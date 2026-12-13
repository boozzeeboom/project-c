// Cloudy Navigator — полноэкранный граф навыков (мод v4-2/4.3: боевое и социальное дерево).
//
// Две вкладки-бирки: БОЕВЫЕ / СОЦИАЛЬНЫЕ. Узлы — реальный каталог Resources/Skills с авторскими treeX/treeY:
// положение считается по шкале легаси SkillTreeWindow (treeX * 2.5 + 10), но от минимума каталога, иначе узлы
// с отрицательным treeY (combat_basic_spike, combat_basic_spinstrike) уезжают за верхний край содержимого.
// Рёбра — Painter2D 2 px от низа предпосылки к верху зависимого узла; зелёное ребро — предпосылка выучена.
//
// Видимость узлов ровно как у легаси (SocialSkillTreeWindow.IsSkillVisible): AlwaysVisible ‖ выучен ‖ известен.
//
// Действия — те же, что в окне персонажа: «ИЗУЧИТЬ»/«ЗАБЫТЬ» идут публичными RPC SkillsServer
// (RequestLearnSkillRpc / RequestForgetSkillRpc), привязка к слоту — локальный SkillInputService.BindSlot
// в том же порядке, что OnBindSlotClicked легаси: снять с другого слота, потом привязать к выбранному.
// Состояние навыков окно не меняет: после запроса оно приходит снапшотом SkillsClientState.
//
// Социальный граф дополнительно включает предпосылки, помеченные другим разделом (в ассетах social_basic_talk
// помечен боевым, хотя от него зависят «Торговля» и «Убеждение»): такой узел помечается «ДРУГОЙ РАЗДЕЛ»,
// иначе ребро некуда вести.
using System;
using System.Collections.Generic;
using System.Text;
using ProjectCCloudyNavigator.Actions;
using ProjectCCloudyNavigator.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Граф навыков: узлы каталога, связи предпосылок и разбор выбранного узла.</summary>
    public sealed class CnSkillsPanel
    {
        private const int ModeCombat = 0;
        private const int ModeSocial = 1;

        /// <summary>SkillCategory.Social = 0, Combat = 1 (ProjectC.Skills.SkillCategory).</summary>
        private const byte SocialCategory = 0;

        // Шкала легаси SkillTreeWindow: node.left = treeX * 2.5 + 10, node.top = treeY * 2.5 + 10.
        private const float Scale = 2.5f;
        private const float PadX = 24f;
        private const float PadY = 24f;
        private const float NodeW = 174f;
        private const float NodeH = 52f;

        /// <summary>Минимальный зазор между узлами одного ряда после разведения (D11).</summary>
        private const float RowGapX = 20f;
        private const float RowGapY = 30f;

        private readonly VisualElement _root;
        private readonly VisualElement _tabs;
        private readonly ScrollView _scroll;
        private readonly VisualElement _graph;
        private readonly VisualElement _rail = CnStyle.Row("cn-quickports");
        private readonly List<VisualElement> _ports = new();
        private readonly Label _stageHint;
        private readonly ScrollView _det;
        private readonly CnActions _actions;
        private readonly Action<CnActionResult> _report;
        private readonly CnTip _tip;
        private readonly Action _onOpenRepair; // T-RCN01 P5: из досье «Полевой ремонт» — в секцию «Ремонт»

        private readonly List<Edge> _edges = new List<Edge>(64);

        private int _mode = ModeCombat;
        private string _selected = string.Empty;
        private string _signature = string.Empty;
        private bool _swapPending; // T-UI22 S3: ручная смена ветки/выбора — Swap
        private readonly CnMotion _motion;
        private bool _revealSelected;
        private CnSkillNodeRow[] _lastNodes;
        private CnSkillSlotRow[] _lastSlots;

        private struct Edge
        {
            public Vector2 a;
            public Vector2 b;
            public Vector2 tangent;
            public bool on;
            public bool focused;
        }

        /// <summary>actions — единственный путь к игре; report — строка отчёта главного окна.</summary>
        public CnSkillsPanel(CnActions actions, Action<CnActionResult> report, CnTip tip, Action onOpenRepair = null, CnMotion motion = null)
        {
            _actions = actions;
            _report = report;
            _tip = tip;
            _motion = motion; // T-UI22 S3: раньше у навыков motion не было
            _onOpenRepair = onOpenRepair; // T-RCN01 P5

            _root = CnStyle.Box("cn-skg");

            _tabs = CnStyle.Row("cn-skg__tabs");
            _root.Add(_tabs);

            var cols = CnStyle.Box("cn-skg__cols");

            var stage = CnStyle.Box("cn-skg__stage");
            stage.Add(new CnAtlasField());
            _scroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal);
            _scroll.AddToClassList("cn-skg__scroll");
            _graph = CnStyle.Box("cn-skg__graph");
            _graph.generateVisualContent += OnGenerate;
            _scroll.Add(_graph);
            stage.Add(_scroll);
            _stageHint = CnStyle.Label("", "cn-skg__stage-hint");
            _stageHint.pickingMode = PickingMode.Ignore;
            stage.Add(_stageHint);
            cols.Add(stage);

            _det = new ScrollView(ScrollViewMode.Vertical);
            _det.AddToClassList("cn-skg__det");
            _det.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            cols.Add(_det);

            _root.Add(cols);
            _root.Add(_rail);
            cols.RegisterCallback<GeometryChangedEvent>(evt => cols.EnableInClassList("is-stacked", evt.newRect.width < 750f));
        }

        public VisualElement Build() => _root;
        public bool Social => _mode == ModeSocial;

        /// <summary>Открыть на нужном графе: true — социальные.</summary>
        public void Open(bool social)
        {
            SetMode(social ? ModeSocial : ModeCombat);
            _signature = string.Empty;
        }

        public void Refresh(CnDataFeed feed)
        {
            if (feed == null || _root.panel == null) return;
            if (_signature.Length > 0 && ReferenceEquals(_lastNodes, feed.skillNodes) && SameSlots(feed.skillSlots)) return;
            _lastNodes = feed.skillNodes;
            if (feed.skillSlots != null)
            {
                if (_lastSlots?.Length != feed.skillSlots.Length) _lastSlots = new CnSkillSlotRow[feed.skillSlots.Length];
                Array.Copy(feed.skillSlots, _lastSlots, _lastSlots.Length);
            }
            else _lastSlots = null;

            string signature = Signature(feed);
            if (signature == _signature) return;
            _signature = signature;

            // T-UI22 S3 (паттерн CnQuestsPanel): ручная ветка/выбор — Swap, данные под окном — без движения.
            if (_swapPending && _motion != null && _root.layout.width > 1f)
            {
                _swapPending = false;
                _motion.Swap(_root, () => Rebuild(feed));
                return;
            }

            _swapPending = false;
            Rebuild(feed);
        }

        private bool SameSlots(CnSkillSlotRow[] slots)
        {
            if (slots == null || _lastSlots == null) return slots == _lastSlots;
            if (slots.Length != _lastSlots.Length) return false;
            for (int index = 0; index < slots.Length; index++)
            {
                var slot = slots[index];
                var previous = _lastSlots[index];
                if (slot.slot != previous.slot || slot.skillId != previous.skillId || slot.code != previous.code ||
                    slot.displayName != previous.displayName || slot.onCooldown != previous.onCooldown || slot.bound != previous.bound || slot.known != previous.known) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ данные

        /// <summary>Ровно гейт легаси: AlwaysVisible ‖ выучен ‖ известен.</summary>
        private static bool Visible(CnSkillNodeRow n) => n.alwaysVisible || n.learned || n.known;

        private string Signature(CnDataFeed feed)
        {
            var sb = new StringBuilder(320);
            sb.Append(_mode).Append('#').Append(_selected).Append('#');

            var all = feed.skillNodes;
            if (all == null) return sb.ToString();

            for (int i = 0; i < all.Length; i++)
            {
                var n = all[i];
                sb.Append(n.skillId).Append(n.displayName).Append(Visible(n) ? 'v' : '-').Append(n.learned ? 'l' : '.')
                  .Append(n.canLearn ? '+' : '-').Append(n.category).Append(n.treeX).Append(',').Append(n.treeY).Append(';');
            }

            // Слоты не входят в узлы, но от них зависит разметка привязки: смена биндинга должна пересобрать разбор.
            sb.Append('#');
            var slots = feed.skillSlots;
            if (slots != null)
            {
                for (int i = 0; i < slots.Length; i++)
                    sb.Append(slots[i].slot).Append(':').Append(slots[i].skillId).Append(slots[i].displayName).Append(slots[i].code)
                      .Append(slots[i].known).Append(slots[i].bound).Append(slots[i].onCooldown ? 'c' : '.').Append(';');
            }

            return sb.ToString();
        }

        private void Rebuild(CnDataFeed feed)
        {
            var all = feed.skillNodes ?? new CnSkillNodeRow[0];
            var byId = new Dictionary<string, CnSkillNodeRow>(all.Length);
            var picked = new List<CnSkillNodeRow>(all.Length);
            int combat = 0;
            int social = 0;
            foreach (var node in all)
            {
                if (!Visible(node) || string.IsNullOrEmpty(node.skillId)) continue;
                byId[node.skillId] = node;
                int mode = Branch(node);
                if (mode == ModeSocial) social++;
                else combat++;
                if (mode == _mode) picked.Add(node);
            }

            if (_selected.Length > 0 && (!byId.TryGetValue(_selected, out var selected) || Branch(selected) != _mode))
                _selected = string.Empty;

            BuildTabs(combat, social);
            BuildRail(byId, feed.skillSlots);
            BuildGraph(picked, byId);
            BuildDetail(picked, byId, feed);
            if (picked.Count == 0)
            {
                _stageHint.text = "В этой ветке пока нет открытых навыков";
                _stageHint.AddToClassList("is-empty");
            }
            else
            {
                _stageHint.text = "Линии показывают известные предпосылки · Выберите навык для разбора";
                _stageHint.RemoveFromClassList("is-empty");
            }
        }

        // ------------------------------------------------------------------ вкладки

        private static int Branch(CnSkillNodeRow node) => node.category == SocialCategory ? ModeSocial : ModeCombat;

        private void BuildTabs(int combat, int social)
        {
            _tabs.Clear();
            _tabs.Add(Tab("Боевые  " + combat, ModeCombat));
            _tabs.Add(Tab("Социальные  " + social, ModeSocial));
            _tabs.Add(CnStyle.Box("cn-grow"));
            _tabs.Add(CnStyle.Label("ОТКРЫТЫЕ НАВЫКИ", "cn-atlas-kicker"));
        }

        private VisualElement Tab(string label, int mode)
        {
            return CnStyle.Waypoint(mode == ModeCombat ? "06" : "07", label, mode == _mode, () => SetMode(mode));
        }

        private void SetMode(int mode)
        {
            if (_mode == mode) return;
            _mode = mode;
            _selected = string.Empty;
            _signature = string.Empty;
            _swapPending = true;
            _scroll.scrollOffset = Vector2.zero;
            _det.scrollOffset = Vector2.zero;
        }

        private void Select(string skillId)
        {
            if (_selected == skillId) return;
            _selected = skillId;
            _signature = string.Empty;
            _swapPending = true;
            _revealSelected = true;
            _det.scrollOffset = Vector2.zero;
        }

        // ------------------------------------------------------------------ граф

        private void BuildGraph(List<CnSkillNodeRow> picked, Dictionary<string, CnSkillNodeRow> byId)
        {
            _edges.Clear();
            _graph.Clear();

            if (picked.Count == 0)
            {
                _graph.style.width = Length.Percent(100f);
                _graph.style.height = Length.Percent(100f);
                _graph.MarkDirtyRepaint();
                return;
            }

            var position = PlaceNodes(picked);
            float right = 0f, bottom = 0f;
            foreach (var p in position.Values)
            {
                right = Mathf.Max(right, p.x + NodeW);
                bottom = Mathf.Max(bottom, p.y + NodeH);
            }
            _graph.style.width = Mathf.Max(right + PadX, 240f);
            _graph.style.height = Mathf.Max(bottom + PadY, 160f);

            var nearby = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in picked)
            {
                if (node.prerequisites == null) continue;
                var to = position[node.skillId];

                foreach (string id in node.prerequisites)
                {
                    if (string.IsNullOrEmpty(id) || id == node.skillId || !position.TryGetValue(id, out var from)) continue;
                    bool focused = node.skillId == _selected || id == _selected;
                    if (focused) nearby.Add(node.skillId == _selected ? id : node.skillId);
                    _edges.Add(CreateEdge(from, to, byId[id].learned, focused));
                }
            }

            foreach (var row in picked)
            {
                var node = MakeNode(row, position[row.skillId], nearby.Contains(row.skillId));
                _graph.Add(node);
                if (_revealSelected && _selected == row.skillId)
                    node.schedule.Execute(() => { if (node.panel != null) _scroll.ScrollTo(node); });
            }

            _revealSelected = false;
            _graph.MarkDirtyRepaint();
        }

        private static Edge CreateEdge(Vector2 from, Vector2 to, bool learned, bool focused)
        {
            var half = new Vector2(NodeW, NodeH) * 0.5f;
            var delta = to - from;
            bool horizontal = Mathf.Approximately(delta.y, 0f);
            var direction = horizontal ? Vector2.right * Mathf.Sign(delta.x) : Vector2.up * Mathf.Sign(delta.y);
            var port = Vector2.Scale(direction, half);
            var start = from + half + port;
            var end = to + half - port;
            return new Edge
            {
                a = start,
                b = end,
                tangent = direction * Mathf.Clamp(Vector2.Distance(start, end) * 0.44f, 8f, 72f),
                on = learned,
                focused = focused
            };
        }

        private VisualElement MakeNode(CnSkillNodeRow n, Vector2 at, bool linked)
        {
            var node = new Button(() => Select(n.skillId));
            node.AddToClassList("cn-skg__node");
            node.style.left = at.x;
            node.style.top = at.y;
            node.style.width = NodeW;
            node.style.height = NodeH;

            node.AddToClassList(n.learned ? "is-learned" : "is-known");
            if (_selected == n.skillId) node.AddToClassList("is-sel");
            node.EnableInClassList("is-linked", linked);
            node.EnableInClassList("is-dim", _selected.Length > 0 && _selected != n.skillId && !linked);

            var name = CnStyle.Label(n.displayName, "cn-skg__title");
            name.enableRichText = false;
            name.pickingMode = PickingMode.Ignore;
            node.Add(name);
            var meta = CnStyle.Deco("cn-skg__node-meta");
            meta.Add(CnStyle.Label(n.learned ? "✓ Изучен" : n.canLearn ? "Можно изучить" : "Известен", "cn-skg__badge"));
            meta.Add(CnStyle.Box("cn-grow"));
            var type = CnStyle.Label(n.active ? "АКТ" : "ПАС", "cn-skg__type");
            type.EnableInClassList("is-on", n.active);
            meta.Add(type);
            node.Add(meta);

            if (n.learned && _ports.Count > 0)
            {
                var grip = CnStyle.Label("≡", "cn-skill-grip");
                grip.AddToClassList("cn-hit");
                grip.AddManipulator(new CnPortDrag(_root, _ports, n.displayName, port =>
                {
                    if (_actions == null || port.userData is not CnSkillSlotRow slot || slot.skillId == n.skillId) return;
                    SkillAction(_actions.BindSkillSlot(slot.slot, n.skillId, slot.code, n.displayName));
                }, () => Select(n.skillId)));
                node.Add(grip);
            }

            // Карточка узла (skill-graph.js nodeCard): имя, тип, стоимость, состояние изучения и чужая ветка.
            var card = CnTipCard.Make(n.displayName, n.active ? "активный" : "пассивный");
            card.Row("стоимость", n.learnXp > 0f ? n.learnXp.ToString("0") + " XP" : "—");
            card.Row("состояние", n.learned ? "выучен" : n.canLearn ? "можно изучить" : "предпосылки не выучены");
            card.Foot(n.learned ? "Нажмите для разбора или потяните ≡ в ячейку назначения" : "Нажмите для разбора");
            _tip?.Hover(node, () => card);
            return node;
        }

        private static Dictionary<string, Vector2> PlaceNodes(List<CnSkillNodeRow> picked)
        {
            picked.Sort((first, second) =>
            {
                int row = first.treeY.CompareTo(second.treeY);
                if (row != 0) return row;
                int col = first.treeX.CompareTo(second.treeX);
                return col != 0 ? col : string.CompareOrdinal(first.skillId, second.skillId);
            });

            int minX = int.MaxValue;
            foreach (var row in picked) minX = Mathf.Min(minX, row.treeX);
            int minY = picked[0].treeY;
            int rowY = minY;
            float height = PadY;
            float nextX = PadX;
            var positions = new Dictionary<string, Vector2>(picked.Count, StringComparer.Ordinal);
            foreach (var node in picked)
            {
                if (node.treeY != rowY)
                {
                    rowY = node.treeY;
                    height = Mathf.Max(height + NodeH + RowGapY, PadY + (rowY - minY) * Scale);
                    nextX = PadX;
                }
                float left = Mathf.Max(nextX, PadX + (node.treeX - minX) * Scale);
                positions[node.skillId] = new Vector2(left, height);
                nextX = left + NodeW + RowGapX;
            }
            return positions;
        }

        private void OnGenerate(MeshGenerationContext context)
        {
            if (_edges.Count == 0) return;

            var painter = context.painter2D;
            painter.lineCap = LineCap.Round;
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var edge in _edges)
                {
                    if (edge.focused != (pass == 1)) continue;
                    var tint = edge.focused ? CnStyle.AtlasBrass : edge.on ? CnStyle.Ice : new Color32(141, 167, 206, 255);
                    tint.a = edge.focused ? 0.95f : _selected.Length > 0 ? 0.17f : edge.on ? 0.65f : 0.36f;
                    painter.strokeColor = tint;
                    painter.lineWidth = edge.focused ? 2f : 1.2f;
                    painter.BeginPath();
                    painter.MoveTo(edge.a);
                    painter.BezierCurveTo(edge.a + edge.tangent, edge.b - edge.tangent, edge.b);
                    painter.Stroke();
                }
            }
        }

        // ------------------------------------------------------------------ разбор узла

        private void BuildDetail(List<CnSkillNodeRow> picked, Dictionary<string, CnSkillNodeRow> byId, CnDataFeed feed)
        {
            _det.Clear();
            _det.Add(CnStyle.Label("ДОСЬЕ НАВЫКА", "cn-atlas-kicker"));

            CnSkillNodeRow row = default;
            bool found = false;
            for (int i = 0; i < picked.Count; i++)
            {
                if (picked[i].skillId != _selected) continue;
                row = picked[i];
                found = true;
                break;
            }

            if (!found)
            {
                _det.Add(CnStyle.Label(picked.Count > 0 ? "ВЫБЕРИ УЗЕЛ" : "НЕЧЕГО ПОКАЗАТЬ", "cn-skg__det-hint"));
                _det.Add(CnStyle.Label(picked.Count > 0
                    ? "клик по узлу покажет состояние, цену изучения и предпосылки"
                    : "видимых навыков нет: знания о навыках открываются в игре, а не в этом окне",
                    "cn-skg__det-note"));
                return;
            }

            _det.Add(CnStyle.Label(row.displayName, "cn-skg__det-title"));

            var meta = CnStyle.Row("cn-skg__det-meta");
            meta.Add(CnStyle.Label(row.learned ? "ВЫУЧЕН" : "ИЗВЕСТЕН", "cn-skg__det-state"));
            meta.Add(CnStyle.Label(row.active ? "АКТИВНЫЙ" : "ПАССИВНЫЙ", "cn-skg__det-type"));
            _det.Add(meta);

            BuildActions(row, feed);

            DetailRow("КУЛДАУН", row.active ? row.cooldown.ToString("0.0") + " с" : "не применяется");
            DetailRow("ИЗУЧЕНИЕ", row.learnXp > 0f ? row.learnXp.ToString("0") + " XP" : "бесплатно");

            var requirements = new StringBuilder(48);
            if (row.requiredStrength > 0) requirements.Append("STR ур. ").Append(row.requiredStrength).Append("  ");
            if (row.requiredDexterity > 0) requirements.Append("DEX ур. ").Append(row.requiredDexterity).Append("  ");
            if (row.requiredIntelligence > 0) requirements.Append("INT ур. ").Append(row.requiredIntelligence);
            DetailRow("ТРЕБУЕТ", requirements.Length > 0 ? requirements.ToString().TrimEnd() : "нет");

            if (!string.IsNullOrEmpty(row.description))
                _det.Add(CnStyle.Label(row.description, "cn-skg__det-desc"));

            _det.Add(CnStyle.Label("ПРЕДПОСЫЛКИ", "cn-skg__det-sec"));
            if (row.prerequisites == null || row.prerequisites.Length == 0)
            {
                _det.Add(CnStyle.Label("нет", "cn-skg__det-v"));
            }
            else
            {
                for (int i = 0; i < row.prerequisites.Length; i++)
                {
                    string id = row.prerequisites[i];
                    if (string.IsNullOrEmpty(id) || !byId.TryGetValue(id, out var pre))
                    {
                        _det.Add(CnStyle.Label("Неизвестная предпосылка", "cn-skg__prereq"));
                        continue;
                    }

                    int branch = Branch(pre);
                    string label = (pre.learned ? "✓ " : "○ ") + pre.displayName;
                    if (branch != _mode) label += branch == ModeSocial ? " · Социальные" : " · Боевые";
                    var link = CnStyle.Control(label + "  ›", "cn-skg__prereq-action", () =>
                    {
                        SetMode(branch);
                        Select(pre.skillId);
                    });
                    _det.Add(link);
                }
            }

            _det.Add(CnStyle.Label(row.learned
                    ? "привязка локальная, как в окне персонажа: клик по слоту переназначает навык, повторный — снимает"
                    : "изучение идёт тем же серверным запросом, что и из окна персонажа (P)",
                "cn-skg__det-note"));
        }

        // ------------------------------------------------------------------ действия узла

        /// <summary>
        /// Действия узла. Набор ровно как в легаси SkillTreeWindow: «изучить» видна только когда выучка возможна,
        /// «забыть» и шесть слотов — только у выученного (L546-555). Ничего не выполняется без _actions.
        /// </summary>
        private void BuildActions(CnSkillNodeRow row, CnDataFeed feed)
        {
            var acts = CnStyle.Row("cn-skg__acts");

            if (row.learned)
            {
                var forget = CnStyle.Tag("забыть");
                forget.AddToClassList("is-first");
                forget.tooltip = null;
                _tip?.Hover(forget, () => CnTipCard.Make("ЗАБЫТЬ", row.displayName)
                    .Foot("слоты, где навык стоит, освободятся в игре"));
                forget.RegisterCallback<ClickEvent>(evt =>
                {
                    evt.StopPropagation();
                    SkillAction(_actions != null ? _actions.ForgetSkill(row.skillId, row.displayName) : default);
                });
                acts.Add(forget);
            }
            else if (row.canLearn)
            {
                var learn = CnStyle.Tag("изучить", row.learnXp > 0f ? row.learnXp.ToString("0") + " XP" : null);
                learn.AddToClassList("is-first");
                learn.tooltip = null;
                _tip?.Hover(learn, () => CnTipCard.Make("ИЗУЧИТЬ", row.displayName)
                    .Row("стоимость", row.learnXp > 0f ? row.learnXp.ToString("0") + " XP" : "—")
                    .Foot("запрос уйдёт на сервер тем же RPC, что из окна персонажа"));
                learn.RegisterCallback<ClickEvent>(evt =>
                {
                    evt.StopPropagation();
                    SkillAction(_actions != null ? _actions.LearnSkill(row.skillId, row.displayName) : default);
                });
                acts.Add(learn);
            }
            else
            {
                acts.Add(CnStyle.Label("предпосылки не выучены — изучение заперто", "cn-skg__blocked"));
            }

            // T-RCN01 P5: «Полевой ремонт» влияет на цену корпуса — бирка ведёт в секцию «Ремонт».
            if (_onOpenRepair != null && row.skillId == "social_pilot_repair")
            {
                var repair = CnStyle.Tag("ремонт");
                repair.tooltip = null;
                _tip?.Hover(repair, () => CnTipCard.Make("РЕМОНТ", row.displayName)
                    .Foot("корпус, цена со скидкой и ближайший док"));
                repair.RegisterCallback<ClickEvent>(evt =>
                {
                    evt.StopPropagation();
                    _onOpenRepair();
                    _report?.Invoke(CnActionResult.Ok("ремонт"));
                });
                acts.Add(repair);
            }

            if (acts.childCount > 0) _det.Add(acts);

        }

        private void BuildRail(Dictionary<string, CnSkillNodeRow> visible, CnSkillSlotRow[] slots)
        {
            _rail.Clear();
            _ports.Clear();
            _rail.Add(CnStyle.Label("НАЗНАЧЕНИЕ", "cn-instrument-kicker"));
            if (slots == null || slots.Length == 0)
            {
                _rail.Add(CnStyle.Label("Служба ввода недоступна", "cn-atlas-caption"));
                return;
            }
            visible.TryGetValue(_selected, out var selected);
            foreach (var slot in slots)
            {
                var port = SlotTag(slot, selected, _ports.Count == 0);
                port.userData = slot;
                _ports.Add(port);
                _rail.Add(port);
            }
        }

        /// <summary>
        /// Слот: занят этим навыком — повторный клик снимает; занят другим — показывает, кого заменит;
        /// перезарядка отмечается отдельно, потому что клиент отдаёт по слоту только флаг IsOnCooldown.
        /// </summary>
        private VisualElement SlotTag(CnSkillSlotRow slot, CnSkillNodeRow row, bool first)
        {
            bool mine = slot.bound && slot.skillId == row.skillId;
            bool taken = slot.bound && !mine;

            var tag = CnStyle.Control(string.Empty, "cn-quickport", () =>
            {
                if (!row.learned || _actions == null) return;
                SkillAction(mine ? _actions.UnbindSkillSlot(slot.slot, slot.code, row.displayName)
                    : _actions.BindSkillSlot(slot.slot, row.skillId, slot.code, row.displayName));
            });
            if (first) tag.AddToClassList("is-first");
            if (mine) tag.AddToClassList("is-on");
            if (taken) tag.AddToClassList("is-taken");
            if (mine && slot.onCooldown) tag.AddToClassList("is-cd");

            var caption = CnStyle.Label(slot.code, "cn-skg__bind-t");
            caption.style.color = mine ? CnStyle.Accent : taken ? CnStyle.Dim : CnStyle.Muted;
            tag.Add(caption);
            string occupant = !slot.bound ? "Свободно" : !slot.known || string.IsNullOrWhiteSpace(slot.displayName) ? "Занято" : slot.displayName;
            tag.Add(CnStyle.Label(occupant, "cn-quickport-name"));

            // Карточка слота (skills.js bindTip): занят этим навыком / другим / свободен — и что сделает клик.
            var slotCard = CnTipCard.Make(slot.code, mine ? "здесь: " + row.displayName :
                taken ? occupant : "свободен");
            if (mine && slot.onCooldown) slotCard.Row("состояние", "перезарядка");
            slotCard.Foot(!row.learned ? "Выберите изученный навык или перетащите его сюда за ≡" : mine ? "клик — снять привязку" : taken ? "клик — заменить" : "клик — привязать");
            tag.tooltip = null;
            _tip?.Hover(tag, () => slotCard);

            return tag;
        }

        /// <summary>Отчёт строкой «СЕЙЧАС» и пересборка разбора: состояние придёт снапшотом или биндингом.</summary>
        private void SkillAction(CnActionResult result)
        {
            if (result.message != null) _report?.Invoke(result);
            _signature = string.Empty;
        }

        private void DetailRow(string key, string value)
        {
            var row = CnStyle.Row("cn-skg__det-row");
            row.Add(CnStyle.Label(key, "cn-skg__det-k"));
            row.Add(CnStyle.Box("cn-grow"));
            row.Add(CnStyle.Label(value, "cn-skg__det-v"));
            _det.Add(row);
        }
    }
}
