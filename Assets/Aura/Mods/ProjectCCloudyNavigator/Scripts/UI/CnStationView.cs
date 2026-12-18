// Cloudy Navigator — левая станция по src/home.js мода.
//
// Порядок блоков как в моде: шапка → прибор-календарь → STR/DEX/INT → кольцо слотов (5 | ниша + кредиты | 5)
// → МОДУЛИ I–III → репутация (последний и единственный гибкий блок, тянется до низа панели).
// Станция недвижима: ширину задаёт окно, высоту — сама колонка; ни лента, ни док её не меняют.
//
// Всё только читает CnDataFeed. Слоты — реальная экипировка (EquipmentClientState, EquipSlot Head…Module3);
// HP — PlayerTarget; кредиты — MarketClientState (как легаси); репутация — ReputationClientState + тиры ассетов.
// Где источника нет — прочерк, а не заглушка.
//
// Ступени компактности (home.js STAGES): если колонке не хватает высоты, ужимается только кольцо слотов
// (ниша под фигуру), остальные блоки и ширина станции не меняются.
using System;
using ProjectC.Equipment;
using ProjectCCloudyNavigator.Actions;
using ProjectCCloudyNavigator.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Левая панель персонажа.</summary>
    public sealed class CnStationView
    {
        private const float RingHeight = 200f;      // 5 слотов по 36 + 4 зазора по 5 (home.js --nicheH)
        private const float RingMin = 108f;          // последняя ступень STAGES
        private const float SlotGap = 5f;

        /// <summary>Индекс первого слота модулей (EquipmentData.SlotToIndex: Module1…3 → 10…12).</summary>
        public const int FirstModuleSlot = 10;
        private const float RepRowHeight = 27f;

        /// <summary>EquipSlot Head…WeaponOff → 0…9, Module1…3 → 10…12 (EquipmentData.SlotToIndex).</summary>
        private static readonly int[] LeftSlots = { 0, 1, 2, 3, 4 };      // Head, Chest, Legs, Feet, Back
        private static readonly int[] RightSlots = { 5, 6, 7, 8, 9 };     // Hands, Accessory1/2, WeaponMain/Off
        private static readonly int[] ModuleSlots = { 10, 11, 12 };       // Module1…3

        private static readonly string[] SlotNames =
        {
            "Голова", "Торс", "Ноги", "Обувь", "Спина", "Руки", "Аксессуар I", "Аксессуар II",
            "Основное оружие", "Вторая рука", "Модуль I", "Модуль II", "Модуль III"
        };

        private static readonly string[] SlotCodes =
        {
            "ГОЛ", "ТОР", "НОГ", "ОБВ", "СПН", "РУК", "АК I", "АК II", "ОРЖ", "ЛЕВ", "I", "II", "III"
        };

        /// <summary>Имя слота экипировки по индексу 0…12 — общее для подсказок станции и сравнения предметов.</summary>
        public static string SlotName(int index) =>
            index >= 0 && index < SlotNames.Length ? SlotNames[index] : "слот";

        private readonly VisualElement _root;
        private readonly VisualElement _previewHost;
        private readonly VisualElement _nicheAct;
        private readonly VisualElement _fig;
        private readonly VisualElement[] _slots = new VisualElement[13];
        private readonly Label[] _slotText = new Label[13];
        private readonly VisualElement[] _slotIcon = new VisualElement[13];   // T-INV-ICON01
        private readonly Label _dropHint;
        private int _dropSlot = -1;

        // T-CN-UNEQUIP01: жесты снятия надетого предмета — меню ЛКМ, 2×ЛКМ, ПКМ, перетаскивание.
        private readonly CnDragPayload[] _slotPayloads = new CnDragPayload[13];
        private readonly bool[] _slotWorn = new bool[13];
        private readonly IManipulator[] _slotManipulators = new IManipulator[13];
        private VisualElement _slotMenu;
        private Label _slotMenuTitle;
        private Button _slotMenuOpen;
        private int _menuSlot = -1;
        private VisualElement _menuPanelRoot;

        private readonly Label _calDate;
        private readonly VisualElement[] _calCells = new VisualElement[CnDataFeed.DaysPerWeek];
        private readonly Label _calTime;
        private readonly Label _calCount;

        private readonly Label _str;
        private readonly Label _dex;
        private readonly Label _int;

        private readonly Label _hpValue;
        private readonly VisualElement _hpRow;
        private readonly VisualElement _hpFill;
        private readonly Label _credits;
        private readonly VisualElement _cr;

        // Клетки STR/DEX/INT и их ключи: подсветка приходит из шины наведения ключом, как home.setHighlight(stats).
        private static readonly string[] StatKeys = { "str", "dex", "int" };
        private readonly VisualElement[] _statCells = new VisualElement[3];

        private readonly CnTip _tip;
        private readonly CnHover _hover;
        private readonly CnItemDrag _drag;

        private readonly VisualElement _rel;
        private readonly Label _relCount;
        private readonly VisualElement _relRows;

        private readonly CnSkillsView _skills;
        private Action<bool> _onOpenSkills;
        private Action _onOpenCalendar;
        private Action _onOpenRel;

        private string[] _weekdayNames;
        private readonly string[] _slotItem = new string[13];
        private bool _hasEquipData;

        private CnFactionRow[] _repRowsSource;
        private string _repSignature = string.Empty;
        private int _calWeekday = -1;
        private int _hpLast = int.MinValue;   // прошлое значение HP: вспышка chflash только на смене
        private float _lastHeight = -1f;
        private int _repFit = 6;

        public VisualElement Root => _root;

        /// <summary>Запрос графа навыков: false — боевые, true — социальные. Ставит окно.</summary>
        public Action<bool> OnOpenSkills
        {
            get => _onOpenSkills;
            set => _onOpenSkills = value;
        }

        /// <summary>Клик по прибору-календарю: полный календарь года. Ставит окно.</summary>
        public Action OnOpenCalendar
        {
            get => _onOpenCalendar;
            set => _onOpenCalendar = value;
        }

        /// <summary>Клик по блоку репутации: полный список отношений. Ставит окно.</summary>
        public Action OnOpenRel
        {
            get => _onOpenRel;
            set => _onOpenRel = value;
        }

        /// <summary>Клик по слоту кольца: индекс EquipmentData.SlotToIndex (0…9 экипировка, 10…12 модули).</summary>
        public Action<int> OnSlotClick { get; set; }

        /// <summary>Результат снятия по клику/меню — окно ставит сюда строку «СЕЙЧАС» (как у попапов).</summary>
        public Action<CnActionResult> OnResult { get; set; }

        /// <summary>Ниша под фигуру персонажа: сюда окно кладёт элемент <see cref="CnFigure"/>.</summary>
        public VisualElement PreviewHost => _previewHost;

        /// <summary>Строка под фигурой: сюда окно кладёт кнопку «ИЗМЕНИТЬ ВНЕШНОСТЬ» на месте снятого 3D-вьюера.</summary>
        public VisualElement NicheActionsHost => _nicheAct;

        public CnStationView(CnTip tip, CnHover hover, CnItemDrag drag = null)
        {
            _tip = tip;
            _hover = hover;
            _drag = drag;

            _root = CnStyle.Box("cn-station");
            CnStyle.Fill(_root, CnStyle.Veil, 0.70f);
            _root.RegisterCallback<GeometryChangedEvent>(_ => Fit());

            // ---- шапка
            _root.Add(CnStyle.Label("ПЕРСОНАЖ", "cn-home__kicker"));

            // ---- прибор-календарь (calendar.js .cal)
            var cal = CnStyle.Box("cn-cal");
            CnStyle.Fill(cal, CnStyle.Veil, 0.6f);

            // 06 §5: .cal > .halo-calhair — латунный волосок 1 × 13 px у левого края прибора (top 5, left −1).
            CnStyle.Bar(cal, -1f, 5f, 1f, 13f, CnStyle.BrassDeep, 0.65f);

            cal.Add(CnStyle.Label("СЕГОДНЯ", "cn-cal__k"));
            _calDate = CnStyle.Label("—", "cn-cal__date");
            cal.Add(_calDate);

            var week = CnStyle.Row("cn-cal__week");
            for (int i = 0; i < _calCells.Length; i++)
            {
                var cell = CnStyle.Box("cn-cal__cell");
                if (i == 0) cell.AddToClassList("is-first");
                CnStyle.Fill(cell, CnStyle.VeilSoft, 0.7f);

                // 06 §6: .cal-cell > .halo-calpulse — рамка 3 px, rgba(120,184,145,.9). 06 §8: calpulse .9 s
                // (scale 1 → 2.07, opacity .9 → 0). Кольцо погашено, показывает его CnHaloFx на смене дня.
                var calPulse = CnStyle.Ring(cell, 0f, 3f, CnStyle.Accent, 0.9f);
                if (calPulse != null)
                {
                    calPulse.AddToClassList(CnHaloFx.PulseClass);
                    calPulse.style.display = DisplayStyle.None;
                }

                _calCells[i] = cell;
                week.Add(cell);

                int day = i;
                _tip?.Hover(cell, () => CnTipCard.Make(WeekdayName(day), "день недели"));
            }
            cal.Add(week);

            var foot = CnStyle.Row("cn-cal__foot");
            _calTime = CnStyle.Label("—", "cn-cal__time");
            foot.Add(_calTime);
            foot.Add(CnStyle.Box("cn-grow"));
            _calCount = CnStyle.Label(string.Empty, "cn-cal__count");
            foot.Add(_calCount);
            cal.Add(foot);

            // Прибор — вход в полный календарь года (как в моде: клик по календарю открывает окно).
            // Наведение показывает карточку дня из тех же данных, что и прибор: своих чисел карточка не считает.
            cal.AddToClassList("cn-clickable");
            _tip?.Hover(cal, () =>
            {
                var card = CnTipCard.Make("КАЛЕНДАРЬ", _calDate.text);
                card.Row("время", _calTime.text);
                card.Row("год", _calCount.text);
                return card.Foot("клик — год целиком");
            });
            cal.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                _onOpenCalendar?.Invoke();
            });
            _root.Add(cal);

            // ---- характеристики
            var stats = CnStyle.Row("cn-stats");
            _str = AddStat(stats, 0, "STR", true);
            _dex = AddStat(stats, 1, "DEX", false);
            _int = AddStat(stats, 2, "INT", false);
            _root.Add(stats);
            _root.Add(CnStyle.Label("ЭКИПИРОВКА", "cn-home__section"));

            // ---- кольцо слотов: 5 | ниша + кредиты | 5
            _fig = CnStyle.Row("cn-fig");
            _fig.style.alignItems = Align.Stretch;
            _fig.Add(SlotColumn(LeftSlots));

            var cent = CnStyle.Box("cn-cent");

            var niche = CnStyle.Box("cn-niche");

            // 06 §4: .hm-niche > .halo-nichen — внутренний ореол rgba(47,124,80,.16), радиус 2px.
            CnStyle.HaloInner(niche, 12, CnStyle.GasBright, 0.16f);

            var hpRow = CnStyle.Row("cn-hp");
            hpRow.Add(CnStyle.Label("HP", "cn-hp__k"));
            hpRow.Add(CnStyle.Box("cn-grow"));
            _hpValue = CnStyle.Label("—", "cn-hp__v");
            hpRow.Add(_hpValue);
            niche.Add(hpRow);

            // 06 §6: .ch-hp > .halo-chhp — рамка 1 px, rgba(74,87,76,.7). 06 §8: chflash .36 s по смене HP:
            // в моде keyframe менял цвет рамки, здесь у рамки-импульса тот же вылет и гаснет прозрачность.
            CnStyle.Ring(hpRow, 0f, 1f, CnStyle.VeilEdge, 0.7f);
            var hpFlash = CnStyle.Ring(hpRow, 0f, 1f, CnStyle.Accent, 0.9f);
            if (hpFlash != null)
            {
                hpFlash.AddToClassList(CnHaloFx.PulseClass);
                hpFlash.style.display = DisplayStyle.None;
            }

            _hpRow = hpRow;

            var hpBar = CnStyle.Box("cn-hp__bar");
            CnStyle.Fill(hpBar, CnStyle.DangerLine, 0.35f);
            _hpFill = CnStyle.Box("cn-hp__fill");
            hpBar.Add(_hpFill);
            niche.Add(hpBar);

            _previewHost = CnStyle.Box("cn-niche__fig");
            niche.Add(_previewHost);

            // Кнопку сюда кладёт окно: у вида нет действий, он только даёт место под фигурой.
            _nicheAct = CnStyle.Row("cn-niche__act");
            niche.Add(_nicheAct);
            cent.Add(niche);

            _cr = CnStyle.Box("cn-cr");
            CnStyle.Fill(_cr, CnStyle.Veil, 0.68f);
            _cr.Add(CnStyle.Label("КРЕДИТЫ", "cn-cr__k"));
            _credits = CnStyle.Label("—", "cn-cr__v");
            _cr.Add(_credits);
            cent.Add(_cr);

            // Кредиты — тот же субъект наведения, что .hm-cr мода ({stat:'credits'}), плюс карточка с числом.
            _cr.RegisterCallback<PointerEnterEvent>(_ => _hover?.SetStat("credits"));
            _cr.RegisterCallback<PointerLeaveEvent>(_ => _hover?.Clear());
            _tip?.Hover(_cr, () =>
            {
                var card = CnTipCard.Make("КРЕДИТЫ", _credits.text);
                return card.Foot("торговый счёт");
            });

            _fig.Add(cent);
            _fig.Add(SlotColumn(RightSlots));

            // T-CN-EQUIP04: подсказка над нишей — какой слот раскрыт под перетаскиваемый предмет.
            _dropHint = CnStyle.Label(string.Empty, "cn-drop-hint");
            _dropHint.pickingMode = PickingMode.Ignore;
            _dropHint.style.display = DisplayStyle.None;
            _fig.Add(_dropHint);
            _root.Add(_fig);

            // ---- модули I–III (вне кольца, высота не сжимается)
            var mods = CnStyle.Row("cn-mods");
            for (int i = 0; i < ModuleSlots.Length; i++)
            {
                var slot = MakeSlot(ModuleSlots[i]);
                slot.AddToClassList("cn-slot--mod");
                if (i == 0) slot.AddToClassList("is-first");
                mods.Add(slot);
            }
            _root.Add(mods);

            // ---- навыки: шесть слотов и вход в социальный граф (под модулями, над репутацией)
            _skills = new CnSkillsView(_tip);
            _skills.OnOpen = social => _onOpenSkills?.Invoke(social);
            _root.Add(_skills.Root);

            // ---- репутация: последний гибкий блок
            _rel = CnStyle.Box("cn-rel");
            var relHead = CnStyle.Row("cn-rel__head");
            relHead.Add(CnStyle.Label("СВЯЗИ И РЕПУТАЦИЯ", "cn-rel__t"));
            relHead.Add(CnStyle.Box("cn-grow"));
            _relCount = CnStyle.Label(string.Empty, "cn-rel__n");
            relHead.Add(_relCount);
            relHead.Add(CnStyle.Label("›", "cn-rel__open"));
            _rel.Add(relHead);
            _relRows = CnStyle.Box("cn-rel__rows");
            _rel.Add(_relRows);
            _rel.AddToClassList("cn-clickable");
            _tip?.Hover(_rel, () =>
            {
                var card = CnTipCard.Make("ОТНОШЕНИЯ", _relCount.text + " фракций");
                return card.Foot("клик — фракции и люди");
            });
            _rel.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                _onOpenRel?.Invoke();
            });
            _rel.RegisterCallback<GeometryChangedEvent>(_ => FitReputation());
            _root.Add(_rel);

            // T-CN-EQUIP04: вся станция — одна зона экипировки. При наведении предмета из багажа
            // раскрывается его слот (рамка, свечение, подсказка), а сброс в любом месте поля персонажа
            // надевает предмет в этот слот. Раньше целью были только сами слоты 36×36 px: промах мимо
            // них молча возвращал предмет, и ни один слот не показывал, куда его можно надеть.
            if (_drag != null)
            {
                _drag.SetTarget(_root, new CnDropTarget
                {
                    Accepts = payload => payload != null && payload.fromBag && payload.equipSlot != 0 &&
                                         EquipmentData.SlotToIndex((EquipSlot)payload.equipSlot) >= 0,
                    CanDrop = payload => CanDropEquip(payload),
                    OnHot = ShowEquipDrop,
                    OnLeave = ClearEquipDrop,
                    Drop = (payload, all) =>
                    {
                        if (!CanDropEquip(payload)) return CnActionResult.Fail("этот предмет уже надет");
                        return _drag.EquipToSlot(payload, payload.equipSlot);
                    }
                });
            }

            BuildSlotMenu();
            _root.RegisterCallback<AttachToPanelEvent>(OnStationAttached);
            _root.RegisterCallback<DetachFromPanelEvent>(OnStationDetached);
            if (_drag != null) _drag.DragBegan += CloseSlotMenu;
        }

        // ------------------------------------------------------------------ постройка

        private Label AddStat(VisualElement row, int index, string key, bool first)
        {
            var cell = CnStyle.Box("cn-stat");
            if (first) cell.AddToClassList("is-first");
            CnStyle.Fill(cell, CnStyle.Veil, 0.6f);
            cell.Add(CnStyle.Label(key, "cn-stat__k"));
            var value = CnStyle.Label("—", "cn-stat__v");
            cell.Add(value);
            row.Add(cell);

            _statCells[index] = cell;

            // Наведение на характеристику — подсветка (.hm-stat.hl мода) и карточка со значением из данных игры.
            string statKey = StatKeys[index];
            cell.RegisterCallback<PointerEnterEvent>(_ => _hover?.SetStat(statKey));
            cell.RegisterCallback<PointerLeaveEvent>(_ => _hover?.Clear());
            _tip?.Hover(cell, () => CnTipCard.Make(key, value.text).Foot("характеристика персонажа"));

            return value;
        }

        private VisualElement SlotColumn(int[] indices)
        {
            var col = CnStyle.Box("cn-col");
            for (int i = 0; i < indices.Length; i++)
            {
                var slot = MakeSlot(indices[i]);
                if (i == 0) slot.AddToClassList("is-first");
                col.Add(slot);
            }
            return col;
        }

        private VisualElement MakeSlot(int index)
        {
            var slot = CnStyle.Box("cn-slot");
            slot.AddToClassList("cn-slot--empty");
            CnStyle.Fill(slot, CnStyle.Veil, 0.4f);

            // Свечение слота (06 §3: .hm-slot > .halo-hmslot — полосы 12/12/12, rgba(120,184,145,.55),
            // opacity 0→1 при .hl за .15s). Взяты полосы, а не радиальный .halo-rad: рампа полос прозрачна
            // в середине, поэтому ореол не заливает заливку и подпись слота. Обрезка содержимого ушла
            // в .cn-slot__in (CN_Window.uss), сам слот больше не режет себя.
            var glow = CnStyle.HaloShadow(slot, 12, 12, 12, CnStyle.Accent, 0.55f);
            glow?.AddToClassList("cn-halo--lit");

            var inner = CnStyle.Box("cn-slot__in");
            // T-INV-ICON01: иконка надетого предмета (заменяет буквенную аббревиатуру).
            var icon = CnStyle.Deco("cn-slot__icon");
            icon.style.display = DisplayStyle.None;
            inner.Add(icon);
            var text = CnStyle.Label(SlotCodes[index], "cn-slot__t");
            inner.Add(text);
            slot.Add(inner);
            _slots[index] = slot;
            _slotText[index] = text;
            _slotIcon[index] = icon;

            // T-CN-UNEQUIP01: данные надетого слота для жестов снятия (обновляются в RefreshEquipment).
            _slotPayloads[index] = new CnDragPayload
            {
                fromBag = false,
                fromEquip = true,
                slotIndex = index,
                equipSlot = (byte)EquipmentData.IndexToSlot(index),
                quantity = 1,
                maxStack = 1,
                displayName = SlotNames[index]
            };

            // Наведение на слот (home.js): карточка «что надето» и подсветка этого слота в кольце.
            int slotIndex = index;
            slot.RegisterCallback<PointerEnterEvent>(_ => _hover?.SetSlot(slotIndex));
            slot.RegisterCallback<PointerLeaveEvent>(_ => _hover?.Clear());
            _tip?.Hover(slot, () => SlotCard(slotIndex));

            // Клик по слоту — переход к тому, что в нём живёт: экипировка → багаж с фильтром «надеваемое»,
            // модули → вкладка МОДУЛИ окна корабля. Занятый слот ведёт манипулятор T-CN-UNEQUIP01
            // (ЛКМ — меню, 2×ЛКМ / ПКМ — снять), пустой — по-прежнему сразу переходит к содержимому.
            slot.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                if (_drag != null && _drag.IsDragging) return;
                if (_drag != null && _slotWorn[slotIndex]) return;
                CloseSlotMenu();
                OnSlotClick?.Invoke(slotIndex);
            });

            return slot;
        }

        // ------------------------------------------------------------------ перетаскивание экипировки (T-CN-EQUIP04)

        /// <summary>Можно ли надеть этот предмет багажа: слот известен, предмет не уже надетый в нём.</summary>
        private static bool CanDropEquip(CnDragPayload payload)
        {
            if (payload == null || !payload.fromBag || payload.equipSlot == 0 || payload.inventoryItemId <= 0)
                return false;
            int slotIndex = EquipmentData.SlotToIndex((EquipSlot)payload.equipSlot);
            if (slotIndex < 0) return false;
            return !IsSameEquipped(slotIndex, payload.inventoryItemId);
        }

        /// <summary>В слоте уже лежит этот же предмет (замена ничего не изменит).</summary>
        private static bool IsSameEquipped(int slotIndex, int inventoryItemId)
        {
            var snapshot = EquipmentClientState.Instance?.CurrentSnapshot;
            if (snapshot == null) return false;
            var equip = snapshot.Value.equip;
            if (!IsSlotOccupied(slotIndex)) return false;
            return equip.slotItemIds != null && slotIndex < equip.slotItemIds.Length &&
                   equip.slotItemIds[slotIndex] == inventoryItemId;
        }

        private static bool IsSlotOccupied(int slotIndex)
        {
            var snapshot = EquipmentClientState.Instance?.CurrentSnapshot;
            if (snapshot == null) return false;
            var occupied = snapshot.Value.equip.slotOccupied;
            return occupied != null && slotIndex >= 0 && slotIndex < occupied.Length && occupied[slotIndex] != 0;
        }

        /// <summary>Раскрыть слот под перетаскиваемый предмет: рамка и свечение слота, остальные слоты приглушены.</summary>
        private void ShowEquipDrop(CnDragPayload payload, bool canDrop)
        {
            int slotIndex = payload != null ? EquipmentData.SlotToIndex((EquipSlot)payload.equipSlot) : -1;
            if (slotIndex < 0 || slotIndex >= _slots.Length)
            {
                ClearEquipDrop();
                return;
            }

            if (_dropSlot != slotIndex)
            {
                ClearEquipDrop();
                _dropSlot = slotIndex;
                _root.AddToClassList("is-drop-active");
            }

            var slot = _slots[slotIndex];
            if (slot == null) return;
            slot.AddToClassList("cn-drop-slot");
            slot.EnableInClassList("cn-drop-ok", canDrop);
            slot.EnableInClassList("cn-drop-blocked", !canDrop);
            CnStyle.Fill(slot, canDrop ? CnStyle.Brass : CnStyle.DangerLine, canDrop ? 0.26f : 0.18f);

            for (int i = 0; i < _slots.Length; i++)
            {
                var other = _slots[i];
                if (other != null) other.EnableInClassList("is-drop-fade", i != slotIndex);
            }

            _dropHint.text = canDrop
                ? (IsSlotOccupied(slotIndex) ? "ЗАМЕНИТЬ: " : "НАТЬ: ") + SlotNames[slotIndex]
                : IsSameEquipped(slotIndex, payload.inventoryItemId) ? "УЖЕ НАДЕТО" : "НЕЛЬЗЯ НАДЕТЬ";
            _dropHint.EnableInClassList("cn-drop-hint--blocked", !canDrop);
            _dropHint.style.display = DisplayStyle.Flex;
        }

        /// <summary>Снять раскрытие слота и вернуть обычную заливку.</summary>
        private void ClearEquipDrop()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                var slot = _slots[i];
                if (slot == null) continue;
                slot.RemoveFromClassList("cn-drop-slot");
                slot.RemoveFromClassList("cn-drop-ok");
                slot.RemoveFromClassList("cn-drop-blocked");
                slot.RemoveFromClassList("is-drop-fade");
            }

            if (_dropSlot >= 0 && _dropSlot < _slots.Length)
            {
                var slot = _slots[_dropSlot];
                bool empty = slot.ClassListContains("cn-slot--empty");
                CnStyle.Fill(slot, CnStyle.Veil, empty ? 0.4f : 0.72f);
            }

            _dropSlot = -1;
            _root.RemoveFromClassList("is-drop-active");
            if (_dropHint != null)
            {
                _dropHint.style.display = DisplayStyle.None;
                _dropHint.text = string.Empty;
            }
        }

        // ------------------------------------------------------------------ снятие предметов (T-CN-UNEQUIP01)

        /// <summary>
        /// Меню надетого слота по ЛКМ: заголовок с именем предмета, кнопка «СНЯТЬ» и переход
        /// к содержимому слота (багаж / модули корабля) — прежний одиночный клик сохранён.
        /// Живёт внутри .cn-fig абсолютом: там нет отступов и рамок, поэтому координаты слота точные.
        /// </summary>
        private void BuildSlotMenu()
        {
            _slotMenu = CnStyle.Box("cn-slot-menu");
            _slotMenu.style.display = DisplayStyle.None;
            _slotMenu.style.position = Position.Absolute;

            _slotMenuTitle = CnStyle.Label(string.Empty, "cn-slot-menu__title");
            _slotMenu.Add(_slotMenuTitle);

            _slotMenu.Add(CnStyle.Control("СНЯТЬ", "cn-slot-menu__btn cn-slot-menu__btn--primary", OnMenuUnequip));
            _slotMenuOpen = CnStyle.Control("В БАГАЖ", "cn-slot-menu__btn", OnMenuOpen);
            _slotMenu.Add(_slotMenuOpen);

            _slotMenu.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (_menuSlot >= 0) PositionSlotMenu();
            });

            _fig.Add(_slotMenu);
        }

        private void OnStationAttached(AttachToPanelEvent evt)
        {
            if (!ReferenceEquals(evt.target, _root)) return;
            var panelRoot = _root.panel != null ? _root.panel.visualTree : null;
            if (panelRoot == null || ReferenceEquals(panelRoot, _menuPanelRoot)) return;
            DetachPanelHandler();
            _menuPanelRoot = panelRoot;
            _menuPanelRoot.RegisterCallback<PointerDownEvent>(OnAnyPointerDown, TrickleDown.TrickleDown);
        }

        private void OnStationDetached(DetachFromPanelEvent evt)
        {
            if (!ReferenceEquals(evt.target, _root)) return;
            DetachPanelHandler();
            CloseSlotMenu();
        }

        private void DetachPanelHandler()
        {
            if (_menuPanelRoot != null)
                _menuPanelRoot.UnregisterCallback<PointerDownEvent>(OnAnyPointerDown, TrickleDown.TrickleDown);
            _menuPanelRoot = null;
        }

        /// <summary>Клик мимо меню и его слота закрывает меню (клик по другому слоту откроет своё).</summary>
        private void OnAnyPointerDown(PointerDownEvent evt)
        {
            if (_menuSlot < 0) return;
            var target = evt.target as VisualElement;
            if (target == null)
            {
                CloseSlotMenu();
                return;
            }
            if (IsInside(_slotMenu, target)) return;
            if (_menuSlot >= 0 && _menuSlot < _slots.Length && IsInside(_slots[_menuSlot], target)) return;
            CloseSlotMenu();
        }

        private static bool IsInside(VisualElement root, VisualElement target)
        {
            if (root == null || target == null) return false;
            return root == target || root.Contains(target);
        }

        private void OpenSlotMenu(int slotIndex)
        {
            if (_slotMenu == null || slotIndex < 0 || slotIndex >= _slots.Length || !_slotWorn[slotIndex]) return;
            _menuSlot = slotIndex;
            string name = _slotItem[slotIndex];
            _slotMenuTitle.text = string.IsNullOrEmpty(name) ? SlotNames[slotIndex] : name;
            _slotMenuOpen.text = slotIndex < FirstModuleSlot ? "В БАГАЖ" : "МОДУЛИ КОРАБЛЯ";
            _tip?.Hide();
            _slotMenu.style.display = DisplayStyle.Flex;
            _slotMenu.BringToFront();
            PositionSlotMenu();
            _slotMenu.schedule.Execute(PositionSlotMenu);
        }

        /// <summary>Поставить меню на высоту надетого слота; высота меню — по факту после раскладки.</summary>
        private void PositionSlotMenu()
        {
            if (_slotMenu == null || _menuSlot < 0 || _menuSlot >= _slots.Length) return;
            var slot = _slots[_menuSlot];
            if (slot == null) return;

            float height = _slotMenu.layout.height;
            if (float.IsNaN(height) || height <= 0f) height = 76f;
            float figHeight = _fig.layout.height;
            if (float.IsNaN(figHeight) || figHeight <= 0f) figHeight = RingHeight;

            Vector2 center = _fig.WorldToLocal(slot.worldBound.center);
            float top = Mathf.Clamp(center.y - height * 0.5f, 2f, Mathf.Max(2f, figHeight - height - 2f));
            _slotMenu.style.top = Mathf.Round(top);
        }

        /// <summary>Закрыть меню слота (окно зовёт при открытии/закрытии навигатора, станция — при драге и смене данных).</summary>
        public void CloseSlotMenu()
        {
            if (_menuSlot < 0) return;
            _menuSlot = -1;
            if (_slotMenu != null) _slotMenu.style.display = DisplayStyle.None;
        }

        private void OnMenuUnequip()
        {
            int slotIndex = _menuSlot;
            if (slotIndex < 0) return;
            UnequipSlot(slotIndex);
        }

        private void OnMenuOpen()
        {
            int slotIndex = _menuSlot;
            if (slotIndex < 0) return;
            CloseSlotMenu();
            OnSlotClick?.Invoke(slotIndex);
        }

        /// <summary>Одиночный ЛКМ по надетому слоту (после окна ожидания двойного клика): открыть/закрыть меню.</summary>
        private void OnSlotLeftClick(int slotIndex)
        {
            if (_drag != null && _drag.IsDragging) return;
            if (slotIndex < 0 || slotIndex >= _slots.Length || !_slotWorn[slotIndex]) return;
            if (_menuSlot == slotIndex) CloseSlotMenu();
            else OpenSlotMenu(slotIndex);
        }

        /// <summary>Снять предмет со слота: 2×ЛКМ, ПКМ, кнопка меню «СНЯТЬ».</summary>
        private void UnequipSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slots.Length) return;
            if (!_slotWorn[slotIndex]) return;
            CloseSlotMenu();
            var payload = _slotPayloads[slotIndex];
            var result = _drag != null
                ? _drag.UnequipSlot(payload)
                : CnActionResult.Fail("нечего снять");
            if (!string.IsNullOrEmpty(result.message)) OnResult?.Invoke(result);
        }

        /// <summary>Занятый слот получает манипулятор драга/кликов, пустой — теряет его (клик снова ведёт в багаж).</summary>
        private void SyncSlotManipulator(int index)
        {
            if (_drag == null) return;
            var slot = _slots[index];
            if (slot == null) return;

            if (_slotWorn[index])
            {
                if (_slotManipulators[index] != null) return;
                int slotIndex = index;
                _slotManipulators[index] = _drag.Attach(slot, _slotPayloads[index],
                    tap: () => OnSlotLeftClick(slotIndex),
                    doubleTap: () => UnequipSlot(slotIndex),
                    rightTap: () => UnequipSlot(slotIndex));
            }
            else
            {
                if (_slotManipulators[index] == null) return;
                slot.RemoveManipulator(_slotManipulators[index]);
                _slotManipulators[index] = null;
                if (_menuSlot == index) CloseSlotMenu();
            }
        }

        // ------------------------------------------------------------------ данные

        public void Refresh(CnDataFeed feed)
        {
            if (feed == null) return;

            RefreshCalendar(feed);
            RefreshStats(feed);
            RefreshHp(feed);
            _credits.text = feed.hasCredits ? FormatCredits(feed.credits) : "—";
            RefreshEquipment(feed);
            _skills.Refresh(feed);
            RefreshReputation(feed);
        }

        /// <summary>Формат легаси «{0:F0} CR» с разрядами, как fmtCR мода.</summary>
        public static string FormatCredits(float credits)
        {
            return Mathf.FloorToInt(credits).ToString("#,0").Replace(',', ' ').Replace('\u00a0', ' ') + " CR";
        }

        private void RefreshCalendar(CnDataFeed feed)
        {
            if (!feed.hasTime)
            {
                _calDate.text = "нет данных календаря";
                _calTime.text = "—";
                _calCount.text = string.Empty;
                SetToday(-1, null);
                return;
            }

            _calDate.text = feed.monthName + " " + feed.day + " · " + feed.weekdayName;

            int hours = Mathf.FloorToInt(feed.timeOfDay) % 24;
            int minutes = Mathf.FloorToInt((feed.timeOfDay - Mathf.Floor(feed.timeOfDay)) * 60f);
            _calTime.text = hours.ToString("00") + ":" + minutes.ToString("00");
            _calCount.text = feed.year + " Г. · Д " + feed.dayOfYear;

            SetToday(feed.weekday, feed.weekdayNames);
        }

        private void SetToday(int weekday, string[] names)
        {
            if (weekday == _calWeekday) return;
            _calWeekday = weekday;

            for (int i = 0; i < _calCells.Length; i++)
            {
                bool today = i == weekday;
                var cell = _calCells[i];
                cell.EnableInClassList("cn-cal__cell--today", today);
                if (today) cell.style.backgroundColor = CnStyle.GasMid;
                else CnStyle.Fill(cell, CnStyle.VeilSoft, 0.7f);
            }

            _weekdayNames = names;

            // Пульс клетки «сегодня» (06 §8: calpulse .9 s, scale 1 → 2.07, opacity .9 → 0).
            if (weekday >= 0 && weekday < _calCells.Length) CnHaloFx.Pulse(_calCells[weekday], 0.9f, 2.07f, 0.9f);
        }

        private string WeekdayName(int index)
        {
            return _weekdayNames != null && index >= 0 && index < _weekdayNames.Length && !string.IsNullOrEmpty(_weekdayNames[index])
                ? _weekdayNames[index]
                : "день " + (index + 1);
        }

        /// <summary>
        /// Карточка слота (home.js tooltip.hover на hm-slot): что надето и его характеристики из ассета
        /// предмета. Данные те же, что у сравнения в багаже (CnItemCompare), поэтому обе карточки согласованы.
        /// </summary>
        private CnTipCard SlotCard(int index)
        {
            return CnItemCompare.SlotCard(index, SlotNames[index], _slotItem[index], _hasEquipData);
        }

        private void RefreshStats(CnDataFeed feed)
        {
            _str.text = feed.hasStats ? Mathf.RoundToInt(feed.strength).ToString() : "—";
            _dex.text = feed.hasStats ? Mathf.RoundToInt(feed.dexterity).ToString() : "—";
            _int.text = feed.hasStats ? Mathf.RoundToInt(feed.intelligence).ToString() : "—";
        }

        private void RefreshHp(CnDataFeed feed)
        {
            if (!feed.hasHp)
            {
                _hpValue.text = "—";
                _hpFill.style.width = Length.Percent(0f);
                _hpLast = int.MinValue;
                return;
            }

            // chflash (06 §8): импульс только на смене значения — первый прочитанный HP вспышкой не считается.
            if (_hpLast != int.MinValue && _hpLast != feed.currentHp) CnHaloFx.Pulse(_hpRow, 0.36f, 1f, 0.9f);
            _hpLast = feed.currentHp;

            _hpValue.text = feed.currentHp + " / " + feed.maxHp;
            float pct = feed.maxHp > 0 ? Mathf.Clamp01((float)feed.currentHp / feed.maxHp) : 0f;
            _hpFill.style.width = Length.Percent(pct * 100f);
            _hpFill.style.backgroundColor = pct > 0.5f ? CnStyle.GasAccent : pct > 0.25f ? CnStyle.Warn : CnStyle.DangerLine;
        }

        private void RefreshEquipment(CnDataFeed feed)
        {
            var names = feed.equipNames;
            _hasEquipData = feed.hasEquipment;

            var snapshot = EquipmentClientState.Instance?.CurrentSnapshot;
            int[] ids = snapshot.HasValue ? snapshot.Value.equip.slotItemIds : null;

            for (int i = 0; i < _slots.Length; i++)
            {
                string item = names != null && i < names.Length ? names[i] ?? string.Empty : string.Empty;
                bool worn = item.Length > 0;

                var payload = _slotPayloads[i];
                if (payload != null)
                {
                    payload.inventoryItemId = worn && ids != null && i < ids.Length ? ids[i] : 0;
                    payload.displayName = worn ? item : SlotNames[i];
                }

                if (_slotWorn[i] != worn)
                {
                    _slotWorn[i] = worn;
                    SyncSlotManipulator(i);
                }

                if (_slotItem[i] == item) continue;
                bool empty = item.Length == 0;
                _slotItem[i] = item;

                if (_menuSlot == i)
                {
                    if (empty) CloseSlotMenu();
                    else if (_slotMenuTitle != null) _slotMenuTitle.text = item;
                }

                var slot = _slots[i];
                slot.EnableInClassList("cn-slot--empty", empty);
                // T-CN-EQUIP04: при наведении предмета из багажа заливку ведёт ShowEquipDrop —
                // обновление данных не должно стирать подсветку цели.
                if (_dropSlot != i) CnStyle.Fill(slot, CnStyle.Veil, empty ? 0.4f : 0.72f);

                // T-INV-ICON01: у надетого предмета показываем иконку, у пустого — код слота.
                Sprite icon = empty ? null : ProjectC.UI.Client.ItemIconResolver.GetIconByName(item);
                if (payload != null) payload.icon = icon;
                var iconEl = _slotIcon[i];
                if (iconEl != null)
                {
                    if (icon != null)
                    {
                        iconEl.style.backgroundImage = new StyleBackground(icon);
                        iconEl.style.display = DisplayStyle.Flex;
                    }
                    else
                    {
                        iconEl.style.display = DisplayStyle.None;
                    }
                }
                _slotText[i].style.display = icon != null ? DisplayStyle.None : DisplayStyle.Flex;
                _slotText[i].text = empty ? SlotCodes[i] : Abbreviate(item);
            }
        }

        /// <summary>Подпись предмета в слоте 36 px: первые буквы имени капсом.</summary>
        private static string Abbreviate(string name)
        {
            string trimmed = name.Trim();
            int length = Mathf.Min(4, trimmed.Length);
            return trimmed.Substring(0, length).ToUpperInvariant();
        }

        private void RefreshReputation(CnDataFeed feed)
        {
            var factions = feed.factions;
            if (ReferenceEquals(factions, _repRowsSource)) return;
            _repRowsSource = factions;

            var sb = new System.Text.StringBuilder(64);
            sb.Append(_repFit).Append('#');
            for (int i = 0; i < factions.Length; i++)
                sb.Append(factions[i].wireId).Append(':').Append(factions[i].value).Append(':').Append(factions[i].tier).Append(';');

            string signature = sb.ToString();
            if (signature == _repSignature) return;
            _repSignature = signature;

            _relCount.text = factions.Length > 0 ? factions.Length.ToString() : string.Empty;
            _relRows.Clear();
            if (factions.Length == 0)
            {
                _relRows.Add(CnStyle.Label("нет известных фракций", "cn-rel__empty"));
                return;
            }

            int shown = Mathf.Min(factions.Length, _repFit);
            for (int i = 0; i < shown; i++) _relRows.Add(RepRow(factions[i], i == 0));
            if (factions.Length > shown)
                _relRows.Add(CnStyle.Label("ещё " + (factions.Length - shown), "cn-rel__more"));
        }

        /// <summary>Строка фракции: имя, тир, значение и шкала −100…+100 от центра (решение №5).</summary>
        private VisualElement RepRow(CnFactionRow faction, bool first)
        {
            var row = CnStyle.Box("cn-rep");
            if (first) row.AddToClassList("is-first");

            var top = CnStyle.Row("cn-rep__top");
            top.Add(CnStyle.Label(faction.displayName, "cn-rep__name"));
            var tier = CnStyle.Label(faction.hasTiers ? faction.tier : "тиры не заданы", "cn-rep__tier");
            tier.style.color = faction.hasTiers ? faction.tierColor : CnStyle.Dim;
            top.Add(tier);
            var value = CnStyle.Label((faction.value > 0 ? "+" : string.Empty) + faction.value, "cn-rep__val");
            top.Add(value);
            row.Add(top);

            var bar = CnStyle.Box("cn-rep__bar");
            CnStyle.Fill(bar, CnStyle.VeilEdge, 0.45f);
            bar.Add(CnStyle.Deco("cn-rep__mid"));

            float v = Mathf.Clamp(faction.value, -100f, 100f) / 100f;
            var fill = CnStyle.Deco("cn-rep__fill");
            fill.style.left = Length.Percent(v >= 0f ? 50f : 50f + v * 50f);
            fill.style.width = Length.Percent(Mathf.Abs(v) * 50f);
            fill.style.backgroundColor = faction.hasTiers ? faction.tierColor : CnStyle.Muted;
            bar.Add(fill);
            row.Add(bar);

            // Карточка репутации: имя, тир, значение и диапазон отображения фракций (−100…+100).
            _tip?.Hover(row, () =>
            {
                var card = CnTipCard.Make(faction.displayName, faction.hasTiers ? faction.tier : "тиры не заданы");
                card.Row("значение", (faction.value > 0 ? "+" : string.Empty) + faction.value);
                card.Row("диапазон", "−100…+100");
                return card.Foot("клик — все отношения");
            });

            return row;
        }

        /// <summary>
        /// Подсветка станции из шины наведения (home.setHighlight): слот кольца или характеристика/кредиты.
        /// Цвет фона ставится кодом — в USS класс не перебьёт заливку, которую виды пишут инлайном.
        /// </summary>
        public void SetHighlight(int slot, string stat)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                var el = _slots[i];
                if (el == null) continue;

                bool on = slot == i;
                el.EnableInClassList("is-hl", on);
                CnStyle.Fill(el, on ? CnStyle.GasMid : CnStyle.Veil,
                    on ? 0.38f : el.ClassListContains("cn-slot--empty") ? 0.4f : 0.72f);
            }

            for (int i = 0; i < _statCells.Length; i++)
            {
                var cell = _statCells[i];
                if (cell == null) continue;

                bool on = !string.IsNullOrEmpty(stat) && StatKeys[i] == stat;
                cell.EnableInClassList("is-hl", on);
                CnStyle.Fill(cell, on ? CnStyle.GasMid : CnStyle.Veil, on ? 0.3f : 0.6f);
            }

            bool credits = stat == "credits";
            _cr.EnableInClassList("is-hl", credits);
            CnStyle.Fill(_cr, credits ? CnStyle.GasMid : CnStyle.Veil, credits ? 0.22f : 0.68f);
        }

        // ------------------------------------------------------------------ ступени компактности

        /// <summary>
        /// home.js fit(): если высоты колонки не хватает, ужимается кольцо слотов (200 → 108 px). Слоты кольца
        /// делят его высоту поровну, ширина колонок слотов 36 px не меняется.
        /// </summary>
        private void Fit()
        {
            float height = _root.resolvedStyle.height;
            if (float.IsNaN(height) || height <= 0f || Mathf.Abs(height - _lastHeight) < 1f) return;
            _lastHeight = height;

            // Всё, кроме кольца и гибкой репутации, — фиксированной высоты (меряем по факту).
            float others = 0f;
            foreach (var child in _root.Children())
            {
                if (child == _fig || child == _rel) continue;
                var s = child.resolvedStyle;
                others += child.layout.height + s.marginTop + s.marginBottom;
            }

            float padding = _root.resolvedStyle.paddingTop + _root.resolvedStyle.paddingBottom;
            float free = height - padding - others - _fig.resolvedStyle.marginTop - _rel.resolvedStyle.marginTop - 72f;
            float ring = Mathf.Clamp(Mathf.Floor(free), RingMin, RingHeight);

            _fig.style.height = ring;
            float slot = Mathf.Floor((ring - 4f * SlotGap) / 5f);
            for (int i = 0; i < 10; i++) _slots[i].style.height = slot;
        }

        /// <summary>Сколько строк фракций помещается в гибкий блок без обрезки.</summary>
        private void FitReputation()
        {
            float h = _relRows.layout.height;
            if (float.IsNaN(h) || h <= 0f) return;
            int fit = Mathf.Max(1, Mathf.FloorToInt((_rel.layout.height - 22f) / RepRowHeight));
            if (fit == _repFit) return;
            _repFit = fit;
            _repRowsSource = null;
            _repSignature = string.Empty;
        }
    }
}
