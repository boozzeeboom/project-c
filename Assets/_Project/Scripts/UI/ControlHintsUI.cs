using System.Collections.Generic;
using ProjectC.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectC.UI
{
    public enum InteractionHintKind
    {
        None,
        Talk,
        UseE,
        Use,
    }

    /// <summary>
    /// F1-HUD подсказок управления в стиле liquid cloud / glass.
    ///
    /// Три компактные стеклянные карточки распределены по нижнему краю экрана
    /// (слева / центр / справа). Набор карточек зависит от режима:
    /// пешком — передвижение и взаимодействие, в корабле — полёт и штурвал.
    ///
    /// HUD виден только в живой игровой сессии и скрывается, как только открыто
    /// любое другое меню (Esc, P/[, рынок, диалог, крафт и т.д.). F1 включает/выключает HUD.
    /// </summary>
    public class ControlHintsUI : MonoBehaviour
    {
        public static ControlHintsUI Instance { get; private set; }

        [Header("Legacy-ссылки (оставлены для совместимости с камерами)")]
        [Tooltip("Старый единый текст подсказок. Скрывается, вместо него строится glass-HUD.")]
        public TextMeshProUGUI hintsText;

        [Tooltip("Контекстная подсказка взаимодействия (теперь рисуется как glass-капсула).")]
        public TextMeshProUGUI interactionHintText;

        [Header("Настройки")]
        [Tooltip("Показывать ли подсказки (переключается F1).")]
        [SerializeField] private bool showHints = true;

        // ---- Палитра liquid cloud glass ----
        private static readonly Color CardFillColor = new Color(0.055f, 0.086f, 0.137f, 0.44f);
        private static readonly Color CardShadowColor = new Color(0f, 0f, 0f, 0.26f);
        private static readonly Color CardBorderColor = new Color(0.596f, 0.784f, 0.882f, 0.18f);
        private static readonly Color KeyFillColor = new Color(0.086f, 0.129f, 0.196f, 0.72f);
        private static readonly Color KeyBorderColor = new Color(0.596f, 0.784f, 0.882f, 0.30f);
        private static readonly Color KeyTextColor = new Color(0.902f, 0.953f, 0.984f, 1f);
        private static readonly Color BodyTextColor = new Color(0.788f, 0.831f, 0.898f, 0.92f);
        private static readonly Color HeaderTextColor = new Color(0.596f, 0.745f, 0.831f, 0.85f);
        private static readonly Color AccentColor = new Color(0.471f, 0.722f, 0.569f, 0.85f);
        private static readonly Color SheenColor = new Color(1f, 1f, 1f, 0.07f);
        private static readonly Color PillFillColor = new Color(0.055f, 0.086f, 0.137f, 0.58f);
        private static readonly Color PillBorderColor = new Color(0.596f, 0.784f, 0.882f, 0.28f);

        private const float MarginX = 32f;
        private const float MarginBottom = 26f;
        private const float CardGap = 18f;
        private const float RowHeight = 26f;

        private enum HintMode
        {
            Unknown,
            Walking,
            Piloting,
            Mine,
        }

        private readonly struct HintEntry
        {
            public readonly string Key;
            public readonly string Action;

            public HintEntry(string key, string action)
            {
                Key = key;
                Action = action;
            }
        }

        private static readonly HintEntry[] WalkingMove =
        {
            new HintEntry("WASD", "управление"),
            new HintEntry("SHIFT", "ускорение"),
            new HintEntry("SPACE", "прыжок"),
        };

        private static readonly HintEntry[] WalkingAct =
        {
            new HintEntry("E", "поговорить"),
            new HintEntry("F", "взаимодействие"),
            // T-CB20/UX-01: бой — раньше в хинтах отсутствовал вообще.
            new HintEntry("ЛКМ", "атака"),
            new HintEntry("Ctrl/Shift+ЛКМ", "навыки"),
            // T-CB20/UX-17: следующая цель — Tab (E остался только «поговорить»).
            new HintEntry("Q / TAB", "цикл цели"),
        };

        private static readonly HintEntry[] PilotingMove =
        {
            new HintEntry("WASD", "управление"),
            new HintEntry("Q\\E", "спуск\\подъём"),
            new HintEntry("Z\\X", "вращение"),
            new HintEntry("C\\V", "рысканье"),
        };

        private static readonly HintEntry[] PilotingAct =
        {
            new HintEntry("T", "рация связи"),
            new HintEntry("F", "убрать штурвал"),
        };

        // T-VOX32 + T-VOX37: подсказки в воксельной шахте (B — стройка, G — модуль, R — форма/поворот).
        private static readonly HintEntry[] MineAct =
        {
            new HintEntry("ЛКМ", "копать / ставить / снять"),
            new HintEntry("B", "режим стройки"),
            new HintEntry("G", "модуль"),
            new HintEntry("R", "форма / поворот"),
            new HintEntry("F", "портал"),
        };

        private static readonly HintEntry[] SystemKeys =
        {
            // T-CB20/UX-01: персонаж открывается на P (InputBindingsConfig.OpenCharacter), клавиши "[" в биндах нет.
            new HintEntry("P", "меню персонажа"),
            new HintEntry("I", "инвентарь"),
            new HintEntry("F1", "убрать подсказку"),
        };

        private InputAction _toggleAction;
        private bool _localeSubscribed;
        private InteractionHintKind _interactionHintKind = InteractionHintKind.None;

        private bool _built;
        private bool _targetVisible;
        private bool _effectiveVisible;
        private bool _compactLayout;
        private float _refreshTimer = 0.15f;
        private float _lastCanvasWidth = -1f;

        private Canvas _canvas;
        private RectTransform _root;
        private CanvasGroup _group;
        private TMP_FontAsset _font;
        private HintMode _mode = HintMode.Unknown;

        private readonly List<RectTransform> _cards = new List<RectTransform>(3);
        private RectTransform _pill;
        private TextMeshProUGUI _pillLabel;

        private static Sprite _cardFill;
        private static Sprite _cardRing;
        private static Sprite _keyFill;
        private static Sprite _keyRing;
        private static Sprite _pillFill;
        private static Sprite _pillRing;

        private static int UiLayer => LayerMask.NameToLayer("UI");

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _toggleAction = new InputAction("ToggleHints", binding: "<Keyboard>/f1", expectedControlType: "Button");
            _toggleAction.performed += OnTogglePerformed;
        }

        private void OnEnable()
        {
            if (Instance != this) return;
            _toggleAction?.Enable();
            SubscribeToLocaleChanges();
        }

        private void OnDisable()
        {
            if (Instance != this) return;
            _toggleAction?.Disable();
            UnsubscribeFromLocaleChanges();
        }

        private void OnDestroy()
        {
            UnsubscribeFromLocaleChanges();

            if (_toggleAction != null)
            {
                _toggleAction.performed -= OnTogglePerformed;
                _toggleAction.Dispose();
                _toggleAction = null;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Start()
        {
            Build();
        }

        private void Update()
        {
            if (!_built) return;

            // Проверки меню/режима — не каждый кадр, но и не реже 6–7 раз в секунду.
            _refreshTimer -= Time.unscaledDeltaTime;
            if (_refreshTimer <= 0f)
            {
                _refreshTimer = 0.15f;
                RefreshState();
            }

            UpdateFade();
        }

        // ==================== BUILD ====================

        private void Build()
        {
            if (_built) return;

            var hud = HUDManager.EnsureExists();
            _canvas = hud.GetOrCreateHUDCanvas();
            if (_canvas == null) return;

            _font = hud.GetDefaultFont();
            DisableLegacyText();
            EnsureSprites();

            var rootGo = new GameObject("ControlHintsRoot", typeof(RectTransform), typeof(CanvasGroup));
            int uiLayer = UiLayer;
            if (uiLayer >= 0) rootGo.layer = uiLayer;

            _root = (RectTransform)rootGo.transform;
            _root.SetParent(_canvas.transform, false);
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.offsetMin = Vector2.zero;
            _root.offsetMax = Vector2.zero;
            _root.SetAsLastSibling();

            _group = rootGo.GetComponent<CanvasGroup>();
            _group.alpha = 0f;
            _group.interactable = false;
            _group.blocksRaycasts = false;

            BuildInteractionPill();

            _built = true;
            RebuildCards();
            RefreshInteractionHint();
            _refreshTimer = 0f;
            UpdateFade();
        }

        /// <summary>Старый единый текст (его создают камеры) больше не показываем.</summary>
        private void DisableLegacyText()
        {
            if (hintsText != null)
            {
                hintsText.enabled = false;
                if (hintsText.gameObject != gameObject)
                {
                    hintsText.gameObject.SetActive(false);
                }
            }

            if (interactionHintText != null && interactionHintText.gameObject != gameObject)
            {
                interactionHintText.gameObject.SetActive(false);
            }
        }

        private void RebuildCards()
        {
            if (!_built) return;

            HintMode mode = ResolveMode();
            if (mode == _mode && _cards.Count == 3) return;

            _mode = mode;
            ClearCards();

            if (mode == HintMode.Piloting)
            {
                _cards.Add(CreateCard("Полёт", PilotingMove));
                _cards.Add(CreateCard("Корабль", PilotingAct));
            }
            else if (mode == HintMode.Mine)
            {
                _cards.Add(CreateCard("Передвижение", WalkingMove));
                _cards.Add(CreateCard("Шахта", MineAct));
            }
            else
            {
                _cards.Add(CreateCard("Передвижение", WalkingMove));
                _cards.Add(CreateCard("Взаимодействие", WalkingAct));
            }

            _cards.Add(CreateCard("Интерфейс", SystemKeys));

            ApplyLayout();
            RefreshInteractionHint();
        }

        private void ClearCards()
        {
            for (int i = 0; i < _cards.Count; i++)
            {
                if (_cards[i] == null) continue;
                _cards[i].gameObject.SetActive(false);
                Destroy(_cards[i].gameObject);
            }
            _cards.Clear();
        }

        private RectTransform CreateCard(string title, HintEntry[] entries)
        {
            RectTransform card = CreateRect("HintsCard_" + title, _root);

            var layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(13, 13, 11, 11);
            layout.spacing = 2f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = card.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            AddGlassBackdrop(card, _cardFill, _cardRing, CardShadowColor, CardFillColor, CardBorderColor, true);
            CreateHeader(card, title);
            CreateUnderline(card);

            for (int i = 0; i < entries.Length; i++)
            {
                CreateRow(card, entries[i].Key, entries[i].Action);
            }

            return card;
        }

        private void CreateHeader(RectTransform card, string title)
        {
            RectTransform row = CreateRect("Header", card);

            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 14f;

            RectTransform dot = CreateRect("Dot", row);
            var dotLayout = dot.gameObject.AddComponent<LayoutElement>();
            dotLayout.preferredWidth = 3f;
            dotLayout.preferredHeight = 3f;
            AddImage(dot, null, AccentColor, false);

            TextMeshProUGUI label = CreateText("Title", row, title.ToUpperInvariant(), 11f, HeaderTextColor);
            label.fontStyle = FontStyles.Bold;
            label.characterSpacing = 6f;
            label.alignment = TextAlignmentOptions.MidlineLeft;
        }

        private static void CreateUnderline(RectTransform card)
        {
            RectTransform line = CreateRect("Underline", card);
            line.gameObject.AddComponent<LayoutElement>().preferredHeight = 1f;
            AddImage(line, null, new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.16f), false);
        }

        private void CreateRow(RectTransform card, string key, string action)
        {
            RectTransform row = CreateRect("Row_" + key, card);

            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            row.gameObject.AddComponent<LayoutElement>().preferredHeight = RowHeight;

            CreateKeycap(row, key);

            TextMeshProUGUI label = CreateText("Action", row, action, 14f, BodyTextColor);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
        }

        private void CreateKeycap(RectTransform row, string key)
        {
            RectTransform cap = CreateRect("Key_" + key, row);
            AddImage(cap, _keyFill, KeyFillColor, true);

            RectTransform ring = CreateRect("Ring", cap);
            Stretch(ring, 0f, 0f, 0f, 0f);
            AddImage(ring, _keyRing, KeyBorderColor, true);

            TextMeshProUGUI glyph = CreateText("Glyph", cap, key, 13f, KeyTextColor);
            glyph.fontStyle = FontStyles.Bold;
            glyph.characterSpacing = 1f;
            glyph.alignment = TextAlignmentOptions.Center;
            Stretch(glyph.rectTransform, 0f, 0f, 0f, 0f);

            var capLayout = cap.gameObject.AddComponent<LayoutElement>();
            float width = Mathf.Ceil(glyph.GetPreferredValues(key).x) + 20f;
            capLayout.preferredWidth = Mathf.Max(30f, width);
            capLayout.preferredHeight = 23f;
        }

        private void BuildInteractionPill()
        {
            _pill = CreateRect("InteractionHint", _root);

            var layout = _pill.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(16, 16, 8, 8);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var fitter = _pill.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            AddGlassBackdrop(_pill, _pillFill, _pillRing, CardShadowColor, PillFillColor, PillBorderColor, false);

            _pillLabel = CreateText("Text", _pill, string.Empty, 16f, KeyTextColor);
            _pillLabel.alignment = TextAlignmentOptions.MidlineLeft;

            // Для совместимости: внешний код может читать interactionHintText.
            interactionHintText = _pillLabel;

            _pill.gameObject.SetActive(false);
        }

        // ==================== LAYOUT ====================

        private void ApplyLayout()
        {
            if (_cards.Count != 3) return;

            // Скрытый HUD не считает layout: на время раскладки включаем корень.
            // Альфа при этом нулевая, поэтому игрок ничего не видит.
            if (!_root.gameObject.activeSelf) _root.gameObject.SetActive(true);

            for (int i = 0; i < _cards.Count; i++)
            {
                if (_cards[i] != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_cards[i]);
            }

            float width = GetCanvasWidth();
            float needed = _cards[0].rect.width + _cards[1].rect.width + _cards[2].rect.width + CardGap * 2f;
            _compactLayout = width > 1f && needed > width - MarginX * 2f;

            if (!_compactLayout)
            {
                AnchorBottomLeft(_cards[0], MarginX);
                AnchorBottomCenter(_cards[1]);
                AnchorBottomRight(_cards[2], MarginX);
            }
            else
            {
                // Узкое окно: собираем карточки в колонку у левого края, чтобы они не наложились.
                float y = MarginBottom;
                for (int i = 0; i < _cards.Count; i++)
                {
                    RectTransform card = _cards[i];
                    card.anchorMin = new Vector2(0f, 0f);
                    card.anchorMax = new Vector2(0f, 0f);
                    card.pivot = new Vector2(0f, 0f);
                    card.anchoredPosition = new Vector2(MarginX, y);
                    y += card.rect.height + CardGap;
                }
            }

            PlaceInteractionPill();
        }

        private void PlaceInteractionPill()
        {
            if (_pill == null) return;

            float maxHeight = 0f;
            float stackHeight = 0f;
            for (int i = 0; i < _cards.Count; i++)
            {
                float height = _cards[i].rect.height;
                maxHeight = Mathf.Max(maxHeight, height);
                stackHeight += height;
            }

            float bottom = MarginBottom + 14f;
            if (_compactLayout)
            {
                bottom += stackHeight + CardGap * Mathf.Max(0, _cards.Count - 1);
            }
            else
            {
                bottom += maxHeight;
            }

            _pill.anchorMin = new Vector2(0.5f, 0f);
            _pill.anchorMax = new Vector2(0.5f, 0f);
            _pill.pivot = new Vector2(0.5f, 0f);
            _pill.anchoredPosition = new Vector2(0f, bottom);
        }

        private static void AnchorBottomLeft(RectTransform rect, float margin)
        {
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = new Vector2(margin, MarginBottom);
        }

        private static void AnchorBottomCenter(RectTransform rect)
        {
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, MarginBottom);
        }

        private static void AnchorBottomRight(RectTransform rect, float margin)
        {
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(-margin, MarginBottom);
        }

        private float GetCanvasWidth()
        {
            if (_canvas == null) return Screen.width;
            return ((RectTransform)_canvas.transform).rect.width;
        }

        // ==================== STATE ====================

        private void RefreshState()
        {
            bool live = UIManager.HasLiveGameplaySession;

            // Все игровые меню разблокируют курсор; UIManager дополнительно знает
            // о окнах, зарегистрированных в его стеке.
            bool menuOpen = UIManager.IsGameplayInputBlocked()
                            || Cursor.lockState != CursorLockMode.Locked;

            _effectiveVisible = live && !menuOpen && showHints;
            _targetVisible = _effectiveVisible;

            if (live)
            {
                RebuildCards();
            }

            float width = GetCanvasWidth();
            if (Mathf.Abs(width - _lastCanvasWidth) > 0.5f)
            {
                _lastCanvasWidth = width;
                ApplyLayout();
            }

            RefreshInteractionHint();
        }

        private void UpdateFade()
        {
            if (_group == null) return;

            float target = _targetVisible ? 1f : 0f;
            float next = Mathf.MoveTowards(_group.alpha, target, Time.unscaledDeltaTime * 7f);
            // T-PERF42: на устоявшейся альфе (1.0/0.0) значение писалось в CanvasGroup
            // каждый кадр, а любая запись в UI-компонент помечает канвас грязным.
            // Canvas.SendWillRenderCanvases стоил ~2.15 мс на кадр (замер 09.12) —
            // пишем только фактическое изменение.
            if (next != _group.alpha) _group.alpha = next;

            bool active = _targetVisible || _group.alpha > 0.002f;
            if (_root.gameObject.activeSelf != active)
            {
                _root.gameObject.SetActive(active);
            }
        }

        private static HintMode ResolveMode()
        {
            try
            {
                if (ProjectC.Docking.Client.DockingClientState.IsLocalPlayerPilotingShip())
                    return HintMode.Piloting;
            }
            catch { }

            try
            {
                var portal = ProjectC.World.VoxelMine.MinePortalService.Instance;
                if (portal != null && portal.IsLocalPlayerInMine(2f))
                    return HintMode.Mine;
            }
            catch { }

            return HintMode.Walking;
        }

        // ==================== INTERACTION HINT ====================

        public void SetInteractionHint(InteractionHintKind kind)
        {
            if (_interactionHintKind == kind) return;
            _interactionHintKind = kind;
            RefreshInteractionHint();
        }

        public InteractionHintKind GetInteractionHintKind() => _interactionHintKind;

        private void RefreshInteractionHint()
        {
            if (!_built || _pill == null || _pillLabel == null) return;

            bool visible = _interactionHintKind != InteractionHintKind.None && _effectiveVisible;
            if (_pill.gameObject.activeSelf != visible)
            {
                _pill.gameObject.SetActive(visible);
            }

            if (!visible) return;

            string key;
            string fallback;
            switch (_interactionHintKind)
            {
                case InteractionHintKind.Talk:
                    key = "ui.interaction_hint.talk";
                    fallback = "Нажмите E, чтобы поговорить";
                    break;
                case InteractionHintKind.UseE:
                    key = "ui.interaction_hint.use_e";
                    fallback = "Нажмите E, чтобы использовать";
                    break;
                case InteractionHintKind.Use:
                    key = "ui.interaction_hint.use";
                    fallback = "Нажмите F, чтобы использовать";
                    break;
                default:
                    return;
            }

            string localized = Loc.Get(key, fallback);
            if (_pillLabel.text != localized)
            {
                _pillLabel.text = localized;
                LayoutRebuilder.ForceRebuildLayoutImmediate(_pill);
                PlaceInteractionPill();
            }
        }

        private void SubscribeToLocaleChanges()
        {
            if (_localeSubscribed) return;
            Loc.OnLocaleChanged += HandleLocaleChanged;
            _localeSubscribed = true;
        }

        private void UnsubscribeFromLocaleChanges()
        {
            if (!_localeSubscribed) return;
            Loc.OnLocaleChanged -= HandleLocaleChanged;
            _localeSubscribed = false;
        }

        private void HandleLocaleChanged()
        {
            RefreshInteractionHint();
        }

        // ==================== TOGGLE ====================

        private void OnTogglePerformed(InputAction.CallbackContext context)
        {
            ToggleHints();
        }

        public void ToggleHints()
        {
            if (!_built) return;
            if (IsTypingInField()) return;

            // В открытом меню F1 не переключает подсказки (курсор разблокирован).
            if (UIManager.IsGameplayInputBlocked() || Cursor.lockState != CursorLockMode.Locked) return;

            showHints = !showHints;
            RefreshState();
        }

        public void ShowHints(bool show)
        {
            showHints = show;
            RefreshState();
        }

        /// <summary>Пересобрать карточки (например, после правки текстов).</summary>
        public void UpdateHints()
        {
            _mode = HintMode.Unknown;
            RebuildCards();
        }

        private static bool IsTypingInField()
        {
            var eventSystem = EventSystem.current;
            var selected = eventSystem != null ? eventSystem.currentSelectedGameObject : null;
            if (selected == null) return false;
            if (selected.GetComponent<InputField>() != null) return true;

            // TMP_InputField живёт в пакетной сборке TextMeshPro: ищем по имени типа.
            return selected.GetComponent("TMP_InputField") != null;
        }

        // ==================== VISUAL HELPERS ====================

        private static void AddGlassBackdrop(RectTransform host, Sprite fill, Sprite ring,
            Color shadowColor, Color fillColor, Color ringColor, bool sheen)
        {
            RectTransform shadow = CreateRect("Shadow", host);
            Stretch(shadow, -4f, -7f, 4f, 1f);
            shadow.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            AddImage(shadow, fill, shadowColor, true);

            RectTransform body = CreateRect("Glass", host);
            Stretch(body, 0f, 0f, 0f, 0f);
            body.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            AddImage(body, fill, fillColor, true);

            if (sheen)
            {
                RectTransform glow = CreateRect("Sheen", host);
                glow.anchorMin = new Vector2(0f, 1f);
                glow.anchorMax = new Vector2(1f, 1f);
                glow.pivot = new Vector2(0.5f, 1f);
                // Полоска блика чуть ниже верхней кромки, иначе её перекрывает рамка.
                glow.offsetMin = new Vector2(12f, -4f);
                glow.offsetMax = new Vector2(-12f, -2f);
                glow.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                AddImage(glow, null, SheenColor, false);
            }

            RectTransform border = CreateRect("Border", host);
            Stretch(border, 0f, 0f, 0f, 0f);
            border.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            AddImage(border, ring, ringColor, true);
        }

        private TextMeshProUGUI CreateText(string name, Transform parent, string text, float size, Color color)
        {
            RectTransform rect = CreateRect(name, parent);
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();

            if (_font != null) label.font = _font;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            label.alignment = TextAlignmentOptions.MidlineLeft;

            return label;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            int uiLayer = UiLayer;
            if (uiLayer >= 0) go.layer = uiLayer;

            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static Image AddImage(RectTransform rect, Sprite sprite, Color color, bool sliced)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.type = sliced && sprite != null ? Image.Type.Sliced : Image.Type.Simple;
            image.raycastTarget = false;
            return image;
        }

        private static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(right, top);
        }

        private static void EnsureSprites()
        {
            if (_cardFill != null) return;

            _cardFill = CreateRoundedSprite(64, 20f, false);
            _cardRing = CreateRoundedSprite(64, 20f, true);
            _keyFill = CreateRoundedSprite(40, 9f, false);
            _keyRing = CreateRoundedSprite(40, 9f, true);
            _pillFill = CreateRoundedSprite(64, 22f, false);
            _pillRing = CreateRoundedSprite(64, 22f, true);
        }

        /// <summary>
        /// Процедурный 9-slice спрайт скруглённой плашки: белый с альфа-формой,
        /// цвет задаётся через Image.color, поэтому один спрайт на все оттенки стекла.
        /// </summary>
        private static Sprite CreateRoundedSprite(int size, float radius, bool ring)
        {
            const float stroke = 1.5f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, false)
            {
                name = ring ? "HintRing" : "HintGlass",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };

            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float inner = half - radius;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - half;
                    float py = y + 0.5f - half;
                    float qx = Mathf.Abs(px) - inner;
                    float qy = Mathf.Abs(py) - inner;

                    float outsideX = Mathf.Max(qx, 0f);
                    float outsideY = Mathf.Max(qy, 0f);
                    float distance = Mathf.Sqrt(outsideX * outsideX + outsideY * outsideY)
                                     + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;

                    float coverage = Mathf.Clamp01(0.5f - distance);
                    float alpha;
                    if (ring)
                    {
                        float innerCoverage = Mathf.Clamp01(0.5f - (distance + stroke));
                        alpha = coverage * (1f - innerCoverage);
                    }
                    else
                    {
                        alpha = coverage;
                    }

                    pixels[y * size + x] = new Color32(255, 255, 255,
                        (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, false);

            float border = Mathf.Min(size * 0.49f, radius + 2f);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
                100f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }
    }
}
