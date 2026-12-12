// Cloudy Navigator — окно «Рынок» (T-MCN01 P4): контекст зона-рынка без открытия окна маркета.
// Читает только CnDataFeed (проекции P3): товары зоны из снимка, контракты текущей зоны,
// последний NPC-торговец из удержанного снимка диалога (standing — только там, где он есть в данных;
// зона-рынку фракция/скидка не выдумываются, см. docs/UI/market-window-CN/01).
// Игровые вызовы — только через CnActions (OpenMarket/OpenMarketAtContract/MarkMarket/контракты)
// и CnDialogPanel.TalkToNpc; сам трейд остаётся окном маркета/диалогом (паттерн T-CN01).
using System;
using System.Collections.Generic;
using System.Text;
using ProjectC.Quests;
using ProjectC.Trade;
using ProjectCCloudyNavigator.Actions;
using ProjectCCloudyNavigator.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Цены зоны · склад · контракты здесь · последний торговец · диплинки в окно маркета.</summary>
    public sealed class CnMarketPanel
    {
        private const int MaxRows = 60;
        private const int MaxMerchantLines = 8;

        private readonly CnActions _actions;
        private readonly Action<CnActionResult> _onResult;
        private readonly CnTip _tip;
        private readonly Action<string> _focusQuest;

        private readonly VisualElement _root;
        private readonly Label _status;
        private readonly Label _credits;
        private readonly Label _faction; // T-MCN02 P11
        private readonly TextField _search;
        private readonly VisualElement _rows;
        private readonly VisualElement _detail;

        private CnDataFeed _feed;
        private string _signature = string.Empty;
        private string _selectedKind = string.Empty; // "item" | "contract"
        private string _selectedId = string.Empty;

        public CnMarketPanel(CnActions actions, Action<CnActionResult> onResult, CnTip tip, CnMotion motion,
            Action<string> focusQuest = null)
        {
            _actions = actions;
            _onResult = onResult;
            _tip = tip;
            _focusQuest = focusQuest;

            _root = CnStyle.Box("cn-market");

            var statusRow = CnStyle.Row("cn-market__statusrow");
            _status = CnStyle.Label(string.Empty, "cn-market__status");
            statusRow.Add(_status);
            statusRow.Add(CnStyle.Box("cn-grow"));
            _credits = CnStyle.Label(string.Empty, "cn-market__credits");
            statusRow.Add(_credits);
            _root.Add(statusRow);

            _faction = CnStyle.Label(string.Empty, "cn-market__faction");
            _faction.style.display = DisplayStyle.None;
            _root.Add(_faction);

            var head = CnStyle.Row("cn-market__head");
            _search = new TextField();
            _search.AddToClassList("cn-market__search");
            _search.textEdition.placeholder = "Поиск: товар, контракт…";
            _search.RegisterValueChangedCallback(_ =>
            {
                _selectedKind = string.Empty;
                _selectedId = string.Empty;
                _signature = string.Empty;
            });
            head.Add(_search);
            _root.Add(head);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("cn-market__scroll");
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _rows = CnStyle.Box("cn-market__rows");
            scroll.Add(_rows);
            _root.Add(scroll);

            var detScroll = new ScrollView(ScrollViewMode.Vertical);
            detScroll.AddToClassList("cn-market__detscroll");
            detScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _detail = CnStyle.Box("cn-market__det");
            detScroll.Add(_detail);
            _root.Add(detScroll);
        }

        public VisualElement Build() => _root;

        /// <summary>Открыть с фокусом на товаре (строка поиска; из окна маркета — выбранный товар).</summary>
        public void Open(string focusItemName)
        {
            if (!string.IsNullOrEmpty(focusItemName))
            {
                _search.SetValueWithoutNotify(focusItemName);
                _selectedKind = string.Empty;
                _selectedId = string.Empty;
            }
            _signature = string.Empty;
            // T-MCN01 P3: снимок зоны без открытия окна маркета (результат молча — секция открывается
            // и вне зоны, статус ниже честно это покажет).
            _actions.SubscribeMarketHere();
            _actions.RequestContractsHere();
        }

        public void Refresh(CnDataFeed feed)
        {
            _feed = feed;
            string sig = ComputeSignature(feed);
            if (sig == _signature) return;
            _signature = sig;
            Rebuild();
        }

        private string ComputeSignature(CnDataFeed feed)
        {
            var sb = new StringBuilder();
            sb.Append(_search != null ? _search.value : string.Empty).Append('|')
              .Append(_actions.Zone.label ?? string.Empty).Append('|')
              .Append(_selectedKind).Append(':').Append(_selectedId).Append('|')
              .Append(feed != null && feed.hasCredits ? feed.credits.ToString("0") : "-").Append('|')
              .Append(feed != null && feed.hasMarketSnapshot ? feed.marketVersion.ToString() : "-").Append('|')
              .Append(feed != null ? feed.marketFactionWireId.ToString() : "0").Append(':')
              .Append(feed != null ? Mathf.RoundToInt(feed.marketFactionReputation).ToString() : "0")
              .Append(':').Append(feed != null ? feed.marketFactionDiscountPercent.ToString() : "0").Append('|')
              .Append(feed != null ? feed.marketItems.Length : 0).Append('|');
            if (feed != null && feed.contracts != null)
            {
                foreach (var c in feed.contracts)
                    sb.Append(c.contractId).Append(':').Append(c.state).Append(':')
                      .Append(Mathf.FloorToInt(c.timeRemaining)).Append(';');
            }
            sb.Append('|');
            if (feed != null && feed.hasMerchantShop)
                sb.Append(feed.merchantShop.npcId).Append(':').Append(feed.merchantShop.standingScore);
            return sb.ToString();
        }

        private void Rebuild()
        {
            _rows.Clear();
            _detail.Clear();

            var zone = _actions.Zone;
            _status.text = zone.label ?? string.Empty;
            _credits.text = _feed != null && _feed.hasCredits
                ? "Кредиты: " + Mathf.FloorToInt(_feed.credits) + " CR"
                : "Кредиты: нет данных";

            // T-MCN02 P11: фракция-владелец рынка и ваш standing (только у фракционных рынков).
            if (_feed != null && _feed.marketFactionWireId > 0 && !string.IsNullOrEmpty(_feed.marketFactionDisplayName))
            {
                string disc = _feed.marketFactionDiscountPercent < 0 ? "скидка " + (-_feed.marketFactionDiscountPercent) + "%"
                    : _feed.marketFactionDiscountPercent > 0 ? "наценка +" + _feed.marketFactionDiscountPercent + "%"
                    : "без скидки";
                _faction.text = "Фракция «" + _feed.marketFactionDisplayName + "»: "
                    + _feed.marketFactionReputation.ToString("+0;-0;0") + " · " + disc;
                _faction.style.display = DisplayStyle.Flex;
            }
            else _faction.style.display = DisplayStyle.None;

            string query = (_search.value ?? string.Empty).Trim().ToLowerInvariant();
            var neededByContracts = NeededByContracts();

            BuildZoneItemsSection(query, neededByContracts);
            BuildContractsSection(zone.marketLocationId);
            BuildMerchantSection();

            BuildDetail();
        }

        private HashSet<string> NeededByContracts()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_feed == null || _feed.contracts == null) return set;
            foreach (var c in _feed.contracts)
                if (!string.IsNullOrEmpty(c.itemId)) set.Add(c.itemId);
            return set;
        }

        private void BuildZoneItemsSection(string query, HashSet<string> neededByContracts)
        {
            _rows.Add(CnStyle.Cap("Товары зоны", "cn-market__sect"));

            if (_feed == null || !_feed.hasMarketSnapshot)
            {
                _rows.Add(CnStyle.Label(
                    "Снимок рынка не подписан — подойдите к рынку зоны: цены, сток и ваш склад появятся здесь.",
                    "cn-market__empty"));
                return;
            }

            var items = _feed.marketItems ?? Array.Empty<CnMarketItemRow>();
            int shown = 0;
            int matched = 0;
            foreach (var item in items)
            {
                string nm = (item.displayName ?? string.Empty).ToLowerInvariant();
                if (query.Length > 0 && !nm.Contains(query)) continue;
                matched++;
                if (shown >= MaxRows) continue;
                shown++;
                _rows.Add(BuildItemRow(item, neededByContracts.Contains(item.itemId ?? string.Empty)));
            }

            if (matched == 0)
                _rows.Add(CnStyle.Label("На этом рынке товаров нет" + (query.Length > 0 ? " по запросу" : string.Empty) + ".", "cn-market__empty"));
            else if (matched > shown)
                _rows.Add(CnStyle.Label("+" + (matched - shown) + " — уточните запрос", "cn-market__more"));
        }

        private VisualElement BuildItemRow(CnMarketItemRow item, bool neededByContract)
        {
            var row = CnStyle.Row("cn-market-row");
            bool selected = _selectedKind == "item" && _selectedId == item.itemId;
            if (selected) row.AddToClassList("cn-market-row--sel");

            var texts = CnStyle.Box("cn-market-row__texts");
            texts.Add(CnStyle.Label(item.displayName ?? item.itemId ?? string.Empty, "cn-market-row__name"));

            string sub = Mathf.FloorToInt(item.price) + " CR · сток " + (item.stock < 0 ? "∞" : item.stock.ToString());
            if (item.warehouseQty > 0) sub += " · на складе " + item.warehouseQty;
            // T-MCN02 P9: режим товара честно в строке.
            if (!item.allowBuy && !item.allowSell) sub += " · недоступно";
            else if (!item.allowBuy) sub += " · только продажа";
            else if (!item.allowSell) sub += " · только покупка";
            var subLbl = CnStyle.Label(sub, "cn-market-row__sub");
            texts.Add(subLbl);
            row.Add(texts);

            if (neededByContract)
                row.Add(CnStyle.Label("НУЖЕН КОНТРАКТУ", "cn-market__badge"));

            string capturedId = item.itemId;
            row.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                _selectedKind = "item";
                _selectedId = capturedId;
                _signature = string.Empty;
                Rebuild();
            });
            return row;
        }

        private void BuildContractsSection(string marketLocationId)
        {
            _rows.Add(CnStyle.Cap("Контракты здесь", "cn-market__sect"));

            var zoneContracts = new List<CnContractRow>();
            if (_feed != null && _feed.contracts != null)
            {
                foreach (var c in _feed.contracts)
                {
                    bool active = c.isActive || c.state == (byte)ContractState.Active;
                    bool availableHere = !active
                        && string.Equals(c.fromLocationId, marketLocationId, StringComparison.OrdinalIgnoreCase);
                    if (active || availableHere) zoneContracts.Add(c);
                }
            }

            if (zoneContracts.Count == 0)
            {
                _rows.Add(CnStyle.Label(
                    string.IsNullOrEmpty(marketLocationId)
                        ? "Подойдите к рынку — здесь появятся контракты зоны."
                        : "Здесь пока нет доступных контрактов — активные видны в Журнале.",
                    "cn-market__empty"));
                return;
            }

            foreach (var c in zoneContracts)
                _rows.Add(BuildContractRow(c));
        }

        private VisualElement BuildContractRow(CnContractRow c)
        {
            var row = CnStyle.Row("cn-market-row");
            bool selected = _selectedKind == "contract" && _selectedId == c.contractId;
            if (selected) row.AddToClassList("cn-market-row--sel");

            var texts = CnStyle.Box("cn-market-row__texts");
            texts.Add(CnStyle.Label("×" + c.quantity + " " + (c.displayName ?? string.Empty), "cn-market-row__name"));

            string state = c.isActive ? "принят" : "доступен";
            string sub = (c.fromName ?? string.Empty) + " → " + (c.toName ?? string.Empty)
                + " · +" + c.reward.ToString("0") + " CR · " + state
                + " · " + (c.timeLimit > 0f ? FormatTimer(c.timeRemaining) : "без срока");
            texts.Add(CnStyle.Label(sub, "cn-market-row__sub"));
            row.Add(texts);

            string capturedId = c.contractId;
            row.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                _selectedKind = "contract";
                _selectedId = capturedId;
                _signature = string.Empty;
                Rebuild();
            });
            return row;
        }

        private void BuildMerchantSection()
        {
            _rows.Add(CnStyle.Cap("Последний торговец (NPC)", "cn-market__sect"));

            if (_feed == null || !_feed.hasMerchantShop)
            {
                _rows.Add(CnStyle.Label(
                    "Вы ещё не говорили с торговцем — его цены, отношение и скидки появятся здесь после разговора.",
                    "cn-market__empty"));
                return;
            }

            var m = _feed.merchantShop;
            var head = CnStyle.Row("cn-market__mhead");
            head.Add(CnStyle.Label(string.IsNullOrEmpty(m.shopTitle) ? (m.npcId ?? "Торговец") : m.shopTitle, "cn-market-row__name"));
            head.Add(CnStyle.Box("cn-grow"));
            string npcId = m.npcId;
            string npcName = string.IsNullOrEmpty(m.shopTitle) ? npcId : m.shopTitle;
            head.Add(Tag("Говорить", null, null, null, () => CnDialogPanel.TalkToNpc(npcId, npcName)));
            _rows.Add(head);

            string tierName = MerchantPriceResolver.GetStandingTierDisplayName((MerchantStandingTier)m.standingTier);
            _rows.Add(CnStyle.Label(
                (m.factionDisplayName ?? string.Empty) + " · " + tierName + " · индекс доверия " + m.standingScore.ToString("0"),
                "cn-market-row__sub"));

            string disc = m.discountPercent < 0 ? " · скидка " + (-m.discountPercent) + "%"
                : m.discountPercent > 0 ? " · наценка +" + m.discountPercent + "%" : string.Empty;
            _rows.Add(CnStyle.Label(
                "отношение " + m.npcAttitudeExact.ToString("0.0") + " · репутация " + m.factionReputationExact.ToString("0.0") + disc,
                "cn-market-row__sub"));

            if (m.isTradeRefused)
            {
                _rows.Add(CnStyle.Label(
                    "торговля закрыта: " + (string.IsNullOrEmpty(m.tradeRefusedReason) ? "низкий standing" : m.tradeRefusedReason),
                    "cn-market__refused"));
            }

            var items = m.items ?? Array.Empty<CnMerchantItemRow>();
            int shown = 0;
            foreach (var it in items)
            {
                if (shown >= MaxMerchantLines) break;
                shown++;
                string line = it.isUnlocked
                    ? (it.itemName ?? string.Empty) + " — " + it.buyPrice + " CR · сток " + (it.stock < 0 ? "∞" : it.stock.ToString())
                    : (it.itemName ?? string.Empty) + " — " + (string.IsNullOrEmpty(it.lockedReason) ? "недоступно" : it.lockedReason);
                var lbl = CnStyle.Label(line, it.isUnlocked ? "cn-market-row__sub" : "cn-market__dimline");
                _rows.Add(lbl);
            }
            if (items.Length > shown)
                _rows.Add(CnStyle.Label("+" + (items.Length - shown) + " — полный ассортимент в диалоге у торговца", "cn-market__more"));
            _rows.Add(CnStyle.Label("снимок последнего разговора с ним", "cn-market__dimline"));
        }

        private void BuildDetail()
        {
            if (_selectedKind == "item") { BuildItemDetail(); return; }
            if (_selectedKind == "contract") { BuildContractDetail(); return; }

            _detail.Add(CnStyle.Label("Выберите товар или контракт выше — здесь появятся действия.", "cn-market__empty"));
        }

        private void BuildItemDetail()
        {
            CnMarketItemRow item = default;
            bool found = false;
            if (_feed != null && _feed.marketItems != null)
            {
                foreach (var it in _feed.marketItems)
                {
                    if (!string.Equals(it.itemId, _selectedId, StringComparison.OrdinalIgnoreCase)) continue;
                    item = it;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                _detail.Add(CnStyle.Label("Товар больше не на этом рынке.", "cn-market__empty"));
                return;
            }

            _detail.Add(CnStyle.Label(item.displayName ?? item.itemId ?? string.Empty, "cn-market-det__title"));
            string line = Mathf.FloorToInt(item.price) + " CR · сток " + (item.stock < 0 ? "∞" : item.stock.ToString())
                + (item.warehouseQty > 0 ? " · на складе " + item.warehouseQty : string.Empty);
            _detail.Add(CnStyle.Label(line, "cn-market-det__line"));

            var acts = CnStyle.Row("cn-market__acts");
            acts.style.flexWrap = Wrap.Wrap;
            string itemId = item.itemId;
            string marketLoc = _feed.marketLocationId;
            acts.Add(Tag("Открыть в рынке", Mathf.FloorToInt(item.price) + " CR", "cn-tag--brass", null,
                () => _actions.OpenMarket("market", itemId, null)));
            if (!string.IsNullOrEmpty(marketLoc))
                acts.Add(Tag("Метка", null, null, null, () => _actions.MarkMarket(marketLoc)));
            _detail.Add(acts);
        }

        private void BuildContractDetail()
        {
            CnContractRow contract = default;
            bool found = false;
            if (_feed != null && _feed.contracts != null)
            {
                foreach (var row in _feed.contracts)
                {
                    if (!string.Equals(row.contractId, _selectedId, StringComparison.OrdinalIgnoreCase)) continue;
                    contract = row;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                _detail.Add(CnStyle.Label("Контракт больше не на доске.", "cn-market__empty"));
                return;
            }

            var c = contract;
            _detail.Add(CnStyle.Label("×" + c.quantity + " " + (c.displayName ?? string.Empty), "cn-market-det__title"));
            _detail.Add(CnStyle.Label(
                (c.fromName ?? string.Empty) + " → " + (c.toName ?? string.Empty)
                + (c.distanceKm > 0f ? " · " + c.distanceKm.ToString("0") + " км" : string.Empty)
                + " · +" + c.reward.ToString("0") + " CR · "
                + (c.timeLimit > 0f ? "осталось " + FormatTimer(c.timeRemaining) : "без срока"),
                "cn-market-det__line"));
            if (c.isReceiptContract)
                _detail.Add(CnStyle.Label("РАСПИСКА: " + (c.receiptCargoIssued ? "груз выдан" : "груз не выдан"), "cn-market-det__line"));

            var acts = CnStyle.Row("cn-market__acts");
            acts.style.flexWrap = Wrap.Wrap;
            string id = c.contractId;
            string fromLoc = c.fromLocationId;
            string fromName = c.fromName;
            byte st = c.state;
            bool active = c.isActive || c.state == (byte)ContractState.Active;
            bool pending = c.state == (byte)ContractState.Pending;

            acts.Add(Tag("Открыть в рынке", "+" + c.reward.ToString("0") + " CR", "cn-tag--brass", null,
                () => _actions.OpenMarketAtContract(id, fromLoc, fromName, active)));

            if (pending)
            {
                bool here = _actions.Zone.allowed && _actions.Zone.isMarket &&
                    string.Equals(_actions.Zone.marketLocationId, fromLoc, StringComparison.OrdinalIgnoreCase);
                acts.Add(Tag("Взять", "+" + c.reward.ToString("0") + " CR", "cn-tag--brass",
                    here ? null : "контракт берут на рынке " + fromName,
                    () => _actions.AcceptContract(id, st)));
            }
            else if (active)
            {
                if (c.isReceiptContract && !c.receiptCargoIssued)
                    acts.Add(Tag("Получить груз", null, null, null, () => _actions.ReceiveCargo(id, st, true, false)));
                else
                    acts.Add(Tag("Сдать", "+" + c.reward.ToString("0") + " CR", "cn-tag--brass", null,
                        () => _actions.CompleteContract(id, st)));
                acts.Add(Tag("Провалить", null, "cn-tag--danger", null, () => _actions.FailContract(id, st)));
            }

            if (_focusQuest != null)
            {
                string focusId = "c:" + id;
                acts.Add(Tag("В журнале", null, null, null, () =>
                {
                    _focusQuest(focusId);
                    return CnActionResult.Ok("журнал: контракт");
                }));
            }

            _detail.Add(acts);
        }

        /// <summary>Бирка действия: результат уходит в строку «СЕЙЧАС» главного окна (образец CnQuestsPanel).</summary>
        private VisualElement Tag(string verb, string value, string modifier, string disabled, Func<CnActionResult> run)
        {
            var tag = CnStyle.Tag(verb, value, modifier, 0f);
            if (disabled != null)
            {
                tag.AddToClassList("cn-tag--off");
                tag.tooltip = null;
                _tip?.Hover(tag, () => CnTipCard.Make(verb, value).Row("состояние", "недоступно").Foot(disabled, 1));
            }

            tag.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                if (disabled != null)
                {
                    _onResult?.Invoke(CnActionResult.Fail(disabled));
                    return;
                }

                if (run == null) return;
                _signature = string.Empty;
                _onResult?.Invoke(run());
            });
            return tag;
        }

        private static string FormatTimer(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return (total / 60) + ":" + (total % 60).ToString("00");
        }
    }
}
