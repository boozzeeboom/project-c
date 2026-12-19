using System;
using System.Globalization;
using ProjectC.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.PhotoMode
{
    /// <summary>
    /// T-PHOTO01: uGUI-панель фоторежима (строится в рантайме, без ассетов/префабов).
    /// Только визуал и события контролов; состояние камеры/пост-эффектов живёт
    /// в <see cref="PhotoModeController"/>.
    /// </summary>
    internal sealed class PhotoModeUI
    {
        public const float FovMin = 20f;
        public const float FovMax = 110f;
        public const float RollMin = -45f;
        public const float RollMax = 45f;
        public const float FocusMin = 0.5f;
        public const float FocusMax = 200f;
        public const float ApertureMin = 1.4f;
        public const float ApertureMax = 22f;
        public const float ExposureMin = -2f;
        public const float ExposureMax = 2f;
        public const float ColorRange = 100f;

        public struct State
        {
            public float Fov;
            public float Roll;
            public float FocusDistance;
            public float Aperture;
            public float Exposure;
            public float Contrast;
            public float Saturation;
            public float Temperature;
            public float Tint;
            public bool DofEnabled;
            public bool FreeCamera;
            public bool HideCharacter;
            public string Status;
        }

        private static readonly Color PanelBackground = new Color(0.035f, 0.050f, 0.080f, 0.90f);
        private static readonly Color BorderColor = new Color(0.596f, 0.784f, 0.882f, 0.24f);
        private static readonly Color SectionColor = new Color(0.596f, 0.745f, 0.831f, 0.92f);
        private static readonly Color TextPrimary = new Color(0.788f, 0.831f, 0.898f, 0.95f);
        private static readonly Color TextBright = new Color(0.930f, 0.955f, 0.985f, 1f);
        private static readonly Color TextDim = new Color(0.596f, 0.660f, 0.745f, 0.86f);
        private static readonly Color AccentSoft = new Color(0.471f, 0.722f, 0.569f, 0.95f);
        private static readonly Color AccentBright = new Color(0.560f, 0.820f, 0.650f, 1f);
        private static readonly Color SliderTrack = new Color(0.11f, 0.145f, 0.205f, 0.95f);
        private static readonly Color SliderFill = new Color(0.471f, 0.722f, 0.569f, 0.92f);
        private static readonly Color HandleColor = new Color(0.86f, 0.92f, 0.96f, 1f);
        private static readonly Color BoxColor = new Color(0.085f, 0.125f, 0.185f, 0.95f);
        private static readonly Color ButtonNeutral = new Color(0.14f, 0.19f, 0.26f, 0.95f);
        private static readonly Color ButtonDanger = new Color(0.34f, 0.17f, 0.19f, 0.95f);
        private static readonly Color ButtonAccent = new Color(0.20f, 0.47f, 0.33f, 0.96f);

        private sealed class ToggleControl
        {
            public Toggle Toggle;
            public Image Check;
        }

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public event Action<float> FovChanged;
        public event Action<float> RollChanged;
        public event Action<float> FocusChanged;
        public event Action<float> ApertureChanged;
        public event Action<float> ExposureChanged;
        public event Action<float> ContrastChanged;
        public event Action<float> SaturationChanged;
        public event Action<float> TemperatureChanged;
        public event Action<float> TintChanged;
        public event Action<bool> DofChanged;
        public event Action<bool> FreeCameraChanged;
        public event Action<bool> HideCharacterChanged;
        public event Action CaptureClicked;
        public event Action ResetClicked;
        public event Action ExitClicked;
        public event Action OpenFolderClicked;

        private TMP_FontAsset _font;
        private GameObject _canvasGo;
        private Canvas _canvas;
        private RectTransform _panelRect;
        private bool _visible;
        private bool _suppress;

        private Slider _fovSlider;
        private Slider _rollSlider;
        private Slider _focusSlider;
        private Slider _apertureSlider;
        private Slider _exposureSlider;
        private Slider _contrastSlider;
        private Slider _saturationSlider;
        private Slider _temperatureSlider;
        private Slider _tintSlider;

        private TextMeshProUGUI _fovValue;
        private TextMeshProUGUI _rollValue;
        private TextMeshProUGUI _focusValue;
        private TextMeshProUGUI _apertureValue;
        private TextMeshProUGUI _exposureValue;
        private TextMeshProUGUI _contrastValue;
        private TextMeshProUGUI _saturationValue;
        private TextMeshProUGUI _temperatureValue;
        private TextMeshProUGUI _tintValue;

        private ToggleControl _dofToggle;
        private ToggleControl _freeCameraToggle;
        private ToggleControl _hideCharacterToggle;

        private TextMeshProUGUI _hintsLabel;
        private TextMeshProUGUI _statusLabel;

        public bool IsVisible => _visible && _canvas != null && _canvas.enabled;

        public GameObject CanvasObject => _canvasGo;

        public PhotoModeUI()
        {
            _font = ResolveFont();
            Build();
            Show(true);
        }

        private static TMP_FontAsset ResolveFont()
        {
            TMP_FontAsset font = null;
            if (HUDManager.Instance != null)
                font = HUDManager.Instance.GetDefaultFont();
            if (font == null)
                font = TMP_Settings.defaultFontAsset;
            return font;
        }

        public void Show(bool visible)
        {
            _visible = visible;
            if (_canvas != null)
                _canvas.enabled = visible;
        }

        public bool IsPointerOverPanel(Vector2 screenPosition)
        {
            if (!IsVisible || _panelRect == null) return false;
            return RectTransformUtility.RectangleContainsScreenPoint(_panelRect, screenPosition, null);
        }

        public void Refresh(State state)
        {
            if (_canvas == null) return;
            _suppress = true;

            SetSlider(_fovSlider, _fovValue, state.Fov, FovMin, FovMax, FormatFov(state.Fov));
            SetSlider(_rollSlider, _rollValue, state.Roll, RollMin, RollMax, FormatSigned(state.Roll, "0"));
            SetSlider(_focusSlider, _focusValue, FocusToSlider(state.FocusDistance), 0f, 1f, FormatFocus(state.FocusDistance));
            SetSlider(_apertureSlider, _apertureValue, state.Aperture, ApertureMin, ApertureMax, "f/" + state.Aperture.ToString("0.0", Inv));
            SetSlider(_exposureSlider, _exposureValue, state.Exposure, ExposureMin, ExposureMax, FormatExposure(state.Exposure));
            SetSlider(_contrastSlider, _contrastValue, state.Contrast, -ColorRange, ColorRange, FormatSigned(state.Contrast, "0"));
            SetSlider(_saturationSlider, _saturationValue, state.Saturation, -ColorRange, ColorRange, FormatSigned(state.Saturation, "0"));
            SetSlider(_temperatureSlider, _temperatureValue, state.Temperature, -ColorRange, ColorRange, FormatSigned(state.Temperature, "0"));
            SetSlider(_tintSlider, _tintValue, state.Tint, -ColorRange, ColorRange, FormatSigned(state.Tint, "0"));

            SetToggle(_dofToggle, state.DofEnabled);
            SetToggle(_freeCameraToggle, state.FreeCamera);
            SetToggle(_hideCharacterToggle, state.HideCharacter);

            if (_focusSlider != null) _focusSlider.interactable = state.DofEnabled;
            if (_apertureSlider != null) _apertureSlider.interactable = state.DofEnabled;

            if (_hintsLabel != null)
            {
                _hintsLabel.text = state.FreeCamera
                    ? "WASD — полёт • Q/E — вниз/вверх • Shift — ускорение\nПКМ — обзор • Колесо — поле зрения"
                    : "ПКМ — вращение вокруг цели • Колесо — дистанция\nСКМ — сдвиг кадра";
            }

            if (_statusLabel != null && state.Status != null)
                _statusLabel.text = state.Status;

            _suppress = false;
        }

        public void SetStatus(string text)
        {
            if (_statusLabel != null)
                _statusLabel.text = text ?? string.Empty;
        }

        public void Dispose()
        {
            _visible = false;
            if (_canvas != null)
                _canvas.enabled = false;
            if (_canvasGo != null)
            {
                UnityEngine.Object.Destroy(_canvasGo);
                _canvasGo = null;
            }
            _canvas = null;
            _panelRect = null;
        }

        // ==================== BUILD ====================

        private void Build()
        {
            _canvasGo = new GameObject("PhotoModeCanvas", typeof(RectTransform));
            _canvas = _canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 5000;
            _canvas.pixelPerfect = false;

            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var raycaster = _canvasGo.AddComponent<GraphicRaycaster>();
            raycaster.ignoreReversedGraphics = true;

            var panelGo = new GameObject("PhotoPanel", typeof(RectTransform));
            panelGo.transform.SetParent(_canvasGo.transform, false);
            _panelRect = (RectTransform)panelGo.transform;
            _panelRect.anchorMin = new Vector2(1f, 0.5f);
            _panelRect.anchorMax = new Vector2(1f, 0.5f);
            _panelRect.pivot = new Vector2(1f, 0.5f);
            _panelRect.anchoredPosition = new Vector2(-24f, 0f);
            _panelRect.sizeDelta = new Vector2(384f, 0f);

            var panelImage = panelGo.AddComponent<Image>();
            panelImage.color = PanelBackground;
            panelImage.raycastTarget = true;

            var outline = panelGo.AddComponent<Outline>();
            outline.effectColor = BorderColor;
            outline.effectDistance = new Vector2(1.2f, -1.2f);
            outline.useGraphicAlpha = true;

            var layout = panelGo.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(16, 16, 14, 14);
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = panelGo.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            BuildHeader(panelGo.transform);
            AddSection(panelGo.transform, "КАМЕРА");
            _fovSlider = AddSliderRow(panelGo.transform, "Поле зрения", "Fov", FovMin, FovMax, 80f, false, out _fovValue,
                v => FovChanged?.Invoke(v));
            _rollSlider = AddSliderRow(panelGo.transform, "Крен", "Roll", RollMin, RollMax, 0f, true, out _rollValue,
                v => RollChanged?.Invoke(v));
            _freeCameraToggle = AddToggleRow(panelGo.transform, "Свободная камера", "V", "FreeCamera", false,
                v => FreeCameraChanged?.Invoke(v));

            AddSection(panelGo.transform, "ПЕРСОНАЖ");
            _hideCharacterToggle = AddToggleRow(panelGo.transform, "Скрыть персонажа", "C", "HideCharacter", false,
                v => HideCharacterChanged?.Invoke(v));

            AddSection(panelGo.transform, "ГЛУБИНА РЕЗКОСТИ");
            _dofToggle = AddToggleRow(panelGo.transform, "Глубина резкости", "DoF", "DofEnabled", true,
                v => DofChanged?.Invoke(v));
            _focusSlider = AddSliderRow(panelGo.transform, "Фокус", "Focus", 0f, 1f, FocusToSlider(5f), false, out _focusValue,
                v => FocusChanged?.Invoke(SliderToFocus(v)));
            _apertureSlider = AddSliderRow(panelGo.transform, "Диафрагма", "Aperture", ApertureMin, ApertureMax, 4f, false, out _apertureValue,
                v => ApertureChanged?.Invoke(v));

            AddSection(panelGo.transform, "ЦВЕТ");
            _exposureSlider = AddSliderRow(panelGo.transform, "Экспозиция", "Exposure", ExposureMin, ExposureMax, 0f, false, out _exposureValue,
                v => ExposureChanged?.Invoke(v));
            _contrastSlider = AddSliderRow(panelGo.transform, "Контраст", "Contrast", -ColorRange, ColorRange, 0f, true, out _contrastValue,
                v => ContrastChanged?.Invoke(v));
            _saturationSlider = AddSliderRow(panelGo.transform, "Насыщенность", "Saturation", -ColorRange, ColorRange, 0f, true, out _saturationValue,
                v => SaturationChanged?.Invoke(v));
            _temperatureSlider = AddSliderRow(panelGo.transform, "Температура", "Temperature", -ColorRange, ColorRange, 0f, true, out _temperatureValue,
                v => TemperatureChanged?.Invoke(v));
            _tintSlider = AddSliderRow(panelGo.transform, "Оттенок", "Tint", -ColorRange, ColorRange, 0f, true, out _tintValue,
                v => TintChanged?.Invoke(v));

            AddButton(panelGo.transform, "CaptureButton", "СДЕЛАТЬ СНИМОК  [Space]",
                ButtonAccent, TextBright, 36f, () => CaptureClicked?.Invoke(), 14);

            var buttonRow = CreateRow(panelGo.transform, "ActionsRow", 30f);
            AddTopLevel(buttonRow.gameObject, 30f);
            AddButton(buttonRow, "ResetButton", "СБРОС", ButtonNeutral, TextPrimary, 30f, () => ResetClicked?.Invoke(), 12);
            AddButton(buttonRow, "ExitButton", "ВЫЙТИ  [Esc]", ButtonDanger, TextBright, 30f, () => ExitClicked?.Invoke(), 12);

            AddButton(panelGo.transform, "FolderButton", "ОТКРЫТЬ ПАПКУ СНИМКОВ",
                ButtonNeutral, TextDim, 26f, () => OpenFolderClicked?.Invoke(), 11);

            _hintsLabel = AddBlockLabel(panelGo.transform, "Hints", 50f, 11, TextDim, TextAlignmentOptions.TopLeft);
            _statusLabel = AddBlockLabel(panelGo.transform, "Status", 20f, 11, AccentSoft, TextAlignmentOptions.MidlineLeft);
        }

        private void BuildHeader(Transform panel)
        {
            var row = CreateRow(panel, "Header", 34f);
            AddTopLevel(row.gameObject, 34f);

            var title = AddLabel(row, "ФОТОРЕЖИМ", 20, TextBright, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, -1f, 1f);
            title.characterSpacing = 4f;

            AddLabel(row, "F10 / Esc", 11, TextDim, TextAlignmentOptions.MidlineRight, FontStyles.Normal, 68f);
        }

        private void AddSection(Transform panel, string text)
        {
            var row = CreateRow(panel, "Section_" + text, 22f);
            AddTopLevel(row.gameObject, 22f);
            var label = AddLabel(row, text, 12, SectionColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, -1f, 1f);
            label.characterSpacing = 2f;
        }

        private static RectTransform CreateRow(Transform parent, string name, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var row = (RectTransform)go.transform;
            var layout = go.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(0, 0, 0, 0);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            return row;
        }

        private static void AddTopLevel(GameObject go, float preferredHeight)
        {
            var le = go.GetComponent<LayoutElement>();
            if (le == null) le = go.AddComponent<LayoutElement>();
            le.preferredHeight = preferredHeight;
            le.minHeight = preferredHeight;
            le.flexibleWidth = 1f;
        }

        private TextMeshProUGUI AddLabel(Transform parent, string text, int size, Color color,
            TextAlignmentOptions alignment, FontStyles style = FontStyles.Normal,
            float preferredWidth = -1f, float flexibleWidth = -1f)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var label = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) label.font = _font;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = alignment;
            label.fontStyle = style;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;

            var le = go.AddComponent<LayoutElement>();
            if (preferredWidth >= 0f)
            {
                le.preferredWidth = preferredWidth;
                le.minWidth = preferredWidth;
                le.flexibleWidth = 0f;
            }
            if (flexibleWidth >= 0f)
                le.flexibleWidth = flexibleWidth;

            return label;
        }

        private TextMeshProUGUI AddBlockLabel(Transform parent, string name, float height, int size, Color color, TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var label = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) label.font = _font;
            label.text = string.Empty;
            label.fontSize = size;
            label.color = color;
            label.alignment = alignment;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Overflow;

            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            le.flexibleWidth = 1f;
            return label;
        }

        private Slider AddSliderRow(Transform panel, string caption, string name, float min, float max, float initial,
            bool wholeNumbers, out TextMeshProUGUI valueLabel, Action<float> onChanged)
        {
            var row = CreateRow(panel, "Row_" + name, 24f);
            AddTopLevel(row.gameObject, 24f);

            AddLabel(row, caption, 13, TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, 130f);

            var slider = CreateSlider(row, min, max, wholeNumbers);
            slider.SetValueWithoutNotify(Mathf.Clamp(initial, min, max));
            slider.onValueChanged.AddListener(v =>
            {
                if (_suppress) return;
                onChanged?.Invoke(v);
            });

            valueLabel = AddLabel(row, string.Empty, 12, AccentSoft, TextAlignmentOptions.MidlineRight, FontStyles.Normal, 58f);
            return slider;
        }

        private static Slider CreateSlider(Transform parent, float min, float max, bool wholeNumbers)
        {
            var sliderGo = new GameObject("Slider", typeof(RectTransform));
            sliderGo.transform.SetParent(parent, false);

            var le = sliderGo.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minWidth = 60f;
            le.preferredHeight = 16f;
            le.minHeight = 16f;

            // Прозрачная подложка на весь RectTransform слайдера: увеличивает зону попадания.
            var hitImage = sliderGo.AddComponent<Image>();
            hitImage.color = new Color(0f, 0f, 0f, 0f);
            hitImage.raycastTarget = true;

            var slider = sliderGo.AddComponent<Slider>();
            slider.transition = Selectable.Transition.None;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = wholeNumbers;

            var bgGo = new GameObject("Background", typeof(RectTransform));
            bgGo.transform.SetParent(sliderGo.transform, false);
            var bgRect = (RectTransform)bgGo.transform;
            bgRect.anchorMin = new Vector2(0f, 0.32f);
            bgRect.anchorMax = new Vector2(1f, 0.68f);
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            var bgImage = bgGo.AddComponent<Image>();
            bgImage.color = SliderTrack;
            bgImage.raycastTarget = true;

            var fillAreaGo = new GameObject("Fill Area", typeof(RectTransform));
            fillAreaGo.transform.SetParent(sliderGo.transform, false);
            var fillAreaRect = (RectTransform)fillAreaGo.transform;
            fillAreaRect.anchorMin = new Vector2(0f, 0.32f);
            fillAreaRect.anchorMax = new Vector2(1f, 0.68f);
            fillAreaRect.offsetMin = Vector2.zero;
            fillAreaRect.offsetMax = Vector2.zero;

            var fillGo = new GameObject("Fill", typeof(RectTransform));
            fillGo.transform.SetParent(fillAreaGo.transform, false);
            var fillRect = (RectTransform)fillGo.transform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            var fillImage = fillGo.AddComponent<Image>();
            fillImage.color = SliderFill;
            fillImage.raycastTarget = false;

            var handleAreaGo = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleAreaGo.transform.SetParent(sliderGo.transform, false);
            var handleAreaRect = (RectTransform)handleAreaGo.transform;
            handleAreaRect.anchorMin = Vector2.zero;
            handleAreaRect.anchorMax = Vector2.one;
            handleAreaRect.offsetMin = new Vector2(5f, 0f);
            handleAreaRect.offsetMax = new Vector2(-5f, 0f);

            var handleGo = new GameObject("Handle", typeof(RectTransform));
            handleGo.transform.SetParent(handleAreaGo.transform, false);
            var handleRect = (RectTransform)handleGo.transform;
            handleRect.anchorMin = new Vector2(0f, 0f);
            handleRect.anchorMax = new Vector2(0f, 1f);
            handleRect.sizeDelta = new Vector2(10f, 0f);
            handleRect.anchoredPosition = Vector2.zero;
            var handleImage = handleGo.AddComponent<Image>();
            handleImage.color = HandleColor;
            handleImage.raycastTarget = true;

            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImage;

            return slider;
        }

        private ToggleControl AddToggleRow(Transform panel, string caption, string hotkey, string name, bool initial,
            Action<bool> onChanged)
        {
            var row = CreateRow(panel, "Toggle_" + name, 24f);
            AddTopLevel(row.gameObject, 24f);

            var toggleGo = new GameObject("Toggle", typeof(RectTransform));
            toggleGo.transform.SetParent(row, false);
            var tle = toggleGo.AddComponent<LayoutElement>();
            tle.minWidth = 18f;
            tle.preferredWidth = 18f;
            tle.minHeight = 18f;
            tle.preferredHeight = 18f;
            tle.flexibleWidth = 0f;

            var boxGo = new GameObject("Box", typeof(RectTransform));
            boxGo.transform.SetParent(toggleGo.transform, false);
            var boxRect = (RectTransform)boxGo.transform;
            boxRect.anchorMin = Vector2.zero;
            boxRect.anchorMax = Vector2.one;
            boxRect.offsetMin = Vector2.zero;
            boxRect.offsetMax = Vector2.zero;
            var boxImage = boxGo.AddComponent<Image>();
            boxImage.color = BoxColor;
            boxImage.raycastTarget = true;

            var checkGo = new GameObject("Check", typeof(RectTransform));
            checkGo.transform.SetParent(toggleGo.transform, false);
            var checkRect = (RectTransform)checkGo.transform;
            checkRect.anchorMin = new Vector2(0.23f, 0.23f);
            checkRect.anchorMax = new Vector2(0.77f, 0.77f);
            checkRect.offsetMin = Vector2.zero;
            checkRect.offsetMax = Vector2.zero;
            var checkImage = checkGo.AddComponent<Image>();
            checkImage.color = AccentBright;
            checkImage.raycastTarget = false;

            var toggle = toggleGo.AddComponent<Toggle>();
            toggle.transition = Selectable.Transition.None;
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            toggle.targetGraphic = boxImage;
            toggle.graphic = checkImage;
            toggle.toggleTransition = Toggle.ToggleTransition.None;

            AddLabel(row, caption, 13, TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, -1f, 1f);
            if (!string.IsNullOrEmpty(hotkey))
                AddLabel(row, hotkey, 11, TextDim, TextAlignmentOptions.MidlineRight, FontStyles.Normal, 34f);

            var control = new ToggleControl { Toggle = toggle, Check = checkImage };
            toggle.SetIsOnWithoutNotify(initial);
            checkImage.canvasRenderer.SetAlpha(initial ? 1f : 0f);
            toggle.onValueChanged.AddListener(v =>
            {
                if (_suppress) return;
                checkImage.canvasRenderer.SetAlpha(v ? 1f : 0f);
                onChanged?.Invoke(v);
            });

            return control;
        }

        private Button AddButton(Transform parent, string name, string text, Color background, Color textColor,
            float height, Action onClick, int fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var image = go.AddComponent<Image>();
            image.color = background;
            image.raycastTarget = true;

            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            le.flexibleWidth = 1f;

            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.82f);
            colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.5f);
            colors.fadeDuration = 0.06f;
            button.colors = colors;
            button.onClick.AddListener(() =>
            {
                if (_suppress) return;
                onClick?.Invoke();
            });

            var label = AddLabel(go.transform, text, fontSize, textColor, TextAlignmentOptions.Center, FontStyles.Bold);
            var rect = label.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            return button;
        }

        // ==================== HELPERS ====================

        private static void SetSlider(Slider slider, TextMeshProUGUI valueLabel, float value, float min, float max, string display)
        {
            if (slider != null)
                slider.SetValueWithoutNotify(Mathf.Clamp(value, min, max));
            if (valueLabel != null)
                valueLabel.text = display;
        }

        private static void SetToggle(ToggleControl control, bool value)
        {
            if (control == null || control.Toggle == null) return;
            control.Toggle.SetIsOnWithoutNotify(value);
            if (control.Check != null)
                control.Check.canvasRenderer.SetAlpha(value ? 1f : 0f);
        }

        private static float FocusToSlider(float distance)
        {
            float clamped = Mathf.Clamp(distance, FocusMin, FocusMax);
            return Mathf.Log(clamped / FocusMin) / Mathf.Log(FocusMax / FocusMin);
        }

        private static float SliderToFocus(float normalized)
        {
            float t = Mathf.Clamp01(normalized);
            return FocusMin * Mathf.Pow(FocusMax / FocusMin, t);
        }

        private static string FormatFov(float value) => value.ToString("0", Inv) + "°";

        private static string FormatFocus(float meters) => meters >= 100f
            ? meters.ToString("0", Inv) + " м"
            : meters.ToString("0.0", Inv) + " м";

        private static string FormatExposure(float value) => (value >= 0f ? "+" : "") + value.ToString("0.00", Inv) + " EV";

        private static string FormatSigned(float value, string format)
        {
            return (value > 0.0001f ? "+" : "") + value.ToString(format, Inv);
        }
    }
}
