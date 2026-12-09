// Project C: Day/Night — T-CONST01
// ConstellationStargazerOverlay: небесная навигация для навыка «Звёздочёт».
// Показывает имя созвездия в центре взгляда, румб и высоту над горизонтом.
// UI строится в рантайме (UI Toolkit), ассеты не нужны.

using ProjectC.Knowledge;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectC.Core
{
    [DisallowMultipleComponent]
    public class ConstellationStargazerOverlay : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private ConstellationController _controller;

        [Header("Display")]
        [Tooltip("Максимальный угол от центра созвездия, при котором показывается подпись.")]
        [Range(4f, 40f)]
        [SerializeField] private float _paddingDegrees = 6f;

        [Tooltip("Скорость появления/исчезновения подписи.")]
        [Range(0.5f, 20f)]
        [SerializeField] private float _fadeSpeed = 6f;

        [Tooltip("Показать приветственную подсказку при первом открытии навыка.")]
        [SerializeField] private bool _showWelcomeToast = true;

        private UIDocument _document;
        private VisualElement _root;
        private Label _title;
        private Label _subtitle;
        private Camera _camera;
        private bool _built;
        private bool _wasActive;
        private bool _welcomeShown;
        private float _opacity;
        private float _appliedOpacity;

        private const string WelcomeText = "✦ Звёздочёт: вы различаете линии созвездий";

        private void Awake()
        {
            if (_controller == null)
                _controller = GetComponent<ConstellationController>();
        }

        private void Update()
        {
            if (_controller == null)
                _controller = GetComponent<ConstellationController>();
            if (_controller == null) return;

            EnsureBuilt();
            if (!_built) return;

            bool active = _controller.StargazerActive;
            if (active && !_wasActive && _showWelcomeToast && !_welcomeShown)
            {
                _welcomeShown = true;
                KnowledgeToast.Instance?.ShowSystemToast(WelcomeText);
            }
            _wasActive = active;

            float targetOpacity = 0f;
            if (active && _controller.SkyVisibility > 0.12f)
            {
                Camera cam = ResolveCamera();
                if (cam != null &&
                    _controller.TryGetLookedAtConstellation(cam, out var view, out float focus, _paddingDegrees))
                {
                    float bearing = _controller.GetBearingDegrees(view);
                    float altitude = _controller.GetAltitudeDegrees(view);

                    if (_title != null)
                        _title.text = "✦ " + view.DisplayName;
                    if (_subtitle != null)
                    {
                        string cardinal = GetCardinalRu(bearing);
                        _subtitle.text = $"{cardinal} · {Mathf.RoundToInt(bearing)}° · " +
                                         $"{Mathf.RoundToInt(altitude)}° над горизонтом";
                    }

                    targetOpacity = Mathf.Clamp01(0.35f + focus * 0.65f);
                }
            }

            _opacity = Mathf.MoveTowards(_opacity, targetOpacity, Time.unscaledDeltaTime * _fadeSpeed);
            // T-PERF42: не дёргать стиль каждый кадр на устоявшейся прозрачности
            // (запись style.opacity = 0 каждый кадр помечает панель UI Toolkit грязной).
            if (_root != null && _appliedOpacity != _opacity)
            {
                _appliedOpacity = _opacity;
                _root.style.opacity = _opacity;
            }
        }

        private static readonly string[] CardinalsRu = { "С", "СВ", "В", "ЮВ", "Ю", "ЮЗ", "З", "СЗ" };

        private static string GetCardinalRu(float headingDegrees)
        {
            float h = Mathf.Repeat(headingDegrees, 360f);
            int idx = Mathf.FloorToInt((h + 22.5f) / 45f) % 8;
            return CardinalsRu[idx];
        }

        private Camera ResolveCamera()
        {
            if (_camera != null && _camera.isActiveAndEnabled) return _camera;

            _camera = Camera.main;
            if (_camera != null) return _camera;

            Camera[] cameras = Camera.allCameras;
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera c = cameras[i];
                if (c != null && c.isActiveAndEnabled && c.cameraType == CameraType.Game)
                {
                    _camera = c;
                    break;
                }
            }
            return _camera;
        }

        private void EnsureBuilt()
        {
            if (_built) return;

            if (_document == null)
            {
                GameObject uiObject = new GameObject("ConstellationStargazerUI");
                uiObject.transform.SetParent(transform, false);
                _document = uiObject.AddComponent<UIDocument>();

                PanelSettings settings = Resources.Load<PanelSettings>("UI/SkillBindingPanelSettings");
                if (settings == null)
                    settings = Resources.Load<PanelSettings>("UI/SkillTreePanelSettings");
                if (settings == null)
                {
                    settings = ScriptableObject.CreateInstance<PanelSettings>();
                    settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                    settings.referenceResolution = new Vector2Int(1920, 1080);
                }
                _document.panelSettings = settings;
            }

            VisualElement docRoot = _document.rootVisualElement;
            if (docRoot == null) return;

            _root = new VisualElement { name = "constellation-stargazer" };
            _root.pickingMode = PickingMode.Ignore;
            _root.style.position = Position.Absolute;
            _root.style.top = Length.Percent(15f);
            _root.style.left = Length.Percent(20f);
            _root.style.right = Length.Percent(20f);
            _root.style.alignItems = Align.Center;
            _root.style.opacity = 0f;

            _title = new Label { name = "constellation-stargazer-title", text = string.Empty };
            _title.pickingMode = PickingMode.Ignore;
            _title.style.fontSize = 24;
            _title.style.unityFontStyleAndWeight = FontStyle.Bold;
            _title.style.color = new Color(0.86f, 0.92f, 1f, 1f);
            _title.style.unityTextAlign = TextAnchor.MiddleCenter;
            _title.style.textShadow = new TextShadow
            {
                offset = new Vector2(1f, 1f),
                blurRadius = 4f,
                color = new Color(0f, 0f, 0f, 0.9f),
            };
            ProjectC.UI.GameplayUiFont.Apply(_title);

            _subtitle = new Label { name = "constellation-stargazer-subtitle", text = string.Empty };
            _subtitle.pickingMode = PickingMode.Ignore;
            _subtitle.style.fontSize = 14;
            _subtitle.style.color = new Color(0.68f, 0.82f, 1f, 0.9f);
            _subtitle.style.unityTextAlign = TextAnchor.MiddleCenter;
            _subtitle.style.textShadow = new TextShadow
            {
                offset = new Vector2(1f, 1f),
                blurRadius = 3f,
                color = new Color(0f, 0f, 0f, 0.85f),
            };
            ProjectC.UI.GameplayUiFont.Apply(_subtitle);

            _root.Add(_title);
            _root.Add(_subtitle);
            docRoot.Add(_root);
            _built = true;
        }
    }
}
