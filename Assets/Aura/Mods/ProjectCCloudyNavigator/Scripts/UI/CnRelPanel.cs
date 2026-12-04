using System.Text;
using ProjectCCloudyNavigator.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Репутация фракций и отношение людей: список с значениями, тирами и шкалами.</summary>
    public sealed class CnRelPanel
    {
        private readonly VisualElement _root;
        private readonly Label _factionCount;
        private readonly CnTip _tip;
        private readonly CnRelGraphView _graph;
        private readonly Button _tabGraph;
        private readonly Button _tabLists;
        private readonly VisualElement _body;
        private readonly VisualElement _lists;
        private readonly Label _npcCount;
        private readonly VisualElement _factions;
        private readonly VisualElement _npcs;

        private string _signature = string.Empty;
        public bool GraphActive { get; private set; }

        public CnRelPanel(CnTip tip)
        {
            _tip = tip;
            _root = CnStyle.Box("cn-relp");

            var head = CnStyle.Row("cn-relp__head");
            head.Add(CnStyle.Label("ШКАЛЫ ОТНОШЕНИЙ", "cn-relp__title"));
            head.Add(CnStyle.Label("Фракции −100…+100 · Люди −100…+200", "cn-relp__note"));
            head.Add(CnStyle.Box("cn-grow"));
            _factionCount = CnStyle.Label(string.Empty, "cn-relp__count");
            head.Add(_factionCount);

            var cols = CnStyle.Row("cn-relp__cols");
            cols.style.alignItems = Align.Stretch;

            var left = CnStyle.Box("cn-relp__col");
            var leftHead = CnStyle.Row("cn-relp__colhead");
            leftHead.Add(CnStyle.Label("ФРАКЦИИ", "cn-relp__colt"));
            left.Add(leftHead);
            _factions = CnStyle.Box("cn-relp__rows");
            left.Add(Wrap(_factions));
            cols.Add(left);

            var right = CnStyle.Box("cn-relp__col");
            right.AddToClassList("cn-relp__col--alt");
            var rightHead = CnStyle.Row("cn-relp__colhead");
            rightHead.Add(CnStyle.Label("ЛЮДИ", "cn-relp__colt"));
            _npcCount = CnStyle.Label(string.Empty, "cn-relp__coln");
            rightHead.Add(_npcCount);
            right.Add(rightHead);
            _npcs = CnStyle.Box("cn-relp__rows");
            right.Add(Wrap(_npcs));
            cols.Add(right);

            _lists = CnStyle.Box("cn-relp__lists");
            _lists.Add(head);
            _lists.Add(cols);

            var tabs = CnStyle.Row("cn-relp__tabs");
            _tabGraph = CnStyle.Waypoint("01", "Карта связей", true, () => SetMode(true));
            _tabLists = CnStyle.Waypoint("02", "Репутация", false, () => SetMode(false));
            tabs.Add(_tabGraph);
            tabs.Add(_tabLists);

            _graph = new CnRelGraphView(tip);

            _body = CnStyle.Box("cn-relp__body");

            _root.Add(tabs);
            _root.Add(_body);

            SetMode(true);
        }

        /// <summary>Вкладка графа или списков. Граф — главный вид, списки остаются справкой по числам.</summary>
        private void SetMode(bool graph)
        {
            if (GraphActive == graph && _body.childCount > 0) return;
            GraphActive = graph;
            _tip?.Hide();
            _body.Clear();
            _body.Add(graph ? _graph.Root : _lists);
            _tabGraph.EnableInClassList("is-on", graph);
            _tabLists.EnableInClassList("is-on", !graph);
        }

        public VisualElement Build() => _root;

        public void Open() => _signature = string.Empty;

        public void TickTrace(float delta, bool reduced) { if (GraphActive) _graph.TickTrace(delta, reduced); }

        public void Refresh(CnDataFeed feed)
        {
            if (feed == null) return;

            if (GraphActive)
            {
                _graph.Refresh(feed);
                return;
            }

            string signature = Signature(feed);
            if (signature == _signature) return;
            _signature = signature;

            var factions = feed.factions ?? new CnFactionRow[0];
            var npcs = feed.npcs ?? new CnNpcRow[0];

            _factionCount.text = factions.Length > 0 ? factions.Length.ToString() : string.Empty;
            _npcCount.text = npcs.Length > 0 ? npcs.Length.ToString() : string.Empty;

            _factions.Clear();
            if (factions.Length == 0)
            {
                _factions.Add(CnStyle.Label("нет известных фракций", "cn-relp__empty"));
            }
            else
            {
                for (int i = 0; i < factions.Length; i++) _factions.Add(FactionRow(factions[i], i == 0));
            }

            _npcs.Clear();
            if (npcs.Length == 0)
            {
                _npcs.Add(CnStyle.Label("нет известных людей", "cn-relp__empty"));
            }
            else
            {
                for (int i = 0; i < npcs.Length; i++) _npcs.Add(NpcRow(npcs[i], i == 0));
            }
        }

        private static string Signature(CnDataFeed feed)
        {
            var sb = new StringBuilder(128);

            var factions = feed.factions;
            if (factions != null)
            {
                for (int i = 0; i < factions.Length; i++)
                    sb.Append(factions[i].wireId).Append(':').Append(factions[i].displayName).Append(':').Append(factions[i].value).Append(':').Append(factions[i].tier).Append(';');
            }

            sb.Append('#');

            var npcs = feed.npcs;
            if (npcs != null)
            {
                for (int i = 0; i < npcs.Length; i++)
                    sb.Append(npcs[i].npcId).Append(':').Append(npcs[i].displayName).Append(':').Append(npcs[i].value).Append(';');
            }

            return sb.ToString();
        }

        private static ScrollView Wrap(VisualElement content)
        {
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("cn-relp__scroll");
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.Add(content);
            return scroll;
        }

        // ------------------------------------------------------------------ строки

        /// <summary>Фракция: имя, тир и шкала от центра −100…+100.</summary>
        private VisualElement FactionRow(CnFactionRow faction, bool first)
        {
            var row = CnStyle.Box("cn-relp__row");
            if (first) row.AddToClassList("is-first");

            var top = CnStyle.Row("cn-relp__top");
            top.Add(CnStyle.Label(faction.displayName, "cn-rep__name"));

            var tier = CnStyle.Label(faction.hasTiers ? faction.tier : "тиры не заданы", "cn-rep__tier");
            tier.style.color = faction.hasTiers ? faction.tierColor : CnStyle.Dim;
            top.Add(tier);

            top.Add(CnStyle.Label((faction.value > 0 ? "+" : string.Empty) + faction.value, "cn-rep__val"));
            row.Add(top);

            var bar = CnStyle.Box("cn-relp__bar");
            CnStyle.Fill(bar, CnStyle.VeilEdge, 0.45f);

            var mid = CnStyle.Deco("cn-relp__mid");
            bar.Add(mid);

            float v = Mathf.Clamp(faction.value, -100f, 100f) / 100f;
            var fill = CnStyle.Deco("cn-rep__fill");
            fill.style.left = Length.Percent(v >= 0f ? 50f : 50f + v * 50f);
            fill.style.width = Length.Percent(Mathf.Abs(v) * 50f);
            fill.style.backgroundColor = faction.hasTiers ? faction.tierColor : CnStyle.Muted;
            bar.Add(fill);
            row.Add(bar);

            // Карточка фракции: значение и диапазон отображения (−100…+100, решение №5), без выдуманных тиров.
            var card = CnTipCard.Make(faction.displayName, faction.value + " · −100…+100");
            card.Row("диапазон", "−100…+100");
            card.Foot(faction.hasTiers ? "тир из ассетов фракции" : "тиры не заданы в ассетах");
            _tip?.Hover(row, () => card);
            return row;
        }

        /// <summary>
        /// Человек: значение отношения −100…+200. Шкала трёхзонная, ноль на трети — так же, как считается
        /// серверное отношение (03 §4), без своих порогов и подписей.
        /// </summary>
        private VisualElement NpcRow(CnNpcRow npc, bool first)
        {
            var row = CnStyle.Box("cn-relp__row");
            if (first) row.AddToClassList("is-first");

            var top = CnStyle.Row("cn-relp__top");
            top.Add(CnStyle.Label(string.IsNullOrEmpty(npc.displayName) ? npc.npcId : npc.displayName, "cn-rep__name"));

            var value = CnStyle.Label((npc.value > 0 ? "+" : string.Empty) + npc.value, "cn-rep__val");
            value.style.color = npc.value < 0 ? CnStyle.DangerInk : npc.value > 0 ? CnStyle.Accent : CnStyle.Ink;
            top.Add(value);
            row.Add(top);

            var bar = CnStyle.Box("cn-relp__bar");
            CnStyle.Fill(bar, CnStyle.VeilEdge, 0.45f);

            var mid = CnStyle.Deco("cn-relp__mid");
            mid.AddToClassList("cn-relp__mid--zero");
            bar.Add(mid);

            const float zero = 100f / 300f;   // 0 отношения на шкале −100…+200
            float pct = Mathf.Clamp((npc.value + 100f) / 300f, 0f, 1f);

            var fill = CnStyle.Deco("cn-rep__fill");
            fill.style.left = Length.Percent(Mathf.Min(zero, pct) * 100f);
            fill.style.width = Length.Percent(Mathf.Abs(pct - zero) * 100f);
            fill.style.backgroundColor = npc.value < 0 ? CnStyle.DangerLine : CnStyle.Accent;
            bar.Add(fill);
            row.Add(bar);

            // Карточка человека: NPC attitude остаётся −100…+200 — диапазон игры, не мода.
            var card = CnTipCard.Make(string.IsNullOrEmpty(npc.displayName) ? npc.npcId : npc.displayName,
                (npc.value > 0 ? "+" : string.Empty) + npc.value);
            card.Row("диапазон", "−100…+200");
            card.Foot("отношение NPC");
            _tip?.Hover(row, () => card);
            return row;
        }
    }
}
