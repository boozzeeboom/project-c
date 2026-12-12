using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectC.UI.Chart
{
    /// <summary>
    /// Карта неба (клавиша M). v1 — каркас интерфейса:
    /// пергамент, север вверх (WorldNorth), своё место (слежение), порты
    /// из AltitudeCorridorSystem, циркуль (клик = пеленг+дистанция), зум.
    ///
    /// Честные заглушки: слои треков/меток/ветров присутствуют в легенде
    /// как «скоро», данных не выдумывают. Треки/метки/пеленг на метку —
    /// следующие шаги (см. docs/world/world_map/00_CHART_CONCEPT_2026-09-17.md §7).
    ///
    /// Открытие: M (NetworkPlayer → ToggleOpen) везде — и пешком, и в корабле.
    /// Закрытие: M / Esc (свой Esc в Update + регистрация в UIManager) / ✕.
    /// Курсор: как CommPanelWindow — открыли: свободный, закрыли: lock (в игре).
    ///
    /// 🟢 Floating Origin: карта рисуется из живых мировых координат каждый
    /// кадр (своя позиция, центры городов, сетка от мировых осей) — кэшей нет,
    /// сдвиг мира все слои двигает согласованно, хук не нужен. Север — поворот,
    /// от трансляции не зависит (см. WorldNorth).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [DisallowMultipleComponent]
    public class ChartWindow : MonoBehaviour
    {
        public static ChartWindow Instance { get; private set; }

        /// <summary>Окно открыто (для UIManager: Esc-маршрутизация, блок ввода).</summary>
        public bool IsOpen { get; private set; }

        [Header("Ссылки")]
        [Tooltip("UIDocument на этом GameObject. auto-cache в Awake.")]
        [SerializeField] private UIDocument _doc;

        [Header("Вид карты")]
        [Tooltip("Стартовый масштаб: метров на пиксель.")]
        [SerializeField] private float _metersPerPixel = 4f;
        [SerializeField] private float _minMetersPerPixel = 0.5f;
        [SerializeField] private float _maxMetersPerPixel = 64f;

        // T-UI22 S2: обёртка карты — CN-вуаль (сама карта внутри остаётся пергаментом-исключением).
        private static readonly Color VeilFrame = new Color(20f / 255f, 32f / 255f, 49f / 255f, 0.96f);
        private static readonly Color VeilLine = new Color(70f / 255f, 89f / 255f, 112f / 255f, 0.55f);
        private static readonly Color VeilLineSolid = new Color(70f / 255f, 89f / 255f, 112f / 255f);
        private static readonly Color FrameInk = new Color(237f / 255f, 243f / 255f, 251f / 255f);
        private static readonly Color FrameDim = new Color(143f / 255f, 164f / 255f, 191f / 255f);
        private VisualElement _panel; // T-UI22 S2: рама окна (анимация открытия/закрытия)
        private Button _closeButton; // T-UI22 S2: программный фокус при открытии
        private UnityEngine.UIElements.IVisualElementScheduledItem _panelFade; // T-UI22 S2: кадр анимации рамы

        private static readonly Color Parchment = new Color(0.93f, 0.87f, 0.72f);
        private static readonly Color ParchmentDark = new Color(0.84f, 0.77f, 0.61f);
        private static readonly Color Ink = new Color(0.25f, 0.18f, 0.10f);
        private static readonly Color InkFaint = new Color(0.25f, 0.18f, 0.10f, 0.25f);
        private static readonly Color Accent = new Color(0.55f, 0.12f, 0.12f);
        private static readonly Color TowerInk = new Color(0.62f, 0.28f, 0.08f, 0.95f);

        private bool _built;
        private VisualElement _overlay;
        private VisualElement _canvas;
        private Label _readoutLabel;
        private Label _statusLabel;
        private Label _zoomLabel;

        // Легенда треков (оживает, когда журнал пишет)
        private VisualElement _tracksDot;
        private Label _tracksLabel;

        // WORLD-MAP-MARKS: легенда меток + режим постановки + выбор
        private VisualElement _marksDot;
        private Label _marksLabel;
        private Button _placeButton;
        private VisualElement _placePanel;
        private Button[] _placeTypeButtons;
        private TextField _placeNameField;
        private Button _deleteButton;
        private bool _placeMode;
        private ProjectC.World.ChartMarkType _placeType = ProjectC.World.ChartMarkType.Landmark;
        private readonly System.Collections.Generic.List<Label> _markLabels =
            new System.Collections.Generic.List<Label>();
        
        private readonly System.Collections.Generic.List<Label> _houseLabels =
            new System.Collections.Generic.List<Label>();
        private const int MaxHouseLabels = 200;
private const int MaxMarkLabels = 24;

        // T-COMMT10: подписи башен связи в зоне
        private readonly System.Collections.Generic.List<Label> _towerLabels =
            new System.Collections.Generic.List<Label>();
        private const int MaxTowerLabels = 12;

        // T-QKN01: подписи портов (имя коридора в пейнт считалось и не использовалось — анонимные круги)
        private readonly System.Collections.Generic.List<Label> _portLabels =
            new System.Collections.Generic.List<Label>();
        private const int MaxPortLabels = 10;

        // T-QKN01: кэш корня ферм Примума (раньше GameObject.Find на каждый пейнт)
        private GameObject _farmsRootCache;

        // T-KNFACT01: слой известных заводов VEIL (производный от FactoryKnowledgeClientState)
        private VisualElement _factoriesDot;
        private Label _factoriesLabel;
        private readonly System.Collections.Generic.List<Label> _factoryLabels =
            new System.Collections.Generic.List<Label>();
        private const int MaxFactoryLabels = 48;
        private string _selectedFactoryId; // сессионный выбор завода кликом (для readout)

        // WORLD-MAP-PAN: свободный осмотр (иначе только слежение)
        private bool _follow = true;
        private float _freeX, _freeZ;
        private bool _hasFree;
        private bool _dragging;
        private Vector2 _downPos;
        private bool _downMoved;
        private Button _followButton;

        // Циркуль: мировая XZ-точка под кликом (сессионная, не сейвится)
        private bool _hasDivider;
        private Vector3 _dividerWorld;

        private ProjectC.Player.NetworkPlayer _localPlayer;
        private ProjectC.Ship.AltitudeCorridorSystem _corridorSystem;
        private float _lastPaint;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            // Журнал треков пишется всегда (даже с закрытой картой).
            ProjectC.World.ChartTrackRecorder.EnsureExists();
            
            
            ProjectC.World.HouseDiscovery.OnHouseDiscovered += _ => { if (IsOpen) UpdateHouseLabels(); };
ProjectC.World.HouseDiscovery.EnsureExists();
ProjectC.World.ChartMarkManager.EnsureExists();
ProjectC.Knowledge.FactoryKnowledgeClientState.EnsureExists(); // T-KNFACT01
ProjectC.Knowledge.VeilFactoryDiscoveryWatcher.EnsureExists(); // T-KNFACT01

            if (_doc == null) _doc = GetComponent<UIDocument>();
            if (_doc != null && _doc.panelSettings == null)
                Debug.LogWarning("[ChartWindow] panelSettings не задан — назначьте ChartPanelSettings в Inspector.");

            if (transform.parent == null && Application.isPlaying)
                DontDestroyOnLoad(gameObject);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!_built) EnsureBuilt();
            if (!_built) return;

            // Esc — закрыть (свой обработчик; UIManager нас пропускает через IsAnyExternalWindowOpen)
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (IsOpen && kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                // T-QKN01: Esc в поле названия сначала снимает фокус, а не закрывает карту.
                if (IsPlaceNameFocused()) { _placeNameField?.Blur(); return; }
                SetOpen(false);
                return;
            }
            if (!IsOpen) return;

            UpdateReadout();

            // Живая точка и циркуль — перерисовка 10 Гц
            if (Time.unscaledTime - _lastPaint > 0.1f)
            {
                _lastPaint = Time.unscaledTime;
                // T-QKN01: подписи домов — тем же троттлом (раньше обновлялись только при пане/discovery
                // и отставали от точек при следовании за игроком).
                UpdateHouseLabels();
                _canvas?.MarkDirtyRepaint();
            }
        }

        // ==================== OPEN/CLOSE ====================

        public void SetOpen(bool open)
        {
            if (!_built) EnsureBuilt();
            if (!_built) return;
            IsOpen = open;
            if (_overlay != null)
            {
                // T-UI22 S2: закрытие без reduced — fade-out рамы (скрытие в PlayPanelOut),
                // иначе мгновенно. Открытие — fade+slide в PlayPanelIn.
                if (open)
                {
                    _overlay.style.display = DisplayStyle.Flex;
                    _overlay.pickingMode = PickingMode.Position;
                }
                else if (ProjectC.UI.UiMotion.Reduced)
                {
                    _overlay.style.display = DisplayStyle.None;
                    _overlay.pickingMode = PickingMode.Ignore;
                }
                else
                {
                    _overlay.pickingMode = PickingMode.Ignore;
                }
            }
            if (open)
            {
                if (_corridorSystem == null)
                    _corridorSystem = FindAnyObjectByType<ProjectC.Ship.AltitudeCorridorSystem>();
                EnsureLocalPlayer();
                _hasDivider = false;
                UpdateReadout();
                _canvas?.MarkDirtyRepaint();
                _doc?.rootVisualElement?.MarkDirtyRepaint();
                PlayPanelIn();
                _closeButton?.Focus(); // T-UI22 S2: клавиатурный фокус сразу на месте
            }
            else
            {
                PlayPanelOut();
            }

            // Курсор — как CommPanelWindow
            if (open)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
            }
            else
            {
                // T-QKN01: не лочим курсор, если поверх открыто другое окно (P-окно).
                var cw = ProjectC.UI.Client.CharacterWindow.Instance;
                bool otherWindowOpen = cw != null && cw.IsVisible();
                var nm = Unity.Netcode.NetworkManager.Singleton;
                if (!otherWindowOpen && nm != null && nm.IsListening)
                {
                    UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                    UnityEngine.Cursor.visible = false;
                }
            }
        }

        public void ToggleOpen() => SetOpen(!IsOpen);

        // T-UI22 S2: анимация рамы как у остальных окон (opacity + slide, без scale);
        // reduced-motion — мгновенно. Кадр ведёт schedule самой рамы.
        private void PlayPanelIn()
        {
            if (_panel == null) return;
            _panelFade?.Pause();
            if (ProjectC.UI.UiMotion.Reduced || _panel.panel == null)
            {
                _panel.style.opacity = 1f;
                _panel.style.translate = new StyleTranslate(new Translate(0f, 0f, 0f));
                return;
            }
            _panel.style.opacity = 0f;
            _panel.style.translate = new StyleTranslate(new Translate(0f, 16f, 0f));
            float t = 0f;
            const float duration = 0.22f;
            _panelFade = _panel.schedule.Execute(() =>
            {
                t += 0.016f;
                float k = Mathf.Clamp01(t / duration);
                float e = 1f - (1f - k) * (1f - k) * (1f - k);
                _panel.style.opacity = e;
                _panel.style.translate = new StyleTranslate(new Translate(0f, Mathf.Lerp(16f, 0f, e), 0f));
                if (k >= 1f)
                {
                    _panelFade?.Pause();
                    _panel.style.opacity = 1f;
                    _panel.style.translate = new StyleTranslate(new Translate(0f, 0f, 0f));
                }
            }).Every(16);
        }

        private void PlayPanelOut()
        {
            if (_overlay == null) return;
            if (_panel == null || ProjectC.UI.UiMotion.Reduced)
            {
                _panelFade?.Pause();
                _overlay.style.display = DisplayStyle.None;
                if (_panel != null)
                {
                    _panel.style.opacity = 1f;
                    _panel.style.translate = new StyleTranslate(new Translate(0f, 0f, 0f));
                }
                return;
            }
            _panelFade?.Pause();
            float t = 0f;
            const float duration = 0.16f;
            _panelFade = _panel.schedule.Execute(() =>
            {
                t += 0.016f;
                float k = Mathf.Clamp01(t / duration);
                float e = k * k;
                _panel.style.opacity = Mathf.Lerp(1f, 0f, e);
                _panel.style.translate = new StyleTranslate(new Translate(0f, Mathf.Lerp(0f, 10f, e), 0f));
                if (k >= 1f)
                {
                    _panelFade?.Pause();
                    _overlay.style.display = DisplayStyle.None;
                    _panel.style.opacity = 1f;
                    _panel.style.translate = new StyleTranslate(new Translate(0f, 0f, 0f));
                }
            }).Every(16);
        }

        // ==================== BUILD ====================

        private void EnsureBuilt()
        {
            if (_built || _doc == null || _doc.rootVisualElement == null || _doc.panelSettings == null) return;

            _overlay = new VisualElement { name = "chart-overlay" };
            _overlay.style.position = Position.Absolute;
            _overlay.style.left = 0; _overlay.style.right = 0;
            _overlay.style.top = 0; _overlay.style.bottom = 0;
            _overlay.style.alignItems = Align.Center;
            _overlay.style.justifyContent = Justify.Center;
            _overlay.style.backgroundColor = new Color(7f / 255f, 13f / 255f, 24f / 255f, 0.66f); // T-UI22 S2: вуаль-скрим вместо чёрного
            _overlay.style.display = DisplayStyle.None;
            _overlay.pickingMode = PickingMode.Ignore;

            var panel = new VisualElement { name = "chart-panel" };
            panel.style.width = Length.Percent(72);
            panel.style.height = Length.Percent(82);
            panel.style.flexDirection = FlexDirection.Column;
            // T-UI22 S2: рама — CN-вуаль; пергамент остаётся только у самой карты и легенды.
            panel.style.backgroundColor = VeilFrame;
            panel.style.borderTopWidth = 1; panel.style.borderBottomWidth = 1;
            panel.style.borderLeftWidth = 1; panel.style.borderRightWidth = 1;
            panel.style.borderTopColor = VeilLineSolid; panel.style.borderBottomColor = VeilLineSolid;
            panel.style.borderLeftColor = VeilLineSolid; panel.style.borderRightColor = VeilLineSolid;
            panel.style.borderTopLeftRadius = 16; panel.style.borderTopRightRadius = 4;
            panel.style.borderBottomLeftRadius = 4; panel.style.borderBottomRightRadius = 16;
            panel.style.paddingTop = 6; panel.style.paddingBottom = 6;
            panel.style.paddingLeft = 6; panel.style.paddingRight = 6;
            _panel = panel;
            _overlay.Add(panel);
            ProjectC.UI.LiquidGlass.ApplyWindow(panel);

            // --- Шапка ---
            var header = new VisualElement { name = "chart-header" };
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.paddingLeft = 12; header.style.paddingRight = 12;
            header.style.paddingTop = 8; header.style.paddingBottom = 8;
            header.style.borderBottomWidth = 1;
            header.style.borderBottomColor = VeilLine;
            panel.Add(header);

            var title = new Label { name = "chart-title", text = "КАРТА" };
            title.style.fontSize = 20;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = FrameInk;
            header.Add(title);

            var subtitle = new Label { name = "chart-sub", text = "журнал полётов • v1: своё место, порты, циркуль" };
            subtitle.style.fontSize = 11;
            subtitle.style.color = FrameDim;
            header.Add(subtitle);

            var closeBtn = MakeChartButton("×  (M / Esc)", () => SetOpen(false), 12);
            // T-UI22 S2: кнопка закрытия — призрак CN (шапка на вуали, не на пергаменте).
            closeBtn.style.backgroundColor = new Color(38f / 255f, 55f / 255f, 78f / 255f, 0.55f);
            closeBtn.style.color = FrameInk;
            closeBtn.style.borderTopColor = VeilLineSolid; closeBtn.style.borderBottomColor = VeilLineSolid;
            closeBtn.style.borderLeftColor = VeilLineSolid; closeBtn.style.borderRightColor = VeilLineSolid;
            closeBtn.style.borderTopLeftRadius = 6; closeBtn.style.borderTopRightRadius = 6;
            closeBtn.style.borderBottomLeftRadius = 6; closeBtn.style.borderBottomRightRadius = 6;
            _closeButton = closeBtn;
            header.Add(closeBtn);

            // --- Тело: canvas + легенда ---
            var body = new VisualElement { name = "chart-body" };
            body.style.flexDirection = FlexDirection.Row;
            body.style.flexGrow = 1;
            body.style.minHeight = 0;
            panel.Add(body);

            _canvas = new VisualElement { name = "chart-canvas" };
            _canvas.style.flexGrow = 1;
            _canvas.style.minWidth = 0;
            _canvas.style.backgroundColor = Parchment;
            _canvas.style.overflow = Overflow.Hidden; // подписи меток не вылезают на легенду
            _canvas.generateVisualContent += OnChartPaint;
            _canvas.RegisterCallback<PointerDownEvent>(OnCanvasPointerDown);
            _canvas.RegisterCallback<PointerMoveEvent>(OnCanvasPointerMove);
            _canvas.RegisterCallback<PointerUpEvent>(OnCanvasPointerUp);
            _canvas.RegisterCallback<WheelEvent>(OnCanvasWheel);
            body.Add(_canvas);

            var legend = new VisualElement { name = "chart-legend" };
            legend.style.width = 170;
            legend.style.minWidth = 170;
            legend.style.flexShrink = 0;
            legend.style.overflow = Overflow.Hidden; // страховка: контент не рвёт панель
            legend.style.paddingLeft = 10; legend.style.paddingRight = 10;
            legend.style.paddingTop = 10;
            legend.style.borderLeftWidth = 1;
            legend.style.borderLeftColor = VeilLine;
            legend.style.backgroundColor = Parchment; // T-UI22 S2: легенда — часть пергаментного листа карты
            body.Add(legend);

            var layersHdr = new Label { text = "СЛОИ" };
            layersHdr.style.fontSize = 12;
            layersHdr.style.unityFontStyleAndWeight = FontStyle.Bold;
            layersHdr.style.color = Ink;
            layersHdr.style.marginBottom = 6;
            legend.Add(layersHdr);

            legend.Add(MakeLayerRow("● Порты", true, false));
            legend.Add(MakeLayerRow("◆ Башни связи (в зоне)", true, false));
            var tracksRow = MakeLayerRow("— Треки", false, true);
            _tracksDot = tracksRow.childCount > 0 ? tracksRow[0] : null;
            _tracksLabel = tracksRow.childCount > 1 ? tracksRow[1] as Label : null;
            legend.Add(tracksRow);
            var marksRow = MakeLayerRow("✕ Метки", false, true);
            _marksDot = marksRow.childCount > 0 ? marksRow[0] : null;
            _marksLabel = marksRow.childCount > 1 ? marksRow[1] as Label : null;
            legend.Add(marksRow);
            // T-KNFACT01: известные заводы VEIL
            var factoriesRow = MakeLayerRow("▣ Заводы", false, true);
            _factoriesDot = factoriesRow.childCount > 0 ? factoriesRow[0] : null;
            _factoriesLabel = factoriesRow.childCount > 1 ? factoriesRow[1] as Label : null;
            legend.Add(factoriesRow);
            legend.Add(MakeLayerRow("⇴ Ветра (скоро)", false, true));

            // --- Постановка метки ---
            _placeButton = MakeChartButton("＋ Метка", () => SetPlaceMode(!_placeMode), 12);
            _placeButton.style.marginTop = 8;
            _placeButton.style.flexShrink = 0; // легенда-колонка не должна их схлопывать
            legend.Add(_placeButton);

            _placePanel = new VisualElement();
            _placePanel.style.flexDirection = FlexDirection.Column;
            _placePanel.style.display = DisplayStyle.None;
            _placePanel.style.marginTop = 4;
            _placePanel.style.width = Length.Percent(100);
            _placePanel.style.flexShrink = 0; // измерено живьём: 76px вместо 122 — давилась вся панель
            legend.Add(_placePanel);

            // Два явных ряда 2×2: кнопки делят ширину поровну
            // (grow + basis 0 по гайду docs/UI/UI_TOOLKIT_GUIDE.md §4.2).
            // Фиксированные px убраны: внутри скролла ширина вьюпорта гуляет
            // из-за полосы прокрутки, проценты адаптируются сами.
            string[] typeNames = { "Ориент.", "Опасн.", "Замет.", "Цель" };
            _placeTypeButtons = new Button[4];
            for (int row = 0; row < 2; row++)
            {
                var typeRow = new VisualElement();
                typeRow.style.flexDirection = FlexDirection.Row;
                typeRow.style.width = Length.Percent(100);
                typeRow.style.height = 26;
                typeRow.style.minHeight = 26;
                typeRow.style.flexShrink = 0; // см. шапку блока: иначе Yoga давит ряды в 2px
                typeRow.style.marginTop = 2;
                _placePanel.Add(typeRow);
                for (int col = 0; col < 2; col++)
                {
                    int idx = row * 2 + col;
                    var tb = MakeChartButton(typeNames[idx], () =>
                    {
                        _placeType = (ProjectC.World.ChartMarkType)idx;
                        RefreshPlaceTypeButtons();
                    }, 10);
                    tb.style.flexGrow = 1;
                    tb.style.flexBasis = 0;
                    tb.style.minWidth = 0;
                    tb.style.height = 26;
                    tb.style.flexShrink = 0;
                    tb.style.marginLeft = 1; tb.style.marginRight = 1;
                    _placeTypeButtons[idx] = tb;
                    typeRow.Add(tb);
                }
            }

            // Подпись НАД полем: в легенде 170px подпись рядом оставляет
            // вводу ноль пикселей (баг: поле было видно, но не жалось).
            var nameCaption = new Label { text = "Название:" };
            nameCaption.style.fontSize = 10;
            nameCaption.style.color = new Color(0.25f, 0.18f, 0.10f, 0.6f);
            nameCaption.style.marginTop = 4;
            nameCaption.style.flexShrink = 0;
            _placePanel.Add(nameCaption);

            _placeNameField = new TextField();
            _placeNameField.value = "";
            _placeNameField.style.fontSize = 11;
            _placeNameField.style.minWidth = 0;
            _placeNameField.style.width = Length.Percent(100);
            _placeNameField.style.flexShrink = 0;
            _placeNameField.style.height = 24;
            _placePanel.Add(_placeNameField);

            var placeHint = new Label { text = "Клик по карте поставит метку." };
            placeHint.style.fontSize = 10;
            placeHint.style.color = new Color(0.25f, 0.18f, 0.10f, 0.6f);
            placeHint.style.whiteSpace = WhiteSpace.Normal;
            placeHint.style.width = Length.Percent(100);
            placeHint.style.flexShrink = 0;
            _placePanel.Add(placeHint);

            _deleteButton = MakeChartButton("Удалить выбранную", DeleteSelectedMark);
            _deleteButton.style.marginTop = 4;
            _deleteButton.style.flexShrink = 0;
            _deleteButton.style.display = DisplayStyle.None;
            // В легенде, НЕ в _placePanel: панель постановки скрыта в обычном
            // режиме, а удаление нужно именно тогда (баг: кнопка была невидима).
            legend.Add(_deleteButton);

            var zoomHdr = new Label { text = "МАСШТАБ" };
            zoomHdr.style.fontSize = 12;
            zoomHdr.style.unityFontStyleAndWeight = FontStyle.Bold;
            zoomHdr.style.color = Ink;
            zoomHdr.style.marginTop = 12;
            zoomHdr.style.marginBottom = 6;
            legend.Add(zoomHdr);

            var zoomRow = new VisualElement();
            zoomRow.style.flexDirection = FlexDirection.Row;
            zoomRow.style.alignItems = Align.Center;
            zoomRow.style.flexShrink = 0; // та же защита от схлопывания, что у рядов меток
            legend.Add(zoomRow);

            var zoomOut = MakeChartButton("−", () => ChangeZoom(2f));
            zoomOut.style.width = 34;
            zoomOut.style.height = 26;
            zoomOut.style.flexShrink = 0;
            zoomRow.Add(zoomOut);
            var zoomIn = MakeChartButton("+", () => ChangeZoom(0.5f));
            zoomIn.style.width = 34;
            zoomIn.style.height = 26;
            zoomIn.style.flexShrink = 0;
            zoomRow.Add(zoomIn);

            _zoomLabel = new Label { text = "" };
            _zoomLabel.style.fontSize = 11;
            _zoomLabel.style.color = Ink;
            _zoomLabel.style.marginLeft = 6;
            zoomRow.Add(_zoomLabel);

            _followButton = MakeChartButton("◎ Слежение: вкл", ToggleFollow);
            _followButton.style.marginTop = 8;
            _followButton.style.flexShrink = 0;
            legend.Add(_followButton);

            var followNote = new Label { text = "Таскание — свободный осмотр, ◎ — вернуться. Колесо — зум." };
            followNote.style.fontSize = 10;
            followNote.style.color = new Color(0.25f, 0.18f, 0.10f, 0.6f);
            followNote.style.marginTop = 12;
            followNote.style.whiteSpace = WhiteSpace.Normal;
            legend.Add(followNote);

            // --- Адаптивность всего правого блока: контент легенды в скролл ---
            // Корень бед (мерялось живьём: ряды в 2px, панель в 76px): при
            // нехватке высоты Yoga давит shrinkable-элементы колонки, и чинить
            // каждый уровень flexShrink-ами — чинить следствие. В скролле у
            // контента свободная высота: давить нечего, лишнее скроллится.
            // (Паттерн из docs/UI/UI_TOOLKIT_GUIDE.md §4.5.)
            var legendScroll = new ScrollView(ScrollViewMode.Vertical);
            legendScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            legendScroll.style.flexGrow = 1;
            legendScroll.style.minHeight = 0;
            StyleChartScroller(legendScroll);
            var legendContent = new VisualElement { name = "chart-legend-content" };
            legendContent.style.flexDirection = FlexDirection.Column;
            legendContent.style.flexShrink = 0;
            var moving = new System.Collections.Generic.List<VisualElement>();
            foreach (var ch in legend.Children()) moving.Add(ch);
            foreach (var ch in moving) legendContent.Add(ch);
            legendScroll.Add(legendContent);
            legend.Add(legendScroll);

            // --- Подвал: циркуль + статус ---
            var footer = new VisualElement { name = "chart-footer" };
            footer.style.flexDirection = FlexDirection.Row;
            footer.style.alignItems = Align.Center;
            footer.style.justifyContent = Justify.SpaceBetween;
            footer.style.paddingLeft = 12; footer.style.paddingRight = 12;
            footer.style.paddingTop = 6; footer.style.paddingBottom = 8;
            footer.style.borderTopWidth = 1;
            footer.style.borderTopColor = VeilLine;
            panel.Add(footer);

            _readoutLabel = new Label { text = "" };
            _readoutLabel.style.fontSize = 13;
            _readoutLabel.style.color = FrameInk;
            footer.Add(_readoutLabel);

            _statusLabel = new Label { text = "" };
            _statusLabel.style.fontSize = 11;
            _statusLabel.style.color = FrameDim;
            footer.Add(_statusLabel);

            _doc.rootVisualElement.Add(_overlay);

            // Пул подписей меток (дети canvas, поверх painter-слоя, клики пропускают)
            for (int i = 0; i < MaxMarkLabels; i++)
            {
                var ml = new Label { text = "" };
                ml.style.position = Position.Absolute;
                ml.style.fontSize = 10;
                ml.style.color = Ink;
                ml.style.backgroundColor = new Color(0.93f, 0.87f, 0.72f, 0.85f);
                ml.style.paddingLeft = 3; ml.style.paddingRight = 3;
                ml.style.display = DisplayStyle.None;
                ml.pickingMode = PickingMode.Ignore;
                _canvas.Add(ml);
                _markLabels.Add(ml);
            }

            // Дома: labels с номерами
            for (int i = 0; i < MaxHouseLabels; i++)
            {
                var hl = new Label { text = "" };
                hl.style.position = Position.Absolute;
                hl.style.fontSize = 9;
                hl.style.color = new Color(0.2f, 0.45f, 0.2f);
                hl.style.unityFontStyleAndWeight = FontStyle.Bold;
                hl.pickingMode = PickingMode.Ignore;
                hl.style.display = DisplayStyle.None;
                _canvas.Add(hl);
                _houseLabels.Add(hl);
            }

            // T-COMMT10: башни связи в зоне (позывной)
            for (int i = 0; i < MaxTowerLabels; i++)
            {
                var tl = new Label { text = "" };
                tl.style.position = Position.Absolute;
                tl.style.fontSize = 9;
                tl.style.color = TowerInk;
                tl.style.unityFontStyleAndWeight = FontStyle.Bold;
                tl.style.backgroundColor = new Color(0.93f, 0.87f, 0.72f, 0.8f);
                tl.style.paddingLeft = 2;
                tl.style.paddingRight = 2;
                tl.pickingMode = PickingMode.Ignore;
                tl.style.display = DisplayStyle.None;
                _canvas.Add(tl);
                _towerLabels.Add(tl);
            }

            // T-QKN01: подписи портов
            for (int i = 0; i < MaxPortLabels; i++)
            {
                var pl = new Label { text = "" };
                pl.style.position = Position.Absolute;
                pl.style.fontSize = 10;
                pl.style.color = Accent;
                pl.style.unityFontStyleAndWeight = FontStyle.Bold;
                pl.style.backgroundColor = new Color(0.93f, 0.87f, 0.72f, 0.85f);
                pl.style.paddingLeft = 2;
                pl.style.paddingRight = 2;
                pl.pickingMode = PickingMode.Ignore;
                pl.style.display = DisplayStyle.None;
                _canvas.Add(pl);
                _portLabels.Add(pl);
            }

            // T-KNFACT01: подписи заводов
            for (int i = 0; i < MaxFactoryLabels; i++)
            {
                var fl = new Label { text = "" };
                fl.style.position = Position.Absolute;
                fl.style.fontSize = 10;
                fl.style.color = Ink;
                fl.style.unityFontStyleAndWeight = FontStyle.Bold;
                fl.style.backgroundColor = new Color(0.93f, 0.87f, 0.72f, 0.85f);
                fl.style.paddingLeft = 2;
                fl.style.paddingRight = 2;
                fl.pickingMode = PickingMode.Ignore;
                fl.style.display = DisplayStyle.None;
                _canvas.Add(fl);
                _factoryLabels.Add(fl);
            }

            _built = true;
        }

        /// <summary>
        /// Кнопка в стиле пергамента (свои цвета/рамка/паддинги).
        /// Дефолтная тема рисует большие серые кнопки — для карты не годится.
        /// </summary>
        private Button MakeChartButton(string text, System.Action onClick, int fontSize = 11)
        {
            var b = new Button(onClick) { text = text };
            b.style.fontSize = fontSize;
            b.style.color = Ink;
            b.style.backgroundColor = ParchmentDark;
            b.style.borderTopWidth = 1; b.style.borderBottomWidth = 1;
            b.style.borderLeftWidth = 1; b.style.borderRightWidth = 1;
            var bc = new Color(0.25f, 0.18f, 0.10f, 0.55f);
            b.style.borderTopColor = bc; b.style.borderBottomColor = bc;
            b.style.borderLeftColor = bc; b.style.borderRightColor = bc;
            b.style.borderTopLeftRadius = 3; b.style.borderTopRightRadius = 3;
            b.style.borderBottomLeftRadius = 3; b.style.borderBottomRightRadius = 3;
            b.style.paddingTop = 2; b.style.paddingBottom = 2;
            b.style.paddingLeft = 4; b.style.paddingRight = 4;
            return b;
        }

                /// <summary>
        /// Тонкий прозрачный скроллер в чернильных тонах карты.
        /// Те же классы, что в docs/UI/SCROLLBAR_STYLING.md (Unity 6:
        /// unity-scroller__*, unity-base-slider__*), но инлайном — у карты
        /// нет USS, всё runtime-constructed. Кнопки +/− скрыты.
        /// </summary>
        private void StyleChartScroller(ScrollView scroll)
        {
            var scroller = scroll?.verticalScroller;
            if (scroller == null) return;

            scroller.style.width = 6;
            scroller.style.minWidth = 6;
            scroller.style.maxWidth = 6;
            scroller.style.backgroundColor = new Color(0f, 0f, 0f, 0f);
            scroller.style.paddingLeft = 0; scroller.style.paddingRight = 0;
            scroller.style.paddingTop = 0; scroller.style.paddingBottom = 0;
            scroller.style.marginLeft = 0; scroller.style.marginRight = 0;
            scroller.style.marginTop = 0; scroller.style.marginBottom = 0;

            // Кнопки +/− — скрыть
            scroller.Query<VisualElement>(className: "unity-scroller__low-button")
                .ForEach(e => e.style.display = DisplayStyle.None);
            scroller.Query<VisualElement>(className: "unity-scroller__high-button")
                .ForEach(e => e.style.display = DisplayStyle.None);

            // Трек и внутренности — прозрачные
            var transparent = new Color(0f, 0f, 0f, 0f);
            foreach (string cls in new[]
            {
                "unity-scroller__slider",
                "unity-slider__input",
                "unity-base-slider__drag-container",
                "unity-base-slider__tracker",
            })
            {
                scroller.Query<VisualElement>(className: cls)
                    .ForEach(e => e.style.backgroundColor = transparent);
            }

            // Бордер ползунка — скрыть
            scroller.Query<VisualElement>(className: "unity-base-slider__dragger-border")
                .ForEach(e => e.style.display = DisplayStyle.None);

            // Ползунок — тонкий чернильный
            scroller.Query<VisualElement>(className: "unity-base-slider__dragger")
                .ForEach(e =>
                {
                    e.style.backgroundColor = new Color(0.25f, 0.18f, 0.10f, 0.45f);
                    e.style.borderTopLeftRadius = 3; e.style.borderTopRightRadius = 3;
                    e.style.borderBottomLeftRadius = 3; e.style.borderBottomRightRadius = 3;
                    e.style.width = 4;
                    e.style.minWidth = 4;
                    e.style.maxWidth = 4;
                    e.style.minHeight = 24;
                    e.style.borderTopWidth = 0; e.style.borderBottomWidth = 0;
                    e.style.borderLeftWidth = 0; e.style.borderRightWidth = 0;
                });
        }

        private VisualElement MakeLayerRow(string text, bool on, bool dimmed)        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 4;
            var dot = new VisualElement();
            dot.style.width = 10; dot.style.height = 10;
            dot.style.minWidth = 10; dot.style.minHeight = 10;
            dot.style.borderTopLeftRadius = 5; dot.style.borderTopRightRadius = 5;
            dot.style.borderBottomLeftRadius = 5; dot.style.borderBottomRightRadius = 5;
            dot.style.backgroundColor = on ? Accent : new Color(0.25f, 0.18f, 0.10f, 0.25f);
            dot.style.marginRight = 6;
            row.Add(dot);
            var label = new Label { text = text };
            label.style.fontSize = 12;
            label.style.color = dimmed
                ? new Color(0.25f, 0.18f, 0.10f, 0.45f)
                : Ink;
            row.Add(label);
            return row;
        }

        private void ChangeZoom(float mult)
        {
            _metersPerPixel = Mathf.Clamp(_metersPerPixel * mult, _minMetersPerPixel, _maxMetersPerPixel);
            _canvas?.MarkDirtyRepaint();
        }

        // ==================== MARKS: PLACE / SELECT / DELETE ====================

        private void SetPlaceMode(bool on)
        {
            _placeMode = on;
            if (_placePanel != null)
                _placePanel.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (_placeButton != null)
                _placeButton.text = on ? "Отмена" : "＋ Метка";
            if (on) RefreshPlaceTypeButtons();
        }

        private void RefreshPlaceTypeButtons()
        {
            if (_placeTypeButtons == null) return;
            for (int i = 0; i < _placeTypeButtons.Length; i++)
            {
                var tb = _placeTypeButtons[i];
                if (tb == null) continue;
                bool sel = (int)_placeType == i;
                tb.style.backgroundColor = sel ? Accent : ParchmentDark;
                tb.style.color = sel ? Color.white : Ink;
                tb.style.unityFontStyleAndWeight = sel ? FontStyle.Bold : FontStyle.Normal;
            }
        }

        private void DeleteSelectedMark()
        {
            var marks = ProjectC.World.ChartMarkManager.Instance;
            if (marks == null || marks.SelectedId < 0) return;
            marks.RemoveMark(marks.SelectedId);
            _hasDivider = false;
            UpdateReadout();
            _canvas?.MarkDirtyRepaint();
        }

        // ==================== INTERACTION ====================

        private void OnCanvasPointerDown(PointerDownEvent evt)
        {
            if (_canvas == null || evt.button != 0) return;
            // Таскание vs клик различаем по движению (см. Move/Up)
            _dragging = true;
            _downPos = evt.localPosition;
            _downMoved = false;
        }

        private void OnCanvasPointerMove(PointerMoveEvent evt)
        {
            if (!_dragging || _canvas == null || _placeMode) return;
            Vector2 cur = evt.localPosition;
            Vector2 d = cur - _downPos;
            if (!_downMoved && d.magnitude < 3f) return;
            _downMoved = true;
            PanByPixels(d.x, d.y);
            _downPos = cur;
        }

        private void OnCanvasPointerUp(PointerUpEvent evt)
        {
            if (!_dragging) return;
            _dragging = false;
            if (_downMoved || evt.button != 0) return;
            HandleCanvasClick(evt.localPosition);
        }

        private void OnCanvasWheel(WheelEvent evt)
        {
            ChangeZoom(evt.delta.y > 0f ? 1.2f : 1f / 1.2f);
            evt.StopPropagation();
        }

        /// <summary>
        /// T-QKN01: сдвиг сессионной свободной точки и циркуля вместе с миром
        /// (вызывает FO-слайс ShiftChartJournal; раньше после F8 они оставались в старом кадре).
        /// </summary>
        public int ApplyRebaseTranslation(Vector3 translation)
        {
            int shifted = 0;
            if (_hasFree) { _freeX += translation.x; _freeZ += translation.z; shifted++; }
            if (_hasDivider) { _dividerWorld += translation; shifted++; }
            return shifted;
        }

        /// <summary>T-QKN01: фокус в поле названия метки (NetworkPlayer не тогглит карту по M во время печати).</summary>
        public bool IsPlaceNameFocused()
        {
            return _placeNameField != null && _placeNameField.panel != null && _placeNameField.panel.focusController != null
                && _placeNameField.panel.focusController.focusedElement == _placeNameField;
        }

        /// <summary>T-CN01: центрировать карту на мировой точке (свободный режим; слежение за собой выключается).</summary>
        public void FocusWorld(Vector3 worldPos)
        {
            _freeX = worldPos.x;
            _freeZ = worldPos.z;
            _hasFree = true;
            if (_follow)
            {
                _follow = false;
                if (_followButton != null) _followButton.text = "◎ Слежение: выкл";
            }
            UpdateReadout();
            _canvas?.MarkDirtyRepaint();
        }

        private void ToggleFollow()
        {
            _follow = true;
            if (_followButton != null) _followButton.text = "◎ Слежение: вкл";
            UpdateReadout();
            _canvas?.MarkDirtyRepaint();
        }

        /// <summary>Центр карты: слежение за собой или запомненная свободная точка.</summary>
        private bool GetCenter(out float cx, out float cz)
        {
            if (_follow && GetOwnXZ(out cx, out cz)) return true;
            if (_hasFree) { cx = _freeX; cz = _freeZ; return true; }
            cx = 0f; cz = 0f;
            return false;
        }

        private void PanByPixels(float dxPx, float dyPx)
        {
            if (!GetCenter(out float cx, out float cz)) return;
            Vector3 north = ProjectC.World.WorldNorth.NorthDirection;
            float k = 1f / _metersPerPixel;
            if (k <= 0f) return;
            // Обратная проекция экранной дельты в мировую (поворот ортонормален)
            float lx = dxPx / k, up = -dyPx / k;
            _freeX = cx - (lx * north.z + up * north.x);
            _freeZ = cz - (-lx * north.x + up * north.z);
            _hasFree = true;
            if (_follow)
            {
                _follow = false;
                if (_followButton != null) _followButton.text = "◎ Слежение: выкл";
            }
            UpdateReadout();
            
                
UpdateHouseLabels();
                _canvas?.MarkDirtyRepaint();
        }

        private void HandleCanvasClick(Vector2 local)
        {
            // Режим постановки: клик = новая метка
            if (_placeMode)
            {
                if (MapToWorld(local.x, local.y, out float mwx, out float mwz))
                {
                    var marks = ProjectC.World.ChartMarkManager.Instance;
                    if (marks != null)
                        marks.AddMark(new Vector3(mwx, 0f, mwz), _placeType,
                            _placeNameField != null ? _placeNameField.value : "");
                    if (_placeNameField != null) _placeNameField.value = "";
                    SetPlaceMode(false);
                    UpdateReadout();
                    _canvas.MarkDirtyRepaint();
                }
                return;
            }

            // Иначе: клик по метке = выбрать, мимо = циркуль + снять выбор
            if (TryPickMark(local.x, local.y, out int pickedId))
            {
                var marks = ProjectC.World.ChartMarkManager.Instance;
                marks?.Select(pickedId);
                _selectedFactoryId = null; // T-KNFACT01
            }
            else if (TryPickFactory(local.x, local.y, out string pickedFactoryId))
            {
                // T-KNFACT01: клик по ромбу завода = выбор завода (readout важнее циркуля)
                ProjectC.World.ChartMarkManager.Instance?.Deselect();
                _selectedFactoryId = pickedFactoryId;
                _hasDivider = false;
            }
            else
            {
                ProjectC.World.ChartMarkManager.Instance?.Deselect();
                _selectedFactoryId = null; // T-KNFACT01
                if (MapToWorld(local.x, local.y, out float wx, out float wz))
                {
                    _dividerWorld = new Vector3(wx, 0f, wz);
                    _hasDivider = true;
                }
            }
            UpdateReadout();
            _canvas.MarkDirtyRepaint();
        }

        /// <summary>T-KNFACT01: завод под курсором (тот же экранный порог 14px, что у меток).</summary>
        private bool TryPickFactory(float px, float py, out string pickedFactoryId)
        {
            pickedFactoryId = null;
            var state = ProjectC.Knowledge.FactoryKnowledgeClientState.Instance;
            if (state == null || state.KnownCount == 0 || _canvas == null) return false;
            if (!GetCenter(out float cx, out float cz)) return false;
            Vector3 north = ProjectC.World.WorldNorth.NorthDirection;
            float k = 1f / _metersPerPixel;
            float w = _canvas.contentRect.width, h = _canvas.contentRect.height;
            float best = 14f * 14f;
            foreach (var kv in state.Known)
            {
                var entry = kv.Value;
                if (!state.TryGetRuntimePosition(entry, out Vector3 pos)) continue;
                WorldToMap(pos.x, pos.z, cx, cz, north, k, w, h, out float mx, out float my);
                float d2 = (mx - px) * (mx - px) + (my - py) * (my - py);
                if (d2 < best) { best = d2; pickedFactoryId = entry.factoryId; }
            }
            return pickedFactoryId != null;
        }

        /// <summary>Метка под курсором (экранный порог 14px), ближайшая.</summary>
        private bool TryPickMark(float px, float py, out int pickedId)
        {
            pickedId = -1;
            var marks = ProjectC.World.ChartMarkManager.Instance;
            if (marks == null || marks.Count == 0 || _canvas == null) return false;
            if (!GetCenter(out float cx, out float cz)) return false;
            Vector3 north = ProjectC.World.WorldNorth.NorthDirection;
            float k = 1f / _metersPerPixel;
            float w = _canvas.contentRect.width, h = _canvas.contentRect.height;
            float best = 14f * 14f;
            foreach (var m in marks.Marks)
            {
                WorldToMap(m.worldPos.x, m.worldPos.z, cx, cz, north, k, w, h, out float mx, out float my);
                float d2 = (mx - px) * (mx - px) + (my - py) * (my - py);
                if (d2 < best) { best = d2; pickedId = m.id; }
            }
            return pickedId >= 0;
        }

        private void EnsureLocalPlayer()
        {
            if (_localPlayer != null) return;
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) return;
            var players = nm.SpawnManager?.PlayerObjects;
            if (players == null) return;
            foreach (var no in players)
            {
                if (no == null) continue;
                var np = no.GetComponent<ProjectC.Player.NetworkPlayer>();
                if (np != null && np.IsOwner) { _localPlayer = np; return; }
            }
        }

        private bool GetOwnXZ(out float wx, out float wz)
        {
            EnsureLocalPlayer();
            if (_localPlayer != null)
            {
                Vector3 p = _localPlayer.transform.position;
                wx = p.x; wz = p.z;
                return true;
            }
            wx = 0f; wz = 0f;
            return false;
        }

        // Север вверху: yaw севера a = atan2(n.x, n.z);
        // sx = (dx*nz − dz*nx)*k; up = (dx*nx + dz*nz)*k (экранный y вниз = −up).
        private bool WorldToMap(float wx, float wz, float cx, float cz,
            Vector3 north, float k, float w, float h, out float sx, out float sy)
        {
            float dx = wx - cx, dz = wz - cz;
            sx = w * 0.5f + (dx * north.z - dz * north.x) * k;
            sy = h * 0.5f - (dx * north.x + dz * north.z) * k;
            return true;
        }

        private bool MapToWorld(float px, float py, out float wx, out float wz)
        {
            wx = 0f; wz = 0f;
            if (_canvas == null) return false;
            if (!GetCenter(out float cx, out float cz)) return false;
            Vector3 north = ProjectC.World.WorldNorth.NorthDirection;
            float k = 1f / _metersPerPixel;
            float w = _canvas.contentRect.width, h = _canvas.contentRect.height;
            if (w <= 1f || h <= 1f || k <= 0f) return false;
            // Обратное преобразование (матрица поворота ортонормальна — транспонируем)
            float lx = (px - w * 0.5f) / k;
            float up = -(py - h * 0.5f) / k;
            wx = cx + lx * north.z + up * north.x;
            wz = cz - lx * north.x + up * north.z;
            return true;
        }

        private void UpdateReadout()
        {
            if (_readoutLabel == null) return;

            var markManager = ProjectC.World.ChartMarkManager.Instance;
            bool hasSelection = markManager != null && markManager.SelectedId >= 0
                && markManager.TryGetMark(markManager.SelectedId, out _);

            if (hasSelection)
            {
                // Выбранная метка важнее циркуля (якорь будущего пеленга в HUD)
                markManager.TryGetMark(markManager.SelectedId, out var sel);
                _readoutLabel.text = $"✕ {ProjectC.World.ChartMarkManager.TypeName(sel.type)}: {sel.text}";
            }
            else if (!string.IsNullOrEmpty(_selectedFactoryId) && TryGetSelectedFactoryReadout(out string factoryReadout))
            {
                // T-KNFACT01: выбранный завод (клик по ромбу) — имя + пеленг/дистанция живьём.
                _readoutLabel.text = factoryReadout;
            }
            else if (_hasDivider && GetOwnXZ(out float ox, out float oz))
            {
                Vector3 dir = _dividerWorld - new Vector3(ox, 0f, oz);
                dir.y = 0f;
                float dist = dir.magnitude;
                if (dist > 1f)
                {
                    float bearing = ProjectC.World.WorldNorth.GetHeadingDegrees(dir);
                    string rumba = ProjectC.World.WorldNorth.GetCardinalLabel(bearing);
                    _readoutLabel.text = $"ЦИРКУЛЬ: пеленг {bearing:F0}° {rumba} • {dist:F0} м";
                }
                else _readoutLabel.text = "ЦИРКУЛЬ: точка под тобой";
            }
            else
            {
                _readoutLabel.text = "Клик по карте — циркуль: пеленг и дистанция от тебя";
            }

            if (_statusLabel != null)
            {
                string hdg = "HDG —";
                if (_localPlayer != null)
                {
                    Vector3 fwd = _localPlayer.CurrentShip != null
                        ? _localPlayer.CurrentShip.transform.forward
                        : _localPlayer.transform.forward;
                    float h = ProjectC.World.WorldNorth.GetHeadingDegrees(fwd);
                    hdg = $"HDG {h:F0}° {ProjectC.World.WorldNorth.GetCardinalLabel(h)}";
                }
                _statusLabel.text = $"{hdg} • {_metersPerPixel:F1} м/пкс • {(_follow ? "СЛЕДОМ" : "СВОБОДНО")}";
            }
            if (_zoomLabel != null) _zoomLabel.text = $"{_metersPerPixel:F1} м/пкс";

            // Легенда треков: оживает с первыми точками журнала
            var recorder = ProjectC.World.ChartTrackRecorder.Instance;
            int trackCount = recorder != null ? recorder.Count : 0;
            if (_tracksLabel != null)
                _tracksLabel.text = trackCount > 0 ? $"— Треки ({trackCount})" : "— Треки (лети — запишу)";
            if (_tracksDot != null)
            {
                bool live = trackCount > 0;
                _tracksDot.style.backgroundColor = live
                    ? Accent
                    : new Color(0.25f, 0.18f, 0.10f, 0.25f);
                // T-QKN01: ожившая строка легенды больше не приглушена (цвет задавался только при билде).
                if (_tracksLabel != null)
                    _tracksLabel.style.color = live ? Ink : new Color(0.25f, 0.18f, 0.10f, 0.45f);
            }

            // Кнопка удаления видна только при выборе метки
            if (_deleteButton != null)
                _deleteButton.style.display = hasSelection ? DisplayStyle.Flex : DisplayStyle.None;

            // Легенда меток: счётчик
            int markCount = markManager != null ? markManager.Count : 0;
            if (_marksLabel != null)
                _marksLabel.text = markCount > 0 ? $"✕ Метки ({markCount})" : "✕ Метки (кнопка ＋)";
            if (_marksDot != null)
            {
                bool marksLive = markCount > 0;
                _marksDot.style.backgroundColor = marksLive
                    ? Accent
                    : new Color(0.25f, 0.18f, 0.10f, 0.25f);
                if (_marksLabel != null)
                    _marksLabel.style.color = marksLive ? Ink : new Color(0.25f, 0.18f, 0.10f, 0.45f); // T-QKN01
            }

            // T-KNFACT01: легенда заводов (счётчик + оживление строки)
            var factoryState = ProjectC.Knowledge.FactoryKnowledgeClientState.Instance;
            int factoryCount = factoryState != null ? factoryState.KnownCount : 0;
            if (_factoriesLabel != null)
                _factoriesLabel.text = factoryCount > 0 ? $"▣ Заводы ({factoryCount})" : "▣ Заводы (подлетайте к низинам)";
            if (_factoriesDot != null)
            {
                bool factoriesLive = factoryCount > 0;
                _factoriesDot.style.backgroundColor = factoriesLive
                    ? Accent
                    : new Color(0.25f, 0.18f, 0.10f, 0.25f);
                if (_factoriesLabel != null)
                    _factoriesLabel.style.color = factoriesLive ? Ink : new Color(0.25f, 0.18f, 0.10f, 0.45f);
            }

            // Подписи меток из пула (проекция каждый кадр, карта живая)
            UpdateMarkLabels();
            UpdateTowerLabels();
            UpdatePortLabels(); // T-QKN01
            UpdateFactoryLabels(); // T-KNFACT01
        }

        /// <summary>T-KNFACT01: строка readout выбранного завода (живая позиция, FO-безопасно).</summary>
        private bool TryGetSelectedFactoryReadout(out string text)
        {
            text = null;
            var state = ProjectC.Knowledge.FactoryKnowledgeClientState.Instance;
            if (state == null || !state.TryGet(_selectedFactoryId, out var entry)) return false;
            if (!state.TryGetRuntimePosition(entry, out Vector3 pos)) return false;
            if (!GetOwnXZ(out float ox, out float oz)) return false;
            Vector3 dir = pos - new Vector3(ox, 0f, oz);
            dir.y = 0f;
            float dist = dir.magnitude;
            string name = string.IsNullOrEmpty(entry.displayName) ? entry.factoryId : entry.displayName;
            if (dist > 1f)
            {
                float bearing = ProjectC.World.WorldNorth.GetHeadingDegrees(dir);
                string rumba = ProjectC.World.WorldNorth.GetCardinalLabel(bearing);
                text = $"▣ {name}: пеленг {bearing:F0}° {rumba} • {dist:F0} м";
            }
            else text = $"▣ {name}";
            return true;
        }

        /// <summary>T-KNFACT01: подписи известных заводов (пул, проекция как у башен).</summary>
        private void UpdateFactoryLabels()
        {
            if (_canvas == null || _factoryLabels.Count == 0) return;
            var rect = _canvas.contentRect;
            float w = rect.width, h = rect.height;
            if (w <= 1f || h <= 1f) return;
            if (!GetCenter(out float cx, out float cz)) return;

            var state = ProjectC.Knowledge.FactoryKnowledgeClientState.Instance;
            int shown = 0;
            if (state != null && state.KnownCount > 0)
            {
                Vector3 north = ProjectC.World.WorldNorth.NorthDirection;
                float k = 1f / _metersPerPixel;
                foreach (var kv in state.Known)
                {
                    if (shown >= _factoryLabels.Count) break;
                    var entry = kv.Value;
                    if (!state.TryGetRuntimePosition(entry, out Vector3 pos)) continue;
                    WorldToMap(pos.x, pos.z, cx, cz, north, k, w, h, out float fx, out float fy);
                    if (fx < -60 || fy < -30 || fx > w + 60 || fy > h + 30) continue;
                    var lb = _factoryLabels[shown++];
                    lb.text = "▣ " + (string.IsNullOrEmpty(entry.displayName) ? entry.factoryId : entry.displayName);
                    lb.style.left = fx + 8f;
                    lb.style.top = fy - 9f;
                    lb.style.display = DisplayStyle.Flex;
                }
            }
            for (int i = shown; i < _factoryLabels.Count; i++)
                _factoryLabels[i].style.display = DisplayStyle.None;
        }

        /// <summary>T-QKN01: имена портов рядом с кругами (пул, проекция как у башен).</summary>
        private void UpdatePortLabels()
        {
            if (_canvas == null || _portLabels.Count == 0) return;
            var rect = _canvas.contentRect;
            float w = rect.width, h = rect.height;
            if (w <= 1f || h <= 1f) return;
            if (!GetCenter(out float cx, out float cz)) return;

            if (_corridorSystem == null)
                _corridorSystem = FindAnyObjectByType<ProjectC.Ship.AltitudeCorridorSystem>();

            int shown = 0;
            if (_corridorSystem != null && _corridorSystem.corridors != null)
            {
                Vector3 north = ProjectC.World.WorldNorth.NorthDirection;
                float k = 1f / _metersPerPixel;
                foreach (var c in _corridorSystem.corridors)
                {
                    if (shown >= _portLabels.Count) break;
                    if (c == null || !c.HasValidCityZone) continue;
                    string name = string.IsNullOrEmpty(c.displayName) ? c.corridorId : c.displayName;
                    Vector3 center = c.RuntimeCityCenter;
                    WorldToMap(center.x, center.z, cx, cz, north, k, w, h, out float px, out float py);
                    if (px < -60 || py < -30 || px > w + 60 || py > h + 30) continue;
                    var lb = _portLabels[shown++];
                    lb.text = name;
                    lb.style.left = px + 8f;
                    lb.style.top = py - 9f;
                    lb.style.display = DisplayStyle.Flex;
                }
            }
            for (int i = shown; i < _portLabels.Count; i++)
                _portLabels[i].style.display = DisplayStyle.None;
        }

        // ==================== T-COMMT10: БАШНИ СВЯЗИ ====================

        /// <summary>Позиция своего судна (в корабле) или персонажа — для зон связи.</summary>
        private bool GetViewerXZ(out float wx, out float wz)
        {
            EnsureLocalPlayer();
            if (_localPlayer != null)
            {
                Vector3 p = _localPlayer.IsInShip && _localPlayer.CurrentShip != null
                    ? _localPlayer.CurrentShip.transform.position
                    : _localPlayer.transform.position;
                wx = p.x;
                wz = p.z;
                return true;
            }
            return GetOwnXZ(out wx, out wz);
        }

        /// <summary>
        /// Отметки башен, в чью зону связи мы уже вошли. Появляются «сами» при
        /// подлёте и исчезают после выхода из зоны — это не постоянные метки.
        /// </summary>
        private void UpdateTowerLabels()
        {
            if (_canvas == null || _towerLabels.Count == 0) return;
            var rect = _canvas.contentRect;
            float w = rect.width, h = rect.height;
            if (w <= 1f || h <= 1f) return;
            if (!GetCenter(out float cx, out float cz)) return;
            if (!GetViewerXZ(out float vx, out float vz)) return;

            Vector3 north = ProjectC.World.WorldNorth.NorthDirection;
            float k = 1f / _metersPerPixel;
            var towers = ProjectC.World.CommTowers.CommTowerRegistry.Towers;

            int shown = 0;
            for (int i = 0; i < towers.Count && shown < _towerLabels.Count; i++)
            {
                var tower = towers[i];
                if (tower == null || !tower.IsOperational) continue;
                if (!tower.IsInZoneXZ(vx, vz)) continue;
                Vector3 tp = tower.WorldPosition;
                WorldToMap(tp.x, tp.z, cx, cz, north, k, w, h, out float mx, out float my);
                if (mx < -40 || my < -40 || mx > w + 40 || my > h + 40) continue;
                var lb = _towerLabels[shown++];
                lb.text = "◆ " + tower.Callsign;
                lb.style.left = mx + 8f;
                lb.style.top = my - 8f;
                lb.style.display = DisplayStyle.Flex;
            }
            for (int i = shown; i < _towerLabels.Count; i++)
                _towerLabels[i].style.display = DisplayStyle.None;
        }

        private void UpdateMarkLabels()
        {
            if (_markLabels == null || _markLabels.Count == 0 || _canvas == null) return;
            var marks = ProjectC.World.ChartMarkManager.Instance;
            int shown = 0;
            if (marks != null && marks.Count > 0 && GetCenter(out float cx, out float cz))
            {
                Vector3 north = ProjectC.World.WorldNorth.NorthDirection;
                float k = 1f / _metersPerPixel;
                float w = _canvas.contentRect.width, h = _canvas.contentRect.height;
                if (w > 1f && h > 1f)
                {
                    foreach (var m in marks.Marks)
                    {
                        if (shown >= _markLabels.Count) break;
                        WorldToMap(m.worldPos.x, m.worldPos.z, cx, cz, north, k, w, h,
                            out float mx, out float my);
                        if (mx < -80 || my < -80 || mx > w + 80 || my > h + 80) continue;
                        var lb = _markLabels[shown++];
                        lb.text = m.text;
                        lb.style.left = mx + 10f;
                        lb.style.top = my - 9f;
                        lb.style.display = DisplayStyle.Flex;
                    }
                }
            }
            for (int i = shown; i < _markLabels.Count; i++)
                _markLabels[i].style.display = DisplayStyle.None;
        }

        
    private void UpdateHouseLabels()
    {
        if (_canvas == null || !_built) return;
        var rect = _canvas.contentRect;
        float w = rect.width, h = rect.height;
        if (w <= 1f || h <= 1f) return;
        if (!GetCenter(out float cx, out float cz)) return;
        Vector3 north = ProjectC.World.WorldNorth.NorthDirection;
        float k = 1f / _metersPerPixel;

        var hd = ProjectC.World.HouseDiscovery.Instance;
        int shown = 0;
        if (hd != null)
        {
            foreach (var entry in hd.Discovered)
            {
                if (shown >= MaxHouseLabels) break;
                WorldToMap(entry.worldPos.x, entry.worldPos.z, cx, cz, north, k, w, h, out float mx, out float my);
                if (mx < -40 || my < -40 || mx > w + 40 || my > h + 40) continue;
                var lb = _houseLabels[shown++];
                lb.text = entry.houseId;
                lb.style.left = mx + 4f;
                lb.style.top = my - 10f;
                lb.style.display = DisplayStyle.Flex;
            }
        }
        for (int i = shown; i < _houseLabels.Count; i++)
            _houseLabels[i].style.display = DisplayStyle.None;
    }

