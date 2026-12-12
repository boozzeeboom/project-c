// Cloudy Navigator — окно «Ремонт» (T-RCN01 P3): контекст дока без дублирования окна станции.
// Читает только CnDataFeed (проекции P2): корабли с корпусом/докингом/модулями, живые доки с ценами,
// скидка «Полевой ремонт», квест Mira, кредиты. Действия — только через CnActions:
// открыть док (OpenRepairStation), метка (MarkRepairStation), починить корпус (RequestRepairHull).
// Установка/продажа/покраска/recall остаются окном дока (паттерн T-CN01, см. docs/UI/repair-window-CN/03).
using System;
using System.Text;
using ProjectCCloudyNavigator.Actions;
using ProjectCCloudyNavigator.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Доки · корабли и корпус · превью цены · квест/знание · следующее действие.</summary>
    public sealed class CnRepairPanel
    {
        private const string RepairSkillId = "social_pilot_repair";
        private const string MiraQuestId = "onboarding_alfa";
        private const string MiraRepairObjectiveId = "reach_repair_manager";
        private const int PreviewBaseFallback = 300; // префабная база корпуса, когда док не загружен (подписывается как превью)

        private readonly CnActions _actions;
        private readonly Action<CnActionResult> _onResult;
        private readonly CnTip _tip;
        private readonly CnViewState _view;
        private readonly Action<string> _focusQuest;
        private readonly Action _openSkillsSocial;
        private readonly Action<int> _openShip;
        private readonly Action _openRel;

        private readonly VisualElement _root;
        private readonly Label _status;
        private readonly Label _credits;
        private readonly Label _preview;
        private readonly TextField _search;
        private readonly VisualElement _rows;
        private readonly VisualElement _detail;

        private CnDataFeed _feed;
        private string _signature = string.Empty;
        private int _focusKeyId = -1; // корабль из диплинка (keyInstanceId), применяется на ближайшем Refresh
        private int _selectedKeyId = -1; // T-RCN02 R2 (F20): якорь выбора ключом (индекс плывёт при респавнах)

        public CnRepairPanel(CnActions actions, Action<CnActionResult> onResult, CnTip tip, CnMotion motion,
            CnViewState view, Action<string> focusQuest = null, Action openSkillsSocial = null,
            Action<int> openShip = null, Action openRel = null)
        {
            _actions = actions;
            _onResult = onResult;
            _tip = tip;
            _view = view;
            _focusQuest = focusQuest;
            _openSkillsSocial = openSkillsSocial;
            _openShip = openShip;
            _openRel = openRel;
            _ = motion; // попап сам анимирует смену содержимого (CnMotion в CnPopup)

            _root = CnStyle.Box("cn-repair");

            var statusRow = CnStyle.Row("cn-repair__statusrow");
            _status = CnStyle.Label(string.Empty, "cn-repair__status");
            statusRow.Add(_status);
            statusRow.Add(CnStyle.Box("cn-grow"));
            _credits = CnStyle.Label(string.Empty, "cn-repair__credits");
            statusRow.Add(_credits);
            _root.Add(statusRow);

            _preview = CnStyle.Label(string.Empty, "cn-repair__preview");
            _root.Add(_preview);

            var head = CnStyle.Row("cn-repair__head");
            _search = new TextField();
            _search.AddToClassList("cn-repair__search");
            _search.textEdition.placeholder = "Поиск: корабль…";
            _search.RegisterValueChangedCallback(_ => { _signature = string.Empty; });
            head.Add(_search);
            _root.Add(head);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("cn-repair__scroll");
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _rows = CnStyle.Box("cn-repair__rows");
            scroll.Add(_rows);
            _root.Add(scroll);

            var detScroll = new ScrollView(ScrollViewMode.Vertical);
            detScroll.AddToClassList("cn-repair__detscroll");
            detScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _detail = CnStyle.Box("cn-repair__det");
            detScroll.Add(_detail);
            _root.Add(detScroll);
        }

        public VisualElement Build() => _root;

        /// <summary>Открыть с фокусом на корабле: focus — keyInstanceId строкой (диплинк из окна/Ship), иначе поиск.</summary>
        public void Open(string focus)
        {
            _focusKeyId = -1;
            _selectedKeyId = -1; // T-RCN02 R2: выбор на это открытие усыновляем из общего selectedShip (Ship-секция)
            if (!string.IsNullOrEmpty(focus))
            {
                if (int.TryParse(focus, out int keyId))
                {
                    _focusKeyId = keyId;
                    _search.SetValueWithoutNotify(string.Empty); // F19: старый поиск не прячет сфокусированный корабль
                }
                else _search.SetValueWithoutNotify(focus);
            }
            _signature = string.Empty;
            // Свежие корабли/док к этому моменту уже в фиде (поллинг 0.2/0.5 с); явного запроса тут нет.
        }

        public void Refresh(CnDataFeed feed)
        {
            _feed = feed;
            ApplyFocusKey(feed);
            string sig = ComputeSignature(feed);
            if (sig == _signature) return;
            _signature = sig;
            Rebuild();
        }

        private void ApplyFocusKey(CnDataFeed feed)
        {
            if (_focusKeyId <= 0 || feed == null || feed.ships == null) return;
            for (int i = 0; i < feed.ships.Length; i++)
            {
                if (feed.ships[i].keyInstanceId != _focusKeyId) continue;
                if (_view != null) _view.selectedShip = i;
                _selectedKeyId = _focusKeyId;
                _focusKeyId = -1; // T-RCN02 R2 (F19): сбрасываем только когда корабль нашёлся; иначе retry на след. Refresh
                break;
            }
        }

        private int SelectedIndex(CnDataFeed feed)
        {
            if (feed == null || feed.ships == null || feed.ships.Length == 0) return -1;
            // T-RCN02 R2 (F20): якорь ключом переживает смену порядка/респавн между poll'ами.
            if (_selectedKeyId > 0)
            {
                for (int i = 0; i < feed.ships.Length; i++)
                {
                    if (feed.ships[i].keyInstanceId != _selectedKeyId) continue;
                    if (_view != null) _view.selectedShip = i;
                    return i;
                }
            }
            int index = _view != null ? Mathf.Clamp(_view.selectedShip, 0, feed.ships.Length - 1) : 0;
            if (_view != null) _view.selectedShip = index;
            _selectedKeyId = feed.ships[index].keyInstanceId;
            return index;
        }

        private string ComputeSignature(CnDataFeed feed)
        {
            var sb = new StringBuilder();
            sb.Append(_search != null ? _search.value : string.Empty).Append('|');
            int sel = SelectedIndex(feed);
            sb.Append(sel).Append('|');
            sb.Append(feed != null && feed.hasCredits ? Mathf.FloorToInt(feed.credits).ToString() : "-").Append('|');
            sb.Append(feed != null ? feed.repairCostMult.ToString("0.00") : "1.00").Append('|');
            if (feed != null && feed.hasRepairStation)
            {
                var st = feed.nearestRepairStation;
                // T-RCN02 R2 (F19): дистанцию бакетим до 5 м — иначе Rebuild до 2 раз/сек при движении.
                sb.Append(st.displayName).Append(':').Append(Mathf.RoundToInt(st.distance / 5f)).Append(':')
                  .Append(st.inRadius ? '1' : '0').Append(':').Append(st.hullRepairCost)
                  .Append(':').Append(st.repaintCost).Append(':').Append(st.shipRecallCost).Append('|');
            }
            else sb.Append("nodock|");
            if (feed != null && feed.ships != null)
            {
                foreach (var s in feed.ships)
                {
                    // T-RCN02 R2 (F7/F19): имя/класс/netId в сигнатуре — заголовок, поиск и захваченный netId не протухают.
                    sb.Append(s.keyInstanceId).Append(':').Append(s.shipNetworkObjectId).Append(':')
                      .Append(s.displayName).Append(':').Append(s.className).Append(':')
                      .Append(s.hullCurrent).Append('/').Append(s.hullMax)
                      .Append(s.isDocked ? 'D' : '-').Append(s.isBroken ? 'B' : '-').Append(';');
                    if (s.modules != null)
                        foreach (var m in s.modules)
                            sb.Append(m.slotType).Append(m.isOccupied ? m.moduleId : string.Empty)
                              .Append(m.isOccupied ? m.displayName : string.Empty).Append(m.costCredits).Append(';');
                }
            }
            sb.Append('|');
            // Квест Mira и навык скидки — подпись меняется только по сути.
            var mira = FindMiraRepairGoal(feed);
            sb.Append(mira.stageId).Append(':').Append(mira.active ? '1' : '0').Append(':').Append(mira.goalCompleted ? '1' : '0').Append('|');
            var skill = FindRepairSkill(feed);
            sb.Append(skill.found ? 'F' : '-').Append(skill.learned ? 'L' : '-').Append(skill.known ? 'K' : '-').Append(skill.canLearn ? 'C' : '-'); // T-RCN02 R2 (F1): found — переход пустоты в контекст
            return sb.ToString();
        }

        private void Rebuild()
        {
            _rows.Clear();
            _detail.Clear();

            _status.text = DockStatusText();
            _credits.text = _feed != null && _feed.hasCredits
                ? "Кредиты: " + Mathf.FloorToInt(_feed.credits) + " CR"
                : "Кредиты: нужен снимок рынка";

            int sel = SelectedIndex(_feed);
            _preview.text = PreviewText(sel);
            _preview.style.display = string.IsNullOrEmpty(_preview.text) ? DisplayStyle.None : DisplayStyle.Flex;

            BuildShipsSection(sel);
            BuildContextSection();
            BuildDetail(sel);
        }

        private string DockStatusText()
        {
            if (_feed == null || !_feed.hasRepairStation)
                return "Док не загружен в этой зоне";
            var st = _feed.nearestRepairStation;
            string dist = st.distance >= 0f ? " · " + Mathf.RoundToInt(st.distance) + " м" : string.Empty;
            return "Док: " + st.displayName + dist + (st.inRadius ? " · в зоне дока" : " · вне зоны дока");
        }

        private int PreviewBase()
        {
            return _feed != null && _feed.hasRepairStation ? _feed.nearestRepairStation.hullRepairCost : PreviewBaseFallback;
        }

        private int PreviewCost(int baseCost)
        {
            float mult = _feed != null ? _feed.repairCostMult : 1f;
            return Mathf.Max(0, Mathf.RoundToInt(baseCost * mult));
        }

        private string PreviewText(int sel)
        {
            if (_feed == null || _feed.ships == null || _feed.ships.Length == 0) return string.Empty;
            int baseCost = PreviewBase();
            int total = PreviewCost(baseCost);
            int discPct = Mathf.RoundToInt((1f - (_feed != null ? _feed.repairCostMult : 1f)) * 100f);
            string disc = discPct > 0 ? " · скидка «Полевой ремонт» −" + discPct + "%" : string.Empty;
            string source = _feed.hasRepairStation ? string.Empty : " · превью по базе префаба (док не загружен)";
            return "Ремонт корпуса: " + total + " CR (база " + baseCost + disc + ")" + source
                + " · сервер спишет свою цену";
        }

        private void BuildShipsSection(int sel)
        {
            _rows.Add(CnStyle.Cap("Корабли", "cn-repair__sect"));

            if (_feed == null || _feed.ships == null || _feed.ships.Length == 0)
            {
                _rows.Add(CnStyle.Label(
                    "Заспавненных кораблей нет — ключ корабля в багаже и корабль в мире появятся здесь со своим корпусом.",
                    "cn-repair__empty"));
                return;
            }

            string query = (_search.value ?? string.Empty).Trim().ToLowerInvariant();
            int shown = 0;
            for (int i = 0; i < _feed.ships.Length; i++)
            {
                var ship = _feed.ships[i];
                string name = string.IsNullOrEmpty(ship.displayName) ? "корабль" : ship.displayName;
                string hay = (name + " " + (ship.className ?? string.Empty)).ToLowerInvariant();
                if (query.Length > 0 && !hay.Contains(query)) continue;
                shown++;
                _rows.Add(BuildShipRow(ship, i, i == sel));
            }
            if (shown == 0)
                _rows.Add(CnStyle.Label("По запросу кораблей нет.", "cn-repair__empty"));
        }

        private VisualElement BuildShipRow(CnShipRow ship, int index, bool selected)
        {
            var row = CnStyle.Row("cn-repair-row");
            row.AddToClassList("cn-hit");
            if (selected) row.AddToClassList("cn-repair-row--sel");

            var texts = CnStyle.Box("cn-repair-row__texts");
            string name = string.IsNullOrEmpty(ship.displayName) ? "корабль" : ship.displayName;
            texts.Add(CnStyle.Label(name, "cn-repair-row__name"));
            int pct = ship.hullMax > 0 ? Mathf.RoundToInt(ship.hullCurrent * 100f / ship.hullMax) : 0;
            int occupied = 0;
            if (ship.modules != null)
                foreach (var m in ship.modules) if (m.isOccupied) occupied++;
            string sub = ship.hullCurrent + "/" + ship.hullMax + " · " + pct + "% · "
                + (ship.isDocked ? "в доке" : "не в доке") + " · модулей " + occupied;
            texts.Add(CnStyle.Label(sub, "cn-repair-row__sub"));
            row.Add(texts);

            if (ship.isBroken) row.Add(CnStyle.Label("КОРПУС СЛОМАН", "cn-repair__badge cn-repair__badge--bad"));
            else if (ship.hullCurrent < ship.hullMax) row.Add(CnStyle.Label("ПОВРЕЖДЁН", "cn-repair__badge"));

            int captured = index;
            var capturedShip = ship;
            _tip?.Hover(row, () => CnTipCard.Make(name, capturedShip.className)
                .Row("корпус", capturedShip.hullCurrent + " / " + capturedShip.hullMax)
                .Row("док", capturedShip.isDocked ? "корабль в доке" : "корабль не в доке")
                .Foot("клик — выбрать корабль"));
            row.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                if (_view != null) _view.selectedShip = captured;
                _selectedKeyId = capturedShip.keyInstanceId; // T-RCN02 R2 (F20)
                _signature = string.Empty;
                Rebuild();
            });
            return row;
        }

        private void BuildContextSection()
        {
            _rows.Add(CnStyle.Cap("Контекст", "cn-repair__sect"));

            var mira = FindMiraRepairGoal(_feed);
            if (mira.active)
            {
                _rows.Add(CnStyle.Label(
                    "Задание Миры: дойти до ремонтного менеджера"
                        + (mira.goalCompleted ? " — готово, возвращайтесь к Мире" : string.Empty) + ".",
                    "cn-repair__dimline"));
            }

            var skill = FindRepairSkill(_feed);
            if (skill.found)
            {
                _rows.Add(CnStyle.Label(
                    skill.learned
                        ? "«Полевой ремонт» выучен: ремонт корпуса дешевле (скидка уже в превью)."
                        : "«Полевой ремонт» не выучен: ремонт без скидки — превью честно без неё.",
                    "cn-repair__dimline"));
            }

            _rows.Add(CnStyle.Label(
                "Док не фракционный: репутация и отношения цену ремонта не меняют.",
                "cn-repair__dimline"));
        }

        private void BuildDetail(int sel)
        {
            if (_feed == null || _feed.ships == null || _feed.ships.Length == 0)
            {
                _detail.Add(CnStyle.Label("Выберите корабль выше — здесь появятся корпус, модули и действия.", "cn-repair__empty"));
                // T-RCN02 R2 (F21): новичку без корабля навигация к доку нужна не меньше — бирки без корабля.
                var emptyActs = CnStyle.Row("cn-repair__acts");
                emptyActs.style.flexWrap = Wrap.Wrap;
                emptyActs.Add(Tag("Открыть в доке", null, null, null, () => _actions.OpenRepairStation(-1, null, null)));
                emptyActs.Add(Tag("Метка", null, null, null, () => _actions.MarkRepairStation()));
                _detail.Add(emptyActs);
                return;
            }

            var ship = _feed.ships[sel];
            string name = string.IsNullOrEmpty(ship.displayName) ? "корабль" : ship.displayName;
            _detail.Add(CnStyle.Label(name, "cn-repair-det__title"));

            int pct = ship.hullMax > 0 ? Mathf.RoundToInt(ship.hullCurrent * 100f / ship.hullMax) : 0;
            string hullState = ship.isBroken ? "сломан"
                : ship.hullCurrent >= ship.hullMax ? "цел" : "повреждён";
            _detail.Add(CnStyle.Label(
                "Корпус: " + ship.hullCurrent + "/" + ship.hullMax + " · " + pct + "% · " + hullState
                + " · " + (ship.isDocked ? "в доке" : "не в доке"),
                "cn-repair-det__line"));

            if (ship.modules != null && ship.modules.Length > 0)
            {
                foreach (var m in ship.modules)
                {
                    string line = m.isOccupied
                        ? m.slotType + ": " + m.displayName + (m.costCredits > 0 ? " · " + m.costCredits + " CR" : string.Empty)
                        : m.slotType + ": пусто";
                    _detail.Add(CnStyle.Label(line, "cn-repair-det__line"));
                }
            }
            else
            {
                _detail.Add(CnStyle.Label("Слотов модулей на корабле нет.", "cn-repair-det__line"));
            }

            // T-RCN02 R2 (F21): цены сервисных действий дока видны в CN (исполнение — в окне).
            if (_feed != null && _feed.hasRepairStation)
            {
                _detail.Add(CnStyle.Label(
                    "Вызов корабля на ближайший пад: " + _feed.nearestRepairStation.shipRecallCost + " CR — в окне дока.",
                    "cn-repair-det__line"));
                _detail.Add(CnStyle.Label(
                    "Покраска: " + _feed.nearestRepairStation.repaintCost + " CR — в окне дока.",
                    "cn-repair-det__line"));
            }
            _detail.Add(CnStyle.Label("Установка, продажа, покраска и вызов — в окне дока.", "cn-repair__dimline"));

            int baseCost = PreviewBase();
            int total = PreviewCost(baseCost);
            string blocking = BlockingReason(ship, total);
            if (!string.IsNullOrEmpty(blocking))
                _detail.Add(CnStyle.Label("Сейчас: " + blocking, "cn-repair__refused"));

            var acts = CnStyle.Row("cn-repair__acts");
            acts.style.flexWrap = Wrap.Wrap;

            int keyId = ship.keyInstanceId;
            ulong netId = ship.shipNetworkObjectId;
            string shipName = name;
            int preview = total;
            acts.Add(Tag("Починить корпус", total + " CR", "cn-tag--brass", blocking,
                () => _actions.RequestRepairHull(keyId, netId, shipName, preview)));
            acts.Add(Tag("Открыть в доке", null, null, null,
                () => _actions.OpenRepairStation(keyId, null, null)));
            acts.Add(Tag("Метка", null, null, null, () => _actions.MarkRepairStation()));

            if (_openShip != null)
            {
                int idx = sel;
                acts.Add(Tag("Корабль", null, null, null, () =>
                {
                    _openShip(idx);
                    return CnActionResult.Ok("корабль");
                }));
            }

            var mira = FindMiraRepairGoal(_feed);
            if (mira.active && _focusQuest != null)
            {
                acts.Add(Tag("В журнале", null, null, null, () =>
                {
                    _focusQuest("q:" + MiraQuestId);
                    return CnActionResult.Ok("журнал: задание Миры");
                }));
            }

            var skill = FindRepairSkill(_feed);
            if (skill.found && !skill.learned && _openSkillsSocial != null)
            {
                acts.Add(Tag("Навык −20%", null, null, null, () =>
                {
                    _openSkillsSocial();
                    return CnActionResult.Ok("социальные навыки");
                }));
            }

            if (_openRel != null)
            {
                acts.Add(Tag("Связи", null, null, null, () =>
                {
                    _openRel();
                    return CnActionResult.Ok("атлас связей");
                }));
            }

            _detail.Add(acts);
        }

        /// <summary>Матрица блокирующего действия (одно первое): ключ → докинг → корпус → кредиты (T-RCN02 R2 F3/F5/F20).
        /// Дистанция до дока больше не блокирует пристыкованный корабль: пады в сцене дальше радиуса NPC,
        /// гейт места в CnActions — «в зоне дока ИЛИ корабль в доке» (сервер валидирует док+ключ).</summary>
        private string BlockingReason(CnShipRow ship, int total)
        {
            if (ship.keyInstanceId <= 0)
                return "корабль без ключа — ремонт недоступен";
            if (!ship.isDocked)
                return "корабль не в доке";
            if (ship.hullCurrent >= ship.hullMax)
                return "корпус целый — ремонт не нужен";
            if (_feed == null || !_feed.hasCredits)
                return "баланс неизвестен — откройте рынок, чтобы увидеть кредиты";
            if (_feed.credits < total)
                return "не хватает кредитов (нужно " + total + ", есть " + Mathf.FloorToInt(_feed.credits) + ")";
            return null;
        }

        private struct MiraGoal { public bool active; public bool goalCompleted; public string stageId; }

        private MiraGoal FindMiraRepairGoal(CnDataFeed feed)
        {
            var result = new MiraGoal { active = false, goalCompleted = false, stageId = string.Empty };
            if (feed == null || feed.quests == null) return result;
            foreach (var q in feed.quests)
            {
                if (!string.Equals(q.questId, MiraQuestId, StringComparison.Ordinal)) continue;
                result.stageId = q.currentStageId ?? string.Empty;
                if (!string.Equals(result.stageId, "go_repair", StringComparison.Ordinal)) { result.active = false; return result; }
                result.active = true;
                if (q.goals != null)
                {
                    foreach (var g in q.goals)
                    {
                        if (!string.Equals(g.objectiveId, MiraRepairObjectiveId, StringComparison.Ordinal)) continue;
                        result.goalCompleted = g.completed;
                        break;
                    }
                }
                return result;
            }
            return result;
        }

        private struct RepairSkill { public bool found; public bool learned; public bool known; public bool canLearn; }

        private RepairSkill FindRepairSkill(CnDataFeed feed)
        {
            var result = new RepairSkill();
            if (feed == null || feed.skillNodes == null) return result;
            foreach (var s in feed.skillNodes)
            {
                if (!string.Equals(s.skillId, RepairSkillId, StringComparison.Ordinal)) continue;
                result.found = true;
                result.learned = s.learned;
                result.known = s.known;
                result.canLearn = s.canLearn;
                return result;
            }
            return result;
        }

        /// <summary>Бирка действия: результат уходит в строку «СЕЙЧАС» главного окна (образец CnMarketPanel).</summary>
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
    }
}
