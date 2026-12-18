using System.Collections;
using System.Collections.Generic;
using System.IO;
using ProjectC.Items;
using ProjectC.Stats;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UIElements;

namespace ProjectC.Admin
{
    /// <summary>
    /// T-ADM-04: runtime-окно админ-панели (D5 — 8 вкладок, D6 — тоггл F12).
    /// UI построен кодом (UXML нет — см. память проекта: programmatic UI only when no UXML exists).
    /// Паттерн спавна — CharacterWindow: синглтон + Resources.Load fallback
    /// (PanelSettings берём из UI/EscMenuPanelSettings, иначе runtime-дефолт).
    /// Чтение F12 — прямое (Keyboard + legacy Input), как старые HUD-тогглы:
    /// осознанное отклонение от IsActionJustPressed (слот AdminPanel в конфиге
    /// оставлен для KeybindingsWindow-отображения и будущего ребинда L3).
    /// Все действия — через AdminFacade, логики в окне нет.
    /// </summary>
    public class AdminRuntimeWindow : MonoBehaviour
    {
        public static AdminRuntimeWindow Instance { get; private set; }

        private UIDocument _doc;
        private VisualElement _root;
        private VisualElement _tabBar;
        private ScrollView _content;
        private Label _statusLabel;
        private readonly Dictionary<string, Button> _tabButtons = new Dictionary<string, Button>();
        private string _currentTab = "fly";
        private float _slowTimer;
        private float _routeTimer;

        // Поля телепорта (пересоздаются с вкладкой — значения держим здесь).
        private string _tpX = "0";
        private string _tpY = "500";
        private string _tpZ = "0";
        private string _peakIndex = "0";
        private string _timeOfDay = "12";

        private static readonly string[] Tabs =
        {
            "fly", "teleport", "grant", "stats", "respawn", "hud", "world", "route", "tests", "logs", "saves"
        };

        private static readonly Dictionary<string, string> TabTitles = new Dictionary<string, string>
        {
            { "fly", "Полёт" }, { "teleport", "Телепорт" }, { "grant", "Выдача" },
            { "stats", "Статы" },
            { "respawn", "Респавн" },
            { "hud", "HUD" }, { "world", "Мир" }, { "route", "Маршрут" },
            { "tests", "Тесты" }, { "logs", "Логи" }, { "saves", "Сейвы" }
        };

        // T-ADM-12: единая палитра окна (инлайн-стили, UXML/USS у панели нет).
        private static readonly Color PanelBg = new Color(0.055f, 0.062f, 0.085f, 0.97f);
        private static readonly Color PanelBorder = new Color(0.22f, 0.62f, 0.86f, 0.9f);
        private static readonly Color TextMain = new Color(0.93f, 0.95f, 0.98f, 1f);
        private static readonly Color TextDim = new Color(0.60f, 0.67f, 0.76f, 1f);
        private static readonly Color Accent = new Color(0.30f, 0.82f, 1f, 1f);
        private static readonly Color AccentDim = new Color(0.13f, 0.32f, 0.44f, 1f);
        private static readonly Color ButtonBg = new Color(0.14f, 0.17f, 0.23f, 1f);
        private static readonly Color ButtonHover = new Color(0.21f, 0.27f, 0.36f, 1f);
        private static readonly Color FieldBg = new Color(0.085f, 0.095f, 0.13f, 1f);
        private static readonly Color FieldBorder = new Color(0.30f, 0.40f, 0.52f, 1f);
        private static readonly Color Divider = new Color(0.20f, 0.24f, 0.31f, 1f);
        private static readonly Color DangerBorder = new Color(0.78f, 0.30f, 0.32f, 0.9f);
        private static readonly Color DangerText = new Color(1f, 0.55f, 0.55f, 1f);

        public static AdminRuntimeWindow EnsureExists()
        {
            if (Instance != null) return Instance;
            var found = FindAnyObjectByType<AdminRuntimeWindow>();
            if (found != null) return found;
            var go = new GameObject("AdminWindow");
            DontDestroyOnLoad(go);
            return go.AddComponent<AdminRuntimeWindow>();
        }

        public bool IsVisible { get; private set; }

        /// <summary>
        /// T-GT01: административный показ всех знаний и связей в Cloudy Navigator.
        /// Переключатель живёт во вкладке «Мир» F12-панели, состояние переживает закрытие панели.
        /// </summary>
        public static bool ShowAllKnowledge { get; private set; }

        /// <summary>
        /// T-GT01: F12 «Открыть все рецепты крафта» — сессионный клиентский флаг:
        /// CraftingWindow считает все рецепты известными, серверный гейт знания
        /// обходится по RPC-флагу (без DTO на 3000+ id и без записи в сейв).
        /// </summary>
        public static bool OpenAllRecipes { get; private set; }

        public static void SetOpenAllRecipes(bool value)
        {
            OpenAllRecipes = value;
            if (Debug.isDebugBuild) Debug.Log($"[AdminRuntimeWindow] OpenAllRecipes={value}");
        }

        public static void SetShowAllKnowledge(bool value)
        {
            ShowAllKnowledge = value;
            if (Debug.isDebugBuild) Debug.Log($"[AdminRuntimeWindow] ShowAllKnowledge={value}");
        }

        /// <summary>
        /// T-ADM-12: true, пока клавиатурный фокус стоит в текстовом поле админ-панели.
        /// Gameplay-код читает Input System напрямую, поэтому UI Toolkit сам по себе
        /// не мешает P/M/T/F/K открывать окна и срабатывать действиям во время набора.
        /// Состояние вычисляется лениво из FocusController — не зависит от порядка Update
        /// и не залипает при смене вкладки, когда поле уничтожается.
        /// </summary>
        public static bool IsTypingText
        {
            get
            {
                var inst = Instance;
                if (inst == null || !inst.IsVisible || inst._root == null) return false;
                var panel = inst._root.panel;
                if (panel == null) return false;
                var focused = panel.focusController?.focusedElement as VisualElement;
                if (focused == null) return false;
                for (var e = focused; e != null; e = e.parent)
                {
                    if (e is TextField || e is DropdownField) return true;
                    if (e == inst._root) break;
                }
                return false;
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            BuildUI();
            SetVisible(false);
        }

        private void Update()
        {
            bool f12 = false;
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null)
                f12 = UnityEngine.InputSystem.Keyboard.current.f12Key.wasPressedThisFrame;
#else
            f12 = Input.GetKeyDown(KeyCode.F12);
#endif
            if (f12) SetVisible(!IsVisible);

            if (!IsVisible) return;
            _slowTimer += Time.unscaledDeltaTime;
            if (_slowTimer >= 0.5f)
            {
                _slowTimer = 0f;
                RefreshStatus();
            }
            // T-ADM-08: живой список маршрутов — пересборка раз в 2с со сохранением скролла.
            if (_currentTab == "route")
            {
                _routeTimer += Time.unscaledDeltaTime;
                if (_routeTimer >= 2f)
                {
                    _routeTimer = 0f;
                    Vector2 scroll = _content != null ? _content.scrollOffset : Vector2.zero;
                    SwitchTab("route");
                    if (_content != null) _content.scrollOffset = scroll;
                }
            }
        }

        public void SetVisible(bool visible)
        {
            IsVisible = visible;
            if (_root != null) _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            // Курсор — по аналогии с CraftingWindow/CustomisationWindow/CommPanelWindow:
            // открыто = свободная мышь, закрыто = лок обратно в игру (только если сеть слушаем).
            if (visible)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
                SwitchTab(_currentTab);
            }
            else
            {
                var nm = Unity.Netcode.NetworkManager.Singleton;
                if (nm != null && nm.IsListening)
                {
                    UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                    UnityEngine.Cursor.visible = false;
                }
            }
        }

        // ==================== Построение ====================

