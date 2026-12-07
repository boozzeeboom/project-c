using System;
using System.Collections.Generic;
using ProjectCCloudyNavigator.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    public sealed partial class CnRelGraphView
    {
        private const int IndexPageSize = 18;
        private const int OrbitPageSize = 8;
        private const float MinZoom = 0.72f;
        private const float MaxZoom = 2.2f;
        private const float WheelFactor = 1.12f;

        private static readonly string[] KindNames = { "Фракция", "Человек", "Задание" };
        private static readonly string[] KindClasses = { "is-f", "is-n", "is-q" };
        private static readonly string[] FacetNames = { "Все", "Фракции", "Люди", "Задания" };
        private static readonly string[] EdgeNames = { "Связь", "Состоит в", "Влияет на", "Отношения фракций", "Участие в задании", "Награда", "Требует" };
        private static readonly Vector2[] Orbit =
        {
            new(0f, -1f), new(1f, -1f), new(1f, 0f), new(1f, 1f),
            new(0f, 1f), new(-1f, 1f), new(-1f, 0f), new(-1f, -1f)
        };

        private sealed class Neighbor
        {
            public readonly CnGraphNode Node;
            public readonly List<CnGraphEdge> Links = new();

            public Neighbor(CnGraphNode node) => Node = node;
        }

        private readonly CnTip _tip;
        private readonly VisualElement _root;
        private readonly VisualElement _canvas;
        private readonly VisualElement _content;
        private readonly VisualElement _edges;
        private readonly VisualElement _cards;
        private readonly ScrollView _index;
        private readonly ScrollView _detail;
        private readonly Label _indexCount;
        private readonly Label _indexPageText;
        private readonly Label _orbitPageText;
        private readonly Label _zoomText;
        private readonly Label _traceText;
        private readonly List<VisualElement> _attachPorts = new(OrbitPageSize + 1);
        private Neighbor _trace;
        private float _tracePhase = 1f;
        private bool _panMoved;
        private int _sheet;
        private readonly Button _indexSheet;
        private readonly Button _detailSheet;
        private readonly VisualElement _orbitPager;
        private readonly VisualElement _empty;
        private readonly Button _back;
        private readonly Button _indexPrev;
        private readonly Button _indexNext;
        private readonly Button _orbitPrev;
        private readonly Button _orbitNext;
        private readonly Button _toggleNotes;
        private readonly Button[] _facets = new Button[FacetNames.Length];
        private readonly List<Button> _indexButtons = new(IndexPageSize);
        private readonly Stack<string> _history = new();

        private readonly Dictionary<string, CnGraphNode> _byKey = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<CnGraphEdge>> _adjacency = new(StringComparer.Ordinal);
        private readonly List<CnGraphNode> _matches = new();
        private readonly List<Neighbor> _neighbors = new();
        private readonly List<(string Key, VisualElement View)> _visibleCards = new(OrbitPageSize + 1);
        private readonly Dictionary<string, Rect> _rects = new(StringComparer.Ordinal);
        private CnGraphNode[] _nodes = Array.Empty<CnGraphNode>();
        private CnGraphEdge[] _edgeList = Array.Empty<CnGraphEdge>();
        private string _selected = string.Empty;
        private string _query = string.Empty;
        private int _facet;
        private int _indexPage;
        private int _orbitPage;
        private bool _hasSnapshot;
        private bool _showNotes;
        private bool _noteChoicesDirty = true;

        private float _zoom = 1f;
        private float _fit = 1f;
        private Vector2 _pan;
        private Vector2 _offset;
        private Vector2 _mapCenter;
        private Vector2 _dragFrom;
        private Vector2 _panFrom;
        private int _panPointer = -1;

        public VisualElement Root => _root;

        public CnRelGraphView(CnTip tip, CnRelNotesStore notes = null)
        {
            _tip = tip;
            _notes = notes ?? new CnRelNotesStore();
            _root = CnStyle.Box("cn-relg");

            var toolbar = CnStyle.Row("cn-atlas-toolbar");
            _back = CnStyle.Control("← Назад", "cn-atlas-tool", Back);
            _back.SetEnabled(false);
            toolbar.Add(_back);
            toolbar.Add(CnStyle.Box("cn-grow"));
            _toggleNotes = CnStyle.Control("Стикеры", "cn-atlas-tool", () => ShowNotes(!_showNotes));
            toolbar.Add(_toggleNotes);
            toolbar.Add(CnStyle.Control("+ Заметка", "cn-atlas-tool", AddNote));
            toolbar.Add(CnStyle.Control("−", "cn-atlas-tool cn-atlas-step", () => Zoom(1f / WheelFactor, CanvasSize() * 0.5f)));
            _zoomText = CnStyle.Label("100%", "cn-atlas-counter");
            toolbar.Add(_zoomText);
            toolbar.Add(CnStyle.Control("+", "cn-atlas-tool cn-atlas-step", () => Zoom(WheelFactor, CanvasSize() * 0.5f)));
            toolbar.Add(CnStyle.Control("К центру", "cn-atlas-tool", ResetCamera));
            _root.Add(toolbar);

            var sheets = CnStyle.Row("cn-atlas-sheets");
            _indexSheet = CnStyle.Control("Указатель", "cn-sheet-link", () => Sheet(_sheet == 1 ? 0 : 1));
            _detailSheet = CnStyle.Control("Досье", "cn-sheet-link", () => Sheet(_sheet == 2 ? 0 : 2));
            sheets.Add(_indexSheet);
            sheets.Add(_detailSheet);
            _root.Add(sheets);

            var body = CnStyle.Box("cn-atlas-body");
            var indexPane = CnStyle.Box("cn-atlas-index");
            indexPane.Add(CnStyle.Label("УКАЗАТЕЛЬ", "cn-atlas-kicker"));
            var search = new TextField { name = "cn-atlas-search" };
            search.textEdition.placeholder = "Поиск по имени";
            search.AddToClassList("cn-atlas-search");
            ApplyFieldFont(search);
            search.RegisterCallback<FocusInEvent>(_ => search.AddToClassList("is-focused"));
            search.RegisterCallback<FocusOutEvent>(_ => search.RemoveFromClassList("is-focused"));
            search.RegisterValueChangedCallback(evt =>
            {
                _query = (evt.newValue ?? string.Empty).Trim();
                _indexPage = 0;
                FilterIndex();
            });
            indexPane.Add(search);

            var facets = CnStyle.Box("cn-atlas-facets");
            for (int facet = 0; facet < FacetNames.Length; facet++)
            {
                int filter = facet;
                var chip = CnStyle.Control(FacetNames[facet], "cn-atlas-facet", () => SetFacet(filter));
                chip.EnableInClassList("is-on", facet == 0);
                _facets[facet] = chip;
                facets.Add(chip);
            }
            indexPane.Add(facets);
            _indexCount = CnStyle.Label(string.Empty, "cn-atlas-caption");
            indexPane.Add(_indexCount);

            _index = Scroll("cn-atlas-index-scroll");
            indexPane.Add(_index);
            var indexPager = CnStyle.Row("cn-atlas-pager");
            _indexPrev = CnStyle.Control("‹", "cn-atlas-step", () => PageIndex(-1));
            _indexNext = CnStyle.Control("›", "cn-atlas-step", () => PageIndex(1));
            _indexPageText = CnStyle.Label(string.Empty, "cn-atlas-counter");
            indexPager.Add(_indexPrev);
            indexPager.Add(_indexPageText);
            indexPager.Add(_indexNext);
            indexPane.Add(indexPager);
            body.Add(indexPane);

            var workspace = CnStyle.Box("cn-atlas-workspace");
            var frame = CnStyle.Box("cn-atlas-frame");
            _canvas = CnStyle.Box("cn-atlas-canvas");
            _canvas.Add(new CnAtlasField());
            _content = CnStyle.Deco("cn-atlas-content");
            _content.usageHints = UsageHints.DynamicTransform;
            _edges = CnStyle.Deco("cn-atlas-layer");
            _edges.generateVisualContent += OnGenerate;
            _content.Add(_edges);
            _cards = CnStyle.Deco("cn-atlas-layer");
            _content.Add(_cards);
            _canvas.Add(_content);

            _empty = CnStyle.Deco("cn-atlas-empty");
            _empty.Add(SafeLabel("Карта пока пуста", "cn-atlas-empty-title"));
            _empty.Add(SafeLabel("Знакомьтесь с людьми и открывайте задания — известные связи появятся здесь.", "cn-atlas-empty-text"));
            _canvas.Add(_empty);

            _cableLayer = CnStyle.Deco("cn-atlas-layer");
            _cableLayer.generateVisualContent += OnGenerateCables;
            _noteLayer = CnStyle.Deco("cn-atlas-layer");
            _canvas.Add(_cableLayer);
            _canvas.Add(_noteLayer);
            ShowNotes(false);
            frame.Add(_canvas);

            _traceText = SafeLabel(string.Empty, "cn-trace-readout");
            frame.Add(_traceText);

            var footer = CnStyle.Row("cn-atlas-footer");
            footer.Add(CnStyle.Label("Колесо — масштаб · фон — панорама", "cn-atlas-caption"));
            footer.Add(CnStyle.Box("cn-grow"));
            _orbitPager = CnStyle.Row("cn-atlas-pager");
            _orbitPrev = CnStyle.Control("‹", "cn-atlas-step", () => PageOrbit(-1));
            _orbitNext = CnStyle.Control("›", "cn-atlas-step", () => PageOrbit(1));
            _orbitPageText = CnStyle.Label(string.Empty, "cn-atlas-counter");
            _orbitPager.Add(_orbitPrev);
            _orbitPager.Add(_orbitPageText);
            _orbitPager.Add(_orbitNext);
            footer.Add(_orbitPager);
            frame.Add(footer);
            workspace.Add(frame);

            _detail = Scroll("cn-atlas-detail");
            workspace.Add(_detail);
            body.Add(workspace);
            _root.Add(body);

            body.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                body.EnableInClassList("is-stacked", evt.newRect.width < 1010f);
                _root.EnableInClassList("is-sheet", evt.newRect.width < 690f);
                if (evt.newRect.width >= 690f && _sheet != 0) Sheet(0);
            });
            _canvas.RegisterCallback<GeometryChangedEvent>(_ => Arrange());
            _canvas.RegisterCallback<PointerDownEvent>(OnPanStart);
            _canvas.RegisterCallback<PointerMoveEvent>(OnPanMove);
            _canvas.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.pointerId != _panPointer || evt.button != 0) return;
                var edge = !_panMoved && ((Vector2)evt.position - _dragFrom).sqrMagnitude < 36f ? EdgeAt(evt.position) : null;
                EndPan();
                if (edge != null) Focus(edge.Node.key);
            });
            _canvas.RegisterCallback<PointerCaptureOutEvent>(evt =>
            {
                if (evt.pointerId == _panPointer) _panPointer = -1;
            });
            _canvas.RegisterCallback<PointerCancelEvent>(evt => { if (evt.pointerId == _panPointer) EndPan(); });
            _canvas.RegisterCallback<PointerLeaveEvent>(_ => Trace(null));
            _canvas.RegisterCallback<DetachFromPanelEvent>(_ => { EndPan(); Trace(null); });
            _canvas.RegisterCallback<WheelEvent>(evt =>
            {
                if (Mathf.Approximately(evt.delta.y, 0f)) return;
                if (evt.target is VisualElement target && _noteLayer.Contains(target)) return;
                evt.StopPropagation();
                Zoom(evt.delta.y > 0f ? WheelFactor : 1f / WheelFactor, _canvas.WorldToLocal(evt.mousePosition));
            });
        }

        public void Refresh(CnDataFeed feed)
        {
            if (_root.panel == null || feed == null) return;
            var nodes = feed.graphNodes ?? Array.Empty<CnGraphNode>();
            var edges = feed.graphEdges ?? Array.Empty<CnGraphEdge>();
            if (_hasSnapshot && ReferenceEquals(nodes, _nodes) && ReferenceEquals(edges, _edgeList))
            {
                RefreshNoteChoices();
                return;
            }

            bool changed = !_hasSnapshot || !SameNodes(nodes, _nodes) || !SameEdges(edges, _edgeList);
            _nodes = nodes;
            _edgeList = edges;
            _hasSnapshot = true;
            if (!changed)
            {
                RefreshNoteChoices();
                return;
            }

            _byKey.Clear();
            _adjacency.Clear();
            foreach (var node in nodes)
                if (!string.IsNullOrEmpty(node.key) && node.kind < KindNames.Length) _byKey[node.key] = node;

            foreach (var edge in edges)
            {
                if (string.IsNullOrEmpty(edge.from) || string.IsNullOrEmpty(edge.to) || edge.from == edge.to ||
                    !_byKey.ContainsKey(edge.from) || !_byKey.ContainsKey(edge.to)) continue;
                AddLink(edge.from, edge);
                AddLink(edge.to, edge);
            }

            if (!_byKey.ContainsKey(_selected))
            {
                _selected = StartKey();
                _orbitPage = 0;
            }

            _noteChoicesDirty = true;
            FilterIndex(false);
            RefreshFocus(false);
        }

        private static bool SameNodes(CnGraphNode[] first, CnGraphNode[] second)
        {
            if (ReferenceEquals(first, second)) return true;
            if (first.Length != second.Length) return false;
            for (int index = 0; index < first.Length; index++)
            {
                var node = first[index];
                var previous = second[index];
                if (node.key != previous.key || node.kind != previous.kind || node.name != previous.name || node.value != previous.value ||
                    node.scaleMin != previous.scaleMin || node.scaleMax != previous.scaleMax || !node.color.Equals(previous.color) ||
                    !SameTiers(node.tierValues, previous.tierValues)) return false;
            }
            return true;
        }

        private static bool SameTiers(int[] first, int[] second)
        {
            if (ReferenceEquals(first, second)) return true;
            if (first == null || second == null || first.Length != second.Length) return false;
            for (int index = 0; index < first.Length; index++) if (first[index] != second[index]) return false;
            return true;
        }

        private static bool SameEdges(CnGraphEdge[] first, CnGraphEdge[] second)
        {
            if (ReferenceEquals(first, second)) return true;
            if (first.Length != second.Length) return false;
            for (int index = 0; index < first.Length; index++) if (!SameLink(first[index], second[index])) return false;
            return true;
        }

        private static bool SameLink(CnGraphEdge first, CnGraphEdge second) =>
            first.from == second.from && first.to == second.to && first.type == second.type &&
            first.negative == second.negative && first.label == second.label;

        private void AddLink(string key, CnGraphEdge edge)
        {
            if (!_adjacency.TryGetValue(key, out var links)) _adjacency[key] = links = new List<CnGraphEdge>();
            links.Add(edge);
        }

        private string StartKey()
        {
            CnGraphNode best = default;
            int bestCount = -1;
            foreach (var node in _byKey.Values)
            {
                int count = _adjacency.TryGetValue(node.key, out var links) ? links.Count : 0;
                if (count < bestCount || (count == bestCount && CompareNodes(node, best) >= 0)) continue;
                best = node;
                bestCount = count;
            }
            return best.key ?? string.Empty;
        }

        private static int CompareNodes(CnGraphNode first, CnGraphNode second)
        {
            int kind = first.kind.CompareTo(second.kind);
            if (kind != 0) return kind;
            int name = string.Compare(first.name, second.name, StringComparison.CurrentCultureIgnoreCase);
            return name != 0 ? name : string.CompareOrdinal(first.key, second.key);
        }

        private void SetFacet(int facet)
        {
            _facet = facet;
            _indexPage = 0;
            for (int index = 0; index < _facets.Length; index++) _facets[index].EnableInClassList("is-on", index == facet);
            FilterIndex();
        }

        private void FilterIndex(bool resetScroll = true)
        {
            _matches.Clear();
            foreach (var node in _byKey.Values)
                if ((_facet == 0 || node.kind == _facet - 1) && (_query.Length == 0 ||
                    DisplayName(node).IndexOf(_query, StringComparison.CurrentCultureIgnoreCase) >= 0)) _matches.Add(node);
            _matches.Sort(CompareNodes);
            RenderIndex(resetScroll);
        }

        private void PageIndex(int delta)
        {
            _indexPage += delta;
            RenderIndex(true);
        }

        private void RenderIndex(bool resetScroll)
        {
            var scroll = _index.scrollOffset;
            _index.Clear();
            _indexButtons.Clear();
            int pages = PageCount(_matches.Count, IndexPageSize);
            _indexPage = Mathf.Clamp(_indexPage, 0, pages - 1);
            int start = _indexPage * IndexPageSize;
            int end = Mathf.Min(start + IndexPageSize, _matches.Count);
            _indexCount.text = "НАЙДЕНО " + _matches.Count + " / " + _byKey.Count;

            if (_matches.Count == 0)
                _index.Add(CnStyle.Label(_byKey.Count > 0 ? "Нет совпадений" : "Нет открытых записей", "cn-atlas-message"));

            for (int index = start; index < end; index++)
            {
                var node = _matches[index];
                var button = CardButton(node, "cn-atlas-entry");
                button.Add(CnStyle.Deco("cn-atlas-dot"));
                var text = CnStyle.Deco("cn-atlas-entry-text");
                text.Add(SafeLabel(DisplayName(node), "cn-atlas-entry-name"));
                text.Add(SafeLabel(KindNames[node.kind], "cn-atlas-entry-kind"));
                button.Add(text);
                _index.Add(button);
                _indexButtons.Add(button);
            }

            _indexPrev.SetEnabled(_indexPage > 0);
            _indexNext.SetEnabled(_indexPage + 1 < pages);
            _indexPageText.text = (_indexPage + 1) + " / " + pages;
            _index.scrollOffset = resetScroll ? Vector2.zero : scroll;
        }

        private void Focus(string key, bool remember = true)
        {
            if (_sheet != 0) Sheet(0);
            if (!_byKey.ContainsKey(key) || _selected == key) return;
            if (remember && _selected.Length > 0) _history.Push(_selected);
            _selected = key;
            _orbitPage = 0;
            _noteChoicesDirty = true;   // заметки принадлежат экрану: при смене фокуса набор другой
            RefreshFocus(true);
        }

        private void Sheet(int sheet)
        {
            _sheet = sheet;
            _root.EnableInClassList("show-index", sheet == 1);
            _root.EnableInClassList("show-detail", sheet == 2);
            _indexSheet.text = sheet == 1 ? "‹  На карту" : "Указатель";
            _detailSheet.text = sheet == 2 ? "‹  На карту" : "Досье";
            Trace(null);
        }

        private void Back()
        {
            while (_history.Count > 0)
            {
                string key = _history.Pop();
                if (!_byKey.ContainsKey(key) || key == _selected) continue;
                Focus(key, false);
                break;
            }
            _back.SetEnabled(_history.Count > 0);
        }

        private void RefreshFocus(bool resetCamera)
        {
            _neighbors.Clear();
            if (_adjacency.TryGetValue(_selected, out var links))
            {
                var byNeighbor = new Dictionary<string, Neighbor>(StringComparer.Ordinal);
                foreach (var edge in links)
                {
                    string key = edge.from == _selected ? edge.to : edge.from;
                    if (!byNeighbor.TryGetValue(key, out var neighbor))
                    {
                        neighbor = new Neighbor(_byKey[key]);
                        byNeighbor.Add(key, neighbor);
                        _neighbors.Add(neighbor);
                    }
                    if (!neighbor.Links.Exists(existing => SameLink(existing, edge))) neighbor.Links.Add(edge);
                }
                _neighbors.Sort((first, second) => CompareNodes(first.Node, second.Node));
            }

            if (resetCamera)
            {
                _pan = Vector2.zero;
                _zoom = 1f;
            }
            foreach (var item in _indexButtons) item.EnableInClassList("is-on", (string)item.userData == _selected);
            _back.SetEnabled(_history.Count > 0);
            RenderOrbit();
            RenderDetail(resetCamera);
            RefreshNoteChoices();
        }

        private void PageOrbit(int delta)
        {
            _orbitPage += delta;
            _zoom = 1f;
            _pan = Vector2.zero;
            RenderOrbit();
        }

        private void RenderOrbit()
        {
            _attachPorts.Clear();
            Trace(null, true);
            _cards.Clear();
            _visibleCards.Clear();
            _rects.Clear();

            int pages = PageCount(_neighbors.Count, OrbitPageSize);
            _orbitPage = Mathf.Clamp(_orbitPage, 0, pages - 1);
            _orbitPager.style.display = pages > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            _orbitPrev.SetEnabled(_orbitPage > 0);
            _orbitNext.SetEnabled(_orbitPage + 1 < pages);
            _orbitPageText.text = "Связи " + (_orbitPage + 1) + " / " + pages;

            bool hasFocus = _byKey.TryGetValue(_selected, out var focus);
            _empty.style.display = hasFocus ? DisplayStyle.None : DisplayStyle.Flex;
            if (hasFocus)
            {
                AddCard(focus, true, KindNames[focus.kind]);
                int start = _orbitPage * OrbitPageSize;
                int end = Mathf.Min(start + OrbitPageSize, _neighbors.Count);
                for (int index = start; index < end; index++)
                {
                    var neighbor = _neighbors[index];
                    string caption = neighbor.Links.Count > 1 ? KindNames[neighbor.Node.kind] + " · " + neighbor.Links.Count
                        : EdgeTitle(neighbor.Links[0]);
                    AddCard(neighbor.Node, false, caption);
                }
            }
            Arrange();
        }

        private void AddCard(CnGraphNode node, bool focused, string caption)
        {
            var button = CardButton(node, "cn-atlas-node");
            button.Add(CnStyle.Deco("cn-atlas-dot"));
            var text = CnStyle.Deco("cn-atlas-node-text");
            text.Add(SafeLabel(focused ? "ФОКУС · " + caption.ToUpperInvariant() : caption, "cn-atlas-node-caption"));
            text.Add(SafeLabel(DisplayName(node), "cn-atlas-node-name"));
            button.Add(text);
            _cards.Add(button);
            if (node.kind < 2) _attachPorts.Add(button);
            _visibleCards.Add((node.key, button));
        }

        private Button CardButton(CnGraphNode node, string className)
        {
            var button = new Button(() => Focus(node.key)) { userData = node.key };
            button.AddToClassList(className);
            button.AddToClassList(KindClasses[node.kind]);
            button.EnableInClassList("is-on", node.key == _selected);
            BindTrace(button, node.key);
            if (className != "cn-atlas-node")
                _tip?.Hover(button, () => CnTipCard.Make(DisplayName(node), KindNames[node.kind]).Foot("Нажмите, чтобы поставить в центр карты"));
            return button;
        }

        private void RenderDetail(bool resetScroll)
        {
            var scroll = _detail.scrollOffset;
            _detail.Clear();
            _detail.Add(CnStyle.Label("ДОСЬЕ", "cn-atlas-kicker"));
            if (!_byKey.TryGetValue(_selected, out var node))
            {
                _detail.Add(CnStyle.Label("Здесь появятся сведения о выбранной записи.", "cn-atlas-message"));
                return;
            }

            _detail.Add(SafeLabel(DisplayName(node), "cn-atlas-detail-name"));
            _detail.Add(CnStyle.Label(KindNames[node.kind], "cn-atlas-caption"));

            if (node.kind < 2)
            {
                var metric = CnStyle.Box("cn-atlas-metric");
                metric.Add(new CnRelRing(38f, node.value, node.scaleMin, node.scaleMax, node.color,
                    node.color.a > 0.01f, node.tierValues));
                var readout = CnStyle.Box("cn-atlas-metric-text");
                readout.Add(CnStyle.Label(node.kind == 0 ? "Репутация" : "Отношение", "cn-atlas-caption"));
                readout.Add(CnStyle.Label((node.value > 0 ? "+" : string.Empty) + node.value +
                    "   /   " + node.scaleMin + "…+" + node.scaleMax, "cn-atlas-metric-value"));
                metric.Add(readout);
                _detail.Add(metric);
            }

            _detail.Add(CnStyle.Label("ПРЯМЫЕ СВЯЗИ   " + _neighbors.Count, "cn-atlas-section"));
            if (_neighbors.Count == 0)
                _detail.Add(CnStyle.Label("Прямых связей в открытых данных нет.", "cn-atlas-message"));
            else
                _detail.Add(CnStyle.Label("→ Исходящая · ← Входящая", "cn-atlas-caption"));

            foreach (var neighbor in _neighbors)
            {
                var block = CnStyle.Box("cn-atlas-relation");
                var link = CnStyle.Control(DisplayName(neighbor.Node) + "  ›", "cn-atlas-open", () => Focus(neighbor.Node.key));
                BindTrace(link, neighbor.Node.key);
                block.Add(link);
                foreach (var edge in neighbor.Links)
                {
                    string verb = EdgeTitle(edge);
                    string title = (edge.from == _selected ? "→  " : "←  ") + verb;
                    if (!string.IsNullOrEmpty(edge.label) && !string.Equals(edge.label, verb, StringComparison.OrdinalIgnoreCase))
                        title += " · " + edge.label;
                    var fact = SafeLabel(title, "cn-atlas-fact");
                    fact.style.color = EdgeColor(edge);
                    block.Add(fact);
                }
                _detail.Add(block);
            }
            _detail.scrollOffset = resetScroll ? Vector2.zero : scroll;
        }

        private void Arrange()
        {
            var size = CanvasSize();
            if (size.x <= 0f || size.y <= 0f) return;
            var frame = new Vector2(Mathf.Max(496f, size.x), Mathf.Max(306f, size.y));
            _fit = Mathf.Min(size.x / frame.x, size.y / frame.y);
            _mapCenter = frame * 0.5f;
            _content.style.width = frame.x;
            _content.style.height = frame.y;

            float nodeWidth = Mathf.Clamp(frame.x * 0.245f, 130f, 180f);
            var pitch = new Vector2(Mathf.Min(frame.x * 0.5f - nodeWidth * 0.5f - 22f, 321f),
                Mathf.Min(frame.y * 0.5f - 55f, 225f));
            int sides = _visibleCards.Count - 1;
            for (int index = 0; index < _visibleCards.Count; index++)
            {
                var card = _visibleCards[index];
                var center = _mapCenter;
                if (index > 0)
                {
                    int slot = sides == 2 ? 2 + (index - 1) * 4 : (index - 1) * Orbit.Length / sides;
                    center += Vector2.Scale(Orbit[slot], pitch);
                }
                var cardSize = index == 0 ? new Vector2(nodeWidth + 24f, 70f) : new Vector2(nodeWidth, 50f);
                var rect = new Rect(center - cardSize * 0.5f, cardSize);
                _rects[card.Key] = rect;
                card.View.style.left = rect.x;
                card.View.style.top = rect.y;
                card.View.style.width = rect.width;
                card.View.style.height = rect.height;
            }
            LayoutNotes();
            ApplyCamera();
            _edges.MarkDirtyRepaint();
        }

        private void OnGenerate(MeshGenerationContext context)
        {
            if (!_rects.TryGetValue(_selected, out var focus)) return;
            var painter = context.painter2D;
            painter.lineCap = LineCap.Round;
            int start = _orbitPage * OrbitPageSize;
            int end = Mathf.Min(start + OrbitPageSize, _neighbors.Count);
            for (int index = start; index < end; index++)
            {
                var neighbor = _neighbors[index];
                if (!_rects.TryGetValue(neighbor.Node.key, out var rect)) continue;
                Curve(focus, rect, out var from, out var control, out var to);
                var tint = neighbor.Links.Count == 1 ? EdgeColor(neighbor.Links[0]) : CnStyle.Ice;
                bool hot = _trace == neighbor;
                bool dim = !hot && _trace != null;
                if (hot) tint = CnStyle.AtlasBrass;
                painter.strokeColor = new Color(tint.r, tint.g, tint.b, hot ? .27f : dim ? .04f : .15f);
                painter.lineWidth = hot ? 8f : 5f;
                DrawCurve(painter, from, control, to);
                painter.strokeColor = new Color(tint.r, tint.g, tint.b, hot ? 1f : dim ? .23f : .72f);
                painter.lineWidth = hot ? 2.4f : 1.25f;
                DrawCurve(painter, from, control, to);
                if (!hot) continue;
                bool forward = neighbor.Links[0].from == _selected;
                float along = forward ? Mathf.Lerp(.12f, .72f, _tracePhase) : Mathf.Lerp(.88f, .28f, _tracePhase);
                var at = Sample(from, control, to, along);
                var tangent = Vector2.Lerp(control - from, to - control, along).normalized * (forward ? 1f : -1f);
                var side = new Vector2(-tangent.y, tangent.x) * 4f;
                painter.fillColor = tint;
                painter.BeginPath();
                painter.MoveTo(at + tangent * 7f);
                painter.LineTo(at - tangent * 4f + side);
                painter.LineTo(at - tangent * 4f - side);
                painter.ClosePath();
                painter.Fill();
            }
        }

        private void BindTrace(VisualElement element, string key)
        {
            void Preview() => Trace(_neighbors.Find(neighbor => neighbor.Node.key == key));
            void Clear() { if (_trace?.Node.key == key) Trace(null); }
            element.RegisterCallback<PointerEnterEvent>(_ => Preview());
            element.RegisterCallback<PointerLeaveEvent>(_ => Clear());
            element.RegisterCallback<FocusEvent>(_ => Preview());
            element.RegisterCallback<BlurEvent>(_ => Clear());
        }

        private void Trace(Neighbor neighbor, bool force = false)
        {
            if (!force && _trace == neighbor) return;
            _trace = neighbor;
            _tracePhase = 0f;
            foreach (var card in _visibleCards) card.View.EnableInClassList("is-traced", card.Key == neighbor?.Node.key);
            _traceText.EnableInClassList("is-reading", neighbor != null);
            if (neighbor == null) _traceText.text = "ТРАССИРОВКА   /   Наведите на линию или соседа. Нажмите, чтобы перейти.";
            else
            {
                var edge = neighbor.Links[0];
                _traceText.text = DisplayName(_byKey[edge.from]) + "   →   " + EdgeTitle(edge) + "   →   " + DisplayName(_byKey[edge.to]) +
                    (neighbor.Links.Count > 1 ? "   ·   ещё " + (neighbor.Links.Count - 1) + " в досье" : string.Empty);
            }
            _edges.MarkDirtyRepaint();
        }

        public void TickTrace(float delta, bool reduced)
        {
            if (_trace == null || _tracePhase >= 1f) return;
            _tracePhase = reduced ? 1f : Mathf.Min(1f, _tracePhase + delta * 2.8f);
            _edges.MarkDirtyRepaint();
        }

        private static void Curve(Rect focus, Rect neighbor, out Vector2 from, out Vector2 control, out Vector2 to)
        {
            var delta = neighbor.center - focus.center;
            from = Port(focus, delta);
            to = Port(neighbor, -delta);
            var perpendicular = new Vector2(-delta.y, delta.x).normalized;
            control = (from + to) * .5f + perpendicular * Mathf.Min(15f, delta.magnitude * .11f);
        }

        private static Vector2 Sample(Vector2 from, Vector2 control, Vector2 to, float along) =>
            Vector2.Lerp(Vector2.Lerp(from, control, along), Vector2.Lerp(control, to, along), along);

        private Neighbor EdgeAt(Vector2 world)
        {
            if (!_rects.TryGetValue(_selected, out var focus) || !_canvas.worldBound.Contains(world)) return null;
            var pointer = _edges.WorldToLocal(world);
            float radius = 8f / Mathf.Max(.05f, _fit * _zoom);
            float nearest = radius * radius;
            Neighbor hit = null;
            int start = _orbitPage * OrbitPageSize;
            int end = Mathf.Min(start + OrbitPageSize, _neighbors.Count);
            for (int index = start; index < end; index++)
            {
                var neighbor = _neighbors[index];
                if (!_rects.TryGetValue(neighbor.Node.key, out var rect)) continue;
                Curve(focus, rect, out var from, out var control, out var to);
                var previous = from;
                for (int segment = 1; segment <= 10; segment++)
                {
                    var next = Sample(from, control, to, segment * .1f);
                    var line = next - previous;
                    float along = Vector2.Dot(pointer - previous, line) / Mathf.Max(.001f, line.sqrMagnitude);
                    float distance = (pointer - Vector2.Lerp(previous, next, along)).sqrMagnitude;
                    if (distance < nearest) { nearest = distance; hit = neighbor; }
                    previous = next;
                }
            }
            return hit;
        }

        private static void DrawCurve(Painter2D painter, Vector2 from, Vector2 control, Vector2 to)
        {
            painter.BeginPath();
            painter.MoveTo(from);
            painter.QuadraticCurveTo(control, to);
            painter.Stroke();
        }

        private static Vector2 Port(Rect rect, Vector2 delta) => rect.center + delta /
            Mathf.Max(Mathf.Abs(delta.x) / (rect.width * 0.5f), Mathf.Abs(delta.y) / (rect.height * 0.5f));

        private void OnPanStart(PointerDownEvent evt)
        {
            if (evt.button != 0 || !evt.isPrimary || _panPointer >= 0 || evt.target != _canvas) return;
            _panPointer = evt.pointerId;
            _panMoved = false;
            _dragFrom = evt.position;
            _panFrom = _pan;
            _canvas.CapturePointer(_panPointer);
        }

        private void OnPanMove(PointerMoveEvent evt)
        {
            if (_panPointer < 0)
            {
                if (evt.target == _canvas && evt.pressedButtons == 0) Trace(EdgeAt(evt.position));
                return;
            }
            if (evt.pointerId != _panPointer) return;
            if (!_panMoved && ((Vector2)evt.position - _dragFrom).sqrMagnitude < 36f) return;
            _panMoved = true;
            Trace(null);
            _pan = _panFrom + (Vector2)evt.position - _dragFrom;
            ApplyCamera();
        }

        private void EndPan()
        {
            int pointer = _panPointer;
            _panPointer = -1;
            if (pointer >= 0 && _canvas.HasPointerCapture(pointer)) _canvas.ReleasePointer(pointer);
        }

        private void ResetCamera()
        {
            _zoom = 1f;
            _pan = Vector2.zero;
            ApplyCamera();
        }

        private void Zoom(float factor, Vector2 anchor)
        {
            var center = CanvasSize() * 0.5f;
            float next = Mathf.Clamp(_zoom * factor, MinZoom, MaxZoom);
            _pan = anchor - center - (anchor - center - _pan) * (next / _zoom);
            _zoom = next;
            ApplyCamera();
        }

        private void ApplyCamera()
        {
            var size = CanvasSize();
            _pan = new Vector2(Mathf.Clamp(_pan.x, -size.x, size.x), Mathf.Clamp(_pan.y, -size.y, size.y));
            float scale = _fit * _zoom;
            _offset = size * 0.5f + _pan - _mapCenter * scale;
            _content.style.translate = new Translate(_offset.x, _offset.y, 0f);
            _content.style.scale = new Scale(new Vector3(scale, scale, 1f));
            _zoomText.text = Mathf.RoundToInt(_zoom * 100f) + "%";
            if (_showNotes) _cableLayer.MarkDirtyRepaint();
        }

        private Vector2 CanvasSize()
        {
            var size = _canvas.contentRect.size;
            return float.IsNaN(size.x) || float.IsNaN(size.y) ? Vector2.zero : size;
        }

        private bool NoteFocused() => _root.panel?.focusController?.focusedElement is VisualElement element && _noteLayer.Contains(element);

        private void RefreshNoteChoices()
        {
            if (_showNotes && _noteChoicesDirty && _draggedNote == null && !NoteFocused()) RebuildNotes();
        }

        private void ShowNotes(bool visible)
        {
            _showNotes = visible;
            _noteLayer.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            _cableLayer.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            _toggleNotes.EnableInClassList("is-on", visible);
            _toggleNotes.text = "Стикеры · " + VisibleNoteCount();
            if (visible && _noteChoicesDirty) RebuildNotes();
        }

        private static ScrollView Scroll(string className)
        {
            var scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.AddToClassList(className);
            return scroll;
        }

        private static Label SafeLabel(string text, string className)
        {
            var label = CnStyle.Label(text, className);
            label.enableRichText = false;
            label.pickingMode = PickingMode.Ignore;
            return label;
        }

        private static int PageCount(int count, int pageSize) => Mathf.Max(1, (count + pageSize - 1) / pageSize);
        private static string DisplayName(CnGraphNode node) => string.IsNullOrWhiteSpace(node.name) ? "Без названия" : node.name;

        private static string EdgeTitle(CnGraphEdge edge)
        {
            if ((edge.type == 3 || edge.type == 4) && !string.IsNullOrEmpty(edge.label)) return edge.label;
            return edge.type < EdgeNames.Length ? EdgeNames[edge.type] : EdgeNames[0];
        }

        private static Color EdgeColor(CnGraphEdge edge)
        {
            if (edge.negative) return new Color32(243, 151, 145, 255);
            return edge.type switch
            {
                1 => CnStyle.Ice,
                2 => new Color32(190, 173, 234, 255),
                3 => new Color32(142, 215, 186, 255),
                4 => CnStyle.AtlasBrass,
                5 => new Color32(219, 198, 142, 255),
                6 => new Color32(170, 187, 221, 255),
                _ => CnStyle.Ice
            };
        }
    }

    internal sealed class CnAtlasField : VisualElement
    {
        public CnAtlasField()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("cn-atlas-layer");
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            var size = contentRect.size;
            if (!(size.x >= 32f && size.y >= 32f)) return;
            var center = size * 0.5f;
            var painter = context.painter2D;
            float radius = Mathf.Min(size.x, size.y) * 0.38f;

            painter.lineWidth = 1f;
            painter.strokeColor = new Color32(133, 170, 207, 37);
            painter.BeginPath();
            painter.MoveTo(new Vector2(18f, center.y));
            painter.LineTo(new Vector2(size.x - 18f, center.y));
            painter.MoveTo(new Vector2(center.x, 18f));
            painter.LineTo(new Vector2(center.x, size.y - 18f));
            painter.Stroke();

            Ring(painter, center, radius * 0.52f, 0f, 360f, new Color32(133, 170, 207, 44));
            Ring(painter, center, radius, 0f, 360f, new Color32(133, 170, 207, 34));
            Ring(painter, center, radius, 206f, 287f, new Color32(220, 178, 117, 108));

            var ray = new Vector2(0.71f, -0.71f) * radius;
            var marker = center + ray;
            painter.strokeColor = new Color32(220, 178, 117, 94);
            painter.BeginPath();
            painter.MoveTo(marker + new Vector2(0f, -5f));
            painter.LineTo(marker + new Vector2(5f, 0f));
            painter.LineTo(marker + new Vector2(0f, 5f));
            painter.LineTo(marker + new Vector2(-5f, 0f));
            painter.ClosePath();
            painter.Stroke();

            painter.lineCap = LineCap.Round;
            painter.strokeColor = new Color32(178, 202, 230, 79);
            painter.BeginPath();
            for (int tick = 0; tick < 46; tick++)
            {
                float horizontal = ((tick * 137 + 41) % 997) / 997f;
                float vertical = ((tick * 79 + 23) % 617) / 617f;
                var position = new Vector2(12f + (size.x - 24f) * horizontal, 12f + (size.y - 24f) * vertical);
                painter.MoveTo(position);
                painter.LineTo(position + Vector2.right * (tick % 9 == 0 ? 2f : 0.6f));
            }
            painter.Stroke();
        }

        private static void Ring(Painter2D painter, Vector2 center, float radius, float start, float end, Color color)
        {
            painter.strokeColor = color;
            painter.BeginPath();
            painter.Arc(center, radius, new Angle(start, AngleUnit.Degree), new Angle(end, AngleUnit.Degree));
            painter.Stroke();
        }
    }
}
