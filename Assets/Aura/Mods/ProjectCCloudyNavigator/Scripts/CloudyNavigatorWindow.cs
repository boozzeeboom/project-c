// Cloudy Navigator — корень окна. Шаг 2: пустое окно; шаг 3: окно владеет читающим слоем CnDataFeed.
// Дерево появится на шаге 4 по USS-контракту мода.
//
// Класс не знает ни о UIDocument, ни о панели: хост передаёт родителя в Mount и тикает Update(dt).
// Такой же приём, как у ProjectCMainMenuWindow — окно монтируется на любой VisualElement и не владеет панелью.
//
// Всё собственное время окна считается в Update(dt) от хоста: setTimeout/@keyframes в порте нет (04 §1).
using System;
using System.Text;
using ProjectCCloudyNavigator.Actions;
using ProjectCCloudyNavigator.Data;
using ProjectCCloudyNavigator.UI;
using ProjectC.Items.Client;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator
{
    /// <summary>Дерево и поведение окна. Пока шаг 3 — корень, контракт жизненного цикла и данные.</summary>
    public sealed class CloudyNavigatorWindow
    {
        private static readonly ProfilerMarker ReadModelMarker = new("UI.CN.ReadModel");
        private static readonly ProfilerMarker RefreshViewsMarker = new("UI.CN.RefreshViews");

        private VisualElement _root;
        private readonly CnDataFeed _feed;
        private readonly CnActions _actions;
        private readonly CnViewState _view;
        private readonly CnStationView _station;
        private readonly CnMainView _main;
        private readonly CnAltRailView _altrail;
        private readonly CnPopups _popups;
        private readonly CnMotion _motion;
        private readonly CnItemDrag _drag;
        private readonly CnTip _tip;
        private readonly CnHover _hover;
        private CnFigure _figure;
        private bool _contractResultSubscribed; // T-MCN02 P13
        private float _lastWidth = -1f;
        private bool _openPending;
        private float _openWait;
        private float _inventoryRetry;

        // Последние посчитанные колонки — только для пробника Probe().
        private float _width;
        private float _homeW;
        private float _altW;
        private float _colW;

        /// <summary>Окно читает игру, но не пишет в неё: единственный владелец данных — CnDataFeed.</summary>
        public CnDataFeed Data => _feed;

        /// <summary>Действия окна: единственная точка вызова игровых Request*-методов (02 §7, шаг 7).</summary>
        public CnActions Actions => _actions;

        /// <summary>log — писать ли [CN]-снимок в консоль для сверки с легаси (только диагностика).</summary>
        public CloudyNavigatorWindow(bool log)
        {
            _feed = new CnDataFeed(log);
            _actions = new CnActions();
            _view = new CnViewState();

            // Два общих слоя порта мода: одна подсказка на всё окно и одна шина наведения.
            // Виды только зовут _tip.Hover(...) и _hover.Set* — сами ничего не рисуют поверх окна.
            _tip = new CnTip();
            _hover = new CnHover();
            _hover.Changed += OnHoverChanged;

            // Слой движения создаётся ДО видов: смена вкладки попапа и подъём дока идут через него.
            // Один слой на всё окно — как в моде, где motion общий для панелей, попапов и дока.
            _motion = new CnMotion();

            // Drag&drop предметов: один слой на всё окно, источники и зоны приёма регистрируются панелями.
            _drag = new CnItemDrag(_actions, _tip);

            _popups = new CnPopups(_actions, _view, _tip, _hover, _motion, _drag);

            _station = new CnStationView(_tip, _hover, _drag);
            _main = new CnMainView(_actions, _popups, _view, _tip, _hover, _motion, _drag);
            _altrail = new CnAltRailView(_tip);

            // Результат действия из попапа показывается строкой «СЕЙЧАС» главного окна — один канал отчёта.
            _popups.OnResult = _main.Report;
            _drag.Report = _popups.ReportResult;
            _station.OnResult = _main.Report;   // T-CN-UNEQUIP01: снятие по клику/меню — тот же канал отчёта

            // Слот навыка на станции открывает боевой граф, бирка — социальный.
            _station.OnOpenSkills = social => _popups.OpenSkills(social);

            // Прибор-календарь и блок репутации станции — входы в свои полные окна.
            _station.OnOpenCalendar = () => _popups.OpenCalendar();
            _station.OnOpenRel = () => _popups.OpenRel();

            // Клик по слоту кольца: экипировка ведёт в багаж с фильтром «надеваемое», модули — во вкладку МОДУЛИ.
            _station.OnSlotClick = OnSlotClicked;
        }

        /// <summary>Корень окна. null до Mount.</summary>
        public VisualElement Root => _root;

        /// <summary>T-CN01: открыть навигатор сразу на секции «Крафт» (диплинк из окна крафта).</summary>
        public void OpenCraftSection(string focusItemName)
        {
            _popups.OpenCraft(focusItemName);
        }

        /// <summary>T-DCN01 P4: открыть навигатор сразу на секции «Диалог» (диплинк из окна диалога, кнопка «В навигаторе»).</summary>
        public void OpenDialogSection(string focusNpcId)
        {
            _popups.OpenDialog(focusNpcId);
        }

        /// <summary>T-MCN01 P2: открыть навигатор сразу на секции «Рынок» (диплинк из окна маркета, кнопка «В навигаторе»).</summary>
        public void OpenMarketSection(string focusItemName)
        {
            _popups.OpenMarket(focusItemName);
        }

        /// <summary>T-RCN01 P3: открыть навигатор сразу на секции «Ремонт» (диплинк из окна дока; focus — keyInstanceId корабля).</summary>
        public void OpenRepairSection(string focusKeyId)
        {
            _popups.OpenRepair(focusKeyId);
        }

        /// <summary>T-MCN01 P2: открыть навигатор сразу на Журнале с фокусом (диплинк из вкладки контрактов маркета).</summary>
        public void OpenQuestsSection(string focusId, bool contracts)
        {
            _popups.OpenQuests(focusId, contracts);
        }

        public void Mount(VisualElement parent)
        {
            if (parent == null) return;
            if (_root != null) return;

            _root = new VisualElement { name = "cn-root" };
            _root.AddToClassList("cn-root");
            CnStyle.ApplyFont(_root);

            // Вуаль окна (D17). В моде за интерфейсом стоит облачная сцена мода, в игре под ним — мир, и он
            // светлее любой панели. Раньше подложкой считалась сама вуаль: у ProjectCMainMenuGamma.Alpha при
            // tint == backdrop разность люминансов уходит в ноль и функция возвращает alpha без коррекции
            // (Gamma.cs:62 — ранний выход), то есть 10 % света мира проходили насквозь и в Linear читались
            // как оливковое поле. Подложка теперь названа честно — свет мира ≈ 0.35 люминанса, и та же 0.94
            // даёт в Linear практически непрозрачную поверхность, как задумано в моде.
            _root.style.backgroundColor = CnStyle.Alpha(CnStyle.Veil, 0.94f, WorldBackdrop);

            _root.Add(_station.Root);
            _root.Add(_main.Root);
            _root.Add(_altrail.Root);
            _popups.Mount(_root);      // попапы выше колонок, но ниже слоя движения
            _drag.Mount(_root);         // призрак предмета выше попапа, но ниже подсказки
            _tip.Mount(_root);          // подсказка выше панелей (ui.js: .tip z-index 80), мышь не ловит
            _root.Add(_motion.Layer);   // слой движения — последним, поверх панелей

            // Фигура в нише станции — только средствами UI Toolkit. 3D-вьюер снят: он заводил GameObject-корень
            // в мировой сцене, а каждый активный корень мировой сцены — участник ребейза floating origin
            // (GlobalMotionControlledRebaseSlice.cs:1113-1129), и вторая копия с тем же именем валила
            // транзакцию: duplicate_participant_id:WORLD_SCENE_ROOT/[CN] Preview Stage. Плоская фигура не
            // создаёт ни одного объекта сцены, поэтому снимается и условие Application.isPlaying.
            _figure = new CnFigure();
            _station.PreviewHost.Add(_figure.Root);

            // Клик по фигуре открывает окно внешности игры (пока легаси-окно CustomisationWindow).
            // Это единственный новый переход из окна наружу, и он не меняет ни одного игрового состояния.
            _figure.OnClick = OnCharacterClicked;
            _tip.Hover(_figure.Root, () => CnTipCard.Make("ВНЕШНОСТЬ", "фигура персонажа").Foot("клик — изменить внешность"));

            // Кнопка на месте снятого 3D-вьюера: тот же переход, что и клик по фигуре, но без догадки,
            // что фигура кликабельна. Место под неё даёт станция — вид действий не знает.
            var editLook = CnStyle.Box("cn-niche__btn");
            editLook.Add(CnStyle.Label("ИЗМЕНИТЬ ВНЕШНОСТЬ", "cn-niche__btn-t"));
            editLook.tooltip = null;
            _tip.Hover(editLook, () => CnTipCard.Make("ВНЕШНОСТЬ", "окно внешности игры").Foot("клик — открыть"));
            editLook.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                OnCharacterClicked();
            });
            _station.NicheActionsHost.Add(editLook);

            _root.RegisterCallback<GeometryChangedEvent>(OnGeometryChanged);

            parent.Add(_root);
            ApplyLayout(parent.resolvedStyle.width);
        }

        /// <summary>Кадр окна. dt уже зажат хостом (≤ 0.1 с), чтобы паузы редактора не рвали анимации.</summary>
        public void Update(float dt)
        {
            float step = Mathf.Clamp(dt, 0f, 0.1f);

            EnsureInventorySnapshot(step);
            EnsureContractResultSubscription(); // T-MCN02 P13

            // Backspace — шаг назад: из полноэкранного окна на главный экран навигатора. В поле ввода
            // клавиша остаётся обычным Backspace и ничего не закрывает.
            if (_popups.IsOpen && Keyboard.current != null && Keyboard.current.backspaceKey.wasPressedThisFrame &&
                !IsTextInputFocused())
            {
                _popups.BackToMain();
            }

            // Показ: блоки проявляются по живой раскладке, поэтому ждём первого кадра с раскладкой
            // (но не дольше 0.2 с — иначе блок так и остался бы прозрачным).
            if (_openPending)
            {
                _openWait += step;
                if (_root.worldBound.width > 1f || _openWait > 0.2f)
                {
                    _openPending = false;
                    _motion.Open(_station.Root);
                    _motion.Open(_main.Root, 0.04f);
                    _motion.Open(_altrail.Root, 0.08f);
                }
            }

            var section = _popups.Current;
            using (ReadModelMarker.Auto())
            {
                _feed.Tick(step, _popups.RelationGraphActive,
                    section == CnPopups.Section.Skills || section == CnPopups.Section.Social
                    || section == CnPopups.Section.Repair); // T-RCN02 R2 (F1): секции ремонта нужен узел скидки
                _actions.Tick(step);
            }

            using (RefreshViewsMarker.Auto())
            {
                _station.Refresh(_feed);
                _main.Refresh(_feed, step);
                _altrail.Refresh(_feed);
                _popups.Refresh(_feed, step);
            }
            _drag.Tick(step);          // отложенный одиночный клик по плитке (не мешает двойному клику)
            _motion.Tick(step);
            CnHaloFx.Tick(step);        // keyframes ореолов (06 §8) — тот же кадр окна, своих таймеров нет
            _tip.Tick(step);            // задержка 140 мс — из кадра окна, своих таймеров нет
        }

        /// <summary>Слой движения окна: визуальный, состояние игры не читает и не меняет.</summary>
        public CnMotion Motion => _motion;

        /// <summary>
        /// Просьба спрятать окно. Ставит хост: легаси-окно персонажа (P) живёт в своих PanelSettings с меньшим
        /// sortingOrder, поэтому перед их показом наша панель должна уйти, иначе она их перекроет.
        /// </summary>
        public Action OnRequestHide;

        /// <summary>
        /// Средний свет мира под окном. Alpha() берёт от подложки только люминансу (Luma), поэтому нейтральный
        /// серый 0.35 — это и есть «мир в среднем 0.35», без претензий на его цвет.
        /// </summary>
        private static readonly Color WorldBackdrop = new Color(0.35f, 0.35f, 0.35f);

        /// <summary>Клик по фигуре: открыть окно внешности навигатора (своя вёрстка, те же данные игры).</summary>
        private void OnCharacterClicked()
        {
            _popups.OpenCustomisation();
        }

        /// <summary>
        /// Слот кольца: 0…9 — экипировка (EquipSlot Head…WeaponOff), 10…12 — модули корабля.
        /// Переход к содержимому слота: экипировка показывает багаж с фильтром «надеваемое»,
        /// модули живут в окне корабля на своей вкладке. Занятый слот ведёт меню станции (T-CN-UNEQUIP01).
        /// </summary>
        private void OnSlotClicked(int index)
        {
            if (index >= CnStationView.FirstModuleSlot) _popups.OpenShip(_view.selectedShip, CnViewState.TabModules);
            else _popups.OpenBag(-1, CnViewState.FilterEquippable);
        }

        /// <summary>Показ: блоки сразу прозрачны и проявляются, как только посчитана раскладка.</summary>
        public void RequestOpen()
        {
            if (_root == null) return;

            // Легаси-окно P запрашивает снимок инвентаря при каждом открытии: сервер шлёт его только
            // по операциям, и без запроса багаж/док пусты до первого открытия P. Делаем то же.
            InventoryClientState.Instance?.RequestRefresh();
            _inventoryRetry = 0f;
            _station.CloseSlotMenu();

            _feed.RefreshOnNextTick();
            _main.RefreshModelsOnNextTick();
            // RequestClose снимал приём кликов с корня на время гашения — возвращаем на показ.
            _root.pickingMode = PickingMode.Position;
            _station.Root.style.opacity = 0f;
            _main.Root.style.opacity = 0f;
            _altrail.Root.style.opacity = 0f;
            _openPending = true;
            _openWait = 0f;
        }

        /// <summary>
        /// Снимка инвентаря может не быть, пока его никто не запросил; сеть к моменту открытия могла
        /// ещё не подняться. Пока снимка нет — повторяем запрос раз в секунду, не каждый кадр.
        /// </summary>
        private void EnsureInventorySnapshot(float step)
        {
            var state = InventoryClientState.Instance;
            if (state == null) return;
            if (state.CurrentSnapshot.HasValue)
            {
                _inventoryRetry = 0f;
                return;
            }

            _inventoryRetry -= step;
            if (_inventoryRetry > 0f) return;
            _inventoryRetry = 1f;
            state.RequestRefresh();
        }

        /// <summary>
        /// Уход: блоки гаснут, пока раскладка ещё живая; корень прячет хост по <see cref="CnMotion.Busy"/>.
        /// </summary>
        public void RequestClose()
        {
            if (_root == null) return;

            _openPending = false;
            _drag.Cancel();
            _station.CloseSlotMenu();

            // Пока идёт гашение, корень ещё видим: он больше не должен перехватывать клики — иначе
            // полсекунды после закрытия окно съедает нажатия по окну, которое под ним.
            _root.pickingMode = PickingMode.Ignore;

            _hover.Clear();
            _tip.Hide();
            _popups.Close();
            CnHaloFx.Reset();   // кадр закрытого окна больше не тикает: недожитые импульсы гасим здесь
            _motion.Close(_station.Root);
            _motion.Close(_main.Root);
            _motion.Close(_altrail.Root);
        }

        private void OnGeometryChanged(GeometryChangedEvent evt) => ApplyLayout(evt.newRect.width);

        /// <summary>
        /// Фокус в текстовом поле: Backspace должен править текст, а не закрывать окно.
        /// Проверяем и UI Toolkit, и легаси uGUI/TMP — окно живёт в одной панели с ними.
        /// </summary>
        private bool IsTextInputFocused()
        {
            var focused = _root?.panel?.focusController?.focusedElement as VisualElement;
            for (var ve = focused; ve != null; ve = ve.parent)
            {
                if (ve is TextField || ve.ClassListContains("unity-text-field")) return true;
            }

            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected == null) return false;
            if (selected.TryGetComponent(out UnityEngine.UI.InputField _)) return true;
            return selected.GetComponent("TMP_InputField") != null;
        }

        /// <summary>
        /// main.js applyHover(): единственное место, где субъект наведения превращается в подсветку видов.
        /// Линия глушит соседние строки, слот/характеристика подсвечивают клетку станции, предмет — линии, которым
        /// он нужен. Связей, которых нет в данных игры, шина не рисует.
        /// </summary>
        private void OnHoverChanged(CnHoverSubject subject)
        {
            switch (subject.kind)
            {
                case CnHoverKind.Line:
                    _station.SetHighlight(-1, null);
                    _main.HighlightLine(subject.id);
                    break;

                case CnHoverKind.Slot:
                    _main.HighlightNone();
                    _station.SetHighlight(subject.slot, null);
                    break;

                case CnHoverKind.Stat:
                    _main.HighlightNone();
                    _station.SetHighlight(-1, subject.id);
                    break;

                case CnHoverKind.Item:
                    _station.SetHighlight(-1, null);
                    _main.HighlightItem(subject.id);
                    break;

                default:
                    _station.SetHighlight(-1, null);
                    _main.HighlightNone();
                    break;
            }
        }

        /// <summary>
        /// Колонки мода (src/main.js layout()): homeW = 152 / 164 / clamp(0.17·W, 186…226),
        /// Полоса высоты держит единицы измерения; narrow при colW &lt; 720, dock-narrow при colW &lt; 660.
        /// Ширина станции и шкалы задаётся здесь, поэтому док не может их сдвинуть.
        /// </summary>
        private void ApplyLayout(float width)
        {
            if (width <= 0f || Mathf.Approximately(width, _lastWidth)) return;
            _lastWidth = width;

            float homeW = width < 760f ? 152f : width < 920f ? 164f : Mathf.Clamp(width * 0.17f, 186f, 226f);
            homeW = Mathf.Round(homeW);
            float altW = width >= 1200f ? 48f : width >= 920f ? 46f : 44f;
            float colW = width - homeW - altW;

            _width = width;
            _homeW = homeW;
            _altW = altW;
            _colW = colW;

            _station.Root.style.width = homeW;
            _altrail.SetWidth(altW);

            _root.EnableInClassList("is-narrow", colW < 720f);
            _root.EnableInClassList("is-dock-narrow", colW < 660f);
            _main.SetNarrow(colW < 720f);
        }

        /// <summary>
        /// Пробник раскладки: числа окна и дока одной строкой key=value — те же величины, что печатает dockProbe()
        /// мода (main.js:805-810). Нужен, чтобы сравнивать порт с модом числами, а не на глаз: rowsH —
        /// фактический замер, rowsEst — старая арифметическая оценка (по ней видно дрейф).
        /// Из editor-скрипта вызывается без Play Mode.
        /// </summary>
        public string Probe()
        {
            if (_root == null) return "cn-probe mounted=0";

            var sb = new StringBuilder(256);
            sb.Append("cn-probe mounted=1");
            sb.Append(" W=").Append(Mathf.RoundToInt(_width));
            sb.Append(" H=").Append(Mathf.RoundToInt(_root.layout.height));
            sb.Append(" homeW=").Append(Mathf.RoundToInt(_homeW));
            sb.Append(" altW=").Append(Mathf.RoundToInt(_altW));
            sb.Append(" colW=").Append(Mathf.RoundToInt(_colW));
            sb.Append(" narrow=").Append(_colW < 720f ? 1 : 0);
            sb.Append(" dockNarrow=").Append(_colW < 660f ? 1 : 0);
            sb.Append(" header=").Append(Mathf.RoundToInt(_main.HeaderHeight));
            sb.Append(" rows=").Append(_main.DockRows);
            sb.Append(" rowsH=").Append(Mathf.RoundToInt(_main.RowsMeasured));
            sb.Append(" rowsEst=").Append(Mathf.RoundToInt(_main.RowsEstimated));
            sb.Append(" free=").Append(Mathf.RoundToInt(_main.DockFree));
            sb.Append(" cap=").Append(Mathf.RoundToInt(_main.DockCap));
            sb.Append(" want=").Append(Mathf.RoundToInt(_main.DockTarget));
            sb.Append(" dock=").Append(Mathf.RoundToInt(_main.DockHeight));
            return sb.ToString();
        }

        // T-MCN02 P13 (E2E): результаты контрактных действий (отказы сервера: WrongDestination,
        // долг, нет груза) показываем в строке «СЕЙЧАС» — раньше CN-кнопки СДАТЬ/ВЗЯТЬ были слепыми.
        private void EnsureContractResultSubscription()
        {
            if (_contractResultSubscribed) return;
            var cs = ProjectC.Trade.Client.ContractClientState.Instance;
            if (cs == null) return;
            cs.OnContractResult += OnContractResultReceived;
            _contractResultSubscribed = true;
        }

        private void OnContractResultReceived(ProjectC.Trade.Dto.ContractResultDto result)
        {
            string message = !string.IsNullOrEmpty(result.message)
                ? result.message
                : ProjectC.Trade.Client.ContractClientState.LocalizeResultCode((ProjectC.Trade.Dto.ContractResultCode)result.code);
            _main.Report(result.IsSuccess ? CnActionResult.Ok(message) : CnActionResult.Fail(message));
        }

        public void Dispose()
        {
            if (_contractResultSubscribed)
            {
                var cs = ProjectC.Trade.Client.ContractClientState.Instance;
                if (cs != null) cs.OnContractResult -= OnContractResultReceived;
                _contractResultSubscribed = false;
            }
            _drag.Dispose();
            _motion.Reset();
            CnHaloFx.Reset();
            _popups.Dispose();
            _tip.Dispose();
            _hover.Dispose();

            if (_figure != null)
            {
                _figure.Dispose();
                _figure = null;
            }

            if (_root != null)
            {
                _root.UnregisterCallback<GeometryChangedEvent>(OnGeometryChanged);
                _root.RemoveFromHierarchy();
            }

            _root = null;
        }
    }
}
