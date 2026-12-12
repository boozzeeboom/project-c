// CloudToastView.cs — T-UI21: единый вид всплывающих сообщений в языке Liquid Clouds.
//
// Зачем: тосты (знания, квесты, добыча, крафт, отказ доступа) строились каждый по-своему —
// плоские чёрные плашки с белым текстом. Здесь один рантайм-конструктор UI Toolkit в языке
// Cloudy Navigator: глубокая бирюзовая подложка, волосяные рамки, латунная кромка, асимметричные
// радиусы, подпись капсом с разрядкой, значение справа и необязательная полоса прогресса.
// Нижняя полоса — общая «дорожка»: несколько тостов встают друг над другом, а не перекрываются.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectC.UI.Toast
{
    /// <summary>Акцент тоста: цвет левой кромки, подписи, иконки и полосы прогресса.</summary>
    public enum CloudToastTone
    {
        Ice,
        Brass,
        Good,
        Warn,
        Danger
    }

    /// <summary>
    /// Готовый тост: собрать контейнер, наполнить текстом, показать/скрыть.
    /// Все дочерние элементы — pickingMode Ignore, тост не перехватывает мышь.
    /// </summary>
    public sealed class CloudToastView
    {
        /// <summary>Нижний отступ «дорожки» тостов от края экрана (px).</summary>
        public const float BaseBottom = 96f;

        private const float RevealDuration = 0.16f;
        private const float DismissDuration = 0.11f;
        private const float RiseOffset = 10f;

        private static readonly Color Depth = new Color32(11, 24, 32, 244);
        private static readonly Color Ink = new Color32(237, 246, 241, 255);
        private static readonly Color Faint = new Color32(146, 173, 175, 255);
        private static readonly Color Brass = new Color32(241, 199, 137, 255);
        private static readonly Color Line = new Color32(126, 159, 200, 87);
        private static readonly Color TrackFill = new Color32(16, 25, 38, 255);
        private static readonly Color TrackLine = new Color32(70, 89, 112, 230);

        public VisualElement Root { get; }
        public VisualElement Card { get; }
        public ProgressBar CompatBar { get; }

        private readonly Label _kicker;
        private readonly Label _value;
        private readonly VisualElement _iconPlate;
        private readonly Label _icon;
        private readonly VisualElement _titleRow;
        private readonly Label _title;
        private readonly Label _sub;
        private readonly VisualElement _track;
        private readonly VisualElement _fill;

        private IVisualElementScheduledItem _motion;
        private bool _visible;
        private bool _dismissing;

        /// <param name="rootName">Имя корня (сохраняем прежние имена для внешних проверок).</param>
        /// <param name="width">Ширина карточки в px.</param>
        /// <param name="compatProgressName">Имя скрытого ProgressBar-совместимого элемента (может быть null).</param>
        public CloudToastView(string rootName, float width = 500f, string compatProgressName = null)
        {
            Root = new VisualElement
            {
                name = rootName,
                pickingMode = PickingMode.Ignore
            };
            Root.style.position = Position.Absolute;
            Root.style.left = 0;
            Root.style.right = 0;
            Root.style.bottom = BaseBottom;
            Root.style.paddingLeft = 24;
            Root.style.paddingRight = 24;
            Root.style.alignItems = Align.Center;
            Root.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);

            Card = new VisualElement
            {
                name = rootName + "-card",
                pickingMode = PickingMode.Ignore
            };
            Card.style.width = width;
            Card.style.maxWidth = Length.Percent(100);
            Card.style.flexDirection = FlexDirection.Column;
            Card.style.backgroundColor = Depth;
            Card.style.overflow = Overflow.Hidden;
            Card.style.borderLeftWidth = 3;
            Card.style.borderRightWidth = 1;
            Card.style.borderTopWidth = 1;
            Card.style.borderBottomWidth = 1;
            Card.style.borderTopColor = new StyleColor(new Color32(185, 145, 90, 140));
            Card.style.borderRightColor = Line;
            Card.style.borderBottomColor = Line;
            Card.style.borderTopLeftRadius = 2;
            Card.style.borderTopRightRadius = 10;
            Card.style.borderBottomLeftRadius = 8;
            Card.style.borderBottomRightRadius = 2;
            Card.style.opacity = 0f;
            Card.RegisterCallback<GeometryChangedEvent>(_ => CloudToastLane.Relayout());

            var body = new VisualElement { pickingMode = PickingMode.Ignore };
            body.style.flexDirection = FlexDirection.Column;
            body.style.paddingTop = 10;
            body.style.paddingBottom = 11;
            body.style.paddingLeft = 14;
            body.style.paddingRight = 14;

            var header = new VisualElement { pickingMode = PickingMode.Ignore };
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.marginBottom = 5;

            _kicker = MakeLabel(rootName + "-kicker");
            _kicker.style.fontSize = 9.5f;
            _kicker.style.unityFontStyleAndWeight = FontStyle.Bold;
            _kicker.style.letterSpacing = 1.3f;
            _kicker.style.flexGrow = 1;
            _kicker.style.flexShrink = 1;
            _kicker.style.overflow = Overflow.Hidden;
            _kicker.style.textOverflow = TextOverflow.Ellipsis;
            _kicker.style.whiteSpace = WhiteSpace.NoWrap;

            _value = MakeLabel(rootName + "-value");
            _value.style.fontSize = 11f;
            _value.style.unityFontStyleAndWeight = FontStyle.Bold;
            _value.style.color = new StyleColor(Brass);
            _value.style.marginLeft = 10;
            _value.style.flexShrink = 0;

            header.Add(_kicker);
            header.Add(_value);

            _titleRow = new VisualElement { pickingMode = PickingMode.Ignore };
            _titleRow.style.flexDirection = FlexDirection.Row;
            _titleRow.style.alignItems = Align.Center;

            _iconPlate = new VisualElement { pickingMode = PickingMode.Ignore };
            _iconPlate.style.width = 20;
            _iconPlate.style.height = 20;
            _iconPlate.style.marginRight = 8;
            _iconPlate.style.flexShrink = 0;
            _iconPlate.style.alignItems = Align.Center;
            _iconPlate.style.justifyContent = Justify.Center;
            _iconPlate.style.borderTopLeftRadius = 3;
            _iconPlate.style.borderTopRightRadius = 3;
            _iconPlate.style.borderBottomLeftRadius = 3;
            _iconPlate.style.borderBottomRightRadius = 3;
            _iconPlate.style.borderTopWidth = 1;
            _iconPlate.style.borderBottomWidth = 1;
            _iconPlate.style.borderLeftWidth = 1;
            _iconPlate.style.borderRightWidth = 1;
            _iconPlate.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);

            _icon = MakeLabel(rootName + "-icon");
            _icon.style.fontSize = 11f;
            _icon.style.unityTextAlign = TextAnchor.MiddleCenter;
            _iconPlate.Add(_icon);

            _title = MakeLabel(rootName + "-label");
            _title.style.fontSize = 14.5f;
            _title.style.unityFontStyleAndWeight = FontStyle.Bold;
            _title.style.color = new StyleColor(Ink);
            _title.style.whiteSpace = WhiteSpace.Normal;
            _title.style.flexGrow = 1;
            _title.style.flexShrink = 1;

            _titleRow.Add(_iconPlate);
            _titleRow.Add(_title);

            _sub = MakeLabel(rootName + "-sub");
            _sub.style.fontSize = 11f;
            _sub.style.color = new StyleColor(Faint);
            _sub.style.whiteSpace = WhiteSpace.Normal;
            _sub.style.marginTop = 3;
            _sub.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);

            _track = new VisualElement { pickingMode = PickingMode.Ignore };
            _track.style.height = 7;
            _track.style.marginTop = 8;
            _track.style.backgroundColor = new StyleColor(TrackFill);
            _track.style.borderTopWidth = 1;
            _track.style.borderBottomWidth = 1;
            _track.style.borderLeftWidth = 1;
            _track.style.borderRightWidth = 1;
            _track.style.borderTopColor = new StyleColor(TrackLine);
            _track.style.borderBottomColor = new StyleColor(TrackLine);
            _track.style.borderLeftColor = new StyleColor(TrackLine);
            _track.style.borderRightColor = new StyleColor(TrackLine);
            _track.style.borderTopLeftRadius = 3;
            _track.style.borderTopRightRadius = 3;
            _track.style.borderBottomLeftRadius = 3;
            _track.style.borderBottomRightRadius = 3;
            _track.style.overflow = Overflow.Hidden;
            _track.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);

            _fill = new VisualElement { pickingMode = PickingMode.Ignore };
            _fill.style.height = Length.Percent(100);
            _fill.style.width = Length.Percent(0);
            _track.Add(_fill);

            body.Add(header);
            body.Add(_titleRow);
            body.Add(_sub);
            body.Add(_track);

            if (!string.IsNullOrEmpty(compatProgressName))
            {
                CompatBar = new ProgressBar
                {
                    name = compatProgressName,
                    lowValue = 0f,
                    highValue = 1f,
                    value = 0f
                };
                CompatBar.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);
                body.Add(CompatBar);
            }

            Card.Add(body);
            Root.Add(Card);
            CloudToastLane.Register(Root, BaseBottom);
        }

        /// <summary>Наполнить тост: подпись капсом, значение справа, заголовок, пояснение, иконка.</summary>
        public void SetContent(string kicker, string value, string title, string sub, CloudToastTone tone,
            string icon = null)
        {
            ApplyTone(tone);

            _kicker.text = string.IsNullOrEmpty(kicker) ? string.Empty : kicker.ToUpperInvariant();
            _kicker.style.display = string.IsNullOrEmpty(_kicker.text)
                ? new StyleEnum<DisplayStyle>(DisplayStyle.None)
                : new StyleEnum<DisplayStyle>(DisplayStyle.Flex);

            _value.text = value ?? string.Empty;
            _value.style.display = string.IsNullOrEmpty(_value.text)
                ? new StyleEnum<DisplayStyle>(DisplayStyle.None)
                : new StyleEnum<DisplayStyle>(DisplayStyle.Flex);

            _icon.text = icon ?? string.Empty;
            _iconPlate.style.display = string.IsNullOrEmpty(_icon.text)
                ? new StyleEnum<DisplayStyle>(DisplayStyle.None)
                : new StyleEnum<DisplayStyle>(DisplayStyle.Flex);

            _title.text = title ?? string.Empty;
            _sub.text = sub ?? string.Empty;
            _sub.style.display = string.IsNullOrEmpty(_sub.text)
                ? new StyleEnum<DisplayStyle>(DisplayStyle.None)
                : new StyleEnum<DisplayStyle>(DisplayStyle.Flex);
        }

        /// <summary>Полоса прогресса внутри тоста.</summary>
        public void SetProgress(bool show, float progress01)
        {
            float clamped = Mathf.Clamp01(progress01);
            _track.style.display = show
                ? new StyleEnum<DisplayStyle>(DisplayStyle.Flex)
                : new StyleEnum<DisplayStyle>(DisplayStyle.None);
            _fill.style.width = Length.Percent(clamped * 100f);
            if (CompatBar != null) CompatBar.value = clamped;
        }

        public bool IsVisible => _visible;

        /// <summary>Показать: плавное проявление снизу, регистрация в дорожке.</summary>
        public void Show()
        {
            if (Root.panel == null) return;

            Root.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.Flex);

            if (_visible)
            {
                // Пришло новое содержимое во время затухания — вернуть карточку к полной видимости.
                if (_dismissing)
                {
                    _motion?.Pause();
                    _motion = null;
                    _dismissing = false;
                    Card.style.opacity = 1f;
                    Card.style.translate = new StyleTranslate(new Translate(0f, 0f));
                }
                return;
            }
            _visible = true;
            CloudToastLane.SetVisible(Root, true);
            PlayReveal();
        }

        /// <summary>Скрыть с коротким затуханием.</summary>
        public void Hide()
        {
            // T-UI22 S1: reduced-motion — уход без затухания.
            if (ProjectC.UI.UiMotion.Reduced && Root.panel != null)
            {
                HideNow();
                return;
            }

            if (Root.panel == null)
            {
                HideNow();
                return;
            }

            if (!_visible)
            {
                Root.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);
                return;
            }

            float from = Card.resolvedStyle.opacity;
            if (float.IsNaN(from)) from = 1f;
            from = Mathf.Clamp01(from);

            float start = Time.unscaledTime;
            _dismissing = true;
            _motion?.Pause();
            _motion = Root.schedule.Execute(() =>
            {
                float k = Mathf.Clamp01((Time.unscaledTime - start) / DismissDuration);
                float e = k * k;
                Card.style.opacity = Mathf.Lerp(from, 0f, e);
                Card.style.translate = new StyleTranslate(new Translate(0f, Mathf.Lerp(0f, RiseOffset * 0.5f, e)));
                if (k < 1f) return;

                _motion?.Pause();
                _motion = null;
                FinishHide();
            }).Every(16);
        }

        /// <summary>Скрыть без анимации (смена сцены, отмена действия).</summary>
        public void HideNow()
        {
            _motion?.Pause();
            _motion = null;
            _dismissing = false;
            FinishHide();
        }

        /// <summary>Снять тост из дорожки при пересборке.</summary>
        public void Dispose()
        {
            _motion?.Pause();
            _motion = null;
            _visible = false;
            CloudToastLane.Unregister(Root);
            Root.RemoveFromHierarchy();
        }

        private void FinishHide()
        {
            Root.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);
            Card.style.opacity = 0f;
            Card.style.translate = new StyleTranslate(new Translate(0f, RiseOffset));
            _visible = false;
            _dismissing = false;
            CloudToastLane.SetVisible(Root, false);
        }

        private void PlayReveal()
        {
            // T-UI22 S1: reduced-motion — тост сразу виден, без rise-анимации.
            if (ProjectC.UI.UiMotion.Reduced)
            {
                _dismissing = false;
                Card.style.opacity = 1f;
                Card.style.translate = new StyleTranslate(new Translate(0f, 0f));
                return;
            }
            float start = Time.unscaledTime;
            _motion?.Pause();
            _dismissing = false;
            Card.style.opacity = 0f;
            Card.style.translate = new StyleTranslate(new Translate(0f, RiseOffset));
            _motion = Root.schedule.Execute(() =>
            {
                float k = Mathf.Clamp01((Time.unscaledTime - start) / RevealDuration);
                float e = 1f - Mathf.Pow(1f - k, 3f);
                Card.style.opacity = e;
                Card.style.translate = new StyleTranslate(new Translate(0f, Mathf.Lerp(RiseOffset, 0f, e)));
                if (k < 1f) return;

                _motion?.Pause();
                _motion = null;
                Card.style.opacity = 1f;
                Card.style.translate = new StyleTranslate(new Translate(0f, 0f));
            }).Every(16);
        }

        private void ApplyTone(CloudToastTone tone)
        {
            Color accent;
            switch (tone)
            {
                case CloudToastTone.Brass:
                    accent = new Color32(241, 199, 137, 255);
                    break;
                case CloudToastTone.Good:
                    accent = new Color32(120, 184, 145, 255);
                    break;
                case CloudToastTone.Warn:
                    accent = new Color32(201, 138, 75, 255);
                    break;
                case CloudToastTone.Danger:
                    accent = new Color32(224, 138, 114, 255);
                    break;
                default:
                    accent = new Color32(146, 219, 210, 255);
                    break;
            }

            Card.style.borderLeftColor = new StyleColor(accent);
            _kicker.style.color = new StyleColor(accent);
            _icon.style.color = new StyleColor(accent);
            _iconPlate.style.borderTopColor = new StyleColor(new Color(accent.r, accent.g, accent.b, 0.55f));
            _iconPlate.style.borderBottomColor = new StyleColor(new Color(accent.r, accent.g, accent.b, 0.55f));
            _iconPlate.style.borderLeftColor = new StyleColor(new Color(accent.r, accent.g, accent.b, 0.55f));
            _iconPlate.style.borderRightColor = new StyleColor(new Color(accent.r, accent.g, accent.b, 0.55f));
            _iconPlate.style.backgroundColor = new StyleColor(new Color(accent.r, accent.g, accent.b, 0.10f));
            _fill.style.backgroundColor = new StyleColor(accent);
        }

        private static Label MakeLabel(string name)
        {
            var label = new Label
            {
                name = name,
                text = string.Empty,
                pickingMode = PickingMode.Ignore
            };
            label.style.marginTop = 0;
            label.style.marginBottom = 0;
            label.style.marginLeft = 0;
            label.style.marginRight = 0;
            label.style.paddingTop = 0;
            label.style.paddingBottom = 0;
            label.style.paddingLeft = 0;
            label.style.paddingRight = 0;
            return label;
        }
    }

    /// <summary>
    /// Общая нижняя дорожка: видимые тосты встают друг над другом с зазором.
    /// Контейнеры живут в разных UIDocument, но координаты у них общие — экранные.
    /// </summary>
    internal static class CloudToastLane
    {
        private const float Gap = 8f;

        private sealed class Entry
        {
            public VisualElement Root;
            public float Base;
            public int Order;
            public bool Visible;
        }

        private static readonly List<Entry> _entries = new List<Entry>(8);
        private static readonly List<Entry> _visible = new List<Entry>(8);
        private static int _order;

        public static void Register(VisualElement root, float baseBottom)
        {
            if (root == null) return;
            Unregister(root);

            // Убрать хвосты от уничтоженных UIDocument (перезагрузка сцены без domain reload).
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                VisualElement entryRoot = _entries[i].Root;
                if (entryRoot == null || (entryRoot.panel == null && entryRoot.parent == null))
                    _entries.RemoveAt(i);
            }

            _entries.Add(new Entry { Root = root, Base = baseBottom, Order = _order++ });
        }

        public static void Unregister(VisualElement root)
        {
            if (root == null) return;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (_entries[i].Root == root) _entries.RemoveAt(i);
            }
            Relayout();
        }

        public static void SetVisible(VisualElement root, bool visible)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Root != root) continue;
                _entries[i].Visible = visible;
                Relayout();
                return;
            }
        }

        public static void Relayout()
        {
            _visible.Clear();
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry entry = _entries[i];
                if (entry.Root == null)
                {
                    _entries.RemoveAt(i--);
                    continue;
                }
                if (!entry.Visible || entry.Root.panel == null) continue;
                _visible.Add(entry);
            }

            _visible.Sort((a, b) =>
            {
                int byBase = a.Base.CompareTo(b.Base);
                return byBase != 0 ? byBase : a.Order.CompareTo(b.Order);
            });

            float cursor = float.NegativeInfinity;
            for (int i = 0; i < _visible.Count; i++)
            {
                Entry entry = _visible[i];
                float bottom = Mathf.Max(entry.Base, cursor);
                if (Mathf.Abs(entry.Root.style.bottom.value.value - bottom) > 0.5f)
                    entry.Root.style.bottom = bottom;

                float height = entry.Root.resolvedStyle.height;
                if (float.IsNaN(height) || height < 0f) height = 0f;
                cursor = bottom + height + Gap;
            }
        }
    }
}
