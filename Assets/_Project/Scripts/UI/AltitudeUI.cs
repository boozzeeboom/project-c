using UnityEngine;
using UnityEngine.UI;
using TMPro;
using ProjectC.Ship;
using ProjectC.Player;
using ProjectC.World.FloatingOrigin;
using Unity.Netcode;

namespace ProjectC.UI
{
    /// <summary>
    /// HUD для отображения высоты корабля и статуса коридора.
    /// Создаёт весь UI программно при старте — не требует настройки в Inspector.
    /// Просто добавьте скрипт на любой GameObject в сцене.
    ///
    /// Статусы:
    /// Safe — зелёный (0.2, 0.8, 0.2)
    /// Warning — жёлтый (1, 0.85, 0)
    /// Danger — красный (1, 0.2, 0.2)
    /// </summary>
    public class AltitudeUI : MonoBehaviour
    {
        [Header("Цвета Статусов")]
        [SerializeField] private Color safeColor = new Color(0.2f, 0.8f, 0.2f);
        [SerializeField] private Color warningColor = new Color(1f, 0.85f, 0f);
        [SerializeField] private Color dangerColor = new Color(1f, 0.2f, 0.2f);

        [Header("Настройки Обновления")]
        [Tooltip("Как часто обновлять UI (сек)")]
        [SerializeField] private float updateInterval = 0.2f;

        // Внутренние ссылки на UI элементы
        private Canvas _canvas;
        private RectTransform _panelRect;
        private TextMeshProUGUI _statusIconText;
        private TextMeshProUGUI _statusText;
        private TextMeshProUGUI _altitudeText;
        private TextMeshProUGUI _corridorText;
        private Image _background;
        // T-PERF68: кэш применённого цвета (без него канвас грязнился на каждом обновлении).
        private Color _lastAppliedColor;
        private bool _hasAppliedColor;

        private float _updateTimer;

        private void Awake()
        {
            SetupUI();
        }

        private void Update()
        {
            _updateTimer += Time.deltaTime;
            if (_updateTimer < updateInterval) return;
            _updateTimer = 0f;

            UpdateUI();
        }

        /// <summary>
        /// Создать всю иерархию UI программно.
        /// </summary>
        /// <summary>
        /// Создать всю иерархию UI программно.
        /// REFACTORED (5_3): Использует HUDManager вместо создания своего Canvas.
        /// </summary>
        private void SetupUI()
        {
            // 1. Используем HUDManager для получения Canvas
            var hudManager = HUDManager.EnsureExists();
            _canvas = hudManager.GetOrCreateHUDCanvas();

            // 2. Создать панель HUD используя HUDManager
            var (panelGo, panelRect, bgImg) = hudManager.CreateHUDPanel(
                "AltitudeHUD_Panel",
                null,
                anchorMin: new Vector2(0.5f, 1f),
                anchorMax: new Vector2(0.5f, 1f),
                anchoredPosition: new Vector2(0f, -20f),
                sizeDelta: new Vector2(400f, 120f),
                backgroundColor: new Color(0f, 0f, 0f, 0.5f)
            );

            _panelRect = panelRect;
            _background = bgImg;

            // 3. Создать текстовые элементы
            float yPos = -10f;
            float lineHeight = 28f;

            // Status Icon
            _statusIconText = CreateTextElement(panelGo.transform, "StatusIcon", fontSize: 22, yPos: yPos);
            yPos -= lineHeight;

            // Status Text
            _statusText = CreateTextElement(panelGo.transform, "StatusText", fontSize: 18, yPos: yPos);
            yPos -= lineHeight + 5f;

            // Altitude Text
            _altitudeText = CreateTextElement(panelGo.transform, "AltitudeText", fontSize: 16, yPos: yPos);
            yPos -= lineHeight;

            // Corridor Text
            _corridorText = CreateTextElement(panelGo.transform, "CorridorText", fontSize: 14, yPos: yPos);

            Debug.Log("[AltitudeUI] UI created using HUDManager.");
        }