// ==================== PAINT ====================

        private void OnChartPaint(MeshGenerationContext ctx)
        {
            var rect = _canvas != null ? _canvas.contentRect : new Rect(0, 0, 100, 100);
            var painter = ctx.painter2D;
            float w = rect.width, h = rect.height;
            if (w <= 1f || h <= 1f) return;

            Vector3 north = ProjectC.World.WorldNorth.NorthDirection;
            float k = 1f / _metersPerPixel;
            bool hasCenter = GetCenter(out float cx, out float cz);
            bool hasOwn = GetOwnXZ(out float ownWX, out float ownWZ);
            if (!hasCenter) return; // не за кем следить и свободной точки нет — пустой пергамент

            // --- Сетка (шаг подбираем под зум, привязка к мировым осям) ---
            float targetPx = 90f;
            float rawStep = _metersPerPixel * targetPx;
            float step = NiceStep(rawStep);
            painter.strokeColor = InkFaint;
            painter.lineWidth = 1f;
            if (step > 0f)
            {
                // Вертикальные: мировые x = m*step
                float xMin = cx - (w * 0.5f) / k, xMax = cx + (w * 0.5f) / k;
                for (float gx = Mathf.Floor(xMin / step) * step; gx <= xMax; gx += step)
                {
                    // Линия постоянного мирового x — рисуем через две точки далеко по z
                    WorldToMap(gx, cz - (h / k), cx, cz, north, k, w, h, out float ax, out float ay);
                    WorldToMap(gx, cz + (h / k), cx, cz, north, k, w, h, out float bx, out float by);
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(ax, ay));
                    painter.LineTo(new Vector2(bx, by));
                    painter.Stroke();
                }
                float zMin = cz - (h * 0.5f) / k, zMax = cz + (h * 0.5f) / k;
                for (float gz = Mathf.Floor(zMin / step) * step; gz <= zMax; gz += step)
                {
                    WorldToMap(cx - (w / k), gz, cx, cz, north, k, w, h, out float ax, out float ay);
                    WorldToMap(cx + (w / k), gz, cx, cz, north, k, w, h, out float bx, out float by);
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(ax, ay));
                    painter.LineTo(new Vector2(bx, by));
                    painter.Stroke();
                }
            }

            // --- Порты (городские коридоры в текущем кадре FO) ---
            if (_corridorSystem == null)
                _corridorSystem = FindAnyObjectByType<ProjectC.Ship.AltitudeCorridorSystem>();
            if (_corridorSystem != null && _corridorSystem.corridors != null)
            {
                foreach (var c in _corridorSystem.corridors)
                {
                    if (c == null || !c.HasValidCityZone) continue;
                    string name = string.IsNullOrEmpty(c.displayName) ? c.corridorId : c.displayName;
                    Vector3 center = c.RuntimeCityCenter;
                    WorldToMap(center.x, center.z, cx, cz, north, k, w, h, out float px, out float py);
                    if (px < -50 || py < -50 || px > w + 50 || py > h + 50) continue;
                    // Круг города по радиусу
                    float pr = c.cityRadius * k;
                    painter.strokeColor = Accent;
                    painter.lineWidth = 1.5f;
                    painter.BeginPath();
                    painter.Arc(new Vector2(px, py), Mathf.Max(4f, pr), 0, 360);
                    painter.Stroke();
                    // Точка-порт
                    painter.fillColor = Accent;
                    painter.BeginPath();
                    painter.Arc(new Vector2(px, py), 3.5f, 0, 360);
                    painter.Fill();
                }
            }

            
            // --- T-COMMT10: башни связи в зоне (видны при подлёте) ---
            var towerList = ProjectC.World.CommTowers.CommTowerRegistry.Towers;
            if (towerList.Count > 0 && GetViewerXZ(out float vx, out float vz))
            {
                painter.lineWidth = 1.5f;
                for (int i = 0; i < towerList.Count; i++)
                {
                    var tower = towerList[i];
                    if (tower == null || !tower.IsOperational) continue;
                    if (!tower.IsInZoneXZ(vx, vz)) continue;
                    Vector3 tp = tower.WorldPosition;
                    WorldToMap(tp.x, tp.z, cx, cz, north, k, w, h, out float tx, out float ty);
                    if (tx < -30 || ty < -30 || tx > w + 30 || ty > h + 30) continue;

                    painter.fillColor = TowerInk;
                    painter.strokeColor = Parchment;
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(tx, ty - 6f));
                    painter.LineTo(new Vector2(tx + 6f, ty));
                    painter.LineTo(new Vector2(tx, ty + 6f));
                    painter.LineTo(new Vector2(tx - 6f, ty));
                    painter.ClosePath();
                    painter.Fill();
                    painter.Stroke();
                }
            }

            // --- Дома (открытые при подходе) + фермы Примума ---
            var houseDiscovery = ProjectC.World.HouseDiscovery.Instance;
            if (houseDiscovery != null)
            {
                foreach (var hd in houseDiscovery.Discovered)
                {
                    WorldToMap(hd.worldPos.x, hd.worldPos.z, cx, cz, north, k, w, h, out float hx, out float hy);
                    if (hx < -30 || hy < -30 || hx > w + 30 || hy > h + 30) continue;
                    painter.fillColor = new Color(0.2f, 0.45f, 0.2f, 0.9f);
                    painter.BeginPath();
                    painter.Arc(new Vector2(hx, hy), 4f, 0, 360);
                    painter.Fill();
                    // номер
                    // (отрисовка текста через UIDocument labels — отдельный шаг; здесь только точка)
                }
            }
            // Фермы Примума (всегда видны как поселения)
            // T-QKN01: корень кэшируем (Unity fake-null сам сбросит после выгрузки сцены).
            if (_farmsRootCache == null) _farmsRootCache = GameObject.Find("Primum_farms");
            var farmRoot = _farmsRootCache;
            if (farmRoot != null)
            {
                foreach (Transform child in farmRoot.transform)
                {
                    Vector3 fp = child.position;
                    WorldToMap(fp.x, fp.z, cx, cz, north, k, w, h, out float fx, out float fy);
                    if (fx < -30 || fy < -30 || fx > w + 30 || fy > h + 30) continue;
                    painter.strokeColor = new Color(0.55f, 0.35f, 0.12f);
                    painter.lineWidth = 1.5f;
                    painter.BeginPath();
                    painter.Arc(new Vector2(fx, fy), 6f, 0, 360);
                    painter.Stroke();
                }
            }
