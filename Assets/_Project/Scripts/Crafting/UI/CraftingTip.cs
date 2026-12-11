// T-GT01 UI фаза1: hover-попапы крафт-окна (паттерн CnTip, без зависимости от Aura-мода).
// Один слой карточки на окно; контент строится функцией в момент показа; задержка копится
// через Tick(dt) окна; позиция справа от якоря с переворотом и клампом у краёв панели.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectC.Crafting.UI
{
    public sealed class CraftingTipCard
    {
        public string Title;
        public string Sub;
        public Sprite Icon;
        public readonly List<KeyValuePair<string, string>> Rows = new List<KeyValuePair<string, string>>();
        public string Foot;
        public int FootTone; // 0 обычная, 1 warn, 2 danger

        public static CraftingTipCard Make(string title, string sub = null, Sprite icon = null)
        {
            return new CraftingTipCard { Title = title, Sub = sub, Icon = icon };
        }

        public CraftingTipCard Row(string key, string value)
        {
            if (!string.IsNullOrEmpty(key))
                Rows.Add(new KeyValuePair<string, string>(key, value ?? "—"));
            return this;
        }

        public CraftingTipCard FootText(string text, int tone = 0)
        {
            Foot = text;
            FootTone = tone;
            return this;
        }
    }

    public sealed class CraftingTip
    {
        private VisualElement _card;
        private VisualElement _anchor;
        private Func<CraftingTipCard> _pendingBuild;
        private float _delay;
        private float _timer;
        private bool _shown;

        public void Mount(VisualElement root)
        {
            if (_card != null || root == null) return;
            _card = new VisualElement { pickingMode = PickingMode.Ignore };
            _card.AddToClassList("crafting-tip-card");
            // Инлайн-стили поверх USS: гарантия читаемости независимо от переменных/темы
            _card.style.backgroundColor = new Color(0.11f, 0.18f, 0.27f, 1f);
            _card.style.borderTopWidth = 1; _card.style.borderBottomWidth = 1; _card.style.borderRightWidth = 1;
            _card.style.borderLeftWidth = 3;
            _card.style.borderTopColor = new Color(0.73f, 0.57f, 0.35f);
            _card.style.borderBottomColor = new Color(0.73f, 0.57f, 0.35f);
            _card.style.borderRightColor = new Color(0.73f, 0.57f, 0.35f);
            _card.style.borderLeftColor = new Color(0.73f, 0.57f, 0.35f);
            _card.style.display = DisplayStyle.None;
            root.Add(_card);
        }

        public void Hover(VisualElement target, Func<CraftingTipCard> build, float delay = 0.35f)
        {
            if (target == null || build == null) return;
            target.RegisterCallback<PointerEnterEvent>(_ =>
            {
                _anchor = target;
                _pendingBuild = build;
                _delay = _shown ? 0.06f : delay;
                _timer = 0f;
            });
            target.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (_anchor == target)
                {
                    _pendingBuild = null;
                    Hide();
                }
            });
            target.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (_anchor == target)
                {
                    _pendingBuild = null;
                    Hide();
                }
            });
        }

        public void Tick(float dt)
        {
            if (_card == null) return;
            if (_pendingBuild != null && !_shown)
            {
                _timer += dt;
                if (_timer >= _delay)
                {
                    var data = _pendingBuild();
                    _pendingBuild = null;
                    Show(data, _anchor);
                }
            }
            if (_shown && (_anchor == null || _anchor.panel == null)) Hide();
        }

        public void Hide()
        {
            if (_card == null) return;
            _card.style.display = DisplayStyle.None;
            _shown = false;
            _anchor = null;
            _pendingBuild = null;
        }

        private void Show(CraftingTipCard data, VisualElement anchor)
        {
            if (data == null || anchor == null || _card == null) return;
            BuildCard(data);
            _card.style.display = DisplayStyle.Flex;
            _card.BringToFront();
            _shown = true;
            Place(anchor);
            _card.schedule.Execute(() => Place(anchor));
        }

        private void BuildCard(CraftingTipCard data)
        {
            _card.Clear();

            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.marginBottom = 6;

            if (data.Icon != null)
            {
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("crafting-tip-icon");
                icon.style.backgroundImage = new StyleBackground(data.Icon);
                header.Add(icon);
            }

            var texts = new VisualElement();
            texts.style.flexDirection = FlexDirection.Column;
            texts.style.flexGrow = 1;
            var title = new Label(data.Title ?? "") { pickingMode = PickingMode.Ignore };
            title.AddToClassList("crafting-tip-title");
            title.style.color = new StyleColor(new Color(0.95f, 0.97f, 1f));
            title.style.fontSize = 13;
            title.style.whiteSpace = WhiteSpace.Normal;
            texts.Add(title);
            if (!string.IsNullOrEmpty(data.Sub))
            {
                var sub = new Label(data.Sub) { pickingMode = PickingMode.Ignore };
                sub.AddToClassList("crafting-tip-sub");
                sub.style.color = new StyleColor(new Color(0.72f, 0.79f, 0.88f));
                texts.Add(sub);
            }
            header.Add(texts);
            _card.Add(header);

            foreach (var kv in data.Rows)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("crafting-tip-row");
                var k = new Label(kv.Key) { pickingMode = PickingMode.Ignore };
                k.AddToClassList("crafting-tip-k");
                k.style.color = new StyleColor(new Color(0.64f, 0.72f, 0.84f));
                var v = new Label(kv.Value) { pickingMode = PickingMode.Ignore };
                v.AddToClassList("crafting-tip-v");
                v.style.color = new StyleColor(new Color(0.95f, 0.97f, 1f));
                row.Add(k);
                row.Add(v);
                _card.Add(row);
            }

            if (!string.IsNullOrEmpty(data.Foot))
            {
                var foot = new Label(data.Foot) { pickingMode = PickingMode.Ignore };
                foot.AddToClassList("crafting-tip-foot");
                foot.style.fontSize = 12;
                foot.style.color = new StyleColor(data.FootTone == 1 ? new Color(0.88f, 0.66f, 0.38f)
                    : data.FootTone >= 2 ? new Color(0.92f, 0.56f, 0.46f)
                    : new Color(0.78f, 0.84f, 0.92f));
                if (data.FootTone == 1) foot.AddToClassList("crafting-tip-foot-warn");
                else if (data.FootTone >= 2) foot.AddToClassList("crafting-tip-foot-danger");
                _card.Add(foot);
            }
        }

        private void Place(VisualElement anchor)
        {
            if (_card == null || anchor == null || _card.parent == null) return;
            var parent = _card.parent;
            float pw = parent.resolvedStyle.width;
            float ph = parent.resolvedStyle.height;
            if (pw <= 0 || ph <= 0) return;

            float cw = _card.resolvedStyle.width > 0 ? _card.resolvedStyle.width : 290f;
            float ch = _card.resolvedStyle.height > 0 ? _card.resolvedStyle.height : 160f;
            var ab = anchor.worldBound;
            var pb = parent.worldBound;

            float x = ab.xMax + 12f - pb.xMin;
            if (x + cw > pw - 8f) x = ab.xMin - pb.xMin - cw - 12f;
            x = Mathf.Clamp(x, 8f, Mathf.Max(8f, pw - cw - 8f));

            float y = ab.yMin - pb.yMin;
            if (y + ch > ph - 8f) y = ab.yMax - pb.yMin - ch;
            y = Mathf.Clamp(y, 8f, Mathf.Max(8f, ph - ch - 8f));

            _card.style.left = x;
            _card.style.top = y;
        }
    }
}