        /// <summary>
        /// Создать TextMeshProUGUI элемент.
        /// </summary>
        private TextMeshProUGUI CreateTextElement(Transform parent, string name, float fontSize, float yPos)
        {
            GameObject textGo = new GameObject(name);
            textGo.transform.SetParent(parent, false);

            var rect = textGo.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, yPos);
            rect.sizeDelta = new Vector2(-20f, fontSize + 4f);

            var tmpText = textGo.AddComponent<TextMeshProUGUI>();
            tmpText.fontSize = fontSize;
            tmpText.alignment = TextAlignmentOptions.Center;
            tmpText.color = Color.white;
            tmpText.raycastTarget = false; // T-PERF46: декоративный текст, вне hover-рейкаста
            tmpText.font = GetDefaultTMPFont();
            tmpText.textWrappingMode = TextWrappingModes.NoWrap;
            tmpText.overflowMode = TextOverflowModes.Overflow;

            return tmpText;
        }

        /// <summary>
        /// Получить дефолтный шрифт TMP.
        /// </summary>
        private TMP_FontAsset GetDefaultTMPFont()
        {
            // Пробуем найти стандартный шрифт TMP
            TMP_FontAsset defaultFont = TMP_Settings.defaultFontAsset;
            if (defaultFont != null)
                return defaultFont;

            // Ищем в ресурсах
            defaultFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
            if (defaultFont != null)
                return defaultFont;

            // Ищем любой TMP шрифт
            defaultFont = FindAnyObjectByType<TMP_FontAsset>();
            if (defaultFont != null)
            {
                TMP_Settings.defaultFontAsset = defaultFont;
                return defaultFont;
            }

            Debug.LogWarning("[AltitudeUI] No TMP_FontAsset found! Text may not render correctly. Import TextMeshPro Essentials via Window > TextMeshPro > Import TMP Essentials.");
            return null;
        }

        /// <summary>
        /// Обновить UI данными из ShipController и AltitudeCorridorSystem.
        /// </summary>
        private void UpdateUI()
        {
            var playerObject = NetworkManager.Singleton?.LocalClient?.PlayerObject;
            if (playerObject == null)
            {
                SetStatus((AltitudeStatus)255, null, null);
                return;
            }

            playerObject.TryGetComponent<NetworkPlayer>(out var player);
            if (player != null && player.IsInShip && player.CurrentShip != null)
            {
                var telemetry = player.CurrentShip.TelemetryState;
                SetStatus(telemetry.hasAltitudeCorridor ? (AltitudeStatus)telemetry.altitudeStatus : (AltitudeStatus)255,
                    telemetry.altitudeWorld, null,
                    telemetry.hasAltitudeCorridor ? telemetry.altitudeMin : (float?)null,
                    telemetry.hasAltitudeCorridor ? telemetry.altitudeMax : (float?)null,
                    telemetry.hasAltitudeCorridor && telemetry.altitudeLowerUnlimited,
                    telemetry.hasAltitudeCorridor && telemetry.altitudeUpperUnlimited);
                return;
            }

            var position = player != null
                ? player.AltitudeReferencePosition
                : playerObject.transform.position;
            var corridorSystem = AltitudeCorridorSystem.Instance;
            var corridor = corridorSystem?.GetActiveCorridor(position);
            var status = corridor != null ? corridorSystem.ValidateAltitude(position, corridor) : (AltitudeStatus)255;
            SetStatus(status, WorldAltitude.FromRuntimeY(position.y), corridor);
        }

