// Cloudy Navigator — оболочка полноразмерного попапа внутри окна (мод v4-2: полноэкранные окна заданий, корабля,
// багажа, календаря, связей и графа навыков).
//
// Почему своя оболочка, а не отдельная панель UIDocument: окно уже живёт в корне cn-root и владеет данными и
// действиями. Попап — ребёнок cn-root, поэтому он не заводит ни своего UIDocument, ни своего PanelSettings и не
// может перекрыть легаси-окна игры: он виден только пока открыто само окно.
//
// Как в моде: тёмный затемняющий слой во весь корень, окно в нём с волосяной рамкой, шапка с заголовком и крестиком,
// закрытие — по крестику и по клику в затемнение. Esc закрывает окно целиком (так его обрабатывает UIManager игры,
// ClosesTopPanel → Hide хоста); попап это не перехватывает, чтобы не спорить с игровым вводом.
using System;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Полноразмерный попап: затемнение, окно, шапка, тело. Содержимое даёт вызывающий.</summary>
    public sealed class CnPopup
    {
        private readonly VisualElement _root;
        private readonly VisualElement _win;
        private readonly VisualElement _body;
        private readonly Label _title;
        private readonly Label _sub;
        private readonly CnTip _tip;

        private Action _onClose;

        public bool IsOpen { get; private set; }

        /// <summary>Слой попапа — кладётся в cn-root последним, чтобы быть выше станции и шкалы.</summary>
        public VisualElement Root => _root;

        /// <summary>Контейнер содержимого: сюда панель кладёт своё дерево.</summary>
        public VisualElement Body => _body;

        public CnPopup(CnTip tip)
        {
            _tip = tip;
            _root = CnStyle.Box("cn-pop");
            _root.style.display = DisplayStyle.None;
            _root.pickingMode = PickingMode.Position;

            var scrim = CnStyle.Deco("cn-pop__scrim");
            scrim.pickingMode = PickingMode.Position;
            CnStyle.Fill(scrim, CnStyle.Veil, 0.80f);
            scrim.RegisterCallback<ClickEvent>(_ => Close());
            _root.Add(scrim);

            _win = CnStyle.Box("cn-pop__win");
            CnStyle.Fill(_win, CnStyle.VeilMid, 0.98f);
            // Ореол окна (06 §3: .bg-pop/.sh-pop/.cal-more/.rw-fly — 34/20/48, rgba(0,0,0,.55)):
            // одна тень на все полноразмерные окна, поэтому окно читается над затемнением, а не как плашка.
            CnStyle.HaloShadow(_win, 34, 20, 48, CnStyle.Shadow, 0.55f);
            // 06 §4: .bg-pop/.sh-pop > .halo-popin — внутренний ореол rgba(47,124,80,.14), радиус 2px.
            // Без него плотная заливка окна читается плоской плашкой: кромка отделяет её от затемнения.
            CnStyle.HaloInner(_win, 12, CnStyle.Ice, 0.08f);
            _win.RegisterCallback<ClickEvent>(evt => evt.StopPropagation());
            _win.RegisterCallback<GeometryChangedEvent>(evt => _win.EnableInClassList("is-compact", evt.newRect.width < 880f));
            _root.Add(_win);

            var head = CnStyle.Row("cn-pop__head");
            var signet = CnStyle.Label("CN", "cn-pop__signet");
            head.Add(signet);
            var heading = CnStyle.Box("cn-pop__heading");
            _title = CnStyle.Label(string.Empty, "cn-pop__title");
            heading.Add(_title);
            _sub = CnStyle.Label(string.Empty, "cn-pop__sub");
            heading.Add(_sub);
            head.Add(heading);
            head.Add(CnStyle.Box("cn-grow"));

            var close = CnStyle.Control("‹  Навигатор", "cn-pop__x", Close);
            head.Add(close);
            _win.Add(head);

            _body = CnStyle.Box("cn-pop__body");
            _win.Add(_body);
        }

        /// <summary>Показ с новым содержимым. content может быть null — тогда тело остаётся пустым.</summary>
        public void Show(string title, string subtitle, VisualElement content, Action onClose)
        {
            _tip?.Hide();
            _title.text = title ?? string.Empty;
            _sub.text = subtitle ?? string.Empty;

            _body.Clear();
            if (content != null) _body.Add(content);

            _onClose = onClose;
            IsOpen = true;
            _root.style.display = DisplayStyle.Flex;
            _root.BringToFront();
            _tip?.BringToFront();   // подсказка окна остаётся выше попапа (в моде .tip z-index 80)
        }

        /// <summary>Закрытие: тело освобождается, вызывающий получает callback (перерисовать ленту, снять фокус).</summary>
        public void Close()
        {
            if (!IsOpen) return;

            IsOpen = false;
            _tip?.Hide();
            _root.style.display = DisplayStyle.None;
            _body.Clear();

            var callback = _onClose;
            _onClose = null;
            callback?.Invoke();
        }

        /// <summary>Уничтожение окна: попап не держит ссылок на элементы панели.</summary>
        public void Dispose()
        {
            _onClose = null;
            _body.Clear();
            _root.RemoveFromHierarchy();
        }
    }
}
