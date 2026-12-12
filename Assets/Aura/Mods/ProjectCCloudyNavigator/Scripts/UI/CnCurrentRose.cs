using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    internal sealed class CnCurrentRose
    {
        private static readonly (CnPopups.Section Route, string Name, string Caption)[] Courses =
        {
            (CnPopups.Section.Rel, "Атлас связей", "Люди, фракции и нити между ними"),
            (CnPopups.Section.Quests, "Журнал", "Активные задания и контракты"),
            (CnPopups.Section.Calendar, "Календарь", "Сроки, события и личные записи"),
            (CnPopups.Section.Bag, "Багаж", "Снаряжение и обмен с трюмом"),
            (CnPopups.Section.Ship, "Корабль", "Состояние судна, модули и груз"),
            (CnPopups.Section.Skills, "Боевые навыки", "Подготовка и привязка навыков"),
            (CnPopups.Section.Social, "Социальные навыки", "Открытые знания и предпосылки"),
            (CnPopups.Section.Craft, "Крафт", "Чертежи, станции и где скрафтить"),
            (CnPopups.Section.Dialog, "Диалог", "Собеседник, его фракция и задания"),
            (CnPopups.Section.Market, "Рынок", "Цены, контракты и торговцы"),
            (CnPopups.Section.Repair, "Ремонт", "Корпус · док · модули") // T-RCN01 P3: 11-й курс — в конец (индексы не сдвигаем)
        };

        private readonly Action<CnPopups.Section> _navigate;
        private readonly VisualElement _stage = CnStyle.Box("cn-rose-stage");
        private readonly VisualElement _chart = CnStyle.Deco("cn-rose-chart");
        private readonly VisualElement _hub = CnStyle.Box("cn-rose-hub");
        private readonly ScrollView _list = new(ScrollViewMode.Vertical);
        private readonly Button[] _ports = new Button[Courses.Length];
        private readonly Label _readout = CnStyle.Label(string.Empty, "cn-rose-readout");
        private readonly Label _bearing = CnStyle.Label("КУРС", "cn-instrument-kicker");
        private readonly VisualElement _surface = CnStyle.Box("cn-rose-surface");
        private Vector2 _axes;
        private int _active = -1;
        private int _pointer = -1;
        private bool _compact;

        public VisualElement Root { get; } = CnStyle.Box("cn-rose");

        public CnCurrentRose(Action<CnPopups.Section> navigate)
        {
            _navigate = navigate;
            _chart.generateVisualContent += Paint;
            _stage.Add(_chart);
            _hub.Add(_bearing);
            _hub.Add(CnStyle.Label("Проведи курс", "cn-rose-hub-name"));
            _stage.Add(_hub);
            _list.AddToClassList("cn-rose-list");
            _list.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _surface.Add(_stage);
            _surface.Add(_list);
            Root.Add(_surface);
            Root.Add(_readout);
            for (int index = 0; index < Courses.Length; index++)
            {
                int route = index;
                var port = CnStyle.Control(string.Empty, "cn-rose-port", () => _navigate(Courses[route].Route));
                port.Add(CnStyle.Label("КУРС   /   " + (index + 1).ToString("00"), "cn-instrument-kicker")); // T-RCN01 P3: фикс «010»
                port.Add(CnStyle.Label(Courses[index].Name, "cn-rose-port-name"));
                port.Add(new CnCourseGlyph(index));
                port.RegisterCallback<PointerEnterEvent>(_ => { if (_pointer < 0) Highlight(route); });
                port.RegisterCallback<FocusEvent>(_ => Highlight(route));
                port.RegisterCallback<PointerLeaveEvent>(_ => { if (_pointer < 0 && _active == route) Highlight(-1); });
                port.RegisterCallback<BlurEvent>(_ => { if (_pointer < 0 && _active == route) Highlight(-1); });
                _ports[index] = port;
                _stage.Add(port);
            }
            _hub.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0 || _pointer >= 0) return;
                evt.StopPropagation();
                _pointer = evt.pointerId;
                _hub.CapturePointer(_pointer);
                _hub.AddToClassList("is-tracing");
                Highlight(-1);
            });
            _hub.RegisterCallback<PointerMoveEvent>(evt => { if (evt.pointerId == _pointer) Highlight(Sector(evt.position)); });
            _hub.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.pointerId != _pointer || evt.button != 0) return;
                int route = Sector(evt.position);
                EndGesture();
                if (route >= 0) _navigate(Courses[route].Route);
            });
            _hub.RegisterCallback<PointerCaptureOutEvent>(evt => { if (evt.pointerId == _pointer) EndGesture(); });
            _hub.RegisterCallback<PointerCancelEvent>(evt => { if (evt.pointerId == _pointer) EndGesture(); });
            Root.RegisterCallback<DetachFromPanelEvent>(_ => EndGesture());
            _surface.RegisterCallback<GeometryChangedEvent>(evt => Arrange(evt.newRect.size));
            Highlight(-1);
        }

        private void EndGesture()
        {
            int pointer = _pointer;
            _pointer = -1;
            if (pointer >= 0 && _hub.HasPointerCapture(pointer)) _hub.ReleasePointer(pointer);
            _hub.RemoveFromClassList("is-tracing");
            Highlight(-1);
        }

        private void Highlight(int index)
        {
            if (_active >= 0) _ports[_active].RemoveFromClassList("is-bearing");
            _active = index;
            if (index >= 0) _ports[index].AddToClassList("is-bearing");
            _bearing.text = index < 0 ? "ИСТОК" : "КУРС   /   " + (index + 1).ToString("00"); // T-RCN01 P3
            _readout.text = index < 0 ? (_compact ? "Выберите курс из списка." : "Нажмите название или проведите от истока к курсу и отпустите.")
                : Courses[index].Name + "   /   " + Courses[index].Caption;
            _chart.MarkDirtyRepaint();
        }

        private int Sector(Vector2 world)
        {
            if (_compact || _axes.x <= 0f || _axes.y <= 0f) return -1;
            var offset = _stage.WorldToLocal(world) - _stage.contentRect.center;
            var norm = new Vector2(offset.x / _axes.x, offset.y / _axes.y);
            if (norm.sqrMagnitude < 0.23f || norm.sqrMagnitude > 1.65f || !_stage.worldBound.Contains(world)) return -1;
            int count = Courses.Length;
            return (Mathf.RoundToInt(Mathf.Atan2(norm.x, -norm.y) * count / (2f * Mathf.PI)) + count) % count;
        }

        private static Vector2 Ray(float angle) => new(Mathf.Sin(angle), -Mathf.Cos(angle));
        private static Vector2 CourseRay(int index) => Ray(index * (2f * Mathf.PI / Courses.Length));

        private void Arrange(Vector2 size)
        {
            if (size.x < 1f || size.y < 1f) return;
            bool compact = size.x < 660f || size.y < 330f;
            if (compact != _compact) EndGesture();
            _compact = compact;
            Root.EnableInClassList("is-list", compact);
            _axes = new Vector2(Mathf.Min(355f, size.x * .5f - 98f), Mathf.Min(214f, size.y * .5f - 39f));
            var center = size * .5f;
            _hub.style.left = center.x - 61f;
            _hub.style.top = center.y - 44f;
            for (int index = 0; index < _ports.Length; index++)
            {
                var button = _ports[index];
                var parent = compact ? _list.contentContainer : _stage;
                if (button.parent != parent) parent.Add(button);
                var at = center + Vector2.Scale(CourseRay(index), _axes);
                button.style.left = compact ? StyleKeyword.Null : new StyleLength(at.x - 84f);
                button.style.top = compact ? StyleKeyword.Null : new StyleLength(at.y - 25f);
            }
            Highlight(-1);
        }

        private void Paint(MeshGenerationContext context)
        {
            if (_compact || _axes.y < 1f) return;
            var painter = context.painter2D;
            var center = _chart.contentRect.center;
            for (int ring = 0; ring < 9; ring++)
            {
                painter.lineWidth = ring == 6 ? 1.6f : 1f;
                painter.strokeColor = ring == 6 ? new Color32(96, 207, 194, 115) : new Color32(110, 186, 197, 48);
                painter.BeginPath();
                for (int step = 0; step < 96; step++)
                {
                    float angle = step * (2f * Mathf.PI / 96f);
                    float ripple = .026f * Mathf.Sin(3f * angle + ring * .27f) + .018f * Mathf.Cos(5f * angle - ring * .18f);
                    var point = center + Vector2.Scale(Ray(angle), _axes) * (.23f + ring * .096f + ripple);
                    if (step == 0) painter.MoveTo(point); else painter.LineTo(point);
                }
                painter.ClosePath();
                painter.Stroke();
            }
            int tickCount = Courses.Length * 10; // T-RCN01 P3: было захардкожено 70 под 10 курсов
            for (int tick = 0; tick < tickCount; tick++)
            {
                var delta = Vector2.Scale(Ray(tick * (2f * Mathf.PI / tickCount)), _axes);
                bool major = tick % 10 == 0;
                bool hot = major && tick / 10 == _active;
                painter.strokeColor = hot ? CnStyle.AtlasBrass : new Color32(146, 209, 206, (byte)(major ? 100 : 70));
                painter.lineWidth = hot ? 2.5f : 1f;
                painter.BeginPath();
                painter.MoveTo(center + delta * (major ? .22f : .83f));
                painter.LineTo(center + delta * (major ? 1f : .85f));
                painter.Stroke();
            }
        }
    }

    internal sealed class CnCourseGlyph : VisualElement
    {
        private static readonly int[][][] Marks =
        {
            new[] { new[] { 3,14, 10,4, 20,12, 12,19, 3,14 }, new[] { 10,4, 12,19 } },
            new[] { new[] { 5,3, 19,3, 19,21, 5,21, 5,3 }, new[] { 8,8, 16,8 }, new[] { 8,12, 14,12 }, new[] { 8,16, 12,16 } },
            new[] { new[] { 4,6, 20,6, 20,20, 4,20, 4,6 }, new[] { 4,10, 20,10 }, new[] { 8,3, 8,8 }, new[] { 16,3, 16,8 }, new[] { 9,14, 13,14 } },
            new[] { new[] { 3,9, 12,4, 21,9, 21,17, 12,22, 3,17, 3,9, 12,14, 21,9 }, new[] { 12,14, 12,22 } },
            new[] { new[] { 2,11, 7,7, 16,6, 22,10, 17,14, 7,15, 2,11 }, new[] { 8,15, 10,19, 16,18, 17,14 }, new[] { 5,11, 19,10 } },
            new[] { new[] { 12,2, 20,10, 12,21, 4,10, 12,2 }, new[] { 8,12, 12,7, 16,12 }, new[] { 12,7, 12,16 } },
            new[] { new[] { 2,6, 16,6, 16,13, 9,13, 5,17, 5,13, 2,13, 2,6 }, new[] { 18,9, 22,9, 22,17, 19,17, 19,20, 15,17, 11,17 } },
            // T-DCN01 P4: глифы курсов 8 (Крафт — отсутствовал при 8 курсах) и 9 (Диалог — пузырь реплик).
            new[] { new[] { 5,4, 19,4, 19,9, 5,9, 5,4 }, new[] { 12,9, 12,15 }, new[] { 7,15, 17,15 }, new[] { 12,15, 12,20 } },
            new[] { new[] { 4,5, 20,5, 20,16, 4,16, 4,5 }, new[] { 8,16, 8,21, 13,16 }, new[] { 8,9, 16,9 }, new[] { 8,12, 13,12 } },
            // T-MCN01 P2: глиф курса 10 (Рынок — весы: стойка, коромысло, две чаши, основание).
            new[] { new[] { 12,3, 12,20 }, new[] { 6,21, 18,21 }, new[] { 4,7, 20,7 }, new[] { 4,7, 1,14, 7,14, 4,7 }, new[] { 20,7, 17,14, 23,14, 20,7 }, new[] { 12,3, 15,6, 12,9, 9,6, 12,3 } },
            // T-RCN01 P3: глиф курса 11 (Ремонт — гаечный ключ: зев-ромб, рукоять, кольцо).
            new[] { new[] { 16,3, 20,7, 17,11, 13,7, 16,3 }, new[] { 14,9, 7,16 }, new[] { 7,16, 4,19, 5,22, 8,21, 9,18, 7,16 } }
        };
        private readonly int _index;
        public CnCourseGlyph(int index)
        {
            _index = index;
            pickingMode = PickingMode.Ignore;
            AddToClassList("cn-course-glyph");
            generateVisualContent += Paint;
        }

        private void Paint(MeshGenerationContext context)
        {
            var painter = context.painter2D;
            painter.strokeColor = CnStyle.Ice;
            painter.lineWidth = 1.4f;
            painter.lineCap = LineCap.Round;
            float scale = Mathf.Min(contentRect.width, contentRect.height) / 24f;
            foreach (var stroke in Marks[_index])
            {
                painter.BeginPath();
                painter.MoveTo(new Vector2(stroke[0], stroke[1]) * scale);
                for (int point = 2; point < stroke.Length; point += 2)
                    painter.LineTo(new Vector2(stroke[point], stroke[point + 1]) * scale);
                painter.Stroke();
            }
        }
    }
}
