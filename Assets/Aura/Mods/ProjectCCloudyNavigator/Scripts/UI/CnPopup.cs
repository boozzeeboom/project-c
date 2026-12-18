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
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Полноразмерный попап: затемнение, окно, шапка, тело. Содержимое даёт вызывающий.</summary>
    public sealed class CnPopup
    {
        // Элементы, на которых ПКМ не считается «пустым местом». Товарные строки, плитки и груз
        // помечаются классом cn-hit при регистрации drag&drop; кнопки и бирки — своими фабриками.
        private static readonly string[] HitClasses =
        {
            "cn-hit", "cn-clickable", "cn-tag", "cn-control",
            "cn-bgp__row", "cn-sh__crow", "cn-shp__crow", "cn-shp__item", "cn-shp__mrow", "cn-tile"
        };

        private readonly VisualElement _root;
        private readonly VisualElement _win;
        private readonly VisualElement _body;
        private readonly Label _title;
        private readonly Label _sub;
        private readonly CnTip _tip;
        private readonly CnMotion _motion;
        private readonly CnPressureRibbon _ribbon;
        private readonly Button _courses;
        private readonly Button _close;
        private readonly Label _signal;
        private readonly Label _stamp;
        private VisualElement _returnFocus;
        private float _signalTime;
        private readonly List<VisualElement> _pickingHidden = new List<VisualElement>(64);

        private Action _onClose;

        public bool IsOpen { get; private set; }

        /// <summary>Слой попапа — кладётся в cn-root последним, чтобы быть выше станции и шкалы.</summary>
        public VisualElement Root => _root;

        /// <summary>Контейнер содержимого: сюда панель кладёт своё дерево.</summary>
        public VisualElement Body => _body;

        public CnPopup(CnTip tip, CnMotion motion, Action openCourses)
        {
            _tip = tip;
            _motion = motion;
            _root = CnStyle.Box("cn-pop");
            _root.style.display = DisplayStyle.None;
            _root.pickingMode = PickingMode.Position;
            _root.RegisterCallback<PointerDownEvent>(OnBackPointerDown, TrickleDown.TrickleDown);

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
            _ribbon = new CnPressureRibbon(head, motion);
            _stamp = CnStyle.Label(string.Empty, "cn-pop__signet");
            head.Add(_stamp);
            var heading = CnStyle.Box("cn-pop__heading");
            heading.Add(CnStyle.Label("LIQUIDCLOUDS   /   БОРТОВОЙ ПРИБОР", "cn-instrument-kicker"));
            _title = CnStyle.Label(string.Empty, "cn-pop__title");
            heading.Add(_title);
            _sub = CnStyle.Label(string.Empty, "cn-pop__sub");
            heading.Add(_sub);
            head.Add(heading);
            head.Add(CnStyle.Box("cn-grow"));

            _courses = CnStyle.Control("Роза течений", "cn-course-trigger", openCourses);
            head.Add(_courses);
            head.Add(CnStyle.Label("ПКМ / Backspace — назад", "cn-pop__backhint"));
            _close = CnStyle.Control("На станцию", "cn-pop__x", Close);
            head.Add(_close);
            _win.Add(head);

            _body = CnStyle.Box("cn-pop__body");
            _win.Add(_body);
            _signal = CnStyle.Label(string.Empty, "cn-action-signal");
            _signal.enableRichText = false;
            _win.Add(_signal);
        }

        /// <summary>Показ с новым содержимым. content может быть null — тогда тело остаётся пустым.</summary>
        public void Show(string title, string subtitle, VisualElement content, Action onClose, int course)
        {
            if (!IsOpen) _returnFocus = _root.panel?.focusController?.focusedElement as VisualElement;
            SetCourse(course);
            _courses.style.display = course > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _signal.RemoveFromClassList("is-live");
            _tip?.Hide();
            _title.text = title ?? string.Empty;
            _sub.text = subtitle ?? string.Empty;

            _body.Clear();
            if (content != null) _body.Add(content);

            _onClose = onClose;
            IsOpen = true;

            // T-CN-EQUIP04: фикс «попапы не открываются после первого закрытия».
            // Close гасит _root через CnMotion.Close (opacity → 0), а Show его не возвращал:
            // после любого закрытия все следующие Show шли с opacity 0. Сбрасываем fade,
            // возвращаем непрозрачность и приём мыши; после fade закрытие снова выключит picking.
            _motion?.Cancel(_root);
            _root.style.opacity = 1f;
            SetInteractive(true);
            _root.style.display = DisplayStyle.Flex;
            _root.BringToFront();
            _close.Focus();
            _motion.Swap(_body, null);
            _ribbon.Pulse();
            _tip?.BringToFront();   // подсказка окна остаётся выше попапа (в моде .tip z-index 80)
        }

        /// <summary>Закрытие: тело освобождается, вызывающий получает callback (перерисовать ленту, снять фокус).
        /// T-UI22 S6: уход — fade через CnMotion.Close (раньше мгновенный display:None на фоне fade главного окна);
        /// reduced — сразу. Повторный Show во время fade не прячется старым колбэком (гард IsOpen).</summary>
        public void Close()
        {
            if (!IsOpen) return;

            IsOpen = false;
            _tip?.Hide();

            if (_returnFocus?.panel != null) _returnFocus.Focus();
            _returnFocus = null;

            var callback = _onClose;
            _onClose = null;

            // Пока идёт fade, гаснущий попап не должен перехватывать клики по главному окну:
            // pickingMode родителя не отключает детей, поэтому гасим приём у всего поддерева.
            SetInteractive(false);

            if (_motion != null && !_motion.Reduced && _root.panel != null)
            {
                _motion.Close(_root, () =>
                {
                    if (IsOpen) return; // успели переоткрыть — старый fade не прячет новый показ
                    _root.style.display = DisplayStyle.None;
                    _body.Clear();
                    callback?.Invoke();
                });
                return;
            }

            _root.style.display = DisplayStyle.None;
            _body.Clear();
            callback?.Invoke();
        }

        /// <summary>Уничтожение окна: попап не держит ссылок на элементы панели.</summary>
        public void Dispose()
        {
            _onClose = null;
            IsOpen = false;
            _returnFocus = null;
            _pickingHidden.Clear();
            _body.Clear();
            _root.RemoveFromHierarchy();
        }

        /// <summary>Включить/выключить приём указателя всем поддеревом попапа (элементы с Ignore не трогаем).</summary>
        private void SetInteractive(bool interactive)
        {
            if (interactive)
            {
                for (int i = 0; i < _pickingHidden.Count; i++)
                {
                    var el = _pickingHidden[i];
                    if (el != null) el.pickingMode = PickingMode.Position;
                }
                _pickingHidden.Clear();
                _root.pickingMode = PickingMode.Position;
                return;
            }

            _pickingHidden.Clear();
            HidePicking(_root);
        }

        private void HidePicking(VisualElement el)
        {
            if (el == null) return;
            if (el.pickingMode == PickingMode.Position)
            {
                _pickingHidden.Add(el);
                el.pickingMode = PickingMode.Ignore;
            }
            int count = el.hierarchy.childCount;
            for (int i = 0; i < count; i++) HidePicking(el.hierarchy[i]);
        }

        public void Signal(string message, bool success)
        {
            if (!IsOpen || string.IsNullOrWhiteSpace(message)) return;
            _signal.text = (success ? "ПРИНЯТО   /   " : "НЕДОСТУПНО   /   ") + message;
            _signal.EnableInClassList("is-rejected", !success);
            _signal.AddToClassList("is-live");
            _signalTime = 4f;
            _ribbon.Pulse();
            // T-UI22 S1: отказ обязан звучать (PlayError раньше не вызывался нигде в проекте).
            if (!success) ProjectC.UI.UIManager.Instance?.PlayError();
        }

        public void SetCourse(int course) => _stamp.text = course > 0 ? course.ToString("00") : "LC";

        public void Tick(float delta)
        {
            _ribbon.Tick(delta);
            if (_signalTime <= 0f) return;
            _signalTime -= delta;
            if (_signalTime <= 0f) _signal.RemoveFromClassList("is-live");
        }

        /// <summary>
        /// ПКМ в пустом месте полноэкранного окна — назад на главный экран навигатора. ПКМ по предмету,
        /// кнопке, бирке, строке заданий или полю ввода оставляет окно открытым.
        /// </summary>
        private void OnBackPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 1 || !IsOpen) return;
            if (!IsEmptySpot(evt.target as VisualElement)) return;
            evt.StopPropagation();
            Close();
        }

        private bool IsEmptySpot(VisualElement target)
        {
            if (target == null) return false;

            for (var ve = target; ve != null; ve = ve.parent)
            {
                if (ve == _root) return true;

                // Поля ввода и полосы прокрутки не пустое место: ПКМ там ничего не должен закрывать.
                if (ve is TextField || ve is Toggle || ve is Slider || ve is SliderInt || ve is DropdownField ||
                    ve is Scroller)
                    return false;

                if (ve.ClassListContains("cn-pop__scrim")) return true;

                for (int i = 0; i < HitClasses.Length; i++)
                    if (ve.ClassListContains(HitClasses[i])) return false;
            }

            return false;
        }
    }
}