// --- Треки: свой пройденный путь (давность = прозрачность) ---
            var trackRecorder = ProjectC.World.ChartTrackRecorder.Instance;
            if (trackRecorder != null && trackRecorder.Count > 1)
            {
                double nowUtc = ProjectC.World.ChartTrackRecorder.NowUtcSeconds();
                var pts = trackRecorder.Points;
                bool hasPrev = false;
                float ppx = 0f, ppy = 0f;
                double prevUtc = 0;
                painter.lineWidth = 2f;
                for (int i = 0; i < pts.Count; i++)
                {
                    var tp = pts[i];
                    if (tp.source != ProjectC.World.ChartTrackSource.Self) continue; // чужие слои — позже
                    WorldToMap(tp.worldPos.x, tp.worldPos.z, cx, cz, north, k, w, h, out float tx, out float ty);
                    bool onScreen = tx > -100f && ty > -100f && tx < w + 100f && ty < h + 100f;
                    if (!onScreen) { hasPrev = false; continue; }
                    if (hasPrev)
                    {
                        // Разрыв телепорта: респаун/вход не тянут линию через карту
                        float segMeters = Vector2.Distance(new Vector2(ppx, ppy), new Vector2(tx, ty)) * _metersPerPixel;
                        double gapSec = tp.utcSeconds - prevUtc;
                        if (segMeters < 5000f && gapSec < 1800.0)
                        {
                            // Свежий — яркий, старый — выцветает (концепт §4)
                            float ageMin = (float)((nowUtc - tp.utcSeconds) / 60.0);
                            float alpha = ageMin < 10f ? 0.85f : Mathf.Max(0.15f, 0.85f - (ageMin - 10f) / 170f * 0.7f);
                            painter.strokeColor = new Color(Ink.r, Ink.g, Ink.b, alpha);
                            painter.BeginPath();
                            painter.MoveTo(new Vector2(ppx, ppy));
                            painter.LineTo(new Vector2(tx, ty));
                            painter.Stroke();
                        }
                    }
                    ppx = tx; ppy = ty; prevUtc = tp.utcSeconds;
                    hasPrev = true;
                }
            }

            // --- Метки: иконки по типам + кольцо выбора ---
            var markManager = ProjectC.World.ChartMarkManager.Instance;
            if (markManager != null && markManager.Count > 0)
            {
                foreach (var mk in markManager.Marks)
                {
                    WorldToMap(mk.worldPos.x, mk.worldPos.z, cx, cz, north, k, w, h, out float mx, out float my);
                    if (mx < -40 || my < -40 || mx > w + 40 || my > h + 40) continue;
                    Vector2 c = new Vector2(mx, my);
                    switch (mk.type)
                    {
                        case ProjectC.World.ChartMarkType.Danger:
                            // Красный треугольник
                            painter.strokeColor = Accent;
                            painter.lineWidth = 2.5f;
                            painter.BeginPath();
                            painter.MoveTo(new Vector2(mx, my - 8f));
                            painter.LineTo(new Vector2(mx + 7f, my + 5f));
                            painter.LineTo(new Vector2(mx - 7f, my + 5f));
                            painter.ClosePath();
                            painter.Stroke();
                            break;
                        case ProjectC.World.ChartMarkType.Note:
                            // Чернильный квадрат
                            painter.strokeColor = Ink;
                            painter.lineWidth = 2f;
                            painter.BeginPath();
                            painter.MoveTo(new Vector2(mx - 5f, my - 5f));
                            painter.LineTo(new Vector2(mx + 5f, my - 5f));
                            painter.LineTo(new Vector2(mx + 5f, my + 5f));
                            painter.LineTo(new Vector2(mx - 5f, my + 5f));
                            painter.ClosePath();
                            painter.Stroke();
                            break;
                        case ProjectC.World.ChartMarkType.Destination:
                            // Двойное кольцо цели
                            painter.strokeColor = Accent;
                            painter.lineWidth = 2f;
                            painter.BeginPath();
                            painter.Arc(c, 5f, 0, 360);
                            painter.Stroke();
                            painter.lineWidth = 1f;
                            painter.BeginPath();
                            painter.Arc(c, 9f, 0, 360);
                            painter.Stroke();
                            break;
                        default:
                            // Ориентир: чернильное кольцо
                            painter.strokeColor = Ink;
                            painter.lineWidth = 2f;
                            painter.BeginPath();
                            painter.Arc(c, 6f, 0, 360);
                            painter.Stroke();
                            break;
                    }
                    if (mk.id == markManager.SelectedId)
                    {
                        painter.strokeColor = Accent;
                        painter.lineWidth = 1.5f;
                        painter.BeginPath();
                        painter.Arc(c, 13f, 0, 360);
                        painter.Stroke();
                    }
                }
            }

            // --- T-KNFACT01: известные заводы VEIL (ромб с трубой; слой производный от знаний) ---
            var factoryState = ProjectC.Knowledge.FactoryKnowledgeClientState.Instance;
            if (factoryState != null && factoryState.KnownCount > 0)
            {
                var factoryFill = new Color(0.35f, 0.20f, 0.08f, 0.95f);
                foreach (var kv in factoryState.Known)
                {
                    var entry = kv.Value;
                    if (!factoryState.TryGetRuntimePosition(entry, out Vector3 fpos)) continue;
                    WorldToMap(fpos.x, fpos.z, cx, cz, north, k, w, h, out float fx, out float fy);
                    if (fx < -20 || fy < -20 || fx > w + 20 || fy > h + 20) continue;
                    // Ромб 7px
                    painter.fillColor = factoryFill;
                    painter.strokeColor = Parchment;
                    painter.lineWidth = 1.5f;
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(fx, fy - 7f));
                    painter.LineTo(new Vector2(fx + 7f, fy));
                    painter.LineTo(new Vector2(fx, fy + 7f));
                    painter.LineTo(new Vector2(fx - 7f, fy));
                    painter.ClosePath();
                    painter.Fill();
                    painter.Stroke();
                    // «Труба» — мелкая риска вверх от ромба (дымящийся завод читается сразу)
                    painter.strokeColor = factoryFill;
                    painter.lineWidth = 1.5f;
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(fx, fy - 7f));
                    painter.LineTo(new Vector2(fx, fy - 12f));
                    painter.Stroke();
                    if (entry.factoryId == _selectedFactoryId)
                    {
                        painter.strokeColor = Accent;
                        painter.lineWidth = 1.5f;
                        painter.BeginPath();
                        painter.Arc(new Vector2(fx, fy), 13f, 0, 360);
                        painter.Stroke();
                    }
                }
            }

            // --- Роза: N вверху (север всегда вверх) ---
            {
                float rx = w - 26f, ry = 26f;
                painter.strokeColor = Ink;
                painter.lineWidth = 2f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(rx, ry + 12f));
                painter.LineTo(new Vector2(rx, ry - 12f));
                painter.Stroke();
                painter.fillColor = Accent;
                painter.BeginPath();
                painter.Arc(new Vector2(rx, ry - 12f), 2.5f, 0, 360);
                painter.Fill();
            }

            // --- Своё место: белая точка с тёмной обводкой + риска курса ---
            // В свободном осмотре точка едет по карте (проекция, не центр).
            if (hasOwn)
            {
                WorldToMap(ownWX, ownWZ, cx, cz, north, k, w, h, out float ox, out float oy);
                painter.fillColor = Color.white;
                painter.BeginPath();
                painter.Arc(new Vector2(ox, oy), 6f, 0, 360);
                painter.Fill();
                painter.strokeColor = Ink;
                painter.lineWidth = 2f;
                painter.BeginPath();
                painter.Arc(new Vector2(ox, oy), 6f, 0, 360);
                painter.Stroke();

                Vector3 fwd = _localPlayer != null
                    ? (_localPlayer.CurrentShip != null
                        ? _localPlayer.CurrentShip.transform.forward
                        : _localPlayer.transform.forward)
                    : Vector3.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 0.001f)
                {
                    // Экранное направление носа при севере вверх
                    float hx = (fwd.x * north.z - fwd.z * north.x);
                    float hu = (fwd.x * north.x + fwd.z * north.z);
                    Vector2 nrm = new Vector2(hx, -hu).normalized;
                    painter.strokeColor = Ink;
                    painter.lineWidth = 2.5f;
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(ox, oy));
                    painter.LineTo(new Vector2(ox + nrm.x * 14f, oy + nrm.y * 14f));
                    painter.Stroke();
                }
            }

            // --- Циркуль: линия от себя + крестик ---
            if (_hasDivider && hasOwn)
            {
                WorldToMap(_dividerWorld.x, _dividerWorld.z, cx, cz, north, k, w, h, out float dx, out float dy);
                WorldToMap(ownWX, ownWZ, cx, cz, north, k, w, h, out float ox, out float oy);
                painter.strokeColor = Accent;
                painter.lineWidth = 1.5f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(ox, oy));
                painter.LineTo(new Vector2(dx, dy));
                painter.Stroke();
                float s = 7f;
                painter.lineWidth = 2.5f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(dx - s, dy - s));
                painter.LineTo(new Vector2(dx + s, dy + s));
                painter.Stroke();
                painter.BeginPath();
                painter.MoveTo(new Vector2(dx - s, dy + s));
                painter.LineTo(new Vector2(dx + s, dy - s));
                painter.Stroke();
            }

            // --- Масштабная линейка ---
            {
                float barMeters = NiceStep(_metersPerPixel * 120f);
                float barPx = barMeters / _metersPerPixel;
                float bx = 14f, by = h - 16f;
                painter.strokeColor = Ink;
                painter.lineWidth = 2f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(bx, by));
                painter.LineTo(new Vector2(bx + barPx, by));
                painter.Stroke();
                painter.BeginPath();
                painter.MoveTo(new Vector2(bx, by - 4f));
                painter.LineTo(new Vector2(bx, by + 4f));
                painter.Stroke();
                painter.BeginPath();
                painter.MoveTo(new Vector2(bx + barPx, by - 4f));
                painter.LineTo(new Vector2(bx + barPx, by + 4f));
                painter.Stroke();
            }
        }

        private static float NiceStep(float raw)
        {
            if (raw <= 0f) return 100f;
            float pow = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(raw)));
            float m = raw / pow;
            float nice = m < 1.5f ? 1f : (m < 3.5f ? 2f : (m < 7.5f ? 5f : 10f));
            return nice * pow;
        }
    }
}
