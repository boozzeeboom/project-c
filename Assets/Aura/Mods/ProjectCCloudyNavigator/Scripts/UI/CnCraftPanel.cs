// Cloudy Navigator — окно «Крафт» (T-CN01): где скрафтить предмет, что я знаю, где ближайший стол.
// Попап только читает CnDataFeed (проекции) + клиентские реестры рецептов; игровые вызовы — только через
// CnActions (OpenCraftingStation / MarkCraftingStation). Экран крафта не дублируется: отсюда — диплинк к столу
// или метка на карте; сам крафт остаётся окном станции. Адаптивность — матрица состояний UX-дизайна:
// нет знания -> нет ИНТ -> станция далеко -> не хватает материалов -> можно.
using System;
using System.Collections.Generic;
using System.Text;
using ProjectC.Crafting;
using ProjectC.Items;
using ProjectCCloudyNavigator.Actions;
using ProjectCCloudyNavigator.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Поиск рецептов по выходу, статусы знаний/ИНТ/материалов, переходы к столам и карте.</summary>
    public sealed class CnCraftPanel
    {
        private readonly CnActions _actions;
        private readonly Action<CnActionResult> _onResult;
        private readonly CnTip _tip;
        private readonly CnMotion _motion;

        private readonly VisualElement _root;
        private readonly TextField _search;
        private readonly Button _knownToggle;
        private readonly Label _hint;
        private readonly VisualElement _stationChips;
        private string _stationFilter = string.Empty;
        private readonly VisualElement _rows;
        private readonly VisualElement _detail;

        private CnDataFeed _feed;
        private string _signature = string.Empty;
        private bool _swapPending; // T-UI22 S3: ручной поиск/выбор — Swap (паттерн CnQuestsPanel)
        private bool _knownOnly = true;
        private ItemData _selectedOutput;
        private string _selectedRecipeId = string.Empty;

        private Dictionary<ItemData, List<RecipeData>> _byOutput;
        private Dictionary<string, CraftingStationConfig> _cfgByRecipeId;
        private Dictionary<string, CraftingStationConfig> _cfgByTypeName;

        public CnCraftPanel(CnActions actions, Action<CnActionResult> onResult, CnTip tip, CnMotion motion)
        {
            _actions = actions;
            _onResult = onResult;
            _tip = tip;
            _motion = motion;

            _root = CnStyle.Box("cn-craft");

            var head = CnStyle.Row("cn-craft__head");
            _search = new TextField();
            _search.AddToClassList("cn-craft__search");
            _search.textEdition.placeholder = "Поиск: что скрафтить…";
            _search.RegisterValueChangedCallback(_ =>
            {
                _selectedOutput = null;
                _signature = string.Empty;
                _swapPending = true;
            });
            head.Add(_search);

            _knownToggle = CnStyle.Control("ТОЛЬКО ИЗВЕСТНЫЕ", "cn-craft__chip", () =>
            {
                _knownOnly = !_knownOnly;
                _signature = string.Empty;
                _swapPending = true;
            });
            head.Add(_knownToggle);
            _root.Add(head);

            _hint = CnStyle.Label(string.Empty, "cn-craft__hint");
            _root.Add(_hint);

            _stationChips = CnStyle.Row("cn-craft__stations");
            _root.Add(_stationChips);

            var cols = CnStyle.Row("cn-craft__cols");
            cols.style.alignItems = Align.Stretch;

            var list = new ScrollView(ScrollViewMode.Vertical);
            list.AddToClassList("cn-craft__list");
            list.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _rows = CnStyle.Box("cn-craft__rows");
            list.Add(_rows);
            cols.Add(list);

            // T-CN01 фикс: деталь — в скролле (без него блоки вариантов сжимались flex-shrink друг на друга)
            var detScroll = new ScrollView(ScrollViewMode.Vertical);
            detScroll.AddToClassList("cn-craft__detscroll");
            detScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _detail = CnStyle.Box("cn-craft__det");
            detScroll.Add(_detail);
            cols.Add(detScroll);

            _root.Add(cols);
        }

        public VisualElement Build() => _root;

        /// <summary>Открыть с фокусом на предмете (имя для поиска; из крафта — карточка предмета).</summary>
        public void Open(string focusItemName)
        {
            if (!string.IsNullOrEmpty(focusItemName))
            {
                _search.SetValueWithoutNotify(focusItemName);
                _selectedOutput = null;
                _knownOnly = false;
            }
            _signature = string.Empty;
        }

        public void Refresh(CnDataFeed feed)
        {
            _feed = feed;
            string sig = ComputeSignature(feed);
            if (sig == _signature) return;
            _signature = sig;

            // T-UI22 S3 (паттерн CnQuestsPanel): ручные поиск/фильтр/выбор — Swap-переход,
            // обновления данных под окном — без движения.
            if (_swapPending && _motion != null && _root.layout.width > 1f)
            {
                _swapPending = false;
                _motion.Swap(_root, () => Rebuild());
                return;
            }

            _swapPending = false;
            Rebuild();
        }

        private string ComputeSignature(CnDataFeed feed)
        {
            var sb = new StringBuilder();
            sb.Append(_search != null ? _search.value : string.Empty).Append('|')
              .Append(_knownOnly ? '1' : '0').Append('|')
              .Append(_stationFilter ?? string.Empty).Append('|')
              .Append(feed.knownRecipeCount).Append('|')
              .Append(feed.intelligenceTier).Append('|');
            if (feed.craftStations != null)
            {
                foreach (var s in feed.craftStations)
                    sb.Append(s.stationNetId).Append(':').Append(s.knownRecipes).Append(':').Append(s.inRadius ? 1 : 0).Append(';');
            }
            sb.Append('|');
            if (feed.bagItems != null)
            {
                int total = 0;
                foreach (var b in feed.bagItems) total += b.quantity;
                sb.Append(total);
            }
            return sb.ToString();
        }

        private void EnsureIndex()
        {
            if (_byOutput != null) return;
            _byOutput = new Dictionary<ItemData, List<RecipeData>>();
            _cfgByRecipeId = new Dictionary<string, CraftingStationConfig>();
            _cfgByTypeName = new Dictionary<string, CraftingStationConfig>();

            var all = RecipeClientRegistry.GetAllRecipes();
            if (all != null)
            {
                foreach (var r in all)
                {
                    if (r == null || r.Outputs == null || r.Outputs.Length == 0 || r.Outputs[0].item == null) continue;
                    var outItem = r.Outputs[0].item;
                    if (!_byOutput.TryGetValue(outItem, out var list))
                    {
                        list = new List<RecipeData>();
                        _byOutput[outItem] = list;
                    }
                    list.Add(r);
                }
            }

            var cfgs = Resources.LoadAll<CraftingStationConfig>("Crafting/Stations");
            foreach (var cfg in cfgs)
            {
                if (cfg == null) continue;
                string typeName = cfg.StationType.ToString();
                if (!_cfgByTypeName.ContainsKey(typeName)) _cfgByTypeName[typeName] = cfg;
                if (cfg.AllowedRecipes != null)
                {
                    foreach (var r in cfg.AllowedRecipes)
                    {
                        if (r != null && !string.IsNullOrEmpty(r.RecipeId) && !_cfgByRecipeId.ContainsKey(r.RecipeId))
                            _cfgByRecipeId[r.RecipeId] = cfg;
                    }
                }
            }
        }

        private bool IsKnown(RecipeData r)
            => r != null && _feed != null && _feed.knownRecipeIds != null && r.RecipeId != null && _feed.knownRecipeIds.Contains(r.RecipeId);

        private CraftingStationConfig ConfigOf(RecipeData r)
        {
            if (r == null || string.IsNullOrEmpty(r.RecipeId)) return null;
            return _cfgByRecipeId != null && _cfgByRecipeId.TryGetValue(r.RecipeId, out var cfg) ? cfg : null;
        }

        private CnCraftStationRow? NearestStation(CraftingStationConfig cfg)
        {
            if (cfg == null || _feed == null || _feed.craftStations == null) return null;
            string typeName = cfg.StationType.ToString();
            CnCraftStationRow? best = null;
            foreach (var s in _feed.craftStations)
            {
                if (s.stationType != typeName) continue;
                if (best == null) { best = s; continue; }
                if (s.inRadius && !best.Value.inRadius) { best = s; continue; }
                if (!s.inRadius && best.Value.inRadius) continue;
                if (s.distance >= 0f && (best.Value.distance < 0f || s.distance < best.Value.distance)) best = s;
            }
            return best;
        }

        private Dictionary<int, int> BagCounts()
        {
            var map = new Dictionary<int, int>();
            if (_feed == null || _feed.bagItems == null) return map;
            foreach (var b in _feed.bagItems)
                map[b.itemId] = (map.TryGetValue(b.itemId, out var c) ? c : 0) + b.quantity;
            return map;
        }

        private int BagHave(Dictionary<int, int> bag, RecipeIngredient ing)
        {
            var st = CraftingClientState.Instance;
            if (st == null) return 0;
            int have = 0;
            var accepted = new List<ItemData>();
            if (ing.item != null) accepted.Add(ing.item);
            if (ing.alternatives != null) accepted.AddRange(ing.alternatives);
            foreach (var a in accepted)
            {
                if (a == null) continue;
                int id = st.GetItemId(a);
                if (id > 0 && bag.TryGetValue(id, out var c)) have += c;
            }
            return have;
        }

        private void Rebuild()
        {
            EnsureIndex();
            _rows.Clear();

            _knownToggle.EnableInClassList("cn-craft__chip--on", _knownOnly);

            bool novice = _feed != null && _feed.knowledgeReady && _feed.knownRecipeCount == 0;
            if (_feed == null || !_feed.knowledgeReady)
            {
                _hint.style.display = DisplayStyle.Flex;
                _hint.text = "Загружаем знания…";
            }
            else if (novice)
            {
                _hint.style.display = DisplayStyle.Flex;
                _hint.text = "Сначала: 1) Игнатий у Миры — спроси про чертежи · 2) Рынок Примума (Обмен) — купи чертёж станции · 3) Жилы у Миры — сырьё (Sn/Pb/Al/Si/W, соль, вода).";
            }
            else
            {
                _hint.style.display = DisplayStyle.None;
            }

            string query = (_search.value ?? string.Empty).Trim().ToLowerInvariant();
            var groups = new List<KeyValuePair<ItemData, List<RecipeData>>>();
            foreach (var kv in _byOutput)
            {
                string nm = (kv.Key.itemName ?? kv.Key.name ?? string.Empty).ToLowerInvariant();
                if (query.Length > 0 && !nm.Contains(query)) continue;
                if (_knownOnly)
                {
                    bool any = false;
                    foreach (var r in kv.Value) if (IsKnown(r)) { any = true; break; }
                    if (!any) continue;
                }
                groups.Add(kv);
            }
            groups.Sort((a, b) => string.Compare(a.Key.itemName ?? a.Key.name, b.Key.itemName ?? b.Key.name, StringComparison.OrdinalIgnoreCase));

            // T-CN01 волна 2: чипы станций по типам из текущей выдачи + фильтр по типу
            var presentTypes = new List<string>();
            foreach (var kv in groups)
            {
                var c0 = kv.Value.Count > 0 ? ConfigOf(kv.Value[0]) : null;
                if (c0 != null && !presentTypes.Contains(c0.StationType.ToString())) presentTypes.Add(c0.StationType.ToString());
            }
            _stationChips.Clear();
            if (presentTypes.Count > 1)
            {
                _stationChips.style.display = DisplayStyle.Flex;
                BuildStationChip("Все", string.Empty);
                foreach (var tn in presentTypes) BuildStationChip(tn, tn);
            }
            else
            {
                _stationChips.style.display = DisplayStyle.None;
            }
            if (!string.IsNullOrEmpty(_stationFilter))
            {
                groups = groups.FindAll(kv =>
                {
                    var c0 = kv.Value.Count > 0 ? ConfigOf(kv.Value[0]) : null;
                    return c0 != null && c0.StationType.ToString() == _stationFilter;
                });
            }

            if (groups.Count == 0)
            {
                var empty = CnStyle.Label(
                    novice ? "Пока без чертежей список пуст — начни с шага 1 выше." : "Ничего не нашлось — измените запрос или отключите «только известные».",
                    "cn-craft__empty");
                _rows.Add(empty);
            }

            int shown = 0;
            foreach (var kv in groups)
            {
                if (shown >= 80) break;
                shown++;
                _rows.Add(BuildGroupRow(kv.Key, kv.Value));
            }
            if (groups.Count > shown)
            {
                _rows.Add(CnStyle.Label("+" + (groups.Count - shown) + " — уточните запрос", "cn-craft__more"));
            }

            BuildDetail();
        }

        private void BuildStationChip(string label, string typeName)
        {
            string glyph = string.Empty;
            if (!string.IsNullOrEmpty(typeName) && _cfgByTypeName != null && _cfgByTypeName.TryGetValue(typeName, out var c0))
                glyph = GlyphOf(c0);
            string text = string.IsNullOrEmpty(typeName) ? label : glyph + " " + label;
            var chip = CnStyle.Control(text, "cn-craft__chip" + (typeName == _stationFilter ? " cn-craft__chip--on" : string.Empty), () =>
            {
                _stationFilter = typeName;
                _signature = string.Empty;
                Rebuild();
            });
            _stationChips.Add(chip);
        }

        private VisualElement BuildGroupRow(ItemData output, List<RecipeData> recipes)
        {
            var row = CnStyle.Row("cn-craft-row");
            row.AddToClassList("cn-hit"); // T-UI22 S3: маркер от ПКМ-закрытия (см. CnMarketPanel)
            if (_selectedOutput == output) row.AddToClassList("cn-craft-row--sel");

            if (output.icon != null)
            {
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("cn-craft__icon");
                icon.style.backgroundImage = new StyleBackground(output.icon);
                row.Add(icon);
            }

            var texts = CnStyle.Box("cn-craft-row__texts");
            int known = 0;
            RecipeData best = null;
            int bestScore = -1;
            foreach (var r in recipes)
            {
                bool k = IsKnown(r);
                if (k) known++;
                int score = (k ? 4 : 0) + (_feed != null && _feed.intelligenceTier >= r.RequiredIntelligenceTier ? 2 : 0);
                var cfg0 = ConfigOf(r);
                var near0 = NearestStation(cfg0);
                if (near0 != null && near0.Value.inRadius) score += 1;
                if (score > bestScore || (score == bestScore && best != null && r.CraftSeconds < best.CraftSeconds))
                {
                    bestScore = score;
                    best = r;
                }
            }
            if (best == null && recipes.Count > 0) best = recipes[0];

            var nameLbl = CnStyle.Label(output.itemName ?? output.name, "cn-craft-row__name");
            texts.Add(nameLbl);

            string sub = known + "/" + recipes.Count + " известно";
            var bestCfg = ConfigOf(best);
            if (bestCfg != null)
                sub += " · " + GlyphOf(bestCfg) + " " + bestCfg.DisplayName;
            var subLbl = CnStyle.Label(sub, "cn-craft-row__sub");
            subLbl.AddToClassList(known > 0 ? "cn-craft__ok" : "cn-craft__dim");
            texts.Add(subLbl);
            row.Add(texts);

            // T-UI22 S3: карточка рецепта при наведении (те же данные, что в строке и детали)
            if (_tip != null)
            {
                var capOutput = output;
                var capKnown = known;
                var capCount = recipes.Count;
                var capBest = best;
                _tip.Hover(row, () =>
                {
                    var card = CnTipCard.Make(capOutput.itemName ?? capOutput.name, null, capOutput.icon)
                        .Row("чертежей известно", capKnown + " / " + capCount);
                    var cfg = ConfigOf(capBest);
                    if (cfg != null) card.Row("станция", cfg.DisplayName);
                    return card.Foot("клик — рецепты и станции ниже");
                });
            }

            var capturedOutput = output;
            var capturedRecipes = recipes;
            row.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                _selectedOutput = capturedOutput;
                _selectedRecipeId = BestRecipeId(capturedRecipes);
                _signature = string.Empty;
                _swapPending = true;
                Rebuild();
            });
            return row;
        }

        private string BestRecipeId(List<RecipeData> recipes)
        {
            RecipeData best = null;
            int bestScore = -1;
            foreach (var r in recipes)
            {
                int score = (IsKnown(r) ? 4 : 0) + (_feed != null && _feed.intelligenceTier >= r.RequiredIntelligenceTier ? 2 : 0);
                var near = NearestStation(ConfigOf(r));
                if (near != null && near.Value.inRadius) score += 1;
                if (score > bestScore || (score == bestScore && best != null && r.CraftSeconds < best.CraftSeconds))
                {
                    bestScore = score;
                    best = r;
                }
            }
            return best != null ? best.RecipeId : (recipes.Count > 0 ? recipes[0].RecipeId : string.Empty);
        }

        private static string GlyphOf(CraftingStationConfig cfg)
        {
            if (cfg == null) return "CT";
            return cfg.StationType switch
            {
                StationType.Shipyard => "SY",
                StationType.Forge => "WA",
                StationType.Loom => "AB",
                StationType.Alchemy => "TL",
                StationType.CompanionBench => "CB",
                StationType.Crusher => "CR",
                StationType.Smelter => "SM",
                StationType.FormingPress => "PR",
                StationType.Lathe => "LT",
                StationType.Wiremill => "WM",
                StationType.Assembler => "AS",
                StationType.ChemicalReactor => "RX",
                _ => "CT",
            };
        }

        private void BuildDetail()
        {
            _detail.Clear();
            if (_selectedOutput == null)
            {
                _detail.Add(CnStyle.Label("Выберите предмет слева — подскажу, где скрафтить.", "cn-craft__det-hint"));
                return;
            }

            var head = CnStyle.Row("cn-craft-det__head");
            if (_selectedOutput.icon != null)
            {
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("cn-craft-det__icon");
                icon.style.backgroundImage = new StyleBackground(_selectedOutput.icon);
                head.Add(icon);
            }
            int knownCount = 0;
            var recipes = _byOutput != null && _byOutput.TryGetValue(_selectedOutput, out var list) ? list : new List<RecipeData>();
            foreach (var r in recipes) if (IsKnown(r)) knownCount++;
            var titleBox = CnStyle.Box("cn-craft-det__titles");
            titleBox.Add(CnStyle.Label(_selectedOutput.itemName ?? _selectedOutput.name, "cn-craft-det__title"));
            titleBox.Add(CnStyle.Label(knownCount + "/" + recipes.Count + " известно", "cn-craft-row__sub"));
            head.Add(titleBox);
            _detail.Add(head);

            var bag = BagCounts();
            foreach (var r in recipes)
                _detail.Add(BuildRecipeBlock(r, bag));
        }

        private VisualElement BuildRecipeBlock(RecipeData r, Dictionary<int, int> bag)
        {
            var block = CnStyle.Box("cn-craft-rec");
            bool selected = !string.IsNullOrEmpty(_selectedRecipeId) && _selectedRecipeId == r.RecipeId;
            if (selected) block.AddToClassList("cn-craft-rec--sel");

            bool known = IsKnown(r);
            bool intOk = _feed != null && _feed.intelligenceTier >= r.RequiredIntelligenceTier;
            var cfg = ConfigOf(r);
            var nearest = NearestStation(cfg);

            block.style.flexShrink = 0;
            var titleLbl = CnStyle.Label(
                (r.DisplayName ?? r.RecipeId) + (cfg != null ? " · " + GlyphOf(cfg) + " " + cfg.DisplayName : string.Empty),
                "cn-craft-rec__title");
            block.Add(titleLbl);

            // Станция
            string stationText;
            if (cfg == null) stationText = "станция не определена";
            else if (nearest == null) stationText = GlyphOf(cfg) + " · " + cfg.DisplayName + " · в этой зоне нет";
            else if (nearest.Value.inRadius) stationText = GlyphOf(cfg) + " · " + cfg.DisplayName + " · ты рядом";
            else stationText = GlyphOf(cfg) + " · " + cfg.DisplayName + " · в " + Mathf.RoundToInt(Mathf.Max(0f, nearest.Value.distance)) + " м";
            AddStatusRow(block, "Станция", stationText, nearest != null && nearest.Value.inRadius ? "cn-craft__ok" : null);

            // Знание
            string knowText;
            string knowClass = null;
            if (known)
            {
                knowText = "известно";
                knowClass = "cn-craft__ok";
            }
            else if (r.KnowledgeUnlockItem != null)
            {
                var bp = r.KnowledgeUnlockItem;
                bool inBag = false;
                var st = CraftingClientState.Instance;
                if (st != null)
                {
                    int bpId = st.GetItemId(bp);
                    if (bpId > 0 && bag.TryGetValue(bpId, out var c) && c > 0) inBag = true;
                }
                if (inBag) knowText = "чертёж у тебя — подбери его, станция откроется";
                else if (cfg != null && cfg.StationType == StationType.Crusher)
                    knowText = "чертёж «" + bp.itemName + "»: рынок Примума (" + bp.basePrice + " CR) или Игнатий за испытание";
                else
                    knowText = "чертёж «" + bp.itemName + "»: рынок Примума (" + bp.basePrice + " CR)";
                knowClass = "cn-craft__warn";
            }
            else if (!string.IsNullOrEmpty(r.KnowledgeUnlockDescription))
            {
                knowText = r.KnowledgeUnlockDescription;
                knowClass = "cn-craft__warn";
            }
            else
            {
                knowText = "чертежа пока не выдаётся";
                knowClass = "cn-craft__dim";
            }
            AddStatusRow(block, "Знание", knowText, knowClass);

            // ИНТ
            string intText = "нужен T" + r.RequiredIntelligenceTier + "+ · у тебя T" + (_feed != null ? _feed.intelligenceTier : 0);
            AddStatusRow(block, "ИНТ", intText, intOk ? "cn-craft__ok" : "cn-craft__bad");

            // В рюкзаке (нехватка поимённо, до 3)
            var missing = new List<string>();
            int missingTotal = 0;
            if (r.Ingredients != null)
            {
                foreach (var ing in r.Ingredients)
                {
                    int have = BagHave(bag, ing);
                    int need = Mathf.Max(0, ing.quantity);
                    if (have < need)
                    {
                        missingTotal++;
                        if (missing.Count < 3 && ing.item != null)
                            missing.Add((ing.item.itemName ?? ing.item.name) + " ×" + (need - have));
                    }
                }
            }
            string bagText;
            string bagClass = null;
            if (missingTotal == 0) { bagText = "хватает"; bagClass = "cn-craft__ok"; }
            else
            {
                bagText = "не хватает: " + string.Join(", ", missing) + (missingTotal > 3 ? " …" : string.Empty);
                bagClass = "cn-craft__warn";
            }
            AddStatusRow(block, "В рюкзаке", bagText, bagClass);

            // Действия по приоритету: нет знания -> нет ИНТ -> далеко -> можно
            var acts = CnStyle.Row("cn-craft-rec__acts");
            if (known && intOk && nearest != null)
            {
                var stRow = nearest.Value;
                var capturedRecipe = r;
                var capturedStation = stRow;
                if (stRow.inRadius)
                {
                    acts.Add(Tag("ОТКРЫТЬ СТОЛ", stRow.glyph, "cn-tag--brass", null,
                        () => _actions.OpenCraftingStation(capturedStation.stationNetId, capturedRecipe.RecipeId)));
                }
                else
                {
                    acts.Add(Tag("МЕТКА", Mathf.RoundToInt(Mathf.Max(0f, stRow.distance)) + " м", null, null,
                        () => _actions.MarkCraftingStation(capturedStation.stationNetId)));
                }
            }
            // T-CN01 волна 2: поставить рецепт целью в ленту главного окна
            {
                var capturedRecipe2 = r;
                string glyphVal = cfg != null ? GlyphOf(cfg) : null;
                acts.Add(Tag("ЦЕЛЬ", glyphVal, null, null, () =>
                {
                    if (_feed != null) _feed.CraftTargetRecipeId = capturedRecipe2.RecipeId;
                    return CnActionResult.Ok("цель: " + (capturedRecipe2.DisplayName ?? capturedRecipe2.RecipeId));
                }));
            }
            if (acts.childCount > 0) block.Add(acts);

            var capturedR = r;
            block.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                _selectedRecipeId = capturedR.RecipeId;
                _signature = string.Empty;
                Rebuild();
            });
            return block;
        }

        private static void AddStatusRow(VisualElement parent, string label, string value, string valueClass)
        {
            var row = CnStyle.Row("cn-craft-status");
            row.Add(CnStyle.Label(label, "cn-craft-status__k"));
            var v = CnStyle.Label(value ?? string.Empty, "cn-craft-status__v");
            if (!string.IsNullOrEmpty(valueClass)) v.AddToClassList(valueClass);
            row.Add(v);
            parent.Add(row);
        }

        /// <summary>Бирка действия (T-UI22 S3: общая фабрика CnStyle.TagAction).</summary>
        private VisualElement Tag(string verb, string value, string modifier, string disabled, Func<CnActionResult> run)
            => CnStyle.TagAction(_tip, verb, value, modifier, disabled, run, _onResult, () => _signature = string.Empty);
    }
}