        private void BuildUI()
        {
            _doc = gameObject.AddComponent<UIDocument>();
            var settings = Resources.Load<UnityEngine.UIElements.PanelSettings>("UI/EscMenuPanelSettings");
            if (settings == null) settings = ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>();
            _doc.panelSettings = settings;
            _doc.sortingOrder = 100;

            _root = new VisualElement();
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.top = 0; _root.style.right = 0; _root.style.bottom = 0;
            _root.style.flexDirection = FlexDirection.Row;
            _root.style.justifyContent = Justify.FlexEnd;
            _root.style.paddingLeft = 12; _root.style.paddingRight = 12;
            _root.style.paddingTop = 12; _root.style.paddingBottom = 12;
            _root.pickingMode = PickingMode.Ignore;
            _doc.rootVisualElement.Add(_root);

            var panel = new VisualElement();
            panel.style.width = 640;
            panel.style.alignSelf = Align.Stretch;
            panel.style.flexShrink = 0;
            // T-ADM-10: цвет наследуется вниз — иначе Label'ы без явного цвета
            // берут тёмный текст из темы рантайма и не читаются на нашем фоне.
            panel.style.color = TextMain;
            panel.style.backgroundColor = PanelBg;
            SetBorder(panel, PanelBorder, 1);
            SetRadius(panel, 12);
            panel.style.paddingLeft = 10; panel.style.paddingRight = 10;
            panel.style.paddingTop = 8; panel.style.paddingBottom = 10;
            panel.pickingMode = PickingMode.Position;
            _root.Add(panel);

            // T-ADM-12: шапка окна с кнопкой закрытия (вместо кнопки внизу).
            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.flexShrink = 0;
            header.style.paddingBottom = 6;
            header.style.borderBottomWidth = 1;
            header.style.borderBottomColor = Divider;
            panel.Add(header);

            var headerTitle = new Label("⚙  АДМИН-ПАНЕЛЬ");
            headerTitle.style.fontSize = 15;
            headerTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            headerTitle.style.color = Accent;
            headerTitle.style.flexGrow = 1;
            header.Add(headerTitle);

            var headerHint = new Label("F12");
            headerHint.style.fontSize = 11;
            headerHint.style.color = TextDim;
            headerHint.style.marginRight = 8;
            header.Add(headerHint);

            var close = new Button(() => SetVisible(false)) { text = "✕" };
            close.style.width = 26; close.style.height = 22;
            close.style.fontSize = 13;
            close.style.color = TextDim;
            close.style.backgroundColor = Color.clear;
            SetBorder(close, Color.clear, 0);
            close.style.unityFontStyleAndWeight = FontStyle.Bold;
            close.RegisterCallback<PointerEnterEvent>(_ => close.style.color = DangerText);
            close.RegisterCallback<PointerLeaveEvent>(_ => close.style.color = TextDim);
            header.Add(close);

            _tabBar = new VisualElement();
            _tabBar.style.flexDirection = FlexDirection.Row;
            _tabBar.style.flexWrap = Wrap.Wrap;
            _tabBar.style.flexShrink = 0;
            _tabBar.style.marginTop = 8;
            _tabBar.style.marginBottom = 6;
            panel.Add(_tabBar);
            _tabButtons.Clear();
            foreach (var tab in Tabs)
            {
                var id = tab;
                var b = new Button(() => SwitchTab(id)) { text = TabTitles[tab] };
                b.style.fontSize = 12;
                b.style.paddingLeft = 9; b.style.paddingRight = 9;
                b.style.paddingTop = 4; b.style.paddingBottom = 4;
                b.style.marginRight = 4; b.style.marginBottom = 4;
                b.style.flexGrow = 0;
                b.style.flexShrink = 0;
                b.style.unityFontStyleAndWeight = FontStyle.Normal;
                SetBorder(b, Divider, 1);
                SetRadius(b, 6);
                b.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    if (_currentTab != id) b.style.backgroundColor = ButtonHover;
                });
                b.RegisterCallback<PointerLeaveEvent>(_ => RefreshTabStyle(id));
                _tabBar.Add(b);
                _tabButtons[id] = b;
            }
            RefreshTabStyles();

            _content = new ScrollView();
            _content.style.flexGrow = 1;
            _content.style.minHeight = 0;
            _content.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            // Не даём контенту уезжать под вертикальный скроллбар.
            _content.contentContainer.style.paddingRight = 10;
            panel.Add(_content);
            StyleScrollbar(_content);

            // T-ADM-12: футер со статусом — фиксированной высоты, чтобы не съедал контент.
            var footer = new VisualElement();
            footer.style.flexShrink = 0;
            footer.style.marginTop = 6;
            footer.style.paddingTop = 6;
            footer.style.borderTopWidth = 1;
            footer.style.borderTopColor = Divider;
            panel.Add(footer);

            _statusLabel = new Label("");
            _statusLabel.style.fontSize = 11;
            _statusLabel.style.color = new Color(0.65f, 0.85f, 0.72f);
            _statusLabel.style.maxHeight = 34;
            _statusLabel.style.overflow = Overflow.Hidden;
            _statusLabel.style.whiteSpace = WhiteSpace.Normal;
            footer.Add(_statusLabel);

            var footerHint = new Label("F12 — закрыть · панель не ставит игру на паузу");
            footerHint.style.fontSize = 10;
            footerHint.style.color = TextDim;
            footerHint.style.marginTop = 3;
            footer.Add(footerHint);
        }

        private void SwitchTab(string id)
        {
            _currentTab = id;
            _routeTimer = 0f;
            RefreshTabStyles();
            // T-ADM-08: строки кораблей широкие — на «Маршруте» разрешаем
            // горизонтальный скролл, на остальных вкладках как было (скрыт).
            _content.horizontalScrollerVisibility = id == "route"
                ? ScrollerVisibility.Auto
                : ScrollerVisibility.Hidden;
            _content.Clear();
            _content.scrollOffset = Vector2.zero;
            switch (id)
            {
                case "fly": BuildFlyTab(); break;
                case "teleport": BuildTeleportTab(); break;
                case "grant": BuildGrantTab(); break;
                case "stats": BuildStatsTab(); break;
                case "respawn": BuildRespawnTab(); break;
                case "hud": BuildHudTab(); break;
                case "world": BuildWorldTab(); break;
                case "route": BuildRouteTab(); break;
                case "tests": BuildTestsTab(); break;
                case "logs": BuildLogsTab(); break;
                case "saves": BuildSavesTab(); break;
            }
            RefreshStatus();
        }

        // ==================== Хелперы ====================

        private AdminFacade Facade() => AdminFacade.EnsureExists();

        private void RefreshTabStyles()
        {
            foreach (var id in _tabButtons.Keys) RefreshTabStyle(id);
        }

        private void RefreshTabStyle(string id)
        {
            if (!_tabButtons.TryGetValue(id, out var b) || b == null) return;
            bool active = id == _currentTab;
            b.style.backgroundColor = active ? AccentDim : ButtonBg;
            b.style.color = active ? Color.white : TextDim;
            b.style.unityFontStyleAndWeight = active ? FontStyle.Bold : FontStyle.Normal;
            SetBorder(b, active ? Accent : Divider, 1);
        }

        private static void SetBorder(VisualElement e, Color color, float width)
        {
            e.style.borderTopWidth = width;
            e.style.borderRightWidth = width;
            e.style.borderBottomWidth = width;
            e.style.borderLeftWidth = width;
            e.style.borderTopColor = color;
            e.style.borderRightColor = color;
            e.style.borderBottomColor = color;
            e.style.borderLeftColor = color;
        }

        private static void SetRadius(VisualElement e, float radius)
        {
            e.style.borderTopLeftRadius = radius;
            e.style.borderTopRightRadius = radius;
            e.style.borderBottomLeftRadius = radius;
            e.style.borderBottomRightRadius = radius;
        }

        /// <summary>Единый стиль кнопки. primary — акцентная, danger — красная (wipe).</summary>
        private static Button StyleButton(Button b, bool primary = false, bool danger = false)
        {
            Color normal = danger ? new Color(0.17f, 0.10f, 0.12f, 1f)
                        : primary ? AccentDim : ButtonBg;
            Color hover = danger ? new Color(0.25f, 0.13f, 0.16f, 1f)
                        : primary ? new Color(0.18f, 0.42f, 0.56f, 1f) : ButtonHover;

            b.style.backgroundColor = normal;
            b.style.color = primary || danger ? Color.white : TextMain;
            b.style.fontSize = 13;
            b.style.whiteSpace = WhiteSpace.Normal;
            b.style.paddingLeft = 8; b.style.paddingRight = 8;
            b.style.paddingTop = 4; b.style.paddingBottom = 4;
            b.style.marginBottom = 2;
            b.style.flexGrow = 0;
            b.style.unityFontStyleAndWeight = primary ? FontStyle.Bold : FontStyle.Normal;
            SetBorder(b, danger ? DangerBorder : primary ? Accent : Divider, 1);
            SetRadius(b, 5);
            b.RegisterCallback<PointerEnterEvent>(_ => b.style.backgroundColor = hover);
            b.RegisterCallback<PointerLeaveEvent>(_ => b.style.backgroundColor = normal);
            return b;
        }

        private void AddSection(string title)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginTop = 10;
            row.style.marginBottom = 5;
            var bar = new VisualElement();
            bar.style.width = 3;
            bar.style.height = 15;
            bar.style.backgroundColor = Accent;
            bar.style.marginRight = 6;
            SetRadius(bar, 2);
            row.Add(bar);
            var l = new Label(title);
            l.style.fontSize = 14;
            l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.color = Accent;
            row.Add(l);
            _content.Add(row);
        }

        private Button AddButton(string label, System.Action onClick, bool primary = false)
        {
            var b = new Button(() => { onClick?.Invoke(); RefreshStatus(); }) { text = label };
            StyleButton(b, primary);
            b.style.width = Length.Percent(100);
            _content.Add(b);
            return b;
        }

        private Label AddLabel(string text, int fontSize = 13)
        {
            var l = new Label(text);
            l.style.fontSize = fontSize;
            l.style.color = TextMain;
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.marginBottom = 2;
            _content.Add(l);
            return l;
        }

        private Toggle AddToggle(string label, bool value, System.Action<bool> onChange)
        {
            var t = new Toggle(label) { value = value };
            t.style.fontSize = 13;
            t.style.color = TextMain;
            t.RegisterValueChangedCallback(e => { onChange?.Invoke(e.newValue); RefreshStatus(); });
            t.style.marginBottom = 4;
            var labelEl = t.Q<Label>(className: "unity-toggle__label");
            if (labelEl != null) labelEl.style.color = TextMain;
            _content.Add(t);
            return t;
        }

        private TextField AddTextRow(string label, string value, System.Action<string> onChange)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 5;
            var l = new Label(label);
            l.style.width = 86;
            l.style.flexShrink = 0;
            l.style.fontSize = 13;
            l.style.color = TextDim;
            row.Add(l);
            var f = new TextField { value = value };
            f.style.flexGrow = 1;
            f.style.flexBasis = 0;
            f.style.minWidth = 0;
            StyleInputField(f);
            f.RegisterValueChangedCallback(e => onChange?.Invoke(e.newValue));
            row.Add(f);
            _content.Add(row);
            return f;
        }

        /// <summary>
        /// T-ADM-12: тема Unity даёт светлый фон поля, а панель наследует белый цвет —
        /// текст ввода был белым по белому. Красим сам инпут явно (inline важнее темы).
        /// </summary>
        private static void StyleInputField(VisualElement field)
        {
            field.style.fontSize = 13;
            field.style.color = TextMain;
            field.style.height = 28;
            field.style.flexShrink = 0;

            // В рантайм-теме поле ввода — это .unity-text-field__input / #unity-text-input
            // (у дропдауна — .unity-base-popup-field__input). Берём все совпадения:
            // внешнему задаём padding, всем — фон/рамку/цвет, иначе белый текст
            // остаётся на светлом фоне темы.
            var inputs = new List<VisualElement>(4);
            void TryAdd(VisualElement el)
            {
                if (el != null && el != field && !inputs.Contains(el)) inputs.Add(el);
            }
            TryAdd(field.Q("unity-text-input"));
            TryAdd(field.Q(className: "unity-text-field__input"));
            TryAdd(field.Q(className: "unity-text-input"));
            TryAdd(field.Q(className: "unity-base-popup-field__input"));
            TryAdd(field.Q(className: "unity-base-field__input"));

            if (inputs.Count == 0)
            {
                field.style.backgroundColor = FieldBg;
                SetBorder(field, FieldBorder, 1);
                SetRadius(field, 5);
                field.style.paddingLeft = 8;
                field.style.paddingRight = 8;
                return;
            }

            for (int i = 0; i < inputs.Count; i++)
            {
                var input = inputs[i];
                input.style.backgroundColor = FieldBg;
                input.style.color = TextMain;
                input.style.justifyContent = Justify.Center;
                SetBorder(input, FieldBorder, 1);
                SetRadius(input, 5);
                if (i == 0)
                {
                    input.style.paddingLeft = 8;
                    input.style.paddingRight = 8;
                }
                var text = input.Q<TextElement>();
                if (text != null)
                {
                    text.style.color = TextMain;
                    text.style.unityTextAlign = TextAnchor.MiddleLeft;
                }
            }

            var outer = inputs[0];
            field.RegisterCallback<FocusInEvent>(_ => SetBorder(outer, Accent, 1));
            field.RegisterCallback<FocusOutEvent>(_ => SetBorder(outer, FieldBorder, 1));
        }

        private static void StyleScrollbar(ScrollView scroll)
        {
            var vertical = scroll.Q<Scroller>(className: "unity-scroller--vertical");
            if (vertical == null) return;
            vertical.style.width = 8;
            vertical.style.backgroundColor = Color.clear;
            var low = vertical.Q(className: "unity-scroller__low-button");
            var high = vertical.Q(className: "unity-scroller__high-button");
            if (low != null) low.style.display = DisplayStyle.None;
            if (high != null) high.style.display = DisplayStyle.None;
            var border = vertical.Q(className: "unity-base-slider__dragger-border");
            if (border != null) border.style.display = DisplayStyle.None;
            var dragger = vertical.Q(className: "unity-base-slider__dragger");
            if (dragger != null)
            {
                dragger.style.width = 5;
                dragger.style.minWidth = 5;
                dragger.style.minHeight = 24;
                dragger.style.backgroundColor = new Color(0.35f, 0.62f, 0.85f, 0.55f);
                SetRadius(dragger, 3);
            }
        }

        private void RefreshStatus()
        {
            if (_statusLabel == null || Facade() == null) return;
            var cheats = Facade().LocalPlayer() != null
                ? Facade().LocalPlayer().GetComponent<AdminMoveCheats>() : null;
            string move = cheats != null
                ? $"god={(cheats.GodMode ? "ON" : "off")} noclip={(cheats.Noclip ? "ON" : "off")} speed=x{cheats.SpeedMult}"
                : "no player";
            string ngo = Facade().GetNgoSummary();
            if (ngo.Length > 120) ngo = ngo.Substring(0, 120);
            _statusLabel.text = $"[{_currentTab}] {move}\n{ngo}";
        }

        // ==================== Вкладки ====================

        private void BuildFlyTab()
        {
            var cheats = Facade().LocalPlayer() != null
                ? Facade().EnsureMoveCheats() : null;
            if (cheats == null) { AddLabel("Нет локального игрока."); return; }

            AddToggle("GOD (бессмертие)", cheats.GodMode, v => Facade().SetGod(v));
            AddToggle("✈ ПОЛЁТ (WASD+E/Q, Shift×4)", cheats.Noclip, v => Facade().SetNoclip(v));
            AddLabel("Скорость бега:");
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            foreach (float m in new[] { 1f, 2f, 5f, 10f })
            {
                float mult = m;
                var b = new Button(() => Facade().SetSpeedMult(mult)) { text = "x" + mult };
                StyleButton(b);
                b.style.flexGrow = 1;
                b.style.fontSize = 13;
                row.Add(b);
            }
            _content.Add(row);

            // Пики: телепорт ИГРОКА (WorldCamera в рантайме нет — см. AdminFacade).
            var peaks = Facade().GetPeaks();
            AddLabel($"Пики ({peaks.Count}):", 13);
            if (peaks.Count == 0)
            {
                AddLabel("WorldGenerator не найден или пиков нет.");
            }
            else
            {
                var nav = new VisualElement();
                nav.style.flexDirection = FlexDirection.Row;
                var prev = new Button(() => PeakStep(-1)) { text = "◀" };
                StyleButton(prev);
                prev.style.flexGrow = 1; prev.style.fontSize = 14;
                var next = new Button(() => PeakStep(1)) { text = "▶" };
                StyleButton(next);
                next.style.flexGrow = 1; next.style.fontSize = 14;
                nav.Add(prev); nav.Add(next);
                _content.Add(nav);
                int show = Mathf.Min(peaks.Count, 15);
                for (int i = 0; i < show; i++)
                {
                    int idx = i;
                    AddButton($"#{idx} {peaks[i].name}", () => Facade().TeleportPlayerToPeak(idx));
                }
                if (peaks.Count > show)
                    AddLabel($"…и ещё {peaks.Count - show} (листай индексом во вкладке Телепорт).", 12);
            }
        }

        private int _peakCursor = -1;

        private void PeakStep(int dir)
        {
            var peaks = Facade().GetPeaks();
            if (peaks.Count == 0) return;
            _peakCursor = (_peakCursor + dir + peaks.Count) % peaks.Count;
            string name = Facade().TeleportPlayerToPeak(_peakCursor);
            if (name != null) _peakIndex = _peakCursor.ToString();
        }

        private void BuildTeleportTab()
        {
            AddTextRow("X:", _tpX, v => _tpX = v);
            AddTextRow("Y:", _tpY, v => _tpY = v);
            AddTextRow("Z:", _tpZ, v => _tpZ = v);
            AddButton("Взять текущие координаты", () =>
            {
                var p = Facade().LocalPlayer();
                if (p == null) return;
                var pos = p.transform.position;
                _tpX = pos.x.ToString("F1"); _tpY = pos.y.ToString("F1"); _tpZ = pos.z.ToString("F1");
                SwitchTab("teleport");
            });
            AddButton("ТЕЛЕПОРТ (сервер если host, иначе локально)", () =>
            {
                if (!float.TryParse(_tpX, out float x)) return;
                if (!float.TryParse(_tpY, out float y)) return;
                if (!float.TryParse(_tpZ, out float z)) return;
                var pos = new Vector3(x, y, z);
                var p = Facade().LocalPlayer();
                if (p != null && Facade().AdminTeleportPlayer(p.OwnerClientId, pos)) return;
                Facade().TeleportLocalPlayer(pos);
            });
            AddTextRow("Пик №:", _peakIndex, v => _peakIndex = v);
            AddButton("К пику №", () =>
            {
                if (int.TryParse(_peakIndex, out int i)) Facade().TeleportToPeak(i);
            });

            // T-ADM-11: основные фермы WorldScene_0_0 (зоны Market_zone_*).
            // Позиции резолвятся фасадом в момент нажатия — FO-безопасно.
            AddLabel("Фермы (WorldScene_0_0):", 14);
            var farms = Facade().GetFarmPoints();
            for (int i = 0; i < farms.Count; i++)
            {
                int idx = i;
                AddButton($"→ {farms[i].Label}", () => Facade().TeleportPlayerToFarm(idx));
            }

            // T-ADM-14: генеративные фермы Гималайя (HimalayaEast_Generated).
            // Список фасада собирается из сцены при открытии вкладки (только коды/имена,
            // без мировых координат), якорь телепорта резолвится при нажатии — FO-безопасно.
            AddSection("Гималайские фермы");
            var generated = Facade().GetGeneratedFarmPoints();
            if (generated.Count == 0)
            {
                AddLabel("HimalayaEast_Generated не найден (WorldScene_0_0 не загружена?).", 12);
            }
            else
            {
                AddLabel($"Найдено ферм: {generated.Count} (центральные k-0 + ветки).", 12);
                int currentCentral = -1;
                VisualElement row = null;
                int inRow = 0;
                foreach (var point in generated)
                {
                    if (point.Central != currentCentral)
                    {
                        currentCentral = point.Central;
                        row = null;
                        inRow = 0;
                        var header = AddLabel($"— Ветка {point.Central}-0 —", 12);
                        header.style.color = TextDim;
                        header.style.marginTop = 6;
                    }
                    if (row == null || inRow >= 3)
                    {
                        row = new VisualElement();
                        row.style.flexDirection = FlexDirection.Row;
                        row.style.marginBottom = 4;
                        _content.Add(row);
                        inRow = 0;
                    }
                    string code = point.Code;
                    var btn = CreateContentButton(code, () => Facade().TeleportPlayerToGeneratedFarm(code));
                    btn.style.flexGrow = 1;
                    btn.style.flexBasis = 0;
                    btn.style.minWidth = 0;
                    btn.style.marginRight = 4;
                    row.Add(btn);
                    inRow++;
                }
            }
        }

        // ==================== Вкладка «Выдача» (T-ADM-10) ====================
        // Деньги: точная сумма + бесконечный режим (сервер, MarketServer).
        // Предметы: каталог ItemRegistry + Resources/Items с поиском, фильтром типа
        // и постраничным списком (2100+ записей в один список не влезают).

        private string _grantSearch = "";
        private int _grantTypeFilter = -1;
        private int _grantPage;
        private string _grantCount = "1";
        private string _creditAmount = "10000";
        private const int GrantPageSize = 25;
        private VisualElement _grantList;
        private Label _grantReport;
        private Label _grantCreditsLabel;
        private Toggle _infiniteToggle;

        private void BuildGrantTab()
        {
            AddSection("💰 Деньги");
            _grantCreditsLabel = AddLabel("Кредитов: " + Facade().GetLocalCreditsText(), 13);
            AddTextRow("Сумма:", _creditAmount, v => _creditAmount = v);

            var presets = new VisualElement();
            presets.style.flexDirection = FlexDirection.Row;
            presets.style.marginBottom = 4;
            string[] presetLabels = { "10 000", "100 000", "1 000 000", "0" };
            float[] presetValues = { 10000f, 100000f, 1000000f, 0f };
            for (int i = 0; i < presetLabels.Length; i++)
            {
                float amount = presetValues[i];
                var preset = CreateContentButton(presetLabels[i], () => ApplyCredits(amount));
                preset.style.flexGrow = 1;
                preset.style.flexBasis = 0;
                preset.style.minWidth = 0;
                presets.Add(preset);
            }
            _content.Add(presets);

            AddButton("УСТАНОВИТЬ СУММУ", () =>
            {
                if (float.TryParse(_creditAmount, out float amount)) ApplyCredits(amount);
                else SetGrantReport("Не число: " + _creditAmount);
            }, true);
            _infiniteToggle = AddToggle("♾ Бесконечные деньги", Facade().InfiniteCreditsEnabled, v =>
            {
                SetGrantReport(Facade().SetInfiniteCredits(v));
                RefreshCreditsLabel();
            });
            AddLabel("Бесконечный режим: сервер раз в секунду возвращает баланс к 999 999 999 CR — покупки не блокируются. " +
                     "Сейв кредитов и торговые операции не меняются. Установка суммы выключает режим.", 11);

            AddSection("📦 Предметы");
            AddTextRow("Поиск:", _grantSearch, v =>
            {
                _grantSearch = v;
                _grantPage = 0;
                RenderGrantList();
            });
            AddTextRow("Кол-во:", _grantCount, v => _grantCount = v);

            var choices = new List<string> { "Все типы" };
            foreach (ItemType type in System.Enum.GetValues(typeof(ItemType)))
                choices.Add(AdminItemCatalog.TypeLabel(type));
            var typeDrop = new DropdownField("Тип", choices, Mathf.Max(0, _grantTypeFilter + 1));
            StyleInputField(typeDrop);
            typeDrop.style.marginBottom = 5;
            var typeLabel = typeDrop.Q<Label>(className: "unity-base-field__label");
            if (typeLabel != null)
            {
                typeLabel.style.color = TextDim;
                typeLabel.style.fontSize = 13;
                typeLabel.style.minWidth = 86;
            }
            typeDrop.RegisterValueChangedCallback(e =>
            {
                _grantTypeFilter = Mathf.Max(-1, choices.IndexOf(e.newValue) - 1);
                _grantPage = 0;
                RenderGrantList();
            });
            _content.Add(typeDrop);

            _grantList = new VisualElement();
            _content.Add(_grantList);
            _grantReport = AddLabel("", 12);
            RenderGrantList();
        }

        private Button CreateContentButton(string label, System.Action onClick)
        {
            var b = new Button(() => { onClick?.Invoke(); RefreshStatus(); }) { text = label };
            StyleButton(b);
            b.style.fontSize = 13;
            b.style.paddingTop = 3; b.style.paddingBottom = 3;
            b.style.marginRight = 4; b.style.marginBottom = 2;
            b.style.flexShrink = 0;
            return b;
        }

        private void ApplyCredits(float amount)
        {
            SetGrantReport(Facade().AdminSetCredits(amount));
            if (_infiniteToggle != null && !Facade().InfiniteCreditsEnabled)
                _infiniteToggle.SetValueWithoutNotify(false);
            RefreshCreditsLabel();
        }

        private void RefreshCreditsLabel()
        {
            if (_grantCreditsLabel != null)
                _grantCreditsLabel.text = "Кредитов: " + Facade().GetLocalCreditsText();
        }

        private void SetGrantReport(string text)
        {
            if (_grantReport != null) _grantReport.text = text ?? string.Empty;
        }

        private void RenderGrantList()
        {
            if (_grantList == null) return;
            _grantList.Clear();

            var all = Facade().GetItemCatalog();
            string search = _grantSearch != null ? _grantSearch.Trim() : "";
            var filtered = new List<AdminItemEntry>();
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                if (_grantTypeFilter >= 0 && (int)e.Type != _grantTypeFilter) continue;
                if (search.Length > 0
                    && e.DisplayName.IndexOf(search, System.StringComparison.OrdinalIgnoreCase) < 0
                    && e.AssetName.IndexOf(search, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                filtered.Add(e);
            }

            int pages = Mathf.Max(1, Mathf.CeilToInt(filtered.Count / (float)GrantPageSize));
            _grantPage = Mathf.Clamp(_grantPage, 0, pages - 1);
            AddLabelTo(_grantList, $"Найдено: {filtered.Count} (стр. {_grantPage + 1}/{pages})", 12);

            var nav = new VisualElement();
            nav.style.flexDirection = FlexDirection.Row;
            nav.Add(CreateContentButton("◀", () =>
            {
                _grantPage = Mathf.Max(0, _grantPage - 1);
                RenderGrantList();
            }));
            nav.Add(CreateContentButton("▶", () =>
            {
                _grantPage++;
                RenderGrantList();
            }));
            nav.Add(CreateContentButton("🔄", () =>
            {
                AdminItemCatalog.Reload();
                _grantPage = 0;
                RenderGrantList();
            }));
            _grantList.Add(nav);

            int start = _grantPage * GrantPageSize;
            int end = Mathf.Min(filtered.Count, start + GrantPageSize);
            for (int i = start; i < end; i++)
            {
                var entry = filtered[i];
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 3;
                row.style.paddingLeft = 6;
                row.style.paddingRight = 5;
                row.style.paddingTop = 4;
                row.style.paddingBottom = 4;
                row.style.backgroundColor = i % 2 == 0
                    ? new Color(0.10f, 0.11f, 0.16f, 1f)
                    : new Color(0.13f, 0.15f, 0.21f, 1f);
                SetRadius(row, 5);

                string idPart = entry.Id > 0 ? $"#{entry.Id}" : "#—";
                string pricePart = entry.BasePrice > 0 ? $" · {entry.BasePrice} CR" : "";
                var textCol = new VisualElement();
                textCol.style.flexGrow = 1;
                textCol.style.flexShrink = 1;
                textCol.style.minWidth = 0;

                var nameLbl = new Label($"{idPart} {entry.DisplayName}");
                nameLbl.style.fontSize = 13;
                nameLbl.style.color = new Color(0.96f, 0.96f, 0.96f, 1f);
                nameLbl.style.minWidth = 0;
                nameLbl.style.whiteSpace = WhiteSpace.Normal;
                nameLbl.style.overflow = Overflow.Hidden;
                nameLbl.style.textOverflow = TextOverflow.Ellipsis;
                textCol.Add(nameLbl);

                var metaLbl = new Label($"{entry.TypeLabel}{pricePart}");
                metaLbl.style.fontSize = 11;
                metaLbl.style.color = new Color(0.6f, 0.82f, 0.95f, 1f);
                metaLbl.style.minWidth = 0;
                metaLbl.style.whiteSpace = WhiteSpace.Normal;
                metaLbl.style.overflow = Overflow.Hidden;
                textCol.Add(metaLbl);
                row.Add(textCol);

                var give = new Button(() => GiveItem(entry)) { text = "Дать" };
                StyleButton(give, true);
                give.style.width = 62;
                give.style.height = 26;
                give.style.fontSize = 12;
                give.style.marginLeft = 8;
                give.style.marginBottom = 0;
                give.style.flexShrink = 0;
                row.Add(give);
                _grantList.Add(row);
            }

            if (filtered.Count == 0)
                AddLabelTo(_grantList, "Ничего не найдено.", 12, new Color(0.75f, 0.75f, 0.75f));
        }

        private void GiveItem(AdminItemEntry entry)
        {
            int count = int.TryParse(_grantCount, out int c)
                ? Mathf.Clamp(c, 1, AdminFacade.AdminGrantMaxCount)
                : 1;
            string report = Facade().AdminGiveItem(entry.Id, entry.AssetName, count);
            SetGrantReport($"{entry.DisplayName} ×{count}: {report}");
        }

        // ==================== Вкладка «Статы» (T-ADM-13) ====================
        // Прямое назначение тиров STR/DEX/INT персонажу, в обход XP.
        // Значение в модели: flat = тир*5+10 (PlayerStats.StatsToFlat), поэтому в поле
        // вводится тир, а рядом показывается flat и текущее состояние персонажа.

        private string _statStrTier = "0";
        private string _statDexTier = "0";
        private string _statIntTier = "0";
        private Label _statReport;

        private void BuildStatsTab()
        {
            AddSection("🧬 Характеристики персонажа");

            bool known = Facade().TryGetLocalStatTiers(out int s, out int d, out int i);
            AddLabel(known
                ? $"Сейчас: STR T{s} ({PlayerStats.StatsToFlat(s)}) · DEX T{d} ({PlayerStats.StatsToFlat(d)}) · " +
                  $"INT T{i} ({PlayerStats.StatsToFlat(i)})"
                : "Сейчас: нет данных (нет локального игрока или снапшота статов)", 12);

            // Поля всегда стартуют с реальных тиров: «Применить» без правок ничего не меняет.
            if (known)
            {
                _statStrTier = s.ToString();
                _statDexTier = d.ToString();
                _statIntTier = i.ToString();
            }

            AddTextRow("STR (тир):", _statStrTier, v => _statStrTier = v);
            AddTextRow("DEX (тир):", _statDexTier, v => _statDexTier = v);
            AddTextRow("INT (тир):", _statIntTier, v => _statIntTier = v);

            AddButton("ПРИМЕНИТЬ STR/DEX/INT", ApplyStats, true);

            AddLabel($"Пресеты ставят все три разом (тир 0..{StatsServer.AdminStatTierMax}):", 12);
            var presets = new VisualElement();
            presets.style.flexDirection = FlexDirection.Row;
            presets.style.marginBottom = 4;
            foreach (int tier in new[] { 0, 5, 10, 20 })
            {
                int t = tier;
                var preset = CreateContentButton($"T{t} ({PlayerStats.StatsToFlat(t)})", () => ApplyStatsTiers(t, t, t));
                preset.style.flexGrow = 1;
                preset.style.flexBasis = 0;
                preset.style.minWidth = 0;
                presets.Add(preset);
            }
            _content.Add(presets);

            AddLabel("1 тир = +5 к характеристике (flat = тир×5+10). Запись идёт на сервер и сразу сохраняется " +
                     "в сейв персонажа; от STR считается max HP, от DEX — меткость/скорость перезарядки, от INT — крит.", 11);
            _statReport = AddLabel("", 12);
        }

        private void ApplyStats()
        {
            if (!int.TryParse(_statStrTier, out int str) ||
                !int.TryParse(_statDexTier, out int dex) ||
                !int.TryParse(_statIntTier, out int intel))
            {
                SetStatsReport("Тиры должны быть целыми числами");
                return;
            }
            ApplyStatsTiers(str, dex, intel);
        }

        private void ApplyStatsTiers(int str, int dex, int intel)
        {
            string a = Facade().AdminSetStatTier(StatType.Strength, str);
            string b = Facade().AdminSetStatTier(StatType.Dexterity, dex);
            string c = Facade().AdminSetStatTier(StatType.Intelligence, intel);

            // Пересобрать вкладку, чтобы «Сейчас» показало применённые значения;
            // отчёт пишем уже в новое дерево элементов.
            SwitchTab("stats");
            SetStatsReport($"{a} · {b} · {c}");
        }

        private void SetStatsReport(string text)
        {
            if (_statReport != null) _statReport.text = text ?? string.Empty;
        }

        private void BuildRespawnTab()
        {
            var points = Facade().GetRespawnPositions();
            if (points.Count == 0) { AddLabel("RespawnManager не найден или точек нет."); return; }
            for (int i = 0; i < points.Count; i++)
            {
                int idx = i;
                Vector3 pos = points[i];
                AddButton($"#{idx}: {pos} →", () => Facade().TeleportLocalPlayer(pos));
            }
            AddLabel("Телепорт локальный; серверный restore при коннекте не трогаем.", 12);
        }

        private bool _perfVisible;
        private bool _sceneVisible = true;
        private bool _daynightVisible = true;

        private void BuildHudTab()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            AddToggle("Perf HUD", _perfVisible, v => { _perfVisible = v; Facade().SetPerfHud(v); });
#endif
            AddToggle("SceneDebug HUD", _sceneVisible, v => { _sceneVisible = v; Facade().SetSceneHud(v); });
            AddToggle("DayNight overlay", _daynightVisible, v => { _daynightVisible = v; Facade().SetDayNightOverlay(v); });
            AddLabel("NGO:", 13);
            AddLabel(Facade().GetNgoSummary(), 12);
        }

        private bool _allRecipesKnown;

        private void BuildWorldTab()
        {
            AddToggle("Открыть все знания и связи", ShowAllKnowledge, SetShowAllKnowledge);
            AddLabel("Cloudy Navigator: показывать всех NPC и фракции, а не только известных игроку.", 12);
            // T-GT01: админ-доступ ко всем рецептам крафта (сессионный флаг + серверный байпас гейта;
            // НЕ путать с «Открыть все знания и связи» выше — та про Cloudy Navigator)
            AddToggle("🔓 Открыть все рецепты крафта (админ, сессия)", _allRecipesKnown, v =>
            {
                _allRecipesKnown = v;
                SetOpenAllRecipes(v);
                Facade().AdminSetAllRecipesKnown(v);
            });
            AddLabel("Включает: все рецепты видны и крафтятся без знаний (INT-гейт остаётся). Выключение закрывает обратно.", 12);

            var slice = FindAnyObjectByType<ProjectC.World.FloatingOrigin.Network.GlobalMotionControlledRebaseSlice>();
            AddLabel(slice != null
                ? $"Rebase: frame={slice.FrameGeneration}, кумулятив={ProjectC.World.FloatingOrigin.Network.GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset}"
                : "RebaseSlice не найден.", 12);
            AddButton("Rebase (F8)", () => Facade().RequestRebase(false));
            AddButton("Rebase + rollback (F9)", () => Facade().RequestRebase(true));
            AddButton("Загрузить чанки здесь", () => Facade().LoadChunksHere());

            var day = FindAnyObjectByType<ProjectC.Core.DayNightController>();
            if (day != null)
            {
                AddLabel($"Время суток: {day.ServerTimeOfDay:F2} (0–24)", 12);
                AddTextRow("Час:", _timeOfDay, v => _timeOfDay = v);
                AddButton("Установить время", () =>
                {
                    if (float.TryParse(_timeOfDay, out float t)) day.SetTimeOfDay(t);
                });
            }
            var storm = FindAnyObjectByType<ProjectC.Core.ServerStormManager>();
            if (storm != null)
                AddLabel($"Шторм глобально: {storm.GlobalStormIntensity:F2}", 12);
        }

        // T-ADM-08: вкладка «Маршрут» — все NPC-корабли + стадия + телепорт 📌.
        // Источники (по приоритету, дедуп по NpcInstanceId):
        //  1) NpcShipZoneRegistry.All — сервер/host, живой реестр контроллеров;
        //  2) FindObjectsByType<NpcShipController> — страховка если реестр пуст;
        //  3) NpcShipClientState.VisibleNpcs — чистый клиент (без transform, только текст).
        // Стадия = NavMode (куда летит прямо сейчас) + NpcShipStatus (FSM) + leg from→to.
        private void BuildRouteTab()
        {
            var controllers = CollectRouteControllers();
            var world = ProjectC.PeacefulShip.Core.NpcShipWorld.Instance;
            var clientState = ProjectC.PeacefulShip.Client.NpcShipClientState.Instance;
            var player = Facade().LocalPlayer();
            Vector3 playerPos = player != null ? player.transform.position : Vector3.zero;
            bool hasPlayer = player != null;

            int worldCount = world != null ? world.AllNpcCount : 0;
            AddLabel($"NPC-кораблей: {controllers.Count} (world={worldCount}, клиент-видимых={clientState?.VisibleNpcs.Count ?? 0})", 13);
            AddButton("🔄 Обновить", () => SwitchTab("route"));

            if (controllers.Count == 0 && (clientState == null || clientState.VisibleNpcs.Count == 0))
            {
                AddLabel("NPC-кораблей не найдено: ни контроллеров на сцене, ни записей клиента.");
                AddLabel("Host/сервер: проверь NpcShipServer (BootstrapScene) и schedule у NpcShipController.", 12);
                return;
            }

            foreach (var c in controllers)
            {
                if (c == null) continue;
                ulong id = c.NpcInstanceId;
                var st = world != null ? world.GetNpc(id) : null;
                var sched = world != null ? world.GetSchedule(id) : null;
                int legCount = sched?.routes?.Length ?? 0;

                string fsm = st != null ? st.Status.ToString() : "—";
                string leg = st != null ? $"{st.CurrentRoute.fromLocationId}→{st.CurrentRoute.toLocationId}" : "—";
                string legIdx = st != null && legCount > 0 ? $"leg {st.ScheduleIndex}/{legCount}" : (st != null ? $"leg {st.ScheduleIndex}" : "");
                string mode = c.CurrentMode.ToString();
                if (c.IsPlayerControlled) mode += " (пилот-игрок!)";
                string pad = string.IsNullOrEmpty(c.AssignedPadId) ? "—" : c.AssignedPadId;
                Vector3 pos = c.transform.position;
                float dist = hasPlayer ? Vector3.Distance(playerPos, pos) : -1f;
                string distStr = hasPlayer ? $"{dist:F0}м" : "—";
                string dwell = c.CurrentMode == ProjectC.PeacefulShip.Stations.NpcShipController.NavMode.Docked
                    ? $"dwell={c.DwellTime:F0}с" : "";

                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.marginBottom = 3;
                row.style.borderBottomWidth = 1;
                row.style.borderBottomColor = new Color(0.25f, 0.25f, 0.3f, 1f);
                row.style.paddingBottom = 3;

                var info = new Label(
                    $"🚢 {c.gameObject.name} (id={id:X})\n" +
                    $"[{mode}] {fsm} | {leg} {legIdx}\n" +
                    $"@({pos.x:F0},{pos.y:F0},{pos.z:F0}) дист={distStr} пад={pad} {dwell}");
                info.style.fontSize = 12;
                info.style.color = new Color(0.92f, 0.92f, 0.92f);
                info.style.whiteSpace = WhiteSpace.Normal;
                info.style.flexGrow = 1;
                info.style.minWidth = 0;
                row.Add(info);

                var pin = new Button(() =>
                {
                    Facade().TeleportPlayerToNpcShip(c.transform.position, c.gameObject.name);
                    RefreshStatus();
                })
                { text = "📌" };
                StyleButton(pin);
                pin.style.width = 44;
                pin.style.fontSize = 16;
                pin.tooltip = $"Телепорт к {c.gameObject.name}";
                row.Add(pin);
                _content.Add(row);
            }

            // Чистый клиент: записи без контроллеров (transform нет — телепорт невозможен).
            if (clientState != null)
            {
                foreach (var v in clientState.VisibleNpcs)
                {
                    bool dup = false;
                    foreach (var c in controllers)
                        if (c != null && c.NpcInstanceId == v.npcInstanceId) { dup = true; break; }
                    if (dup) continue;
                    AddLabel($"🚢 {v.displayName} — {v.statusDisplay} @ {v.currentStationId} (только клиент-запись, transform нет)", 12);
                }
            }

            AddLabel("📌 = телепорт игрока к кораблю (+20м вверх, +10м вбок — корабль в поле зрения).", 12);
        }

        /// <summary>Собрать все NpcShipController сцены, дедуп по NpcInstanceId (0 = без id — по ссылке).</summary>
        private System.Collections.Generic.List<ProjectC.PeacefulShip.Stations.NpcShipController> CollectRouteControllers()
        {
            var result = new System.Collections.Generic.List<ProjectC.PeacefulShip.Stations.NpcShipController>();
            var seen = new System.Collections.Generic.HashSet<ulong>();
            foreach (var kv in ProjectC.PeacefulShip.Network.NpcShipZoneRegistry.All)
            {
                var c = kv.Value;
                if (c == null) continue;
                ulong id = c.NpcInstanceId;
                if (id != 0 && !seen.Add(id)) continue;
                result.Add(c);
            }
            var scene = FindObjectsByType<ProjectC.PeacefulShip.Stations.NpcShipController>();
            foreach (var c in scene)
            {
                if (c == null) continue;
                ulong id = c.NpcInstanceId;
                if (id != 0)
                {
                    if (!seen.Add(id)) continue;
                }
                else if (result.Contains(c)) continue;
                result.Add(c);
            }
            result.Sort((a, b) => string.Compare(a.gameObject.name, b.gameObject.name, System.StringComparison.Ordinal));
            return result;
        }

        // ==================== Вкладка «Тесты» (T-ADM-09) ====================
        // Читает docs/dev/global_needtotest из открытого git по сети —
        // тот же приём что changelog в MainMenuWindow (raw.githubusercontent).
        // Список файлов папки — через GitHub Contents API, сами файлы — по download_url.
        // Только чтение: галочек нет, счётчики считаются из [ ]/[x] в файлах.
        // Состояние Foldout'ов живёт в _testsOpen и переживает пересборки.

        private const string TestsApiUrl =
            "https://api.github.com/repos/boozzeeboom/project-c/contents/docs/dev/global_needtotest?ref=main";

        private Coroutine _testsCoroutine;
        private string _testsStatus = "Не загружено.";
        private readonly Dictionary<string, NeedToTestFile> _testsParsed = new Dictionary<string, NeedToTestFile>();
        private readonly HashSet<string> _testsOpen = new HashSet<string>();
        private VisualElement _testsBody;

        [System.Serializable]
        private struct GitHubContentEntry
        {
            public string name;
            public string type;
            public string download_url;
        }

        [System.Serializable]
        private class GitHubContentList
        {
            public GitHubContentEntry[] items;
        }

        private void BuildTestsTab()
        {
            AddLabel("Ручные тесты из git (docs/dev/global_needtotest). Только чтение.", 12);
            AddLabel(_testsStatus, 12);
            AddButton("🔄 Обновить из GitHub", () => FetchTestsTab());
            _testsBody = new VisualElement();
            _content.Add(_testsBody);
            if (_testsParsed.Count == 0)
            {
                if (_testsCoroutine == null) FetchTestsTab();
                else AddLabelTo(_testsBody, "Загрузка…", 12);
            }
            else RenderTestsTab();
        }

        private void FetchTestsTab()
        {
            if (_testsCoroutine != null) StopCoroutine(_testsCoroutine);
            _testsCoroutine = StartCoroutine(TestsFetchRoutine());
        }

        private IEnumerator TestsFetchRoutine()
        {
            _testsStatus = "Список файлов…";
            RebuildTestsStatus();
            var files = new Dictionary<string, string>(); // fileName → markdown

            // Шаг 1: список .md папки через GitHub Contents API (нужен User-Agent).
            string listError = null;
            using (var req = UnityWebRequest.Get(TestsApiUrl))
            {
                req.timeout = 10;
                req.SetRequestHeader("User-Agent", "ProjectC-AdminPanel");
                req.SetRequestHeader("Accept", "application/vnd.github+json");
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                    listError = string.IsNullOrEmpty(req.error) ? $"HTTP {req.responseCode}" : req.error;
                else
                    CollectTestsApiEntries(req.downloadHandler.text);
            }

            // Шаг 2: скачать каждый .md по download_url (заглушки без URL пропускаем).
            var urls = new List<KeyValuePair<string, string>>(_testsPendingUrls);
            urls.Sort((a, b) => string.Compare(a.Key, b.Key, System.StringComparison.Ordinal));
            _testsPendingUrls.Clear();
            foreach (var kv in urls)
            {
                string fileName = kv.Key;
                _testsStatus = $"Загрузка {fileName}…";
                RebuildTestsStatus();
                using (var req = UnityWebRequest.Get(kv.Value))
                {
                    req.timeout = 10;
                    req.SetRequestHeader("User-Agent", "ProjectC-AdminPanel");
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                        files[fileName] = req.downloadHandler.text;
                    else
                        Debug.LogWarning($"[AdminRuntimeWindow] Tests: {fileName} не скачан: {req.error}");
                }
            }

            // Шаг 3: fallback — локальная рабочая копия, если сеть не отдала ничего.
            if (files.Count == 0)
            {
                string localDir = Path.Combine(Application.dataPath, "..", "docs", "dev", "global_needtotest");
                if (Directory.Exists(localDir))
                {
                    foreach (var path in Directory.GetFiles(localDir, "*.md"))
                    {
                        try { files[Path.GetFileName(path)] = File.ReadAllText(path); }
                        catch (System.Exception e) { Debug.LogWarning($"[AdminRuntimeWindow] Tests: не прочитан {path}: {e.Message}"); }
                    }
                    if (files.Count > 0)
                        _testsStatus = $"GitHub недоступен ({listError ?? "пусто"}) — показана локальная копия.";
                }
                if (files.Count == 0)
                    _testsStatus = $"Не загружено: {listError ?? "файлов нет"}. Проверь сеть / GitHub.";
            }
            else
            {
                _testsStatus = $"Обновлено из GitHub ({files.Count} ф.).";
            }

            _testsParsed.Clear();
            var names = new List<string>(files.Keys);
            names.Sort(System.StringComparer.Ordinal);
            foreach (var name in names)
                _testsParsed[name] = NeedToTestParser.Parse(name, files[name]);

            _testsCoroutine = null;
            // Пересобрать вкладку только если пользователь всё ещё на ней.
            if (IsVisible && _currentTab == "tests") SwitchTab("tests");
            else RefreshStatus();
        }

        private readonly Dictionary<string, string> _testsPendingUrls = new Dictionary<string, string>();

        private void CollectTestsApiEntries(string json)
        {
            _testsPendingUrls.Clear();
            if (string.IsNullOrEmpty(json)) return;
            GitHubContentList list = null;
            try { list = JsonUtility.FromJson<GitHubContentList>("{\"items\":" + json + "}"); }
            catch (System.Exception e) { Debug.LogWarning($"[AdminRuntimeWindow] Tests: API JSON не разобран: {e.Message}"); }
            if (list?.items == null) return;
            foreach (var e in list.items)
            {
                if (e.type != null && !e.type.Equals("file", System.StringComparison.OrdinalIgnoreCase)) continue;
                if (string.IsNullOrEmpty(e.name) || !e.name.EndsWith(".md", System.StringComparison.OrdinalIgnoreCase)) continue;
                if (string.IsNullOrEmpty(e.download_url)) continue;
                _testsPendingUrls[e.name] = e.download_url;
            }
            // files заполнится на шаге 2; здесь только очередь URL.
        }

        private void RebuildTestsStatus()
        {
            if (IsVisible && _currentTab == "tests") SwitchTab("tests");
        }

        private void RenderTestsTab()
        {
            if (_testsBody == null) return;
            _testsBody.Clear();
            var names = new List<string>(_testsParsed.Keys);
            names.Sort(System.StringComparer.Ordinal);
            if (names.Count == 0) { AddLabelTo(_testsBody, "Файлов нет.", 12); return; }
            foreach (var name in names)
            {
                var file = _testsParsed[name];
                int total = 0, done = 0, red = 0, yellow = 0, green = 0;
                foreach (var s in file.Sections)
                    foreach (var it in s.Items)
                    {
                        total++;
                        if (it.Done) done++;
                        else if (it.Priority == "red") red++;
                        else if (it.Priority == "yellow") yellow++;
                        else if (it.Priority == "green") green++;
                    }
                string fileKey = "f:" + name;
                var fileFold = new Foldout
                {
                    text = $"📄 {name} — ✅{done}/{total} (🔴{red} 🟡{yellow} 🟢{green})",
                    value = _testsOpen.Contains(fileKey) || _testsParsed.Count <= 3
                };
                if (fileFold.value) _testsOpen.Add(fileKey);
                fileFold.style.fontSize = 14;
                fileFold.RegisterValueChangedCallback(e =>
                {
                    if (e.newValue) _testsOpen.Add(fileKey);
                    else _testsOpen.Remove(fileKey);
                });
                _testsBody.Add(fileFold);
                if (!string.IsNullOrEmpty(file.Title) && file.Title != name)
                    AddLabelTo(fileFold, file.Title, 13);
                foreach (var q in file.Preamble)
                    AddLabelTo(fileFold, q, 11, new Color(0.65f, 0.7f, 0.75f));
                foreach (var s in file.Sections)
                {
                    int st = s.Items.Count, sd = 0;
                    foreach (var it in s.Items) if (it.Done) sd++;
                    string secKey = fileKey + "|s:" + s.Title;
                    var secFold = new Foldout
                    {
                        text = $"{s.Title} — ✅{sd}/{st}",
                        value = _testsOpen.Contains(secKey)
                    };
                    secFold.style.fontSize = 13;
                    secFold.RegisterValueChangedCallback(e =>
                    {
                        if (e.newValue) _testsOpen.Add(secKey);
                        else _testsOpen.Remove(secKey);
                    });
                    fileFold.Add(secFold);
                    foreach (var q in s.Preamble)
                        AddLabelTo(secFold, q, 11, new Color(0.65f, 0.7f, 0.75f));
                    foreach (var it in s.Items)
                    {
                        var l = new Label((it.Done ? "[x] " : "[ ] ") + it.Text);
                        l.style.fontSize = 12;
                        l.style.whiteSpace = WhiteSpace.Normal;
                        l.style.marginBottom = 2;
                        l.style.color = TestsItemColor(it);
                        secFold.Add(l);
                    }
                }
            }
        }

        private static Color TestsItemColor(NeedToTestItem it)
        {
            if (it.Done) return new Color(0.55f, 0.75f, 0.55f);
            switch (it.Priority)
            {
                case "red": return new Color(1f, 0.55f, 0.55f);
                case "yellow": return new Color(1f, 0.9f, 0.55f);
                case "green": return new Color(0.65f, 0.95f, 0.65f);
                default: return new Color(0.92f, 0.92f, 0.92f);
            }
        }

        private static Label AddLabelTo(VisualElement parent, string text, int fontSize = 13, Color? color = null)
        {
            var l = new Label(text);
            l.style.fontSize = fontSize;
            l.style.color = color ?? new Color(0.92f, 0.92f, 0.92f);
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.marginBottom = 2;
            parent.Add(l);
            return l;
        }

        private bool _logsMuted;

        private void BuildLogsTab()
        {
            AddToggle("MUTE всех дебаг-логов", _logsMuted, v => { _logsMuted = v; Facade().SetLogsMuted(v); });
            AddLabel("Ставит флаги: NpcSpawner, Player/ShipPositionServer, RespawnTracker, PlayerTarget, LocalDensityBuffer, DayNight, Constellation. Сами поля не удаляются.", 12);
        }

        private string _wipeArmed = "";
        private Label _wipeReport;

        private void BuildSavesTab()
        {
            AddLabel("⚠ Удаление сейвов. Первое нажатие — armed, второе — выполнить.", 12);
            AddWipeButton("Всё", () => Facade().WipeAllSaves());
            AddWipeButton("Позиции", () => Facade().WipePositions());
            AddWipeButton("Инвентарь", () => Facade().WipeInventory());
            AddWipeButton("Прогрессия", () => Facade().WipeProgression());
            AddWipeButton("Кастомизация", () => Facade().WipeCustomisation());
            AddWipeButton("Квесты", () => Facade().WipeQuests());
            AddWipeButton("Скилл-бинды", () => Facade().WipeSkillBindings());
            AddWipeButton("Ключи", () => Facade().WipeKeyInstances());
            AddWipeButton("Время мира", () => Facade().WipeWorldTime());
            AddWipeButton("Торговля", () => Facade().WipeTrade());
            AddWipeButton("Шахта", () => Facade().WipeVoxelMine());
            _wipeReport = AddLabel("", 12);
        }

        private void AddWipeButton(string scope, System.Func<string> action)
        {
            var b = new Button(null) { text = $"Wipe: {scope}" };
            StyleButton(b, danger: true);
            b.style.width = Length.Percent(100);
            b.style.marginBottom = 3;
            b.clicked += () =>
            {
                if (_wipeArmed == scope)
                {
                    _wipeArmed = "";
                    string report = action();
                    if (_wipeReport != null) _wipeReport.text = report;
                    b.text = $"Wipe: {scope}";
                }
                else
                {
                    _wipeArmed = scope;
                    b.text = $"Точно {scope}? Жми ещё раз";
                }
                RefreshStatus();
            };
            _content.Add(b);
        }
    }
}
