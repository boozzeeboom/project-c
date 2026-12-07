// Cloudy Navigator — единственный слой подсказки окна (порт src/ui.js:118-266 мода).
//
// В моде наведение — не свойство отдельных элементов, а общий слой: createTooltip() держит ОДИН .tip на всё окно,
// задержку 140 мс копит кадровый update(dt) (своих таймеров у подсказки нет), карточку ставит справа от якоря +12 px,
// при нехватке места переворачивает влево, ниже якоря или над ним и прижимает к экрану с полем 8 px.
// Содержимое строит cloudCard(): заголовок, подзаголовок, строки «ключ — значение», сноска с тоном (warn/danger).
//
// Здесь то же самое: один слой на окно, время — только из Tick(dt) окна (как у CnMotion), карточка мышь не принимает,
// поэтому перекрывать наводимый элемент не может. Никаких новых данных карточка не берёт: текст даёт вызывающий вид.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Содержимое облачной карточки (cloudCard мода). Поля ровно те же, что в моде.</summary>
    public sealed class CnTipCard
    {
        public string title;
        public string sub;
        public string foot;
        public byte tone;   // 0 — обычная сноска, 1 — warn, 2 — danger (.tip-foot мода)
        public Sprite icon; // T-INV-ICON01: иконка предмета в шапке карточки

        // T-CN-EQUIP03: своя таблица вместо строк k/v — сравнение «надето / новое».
        // body строится в момент показа, как и rows: данные всегда текущие.
        public Func<VisualElement> body;
        public float width; // желаемая max-width карточки; 0 — стандартные 290 px

        public readonly List<KeyValuePair<string, string>> rows = new List<KeyValuePair<string, string>>();

        public static CnTipCard Make(string title, string sub = null, Sprite icon = null)
        {
            return new CnTipCard { title = title, sub = sub, icon = icon };
        }

        /// <summary>Строка «ключ — значение»; пустая пара не добавляется, null в значении печатается прочерком.</summary>
        public CnTipCard Row(string key, string value)
        {
            if (string.IsNullOrEmpty(key) && string.IsNullOrEmpty(value)) return this;
            rows.Add(new KeyValuePair<string, string>(key ?? string.Empty, value ?? "—"));
            return this;
        }

        public CnTipCard Foot(string text, byte footTone = 0)
        {
            foot = text;
            tone = footTone;
            return this;
        }

        /// <summary>Своё содержимое карточки (таблица сравнения) и, при нужде, её ширина.</summary>
        public CnTipCard Body(Func<VisualElement> build, float maxWidth = 0f)
        {
            body = build;
            width = maxWidth;
            return this;
        }
    }

    /// <summary>Слой подсказки: одна карточка, одна задержка, одно размещение — на всё окно.</summary>
    public sealed class CnTip
    {
        /// <summary>ui.js: createTooltip(document.body, { delay: 140 }) — 140 мс.</summary>
        public const float Delay = 0.14f;

        private const float Margin = 8f;    // ui.js: const m = 8
        private const float Offset = 12f;   // ui.js: x = anchor.right + 12
        private const float MaxWidth = 290f; // .tip { max-width: 290px }

        private readonly VisualElement _layer;
        private readonly VisualElement _card;
        private ConditionalWeakTable<VisualElement, Func<CnTipCard>> _targets = new();

        private VisualElement _pending;   // цель, ждущая задержки
        private float _timer;
        private VisualElement _shown;     // цель показанной карточки
        private Rect _anchor;
        private bool _placed;
        private float _maxWidth = MaxWidth;

        public CnTip()
        {
            _layer = CnStyle.Box("cn-tip");
            _layer.pickingMode = PickingMode.Ignore;

            _card = CnStyle.Box("cn-tip__card");
            _card.pickingMode = PickingMode.Ignore;
            // 06 §3: .tip-card > .halo-tipsh — 26/16/36, rgba(0,0,0,.45). Карточка висит над окном без подложки.
            CnStyle.HaloShadow(_card, 26, 16, 36, CnStyle.Shadow, 0.45f);
            _card.AddToClassList("is-idle");
            _card.RegisterCallback<GeometryChangedEvent>(_ => Place());
            _layer.Add(_card);
        }

        /// <summary>Слой кладётся в корень окна последним из панелей: подсказка всегда над ними.</summary>
        public void Mount(VisualElement parent)
        {
            if (parent == null || _layer.parent == parent) return;
            parent.Add(_layer);
            parent.RegisterCallback<PointerDownEvent>(_ => Hide(), TrickleDown.TrickleDown);
            _layer.BringToFront();
        }

        /// <summary>
        /// Слой подсказки всегда последний. Панели попапов добавляются в корень позже подсказки (CnPopup.Show зовёт
        /// BringToFront на себе), поэтому после каждого такого показа карточка должна вернуться наверх — иначе клик
        /// по попапу «съедает» подсказку, и она оказывается под ним.
        /// </summary>
        public void BringToFront()
        {
            _layer.BringToFront();
        }

        /// <summary>
        /// Наведение на элемент: content вызывается в момент показа, поэтому карточка всегда описывает текущее
        /// состояние данных, а не то, что было при постройке вида.
        /// </summary>
        public void Hover(VisualElement target, Func<CnTipCard> content)
        {
            if (target == null) return;

            if (content == null) return;
            bool registered = _targets.Remove(target);
            _targets.Add(target, content);
            if (registered) return;

            target.RegisterCallback<PointerEnterEvent>(_ => Enter(target));
            target.RegisterCallback<PointerLeaveEvent>(_ => Leave(target));
            target.RegisterCallback<FocusEvent>(_ => Enter(target));
            target.RegisterCallback<BlurEvent>(_ => Leave(target));
            target.RegisterCallback<PointerDownEvent>(_ => Hide());
            target.RegisterCallback<DetachFromPanelEvent>(_ => Leave(target));
        }

        /// <summary>Показ без наведения (для проверки вида): карточка висит, пока не позовут Hide.</summary>
        public void Show(CnTipCard card, Rect anchor)
        {
            if (card == null) return;
            Fill(card);
            _anchor = anchor;
            _placed = false;
            _card.RemoveFromClassList("is-idle");
            Place();
        }

        public void Hide()
        {
            _pending = null;
            _shown = null;
            _placed = false;
            _card.AddToClassList("is-idle");
        }

        /// <summary>Кадр окна: задержка показа копится здесь — своих таймеров у подсказки нет.</summary>
        public void Tick(float dt)
        {
            if (_pending == null) return;

            _timer += dt;
            if (_timer < Delay) return;

            VisualElement target = _pending;
            _pending = null;

            if (target.panel == null || target.resolvedStyle.display == DisplayStyle.None) return;

            Func<CnTipCard> build;
            if (!_targets.TryGetValue(target, out build) || build == null) return;

            CnTipCard card = build();
            if (card == null) return;

            Fill(card);
            _shown = target;
            _anchor = LocalRect(target);
            _placed = false;
            _card.RemoveFromClassList("is-idle");
            _layer.BringToFront();   // попап мог быть показан после монтирования подсказки
            Place();
        }

        public void Dispose()
        {
            _targets = new();
            Hide();
            _layer.RemoveFromHierarchy();
        }

        // ------------------------------------------------------------------ внутреннее

        private void Enter(VisualElement target)
        {
            if (_shown == target) return;
            _pending = target;
            _timer = 0f;
        }

        private void Leave(VisualElement target)
        {
            if (_pending == target) _pending = null;
            if (_shown == target) Hide();
        }

        /// <summary>Прямоугольник цели в координатах слоя (окно ConstantPixelSize, scale 1 — панель = пиксели).</summary>
        private Rect LocalRect(VisualElement target)
        {
            Rect t = target.worldBound;
            Rect origin = _layer.worldBound;
            return new Rect(t.x - origin.x, t.y - origin.y, t.width, t.height);
        }

        /// <summary>
        /// Размещение один в один по ui.js:184-208. Первый проход — по оценке текста (раскладка ещё не посчитана),
        /// второй — по настоящей геометрии карточки после раскладки; смещение меняется до появления, поэтому не видно.
        /// </summary>
        private void Place()
        {
            if (_shown == null && _card.ClassListContains("is-idle")) return;

            float vw = _layer.resolvedStyle.width;
            float vh = _layer.resolvedStyle.height;
            if (float.IsNaN(vw) || float.IsNaN(vh) || vw <= 1f || vh <= 1f) return;

            float w = _card.resolvedStyle.width;
            float h = _card.resolvedStyle.height;
            bool measured = !float.IsNaN(w) && !float.IsNaN(h) && w > 1f && h > 1f && _placed;

            if (!measured)
            {
                w = Mathf.Min(MaxWidth, EstimateWidth());
                h = EstimateHeight();
            }

            float x = _anchor.xMax + Offset;
            if (x + w > vw - Margin) x = _anchor.xMin - Offset - w;

            float y;
            if (x < Margin)
            {
                x = Mathf.Min(Mathf.Max(Margin, _anchor.center.x - w * 0.5f), Mathf.Max(Margin, vw - w - Margin));
                y = _anchor.yMax + Offset;
                if (y + h > vh - Margin) y = _anchor.yMin - Offset - h;
            }
            else
            {
                y = _anchor.center.y - h * 0.5f;
            }

            x = Mathf.Min(Mathf.Max(Margin, x), Mathf.Max(Margin, vw - w - Margin));
            y = Mathf.Min(Mathf.Max(Margin, y), Mathf.Max(Margin, vh - h - Margin));

            _card.style.left = Mathf.Round(x);
            _card.style.top = Mathf.Round(y);
            _placed = true;
        }

        /// <summary>Оценка ширины по Inter: нужна только первому кадру, настоящая ширина приходит из раскладки.</summary>
        private float EstimateWidth()
        {
            float widest = 0f;
            ScanWidth(_card, ref widest);
            return Mathf.Clamp(widest + 26f, 120f, _maxWidth);
        }

        private static void ScanWidth(VisualElement element, ref float widest)
        {
            for (int i = 0; i < element.childCount; i++)
            {
                var child = element[i];
                if (child is Label label)
                {
                    widest = Mathf.Max(widest, CnStyle.TextWidth(label.text, 11.5f, false));
                }
                else
                {
                    if (child.ClassListContains("cn-tip__icon")) widest = Mathf.Max(widest, 44f);
                    ScanWidth(child, ref widest);
                }
            }
        }

        private float EstimateHeight()
        {
            int lines = 0;
            ScanLines(_card, ref lines);
            return 12f + Mathf.Max(1, lines) * 19f;
        }

        private static void ScanLines(VisualElement element, ref int lines)
        {
            for (int i = 0; i < element.childCount; i++)
            {
                var child = element[i];
                if (child is Label) lines++;
                else ScanLines(child, ref lines);
            }
        }

        /// <summary>cloudCard(): уголки, заголовок, подзаголовок, строки k/v, сноска.</summary>
        private void Fill(CnTipCard card)
        {
            _card.Clear();

            // Широкая карточка (сравнение предметов) — свой предел ширины вместо 290 px из USS.
            _maxWidth = card.width > 0f ? card.width : MaxWidth;
            _card.style.maxWidth = _maxWidth;
            _card.EnableInClassList("is-wide", card.width > 0f);

            // 06 §4: .tip-card > .halo-tipin — внутренний ореол rgba(47,124,80,.14). Ставится после Clear:
            // содержимое карточки пересобирается на каждом показе, и ореол обязан собираться вместе с ним.
            CnStyle.HaloInner(_card, 9, CnStyle.GasBright, 0.14f);

            _card.Add(Corner("cn-tip__corner--a"));
            _card.Add(Corner("cn-tip__corner--b"));

            _card.Add(CnStyle.Label("LIQUIDCLOUDS   /   СВЕДЕНИЯ", "cn-instrument-kicker"));

            // T-INV-ICON01: шапка карточки — иконка предмета + название/подзаголовок.
            if (!string.IsNullOrEmpty(card.title) || !string.IsNullOrEmpty(card.sub) || card.icon != null)
            {
                var head = CnStyle.Row("cn-tip__head");
                if (card.icon != null)
                {
                    var icon = CnStyle.Deco("cn-tip__icon");
                    icon.style.backgroundImage = new StyleBackground(card.icon);
                    head.Add(icon);
                }

                var text = CnStyle.Box("cn-tip__headtext");
                if (!string.IsNullOrEmpty(card.title))
                    text.Add(CnStyle.Label(card.title.ToUpperInvariant(), "cn-tip__title"));
                if (!string.IsNullOrEmpty(card.sub))
                    text.Add(CnStyle.Label(card.sub, "cn-tip__sub"));
                head.Add(text);
                _card.Add(head);
            }

            if (card.body != null)
            {
                var body = card.body();
                if (body != null) _card.Add(body);
            }

            for (int i = 0; i < card.rows.Count; i++)
            {
                var row = CnStyle.Row("cn-tip__row");
                row.Add(CnStyle.Label(card.rows[i].Key, "cn-tip__k"));
                row.Add(CnStyle.Label(card.rows[i].Value, "cn-tip__v"));
                _card.Add(row);
            }

            if (!string.IsNullOrEmpty(card.foot))
            {
                var foot = CnStyle.Label(card.foot, "cn-tip__foot");
                if (card.tone != 0) foot.AddToClassList(card.tone == 1 ? "cn-tip__foot--warn" : "cn-tip__foot--danger");
                _card.Add(foot);
            }
            _card.Query<VisualElement>().ForEach(element => element.pickingMode = PickingMode.Ignore);
        }

        private static VisualElement Corner(string modifier)
        {
            var corner = CnStyle.Deco("cn-tip__corner");
            corner.AddToClassList(modifier);
            return corner;
        }
    }
}
