using ProjectC.Items;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectC.UI.PickupNotification
{
    /// <summary>
    /// T-UI23: один кружок уведомления в общей «орбите» HUD:
    /// кольцо с градиентной заливкой, иконка предмета и подпись «+N/всего»
    /// (или «-N/всего» красным при списании).
    /// </summary>
    internal sealed class PickupNotificationSlot
    {
        public const float Width = 72f;
        public const float CircleBox = 56f;
        public const float CircleCenterY = CircleBox * 0.5f;
        private const float IconSize = 22f;

        private static readonly Color32 Ink = new Color32(237, 246, 241, 255);
        private static readonly Color32 GainAccent = new Color32(158, 247, 184, 255);
        private static readonly Color32 LossAccent = new Color32(255, 158, 134, 255);
        private static readonly Color32 NeutralAccent = new Color32(184, 216, 232, 255);
        private static readonly Color32 PillBackground = new Color32(11, 24, 32, 242);

        public VisualElement Root { get; }
        public int ItemId { get; }
        public float ExpireAt => _expireAt;
        public bool IsRemoving => _removing;

        private readonly PickupRingTexture _ringTexture;
        private readonly VisualElement _ring;
        private readonly VisualElement _pill;
        private readonly Label _label;
        private readonly VisualElement _icon;
        private readonly Label _glyph;

        private readonly float _holdSeconds;
        private readonly float _fillSeconds;
        private readonly float _fadeSeconds;

        private int _netDelta;
        private int _total;
        private bool _loss;

        private float _displayed;
        private float _animFrom;
        private float _animTarget;
        private float _animStart;
        private float _animDuration;
        private bool _animating;
        private bool _ringDirty;

        private Vector2 _posCurrent;
        private Vector2 _posTarget;

        private float _bornAt;
        private float _pulseStart;
        private float _expireAt;
        private bool _removing;
        private float _removeStart;

        private float _appliedX = float.NaN;
        private float _appliedY = float.NaN;
        private float _appliedScale = float.NaN;
        private float _appliedOpacity = float.NaN;

        public PickupNotificationSlot(
            int itemId,
            ItemType itemType,
            string itemName,
            int delta,
            int total,
            Vector2 startPosition,
            float now,
            float holdSeconds,
            float fillSeconds,
            float fadeSeconds,
            Sprite icon)
        {
            ItemId = itemId;
            _holdSeconds = holdSeconds;
            _fillSeconds = fillSeconds;
            _fadeSeconds = fadeSeconds;

            _netDelta = delta;
            _total = Mathf.Max(0, total);
            _loss = delta < 0;
            _posCurrent = startPosition;
            _posTarget = startPosition;
            _bornAt = now;
            _pulseStart = now;
            _expireAt = now + holdSeconds;

            _ringTexture = new PickupRingTexture();
            _displayed = 0f;
            _animFrom = 0f;
            _animTarget = PickupNotificationMath.GetFill01(_total);
            _animStart = now;
            _animDuration = fillSeconds;
            _animating = true;
            _ringDirty = true;
            _ringTexture.Redraw(0f, _loss, true);

            Root = new VisualElement
            {
                name = "pickup-notification-slot-" + itemId,
                pickingMode = PickingMode.Ignore
            };
            Root.style.position = Position.Absolute;
            Root.style.left = 0f;
            Root.style.top = 0f;
            Root.style.width = Width;
            Root.style.flexDirection = FlexDirection.Column;
            Root.style.alignItems = Align.Center;
            Root.style.opacity = 1f;
            Root.style.translate = new StyleTranslate(new Translate(startPosition.x, startPosition.y, 0f));
            Root.style.scale = new StyleScale(new Scale(new Vector2(0.65f, 0.65f)));

            _ring = new VisualElement
            {
                name = "pickup-notification-ring",
                pickingMode = PickingMode.Ignore
            };
            _ring.style.width = CircleBox;
            _ring.style.height = CircleBox;
            _ring.style.alignItems = Align.Center;
            _ring.style.justifyContent = Justify.Center;
            _ring.style.backgroundImage = new StyleBackground(Background.FromTexture2D(_ringTexture.Texture));
            _ring.style.unityBackgroundScaleMode = UnityEngine.ScaleMode.StretchToFill;

            _icon = new VisualElement
            {
                name = "pickup-notification-icon",
                pickingMode = PickingMode.Ignore
            };
            _icon.style.width = IconSize;
            _icon.style.height = IconSize;
            _icon.style.unityBackgroundScaleMode = UnityEngine.ScaleMode.ScaleToFit;

            _glyph = new Label
            {
                name = "pickup-notification-glyph",
                text = string.Empty,
                pickingMode = PickingMode.Ignore
            };
            _glyph.style.position = Position.Absolute;
            _glyph.style.marginTop = 0f;
            _glyph.style.marginBottom = 0f;
            _glyph.style.marginLeft = 0f;
            _glyph.style.marginRight = 0f;
            _glyph.style.paddingTop = 0f;
            _glyph.style.paddingBottom = 0f;
            _glyph.style.paddingLeft = 0f;
            _glyph.style.paddingRight = 0f;
            _glyph.style.fontSize = 13f;
            _glyph.style.unityFontStyleAndWeight = FontStyle.Bold;
            _glyph.style.color = new StyleColor(Ink);
            _glyph.style.unityTextAlign = TextAnchor.MiddleCenter;
            _glyph.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);

            _ring.Add(_icon);
            _ring.Add(_glyph);

            _pill = new VisualElement
            {
                name = "pickup-notification-pill",
                pickingMode = PickingMode.Ignore
            };
            _pill.style.marginTop = 2f;
            _pill.style.paddingLeft = 6f;
            _pill.style.paddingRight = 6f;
            _pill.style.paddingTop = 1f;
            _pill.style.paddingBottom = 1f;
            _pill.style.backgroundColor = new StyleColor(PillBackground);
            _pill.style.borderTopWidth = 1f;
            _pill.style.borderBottomWidth = 1f;
            _pill.style.borderLeftWidth = 1f;
            _pill.style.borderRightWidth = 1f;
            _pill.style.borderTopLeftRadius = 8f;
            _pill.style.borderTopRightRadius = 8f;
            _pill.style.borderBottomLeftRadius = 8f;
            _pill.style.borderBottomRightRadius = 8f;
            _pill.style.alignItems = Align.Center;
            _pill.style.justifyContent = Justify.Center;

            _label = new Label
            {
                name = "pickup-notification-label",
                text = string.Empty,
                pickingMode = PickingMode.Ignore
            };
            _label.style.marginTop = 0f;
            _label.style.marginBottom = 0f;
            _label.style.marginLeft = 0f;
            _label.style.marginRight = 0f;
            _label.style.paddingTop = 0f;
            _label.style.paddingBottom = 0f;
            _label.style.paddingLeft = 0f;
            _label.style.paddingRight = 0f;
            _label.style.fontSize = 11f;
            _label.style.unityFontStyleAndWeight = FontStyle.Bold;
            _label.style.unityTextAlign = TextAnchor.MiddleCenter;
            _label.style.whiteSpace = WhiteSpace.NoWrap;

            _pill.Add(_label);
            Root.Add(_ring);
            Root.Add(_pill);

            ProjectC.UI.GameplayUiFont.Apply(_label);
            ProjectC.UI.GameplayUiFont.Apply(_glyph);

            SetIcon(icon, itemName);
            UpdateTextAndTone();
        }

        public void SetTargetPosition(Vector2 position)
        {
            _posTarget = position;
        }

        /// <summary>Обновить существующий кружок: накопить дельту, пересчитать цифры и кольцо.</summary>
        public void ApplyDelta(int delta, int newTotal, float now)
        {
            long oldThreshold = PickupNotificationMath.GetThreshold(_total);
            long newThreshold = PickupNotificationMath.GetThreshold(Mathf.Max(0, newTotal));

            _netDelta += delta;
            _total = Mathf.Max(0, newTotal);
            _loss = _netDelta < 0;

            float target = PickupNotificationMath.GetFill01(_total);
            bool tierChanged = oldThreshold != newThreshold;
            if (tierChanged)
            {
                // Перешли на новый круглый порог (1→10→100→1000...) — кольцо начинает новый круг.
                _displayed = 0f;
                _animFrom = 0f;
            }
            else
            {
                _animFrom = _displayed;
            }

            _animTarget = target;
            _animStart = now;
            _animDuration = _fillSeconds;
            _animating = true;
            _ringDirty = true;
            _pulseStart = now;
            _expireAt = now + _holdSeconds;
            UpdateTextAndTone();
        }

        /// <summary>Кадровая анимация. Возвращает false, когда кружок полностью погас и его пора удалить.</summary>
        public bool Tick(float now, float deltaTime)
        {
            bool ringChanged = _ringDirty;
            if (_animating)
            {
                float k = _animDuration > 0.0001f ? Mathf.Clamp01((now - _animStart) / _animDuration) : 1f;
                float eased = 1f - Mathf.Pow(1f - k, 3f);
                _displayed = Mathf.LerpUnclamped(_animFrom, _animTarget, eased);
                if (k >= 1f)
                {
                    _displayed = _animTarget;
                    _animating = false;
                }
                ringChanged = true;
            }
            if (ringChanged)
            {
                _ringTexture.Redraw(_displayed, _loss);
                _ringDirty = false;
            }

            float posT = 1f - Mathf.Exp(-16f * Mathf.Max(0f, deltaTime));
            _posCurrent.x = Mathf.Lerp(_posCurrent.x, _posTarget.x, posT);
            _posCurrent.y = Mathf.Lerp(_posCurrent.y, _posTarget.y, posT);
            if (Mathf.Abs(_posCurrent.x - _posTarget.x) < 0.05f) _posCurrent.x = _posTarget.x;
            if (Mathf.Abs(_posCurrent.y - _posTarget.y) < 0.05f) _posCurrent.y = _posTarget.y;

            float birthK = Mathf.Clamp01((now - _bornAt) / 0.16f);
            float birthEase = 1f - Mathf.Pow(1f - birthK, 3f);
            float birthScale = Mathf.Lerp(0.65f, 1f, birthEase);

            float pulse = 1f;
            float pulseK = Mathf.Clamp01((now - _pulseStart) / 0.2f);
            if (pulseK < 1f) pulse = 1f + 0.08f * (1f - pulseK) * (1f - pulseK);

            float alpha = 1f;
            float fadeScale = 1f;
            if (!_removing && now >= _expireAt)
            {
                _removing = true;
                _removeStart = now;
            }
            if (_removing)
            {
                float k = _fadeSeconds > 0.0001f ? Mathf.Clamp01((now - _removeStart) / _fadeSeconds) : 1f;
                alpha = 1f - k;
                fadeScale = Mathf.Lerp(1f, 0.82f, k);
                if (k >= 1f) return false;
            }

            float scale = birthScale * pulse * fadeScale;

            if (_appliedX != _posCurrent.x || _appliedY != _posCurrent.y)
            {
                _appliedX = _posCurrent.x;
                _appliedY = _posCurrent.y;
                Root.style.translate = new StyleTranslate(new Translate(_posCurrent.x, _posCurrent.y, 0f));
            }
            if (_appliedScale != scale)
            {
                _appliedScale = scale;
                Root.style.scale = new StyleScale(new Scale(new Vector2(scale, scale)));
            }
            if (_appliedOpacity != alpha)
            {
                _appliedOpacity = alpha;
                Root.style.opacity = alpha;
            }
            return true;
        }

        public void Dispose()
        {
            _ringTexture?.Destroy();
            Root?.RemoveFromHierarchy();
        }

        private void SetIcon(Sprite sprite, string itemName)
        {
            if (sprite != null)
            {
                _icon.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.Flex);
                _icon.style.backgroundImage = new StyleBackground(sprite);
                _glyph.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);
                return;
            }

            _icon.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);
            _glyph.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.Flex);
            string initial = !string.IsNullOrEmpty(itemName) ? itemName.Substring(0, 1).ToUpperInvariant() : "?";
            _glyph.text = initial;
        }

        private void UpdateTextAndTone()
        {
            int absolute = Mathf.Abs(_netDelta);
            string prefix = _netDelta > 0 ? "+" : (_netDelta < 0 ? "-" : string.Empty);
            _label.text = prefix + absolute + "/" + _total;

            Color accent = _netDelta > 0 ? (Color)GainAccent : (_netDelta < 0 ? (Color)LossAccent : (Color)NeutralAccent);
            _label.style.color = new StyleColor(accent);
            Color border = new Color(accent.r, accent.g, accent.b, 0.5f);
            _pill.style.borderTopColor = new StyleColor(border);
            _pill.style.borderBottomColor = new StyleColor(border);
            _pill.style.borderLeftColor = new StyleColor(border);
            _pill.style.borderRightColor = new StyleColor(border);
        }
    }
}
