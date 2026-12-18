// Cloudy Navigator — полноэкранный багаж (мод v4-2: src/cargowin.js, src/cargo.js).
//
// Один интерфейс для двух источников: багаж игрока (InventoryClientState) и груз корабля (тельеметрия трюма).
// Переключение фокуса — бирки «У ИГРОКА» и корабли; сортировка — ТИП / ВЕС / КОЛИЧЕСТВО / ОПАСНЫЕ / ХРУПКИЕ
// (состояние вида, не игры). Перенос — тот же запрос, что в доке: упаковками по реальному курсу обмена и только
// в зоне рынка либо консоли трюма этого корабля; вне зоны действие недоступно и объясняет причину.
//
// Второго инвентаря окно не заводит: строки читаются из тех же массивов CnDataFeed, что у дока и корабля.
using System;
using System.Collections.Generic;
using System.Text;
using ProjectC.Items;
using ProjectC.Items.Client;
using ProjectC.Crafting;
using ProjectCCloudyNavigator.Actions;
using ProjectCCloudyNavigator.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Багаж игрока и трюм выбранного корабля: фокус, сортировка, перенос.</summary>
    public sealed class CnBagPanel
    {
        private static readonly string[] SortNames = { "ТИП", "ВЕС", "КОЛИЧЕСТВО", "ОПАСНЫЕ", "ХРУПКИЕ" };

        private readonly CnActions _actions;
        private readonly CnViewState _view;
        private readonly Action<CnActionResult> _onResult;
        private readonly CnTip _tip;
        private readonly CnMotion _motion; // T-UI22 S3
        private int _lastViewKey = int.MinValue; // фокус/фильтр/сортировка: ручная смена — по Swap
        private readonly CnHover _hover;
        private readonly CnItemDrag _drag;
        private readonly Action<string> _onOpenCraft; // T-CN01 волна 2: переход в «Крафт» по R
        private string _hoverEntryName; // T-CN01 волна 2: предмет под курсором (для клавиши R)

        private readonly VisualElement _root;
        private readonly VisualElement _focus;
        private readonly Label _summary;
        private readonly VisualElement _sorts;
        private readonly VisualElement _filters;
        private readonly ScrollView _scroll;
        private readonly VisualElement _rows;
        private readonly Label _footer;
        private readonly Label _port;

        private string _signature = string.Empty;
        // T-CN-DRAG01: последние данные для зон приёма (фокус-бирки и полоса «ПРИЁМ»).
        private CnShipRow[] _lastShips;
        private ulong _lastDestinationShipId;
        private ulong _lastCargoShipId;

        private struct Entry
        {
            public bool fromShip;
            public string name;
            public string typeLabel;
            public int type;
            public byte equipSlot;
            public int quantity;
            public float weight;
            public bool dangerous;
            public bool fragile;
            public ulong shipId;
            public string cargoItemId;
            public int inventoryItemId;
            public int slotIndex;       // T-INV-STACK01: слот в снапшоте (для RequestSplit)
            public int maxStack;        // T-INV-STACK01: предел стека предмета
            public Sprite icon;         // T-INV-ICON01: иконка предмета/груза
            public int packs;
            public string rate;
            public bool allowed;
        }

        public CnBagPanel(CnActions actions, CnViewState view, Action<CnActionResult> onResult, CnTip tip, CnHover hover,
            CnItemDrag drag, Action<string> onOpenCraft = null, CnMotion motion = null)
        {
            _actions = actions;
            _view = view;
            _onResult = onResult;
            _tip = tip;
            _hover = hover;
            _drag = drag;
            _onOpenCraft = onOpenCraft;
            _motion = motion; // T-UI22 S3: раньше у багажа motion не было вообще

            _root = CnStyle.Box("cn-bgp");

            // T-CN01 волна 2: R по наведённому предмету — открыть секцию «Крафт» с фокусом на нём
            _root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.R && !string.IsNullOrEmpty(_hoverEntryName))
                {
                    evt.StopPropagation();
                    _onOpenCraft?.Invoke(_hoverEntryName);
                }
            });

            _focus = CnStyle.Row("cn-bgp__focus");
            _root.Add(_focus);

            var head = CnStyle.Row("cn-bgp__head");
            _summary = CnStyle.Label(string.Empty, "cn-bgp__sum");
            head.Add(_summary);
            head.Add(CnStyle.Box("cn-grow"));
            _footer = CnStyle.Label(string.Empty, "cn-bgp__zone");
            head.Add(_footer);
            _root.Add(head);

            _sorts = CnStyle.Row("cn-bgp__sorts");
            _root.Add(_sorts);

            _filters = CnStyle.Row("cn-bgp__sorts");
            _root.Add(_filters);

            _port = CnStyle.Label(string.Empty, "cn-receiving-port");
            _port.enableRichText = false;
            _port.AddToClassList("cn-hit");
            _drag?.SetTarget(_port, PortTarget());
            _root.Add(_port);

            _scroll = new ScrollView(ScrollViewMode.Vertical);
            _scroll.AddToClassList("cn-bgp__scroll");
            _scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _rows = CnStyle.Box("cn-bgp__rows");
            _scroll.Add(_rows);
            _root.Add(_scroll);
        }

        public VisualElement Build() => _root;

        public void Open() => _signature = string.Empty;

        public void Refresh(CnDataFeed feed)
        {
            if (feed == null) return;
            // Пока тянем строку, не пересобираем список: Clear() отцепил бы источник и оборвал драг.
            if (_drag != null && _drag.IsDragging) return;

            string signature = Signature(feed);
            if (signature == _signature) return;
            _signature = signature;

            // T-UI22 S3 (паттерн CnQuestsPanel): ручная смена фокуса/фильтра/сортировки — Swap,
            // обновления инвентаря под окном — без движения.
            int viewKey = (_view.bagFocus << 16) ^ (_view.bagFilter << 8) ^ _view.bagSort;
            bool manual = _lastViewKey != int.MinValue && viewKey != _lastViewKey;
            _lastViewKey = viewKey;
            if (manual && _motion != null && _root.layout.width > 1f)
            {
                _motion.Swap(_root, () => RebuildAll(feed));
                return;
            }

            RebuildAll(feed);
        }

        private void RebuildAll(CnDataFeed feed)
        {
            BuildFocus(feed);
            BuildSorts();
            BuildFilters(feed);
            BuildRows(feed);
        }

        private string Signature(CnDataFeed feed)
        {
            var sb = new StringBuilder(192);
            sb.Append(_view.bagFocus).Append('#').Append(_view.bagSort).Append('#').Append(_view.bagFilter)
              .Append('#').Append(_view.selectedShip).Append('#').Append(_actions.Zone.label)
              .Append(_actions.Zone.allowed).Append(_actions.Zone.isMarket).Append(_actions.Zone.consoleShipNetworkObjectId).Append('#');

            var ships = feed.ships;
            if (ships != null)
            {
                for (int i = 0; i < ships.Length; i++)
                {
                    var s = ships[i];
                    sb.Append(s.shipNetworkObjectId).Append(':').Append(s.displayName).Append(s.cargoUsed).Append('/').Append(s.cargoMax).Append(';');
                    if (s.cargoDetail != null)
                        for (int k = 0; k < s.cargoDetail.Length; k++)
                            sb.Append(s.cargoDetail[k].itemId).Append(':').Append(s.cargoDetail[k].quantity).Append(',');
                }
            }

            sb.Append('#').Append(feed.bagMaxSlots);

            var items = feed.bagItems;
            if (items != null)
                for (int i = 0; i < items.Length; i++)
                    sb.Append(items[i].itemId).Append(':').Append(items[i].quantity).Append(',');

            return sb.ToString();
        }

        // ------------------------------------------------------------------ фокус и сортировка

        private void BuildFocus(CnDataFeed feed)
        {
            _focus.Clear();

            var ships = feed.ships ?? new CnShipRow[0];
            _lastShips = ships;
            if (_view.bagFocus >= ships.Length) _view.bagFocus = ships.Length - 1;
            if (_view.bagFocus < -1) _view.bagFocus = -1;

            _focus.Add(FocusTag("У ИГРОКА", _view.bagFocus == -1, -1));
            for (int i = 0; i < ships.Length; i++)
            {
                string name = string.IsNullOrEmpty(ships[i].displayName) ? "корабль" : ships[i].displayName;
                _focus.Add(FocusTag(FocusLetter(i) + " · " + name, _view.bagFocus == i, i));
            }

            _focus.Add(CnStyle.Box("cn-grow"));
        }

        private VisualElement FocusTag(string label, bool active, int index)
        {
            var tag = CnStyle.Box("cn-bgp__ftag");
            tag.AddToClassList("cn-hit");
            if (_focus.childCount == 0) tag.AddToClassList("is-first");
            if (active) tag.AddToClassList("is-on");
            tag.Add(CnStyle.Label(label, "cn-bgp__ftag-t"));
            _drag?.SetTarget(tag, FocusTarget(index));
            tag.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                if (_view.bagFocus == index) return;
                _view.bagFocus = index;
                _signature = string.Empty;
            });
            return tag;
        }

        private static string FocusLetter(int index)
        {
            if (index < 0) return "—";
            return index < 26 ? ((char)('A' + index)).ToString() : (index + 1).ToString();
        }

        // ------------------------------------------------------------------ зоны приёма drag&drop

        /// <summary>
        /// Бирка контейнера — тоже зона приёма: тянуть предмет на «У ИГРОКА» или на корабль понятнее,
        /// чем целиться в тонкую полосу «ПРИЁМ». Для неё и для полосы действуют те же правила обменника.
        /// </summary>
        private CnDropTarget FocusTarget(int index)
        {
            if (index < 0)
            {
                return new CnDropTarget
                {
                    Accepts = payload => !payload.fromBag && !payload.fromEquip,
                    CanDrop = payload => payload.shipId != 0 &&
                                         CnViewState.ZoneAllows(_actions.Zone, payload.shipId) &&
                                         _actions.PacksForRetrieve(payload.cargoItemId, payload.quantity) > 0,
                    Drop = (payload, all) => payload.shipId == 0
                        ? CnActionResult.Fail("нет корабля")
                        : _actions.RetrieveFromShip(payload.shipId, payload.cargoItemId, payload.displayName,
                            payload.quantity, all ? 0 : 1)
                };
            }

            return new CnDropTarget
            {
                Accepts = payload => payload.fromBag,
                CanDrop = payload =>
                {
                    var ships = _lastShips;
                    if (ships == null || index < 0 || index >= ships.Length) return false;
                    ulong shipId = ships[index].shipNetworkObjectId;
                    return shipId != 0 && CnViewState.ZoneAllows(_actions.Zone, shipId) &&
                           _actions.PacksForStore(payload.inventoryItemId, payload.quantity) > 0;
                },
                Drop = (payload, all) =>
                {
                    var ships = _lastShips;
                    if (ships == null || index < 0 || index >= ships.Length)
                        return CnActionResult.Fail("нет корабля");
                    return _actions.StoreToShip(ships[index].shipNetworkObjectId, payload.inventoryItemId,
                        payload.displayName, payload.quantity, all ? 0 : 1);
                }
            };
        }

        /// <summary>Полоса «ПРИЁМ»: приёмник зависит от того, что сейчас открыто — багаж или трюм.</summary>
        private CnDropTarget PortTarget()
        {
            return new CnDropTarget
            {
                Accepts = payload => _view.bagFocus < 0 ? payload.fromBag : !payload.fromBag && !payload.fromEquip,
                CanDrop = payload =>
                {
                    if (_view.bagFocus < 0)
                    {
                        ulong shipId = _lastDestinationShipId;
                        return shipId != 0 && CnViewState.ZoneAllows(_actions.Zone, shipId) &&
                               _actions.PacksForStore(payload.inventoryItemId, payload.quantity) > 0;
                    }

                    return _lastCargoShipId != 0 && payload.shipId == _lastCargoShipId &&
                           CnViewState.ZoneAllows(_actions.Zone, payload.shipId) &&
                           _actions.PacksForRetrieve(payload.cargoItemId, payload.quantity) > 0;
                },
                Drop = (payload, all) =>
                {
                    if (_view.bagFocus < 0)
                    {
                        if (_lastDestinationShipId == 0) return CnActionResult.Fail("нет корабля");
                        return _actions.StoreToShip(_lastDestinationShipId, payload.inventoryItemId,
                            payload.displayName, payload.quantity, all ? 0 : 1);
                    }

                    if (_lastCargoShipId == 0 || payload.shipId != _lastCargoShipId)
                        return CnActionResult.Fail("это груз другого корабля");
                    return _actions.RetrieveFromShip(payload.shipId, payload.cargoItemId,
                        payload.displayName, payload.quantity, all ? 0 : 1);
                }
            };
        }

        private void BuildSorts()
        {
            _sorts.Clear();
            _sorts.Add(CnStyle.Label("СОРТИРОВКА", "cn-bgp__sortk"));

            for (int i = 0; i < SortNames.Length; i++)
            {
                int sort = i;
                var tag = CnStyle.Box("cn-bgp__stab");
                tag.AddToClassList("cn-hit");
                if (_view.bagSort == sort) tag.AddToClassList("is-on");
                tag.Add(CnStyle.Label(SortNames[i], "cn-bgp__stab-t"));
                tag.RegisterCallback<ClickEvent>(evt =>
                {
                    evt.StopPropagation();
                    if (_view.bagSort == sort) return;
                    _view.bagSort = sort;
                    _signature = string.Empty;
                });
                _sorts.Add(tag);
            }
        }

        // ------------------------------------------------------------------ фильтр

        /// <summary>
        /// Фильтр багажа игрока. Значения — данные, а не подписи: «надеваемое» — это ItemData.equipSlot ≠ None
        /// у ассета предмета, остальные чипы — реальные ItemType, которые сейчас лежат в багаже. У трюма фильтра
        /// нет: у груза корабля тип предмета не приходит, и выдумывать его нельзя.
        /// </summary>
        private void BuildFilters(CnDataFeed feed)
        {
            _filters.Clear();
            if (_view.bagFocus >= 0)
            {
                // У трюма фильтра нет — строка не должна занимать свои 24 px впустую.
                _filters.style.display = DisplayStyle.None;
                return;
            }
            _filters.style.display = DisplayStyle.Flex;

            _filters.Add(CnStyle.Label("ФИЛЬТР", "cn-bgp__sortk"));
            _filters.Add(FilterTag("ВСЕ", CnViewState.FilterAll));

            var items = feed.bagItems ?? new CnBagItem[0];
            bool equippable = _view.bagFilter == CnViewState.FilterEquippable;
            var types = new List<int>(8);
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].equipSlot != 0) equippable = true;
                if (!types.Contains(items[i].type)) types.Add(items[i].type);
            }

            // Чип живёт, пока в багаже есть надеваемое, либо пока фильтр включён именно он — иначе он бы исчез
            // вместе со своим состоянием и фильтр нельзя было бы снять.
            if (equippable) _filters.Add(FilterTag("НАДЕВАЕМОЕ", CnViewState.FilterEquippable));

            // Выбранный тип остаётся в списке, даже когда таких предметов больше нет: иначе чип исчезает вместе
            // со своим состоянием и фильтр нельзя снять. В моде список категорий постоянный (bag.js:395).
            if (_view.bagFilter >= 0 && !types.Contains(_view.bagFilter)) types.Add(_view.bagFilter);

            types.Sort();
            for (int i = 0; i < types.Count; i++)
                _filters.Add(FilterTag(ItemTypeNames.GetDisplayName((ItemType)types[i]), types[i]));
        }

        private VisualElement FilterTag(string label, int filter)
        {
            var tag = CnStyle.Box("cn-bgp__stab");
            tag.AddToClassList("cn-hit");
            if (_view.bagFilter == filter) tag.AddToClassList("is-on");
            tag.Add(CnStyle.Label(label, "cn-bgp__stab-t"));
            tag.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                if (_view.bagFilter == filter) return;
                _view.bagFilter = filter;
                _signature = string.Empty;
            });
            return tag;
        }

        /// <summary>Проходит ли строка фильтр. Трюм не фильтруется — у груза нет типа предмета.</summary>
        private bool Passes(in Entry e)
        {
            if (_view.bagFocus >= 0) return true;

            int filter = _view.bagFilter;
            if (filter == CnViewState.FilterAll) return true;
            if (filter == CnViewState.FilterEquippable) return e.equipSlot != 0;
            return e.type == filter;
        }

        // ------------------------------------------------------------------ строки

        private void BuildRows(CnDataFeed feed)
        {
            _rows.Clear();

            var zone = _actions.Zone;
            var entries = new List<Entry>(32);

            int destination = _view.bagFocus < 0 ? CnViewState.TargetShip(feed, _view, zone) : _view.bagFocus;
            bool hasShip = destination >= 0 && destination < (feed.ships?.Length ?? 0);
            bool reachable = hasShip && CnViewState.ZoneAllows(zone, feed.ships[destination].shipNetworkObjectId);
            _lastDestinationShipId = _view.bagFocus < 0 && hasShip ? feed.ships[destination].shipNetworkObjectId : 0;
            _lastCargoShipId = _view.bagFocus >= 0 && hasShip ? feed.ships[destination].shipNetworkObjectId : 0;
            string receiver = _view.bagFocus >= 0 ? "Личный багаж" : hasShip ? "Трюм · " + feed.ships[destination].displayName : "Нет корабля";
            _port.text = reachable ? "ПРИЁМ   /   " + receiver + "     ·     Потяните строку сюда · Shift — все упаковки"
                : "ПРИЁМ ЗАКРЫТ   /   " + (!hasShip ? "Нет корабля для обмена" : !zone.allowed ? zone.label : "Нужна консоль этого корабля");
            _port.EnableInClassList("is-offline", !reachable);

            int focus = _view.bagFocus;
            if (focus < 0)
            {
                int target = CnViewState.TargetShip(feed, _view, zone);
                ulong shipId = target >= 0 ? feed.ships[target].shipNetworkObjectId : 0;
                bool allowed = CnViewState.ZoneAllows(zone, shipId);

                var items = feed.bagItems ?? new CnBagItem[0];
                for (int i = 0; i < items.Length; i++)
                {
                    var it = items[i];
                    entries.Add(new Entry
                    {
                        fromShip = false,
                        name = string.IsNullOrWhiteSpace(it.itemName) ? "Предмет без названия" : it.itemName,
                        typeLabel = ItemTypeNames.GetDisplayName((ItemType)it.type),
                        type = it.type,
                        equipSlot = it.equipSlot,
                        quantity = it.quantity,
                        weight = it.quantity * it.weightKg,
                        shipId = shipId,
                        inventoryItemId = it.itemId,
                        slotIndex = it.slotIndex,
                        maxStack = it.maxStack,
                        icon = it.icon,
                        packs = _actions.PacksForStore(it.itemId, it.quantity),
                        rate = _actions.StoreRateLabel(it.itemId),
                        allowed = allowed
                    });
                }

                float weight = 0f;
                for (int i = 0; i < entries.Count; i++) weight += entries[i].weight;
                _summary.text = "СЛОТЫ " + items.Length + " / " + feed.bagMaxSlots + " · " + weight.ToString("0.0") + " КГ";
            }
            else
            {
                var ships = feed.ships ?? new CnShipRow[0];
                if (focus >= ships.Length) focus = ships.Length - 1;

                if (focus < 0)
                {
                    _rows.Add(CnStyle.Label("кораблей нет", "cn-bgp__empty"));
                    _summary.text = string.Empty;
                    _footer.text = zone.label;
                    return;
                }

                var ship = ships[focus];
                bool allowed = CnViewState.ZoneAllows(zone, ship.shipNetworkObjectId);

                var cargo = ship.cargoDetail ?? new CnCargoRow[0];
                float weight = 0f;
                int pieces = 0;

                for (int i = 0; i < cargo.Length; i++)
                {
                    var c = cargo[i];
                    weight += c.quantity * c.unitWeight;
                    pieces += c.quantity;

                    entries.Add(new Entry
                    {
                        fromShip = true,
                        name = c.displayName,
                        typeLabel = "груз",
                        quantity = c.quantity,
                        weight = c.quantity * c.unitWeight,
                        dangerous = c.dangerous,
                        fragile = c.fragile,
                        shipId = ship.shipNetworkObjectId,
                        cargoItemId = c.itemId,
                        slotIndex = -1,
                        maxStack = 1,
                        icon = c.icon,
                        packs = _actions.PacksForRetrieve(c.itemId, c.quantity),
                        rate = _actions.RetrieveRateLabel(c.itemId),
                        allowed = allowed
                    });
                }

                string shipName = string.IsNullOrEmpty(ship.displayName) ? "корабль" : ship.displayName;
                _summary.text = shipName.ToUpperInvariant() + " · " + cargo.Length + " ПОЗ. · " + pieces + " ШТ · " +
                                weight.ToString("0.0") + " КГ · СЛОТЫ " + ship.cargoUsed + " / " + ship.cargoMax;
            }

            entries.Sort(Compare);

            if (entries.Count == 0)
            {
                _rows.Add(CnStyle.Label(_view.bagFocus < 0 ? "багаж пуст" : "трюм пуст", "cn-bgp__empty"));
            }
            else
            {
                int shown = 0;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (!Passes(entries[i])) continue;
                    _rows.Add(Row(entries[i], shown == 0));
                    shown++;
                }

                if (shown == 0) _rows.Add(EmptyFilterReset());
            }

            _footer.text = zone.label;
            _footer.EnableInClassList("cn-bgp__zone--on", zone.allowed);
        }

        /// <summary>
        /// Пустая строка фильтра снимает фильтр по клику — так же, как в моде `.bg-empty` вызывает
        /// `resetFilters()` (bag.js:101, 434). Иначе на пустом отборе не видно, как из него выйти.
        /// </summary>
        private VisualElement EmptyFilterReset()
        {
            var empty = CnStyle.Label("ничего не найдено · сбросить", "cn-bgp__empty");
            empty.AddToClassList("cn-clickable");
            empty.AddToClassList("cn-hit");
            empty.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                if (_view.bagFilter == CnViewState.FilterAll) return;
                _view.bagFilter = CnViewState.FilterAll;
                _signature = string.Empty;
            });
            return empty;
        }

        private int Compare(Entry a, Entry b)
        {
            switch (_view.bagSort)
            {
                case CnViewState.SortWeight:
                    return b.weight.CompareTo(a.weight);
                case CnViewState.SortQuantity:
                    return b.quantity.CompareTo(a.quantity);
                case CnViewState.SortDangerous:
                    if (a.dangerous != b.dangerous) return a.dangerous ? -1 : 1;
                    return string.CompareOrdinal(a.name, b.name);
                case CnViewState.SortFragile:
                    if (a.fragile != b.fragile) return a.fragile ? -1 : 1;
                    return string.CompareOrdinal(a.name, b.name);
                default:
                    int byType = string.CompareOrdinal(a.typeLabel, b.typeLabel);
                    return byType != 0 ? byType : string.CompareOrdinal(a.name, b.name);
            }
        }

        private VisualElement Row(Entry entry, bool first)
        {
            var row = CnStyle.Row("cn-bgp__row");
            if (first) row.AddToClassList("is-first");

            bool available = entry.allowed && entry.packs > 0 && entry.shipId != 0;
            var grip = CnStyle.Label(available ? "≡" : "—", "cn-drag-grip");
            row.Add(grip);
            void Transfer() => _onResult?.Invoke(entry.fromShip
                ? _actions.RetrieveFromShip(entry.shipId, entry.cargoItemId, entry.name, entry.quantity, 1)
                : _actions.StoreToShip(entry.shipId, entry.inventoryItemId, entry.name, entry.quantity, 1));

            // T-CN-DRAG01: тянется вся строка, а не только ручка ≡. Для багажа Alt+ЛКМ сразу выбрасывает
            // на землю; у груза трюма такого пути нет — сначала распаковка в багаж.
            var payload = new CnDragPayload
            {
                fromBag = !entry.fromShip,
                inventoryItemId = entry.inventoryItemId,
                slotIndex = entry.slotIndex,
                quantity = entry.quantity,
                maxStack = entry.maxStack,
                equipSlot = entry.equipSlot,
                cargoItemId = entry.cargoItemId,
                shipId = entry.shipId,
                displayName = entry.name,
                icon = entry.icon
            };
            // T-CN-EQUIP03: двойной клик по надеваемому предмету — надеть в его слот. Если слот занят,
            // серверная операция заменяет надетое и возвращает прежний предмет в багаж.
            Action doubleTap = null;
            if (!entry.fromShip && entry.equipSlot != 0)
            {
                var equipEntry = entry;
                row.AddToClassList("cn-bgp__row--equip");
                doubleTap = () =>
                {
                    _onResult?.Invoke(_actions.EquipItemReplacing(equipEntry.inventoryItemId,
                        equipEntry.equipSlot, equipEntry.name));
                    _tip?.Hide();
                };
            }
            _drag?.Attach(row, payload, quickDrop: all => _drag.QuickDrop(payload, all), doubleTap: doubleTap);

            // T-INV-ICON01: иконка предмета/груза в строке багажа.
            var icon = CnStyle.Deco("cn-bgp__icon");
            SetIcon(icon, entry.icon);
            row.Add(icon);

            row.Add(CnStyle.Label(entry.name, "cn-bgp__name"));

            if (!entry.fromShip)
            {
                row.Add(CnStyle.Label(entry.typeLabel, "cn-bgp__type"));
            }
            else
            {
                string flags = (entry.dangerous ? " ⚠" : string.Empty) + (entry.fragile ? " ❄" : string.Empty);
                row.Add(CnStyle.Label(flags.Length > 0 ? flags.Trim() : "—", "cn-bgp__type"));
            }

            row.Add(CnStyle.Label("×" + entry.quantity, "cn-bgp__q"));
            row.Add(CnStyle.Label(entry.weight.ToString("0.0") + " кг", "cn-bgp__w"));

            var act = CnStyle.Control(entry.fromShip ? "В багаж" : "В трюм", "cn-bgp__act", Transfer);
            act.SetEnabled(available);
            act.EnableInClassList("is-blocked", !available);
            row.Add(act);

            // T-INV-STACK01: Shift+ЛКМ — разделить пополам, Ctrl+ЛКМ — отделить 1 шт.
            bool canSplit = !entry.fromShip && entry.quantity > 1 && entry.maxStack > 1 && entry.slotIndex >= 0;
            if (canSplit)
            {
                var splitEntry = entry;
                row.RegisterCallback<MouseDownEvent>(evt =>
                {
                    if (evt.button != 0) return;
                    if (evt.altKey) return;   // Alt+ЛКМ — быстрый сброс на землю, не деление
                    if (!evt.shiftKey && !evt.ctrlKey && !evt.commandKey) return;
                    evt.StopPropagation();
                    int amount = evt.shiftKey ? Mathf.Max(1, splitEntry.quantity / 2) : 1;
                    var state = InventoryClientState.Instance;
                    if (state == null) return;
                    state.RequestSplit(splitEntry.slotIndex, amount);
                    _onResult?.Invoke(CnActionResult.Ok("Отделено: " + amount + " шт."));
                    _tip?.Hide();
                });
                row.AddToClassList("cn-bgp__row--split");
            }

            // Карточка строки (cargo.js tooltip): предмет, количество, вес, курс обмена и честная причина отказа.
            // T-CN-EQUIP03: у надеваемого предмета карточка строится в момент показа — она сравнивает его
            // с надетым в тот же слот (две колонки «НАДЕТО / НОВОЕ» и дельта), поэтому состояние читается
            // заново при каждом наведении, а не на момент постройки строки.
            _tip?.Hover(row, () => Card(entry, available, canSplit));

            // Наведение на предмет — субъект «предмет»: лента подсвечивает линии, которым он нужен.
            string hoverName = entry.name;
            row.RegisterCallback<PointerEnterEvent>(_ =>
            {
                _hoverEntryName = hoverName;
                _hover?.SetItem(hoverName);
            });
            row.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                _hoverEntryName = null;
                _hover?.Clear();
            });

            return row;
        }

        // T-CN01 волна 2: имена предметов, участвующих в рецептах (выходы и входы) — для R-подсказки
        private static HashSet<string> _craftItemNames;

        private static HashSet<string> CraftItemNames()
        {
            if (_craftItemNames != null) return _craftItemNames;
            _craftItemNames = new HashSet<string>();
            var all = RecipeClientRegistry.GetAllRecipes();
            if (all != null)
            {
                foreach (var r in all)
                {
                    if (r == null) continue;
                    if (r.Outputs != null)
                        foreach (var o in r.Outputs)
                            if (o.item != null) _craftItemNames.Add(o.item.itemName ?? o.item.name);
                    if (r.Ingredients != null)
                    {
                        foreach (var ing in r.Ingredients)
                        {
                            if (ing.item != null) _craftItemNames.Add(ing.item.itemName ?? ing.item.name);
                            if (ing.alternatives != null)
                                foreach (var a in ing.alternatives)
                                    if (a != null) _craftItemNames.Add(a.itemName ?? a.name);
                        }
                    }
                }
            }
            return _craftItemNames;
        }

        /// <summary>Карточка строки: для надеваемого — сравнение с надетым плюс строки обмена и сброса.</summary>
        private CnTipCard Card(Entry entry, bool available, bool canSplit)
        {
            bool equippable = !entry.fromShip && entry.equipSlot != 0;
            var card = equippable
                ? CnItemCompare.Build(ToBagItem(entry))
                : CnTipCard.Make(entry.name, "×" + entry.quantity + " · " + entry.weight.ToString("0.0") + " кг", entry.icon);

            if (!string.IsNullOrEmpty(entry.typeLabel)) card.Row("тип", entry.typeLabel);
            if (entry.dangerous) card.Row("свойство", "опасный ⚠");
            if (entry.fragile) card.Row("свойство", "хрупкий ❄");
            // T-CN01 волна 2: предмет участвует в крафте — подсказка перехода по R
            if (CraftItemNames().Contains(entry.name)) card.Row("крафт", "R — как сделать");
            card.Row("курс", string.IsNullOrEmpty(entry.rate) ? "обмена нет" : entry.rate + " · упаковок: " + entry.packs);
            if (!entry.fromShip) card.Row("на землю", "Alt+ЛКМ — 1 шт. · Alt+Shift — весь стак");
            if (canSplit) card.Row("деление", "Shift+ЛКМ — пополам · Ctrl+ЛКМ — 1 шт.");

            // У надеваемого предмета сноска объясняет надевание: зона обменника на экипировку не влияет,
            // её причина уже видна в строке «курс».
            if (equippable)
            {
                return card;
            }

            if (!available)
            {
                card.Foot(!entry.allowed
                    ? _actions.Zone.label
                    : entry.packs <= 0 ? "нет полной упаковки по курсу" : "нет корабля для переноса", 1);
            }
            else
            {
                card.Foot(entry.fromShip
                    ? "потяните строку в багаж · Shift — все упаковки · клик — одна"
                    : "потяните строку в приём · Shift — все упаковки · Alt+ЛКМ — на землю");
            }

            return card;
        }

        private static CnBagItem ToBagItem(in Entry entry)
        {
            return new CnBagItem
            {
                itemId = entry.inventoryItemId,
                itemName = entry.name,
                quantity = entry.quantity,
                weightKg = entry.quantity > 0 ? entry.weight / entry.quantity : 0f,
                equipSlot = entry.equipSlot,
                icon = entry.icon
            };
        }

        /// <summary>T-INV-ICON01: пустой бокс-заглушка, если иконки нет (без «битых» картинок).</summary>
        private static void SetIcon(VisualElement icon, Sprite sprite)
        {
            if (icon == null) return;
            if (sprite != null)
            {
                icon.style.backgroundImage = new StyleBackground(sprite);
                icon.RemoveFromClassList("is-empty");
            }
            else
            {
                icon.style.backgroundImage = new StyleBackground(StyleKeyword.Null);
                icon.AddToClassList("is-empty");
            }
        }

        private string BuildTooltip(Entry entry, bool available)
        {
            var sb = new StringBuilder(96);
            sb.Append(entry.name).Append(" ×").Append(entry.quantity).Append(" · ").Append(entry.weight.ToString("0.0"))
              .Append(" кг");

            if (!string.IsNullOrEmpty(entry.rate)) sb.Append('\n').Append("курс: ").Append(entry.rate).Append(" · упаковок: ").Append(entry.packs);

            if (!available)
            {
                sb.Append('\n').Append(!entry.allowed
                    ? _actions.Zone.label
                    : entry.packs <= 0 ? "нет полной упаковки по курсу" : "нет корабля для переноса");
            }

            return sb.ToString();
        }
    }
}