        /// <summary>
        /// Установить статус и обновить визуал.
        /// </summary>
        private void SetStatus(AltitudeStatus status, float? altitude, AltitudeCorridorData corridor,
            float? minimum = null, float? maximum = null,
            bool lowerUnlimited = false, bool upperUnlimited = false)
        {
            // Тексты высоты и коридора (T-PERF43: пишем только при изменении значения —
            // SetText на равную строку всё равно будит пересборку мешей TMP и канваса).
            if (_altitudeText != null)
            {
                string altitudeStr = altitude.HasValue ? $"Altitude: {altitude.Value:F0}m" : "Altitude: —";
                if (_altitudeText.text != altitudeStr) _altitudeText.text = altitudeStr;
            }

            if (corridor != null)
            {
                minimum = corridor.minAltitude;
                maximum = corridor.maxAltitude;
                lowerUnlimited = false;
                upperUnlimited = false;
            }
            if (_corridorText != null && (minimum.HasValue || lowerUnlimited) &&
                (maximum.HasValue || upperUnlimited))
            {
                string minStr = lowerUnlimited ? "∞" : $"{minimum.Value:F0}m";
                string maxStr = upperUnlimited ? "∞" : $"{maximum.Value:F0}m";
                string corridorStr = $"[{minStr} — {maxStr}]";
                if (_corridorText.text != corridorStr) _corridorText.text = corridorStr;
            }
            else if (_corridorText != null && _corridorText.text != "[No corridor data]")
                _corridorText.text = "[No corridor data]";

            // Цвета и иконки по статусу
            Color textColor;
            string icon;
            string statusLabel;

            switch (status)
            {
                case AltitudeStatus.Safe:
                    icon = "🟢";
                    statusLabel = "SAFE";
                    textColor = safeColor;
                    break;

                case AltitudeStatus.WarningLower:
                    icon = "🟡";
                    statusLabel = "WARNING: Approaching lower limit";
                    textColor = warningColor;
                    break;

                case AltitudeStatus.WarningUpper:
                    icon = "🟡";
                    statusLabel = "WARNING: Approaching upper limit";
                    textColor = warningColor;
                    break;

                case AltitudeStatus.DangerLower:
                    icon = "🔴";
                    statusLabel = "DANGER: BELOW CORRIDOR! TURBULENCE!";
                    textColor = dangerColor;
                    break;

                case AltitudeStatus.DangerUpper:
                    icon = "🔴";
                    statusLabel = "DANGER: ABOVE CRITICAL ALTITUDE!";
                    textColor = dangerColor;
                    break;

                default:
                    icon = "⚪";
                    statusLabel = "UNKNOWN";
                    textColor = Color.white;
                    break;
            }

            // T-ALT02: снятый предел не должен выглядеть как обычный Safe внутри коридора.
            if (status == AltitudeStatus.Safe && (lowerUnlimited || upperUnlimited))
            {
                statusLabel = lowerUnlimited && upperUnlimited
                    ? "UNLIMITED"
                    : lowerUnlimited ? "SAFE · LOWER ∞" : "SAFE · UPPER ∞";
            }

            // Применяем тексты (T-PERF43: только при изменении)
            if (_statusIconText != null && _statusIconText.text != icon)
                _statusIconText.text = icon;

            if (_statusText != null && _statusText.text != statusLabel)
                _statusText.text = statusLabel;

            // Применяем цвет ко всем текстам (T-PERF68: только при изменении — иначе канвас грязный каждый кадр)
            if (!_hasAppliedColor || _lastAppliedColor != textColor)
            {
                _hasAppliedColor = true;
                _lastAppliedColor = textColor;
                if (_statusIconText != null) _statusIconText.color = textColor;
                if (_statusText != null) _statusText.color = textColor;
                if (_altitudeText != null) _altitudeText.color = textColor;
                if (_corridorText != null) _corridorText.color = textColor;

                // Фон панели
                if (_background != null)
                {
                    Color bgColor = textColor;
                    bgColor.a = 0.3f;
                    _background.color = bgColor;
                }
            }
        }

        /// <summary>
        /// Скрыть панель.
        /// </summary>
        public void Hide()
        {
            if (_panelRect != null)
                _panelRect.gameObject.SetActive(false);
        }

        /// <summary>
        /// Показать панель.
        /// </summary>
        public void Show()
        {
            if (_panelRect != null)
                _panelRect.gameObject.SetActive(true);
        }
    }
}
