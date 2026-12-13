using System;
using System.Text;
using ProjectCCloudyNavigator.Actions;
using ProjectCCloudyNavigator.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Репутация фракций и отношение людей: список с значениями, тирами и шкалами.
    /// T-KNFACT01: третья вкладка «Заводы» — подгруппа знаний о заводах VEIL (координаты + метка на карте).</summary>
    public sealed class CnRelPanel
    {
        private readonly VisualElement _root;
        private readonly Label _factionCount;
        private readonly CnTip _tip;
        private readonly CnMotion _motion; // T-UI22 S3
        private bool _swapPending; // ручная смена вкладки — Swap
        private readonly CnRelGraphView _graph;
        private readonly Button _tabGraph;
        private readonly Button _tabLists;
        private readonly Button _tabFactories; // T-KNFACT01
        private readonly VisualElement _body;
        private readonly VisualElement _lists;
        private readonly VisualElement _factoriesRoot; // T-KNFACT01
        private readonly VisualElement _factoriesList; // T-KNFACT01
        private readonly CnActions _actions; // T-KNFACT01: диплинк «НА КАРТЕ»
        private readonly Action<CnActionResult> _onResult; // T-KNFACT01
        private readonly Label _npcCount;
        private readonly VisualElement _factions;
        private readonly VisualElement _npcs;

        private string _signature = string.Empty;
        private int _mode; // T-KNFACT01: 0 граф, 1 репутация, 2 заводы (был bool GraphActive)
        public bool GraphActive => _mode == 0;

        public CnRelPanel(CnTip tip, CnActions actions = null, Action<CnActionResult> onResult = null, CnMotion motion = null)
        {
            _tip = tip;
            _actions = actions;
            _onResult = onResult;
            _motion = motion; // T-UI22 S3: раньше у атласа motion не было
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

            // T-KNFACT01: корень вкладки заводов (список в скролле, как у фракций/людей)
            _factoriesRoot = CnStyle.Box("cn-relp__factories");
            _factoriesList = CnStyle.Box("cn-relp__rows");
            _factoriesRoot.Add(Wrap(_factoriesList));

            var tabs = CnStyle.Row("cn-relp__tabs");
            _tabGraph = CnStyle.Waypoint("01", "Карта связей", true, () => SetMode(0));
            _tabLists = CnStyle.Waypoint("02", "Репутация", false, () => SetMode(1));
            _tabFactories = CnStyle.Waypoint("03", "Заводы", false, () => SetMode(2)); // T-KNFACT01
            tabs.Add(_tabGraph);
            tabs.Add(_tabLists);
            tabs.Add(_tabFactories);

            _graph = new CnRelGraphView(tip);

            _body = CnStyle.Box("cn-relp__body");

            _root.Add(tabs);
            _root.Add(_body);

            SetMode(0);
        }

        /// <summary>Вкладка графа, списков репутации или заводов. Граф — главный вид, списки — справка по числам.</summary>
        private void SetMode(int mode)
        {
            if (_mode == mode && _body.childCount > 0) return;
            _mode = mode;
            _tip?.Hide();
            _body.Clear();
            _body.Add(mode == 0 ? _graph.Root : mode == 1 ? _lists : _factoriesRoot);
            _tabGraph.EnableInClassList("is-on", mode == 0);
            _tabLists.EnableInClassList("is-on", mode == 1);
            _tabFactories.EnableInClassList("is-on", mode == 2);
            _signature = string.Empty; // T-KNFACT01: перестройка списка при входе на вкладку
            _swapPending = true; // T-UI22 S3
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

            string signature = Signature(feed) + "|" + _mode;
            if (signature == _signature) return;
            _signature = signature;

            // T-UI22 S3 (паттерн CnQuestsPanel): ручная вкладка — Swap списков;
            // граф выше идёт своим Refresh без этой ветки (трассировка уже анимирована).
            if (_swapPending && _motion != null && _root.layout.width > 1f)
            {
                _swapPending = false;
                _motion.Swap(_root, () => RefreshLists(feed));
                return;
            }

            _swapPending = false;
            RefreshLists(feed);
        }

        private void RefreshLists(CnDataFeed feed)
        {
            // T-KNFACT01: вкладка заводов (дистанция в сигнатуре — с запасом: пересборка не чаще,
            // чем игрок пролетает 250 м, чтобы видеть живые числа без дёргания списка).
            if (_mode == 2)
            {
                RefreshFactories(feed);
                return;
            }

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

            // T-KNFACT01: заводы — id + имя + корзина дистанции (250 м).
            sb.Append('#');
            var factories = feed.factories;
            if (factories != null)
            {
                for (int i = 0; i < factories.Length; i++)
                {
                    int distBucket = factories[i].distance < 0f ? -1 : (int)(factories[i].distance / 250f);
                    sb.Append(factories[i].factoryId).Append(':').Append(factories[i].displayName).Append(':').Append(distBucket).Append(';');
                }
            }

            return sb.ToString();
        }

        // ------------------------------------------------------------------ T-KNFACT01: заводы VEIL

        private void RefreshFactories(CnDataFeed feed)
        {
            _factoriesList.Clear();
            var factories = feed.factories ?? new CnFactoryRow[0];
            if (factories.Length == 0)
            {
                _factoriesList.Add(CnStyle.Label("нет известных заводов — подлетайте ближе к заводам VEIL в низинах, знание запишется само", "cn-relp__empty"));
                return;
            }

            for (int i = 0; i < factories.Length; i++) _factoriesList.Add(FactoryRow(factories[i], i == 0));
        }

        private static string FormatFactoryDistance(float distance)
        {
            if (distance < 0f) return "—";
            if (distance < 1000f) return distance.ToString("0") + " м";
            return (distance / 1000f).ToString("0.0") + " км";
        }

        /// <summary>Завод: глиф+имя, дистанция, карточка и диплинк «НА КАРТЕ» (метка + фокус карты M).</summary>
        private VisualElement FactoryRow(CnFactoryRow factory, bool first)
        {
            var row = CnStyle.Box("cn-relp__row");
            if (first) row.AddToClassList("is-first");

            var top = CnStyle.Row("cn-relp__top");
            top.Add(CnStyle.Label("▣ " + factory.glyph + "  " + factory.displayName, "cn-rep__name"));
            top.Add(CnStyle.Label(FormatFactoryDistance(factory.distance), "cn-rep__val"));
            row.Add(top);

            string variantLabel = ProjectC.World.VeilFactory.VeilFactoryWorldSpawner.VariantLabel(factory.variant);
            row.AddText(CnStyle.Dim, variantLabel + " · знание о координатах", 12);

            var card = CnTipCard.Make(factory.displayName, FormatFactoryDistance(factory.distance));
            card.Row("вариант", variantLabel);
            card.Row("дистанция", FormatFactoryDistance(factory.distance));
            card.Foot("Кнопка ниже поставит метку на карте (M). Знание можно также получить у NPC.");
            _tip?.Hover(row, () => card);

            if (_actions != null)
            {
                var btnRow = CnStyle.Row(string.Empty);
                btnRow.style.marginTop = 6;
                string factoryId = factory.factoryId;
                var mapBtn = CnStyle.Control("НА КАРТЕ", string.Empty, () =>
                {
                    var result = _actions.MarkVeilFactory(factoryId);
                    _onResult?.Invoke(result);
                    _signature = string.Empty;
                });
                btnRow.Add(mapBtn);
                row.Add(btnRow);
            }
            return row;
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
