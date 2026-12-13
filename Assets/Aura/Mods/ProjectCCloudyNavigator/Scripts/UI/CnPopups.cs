// Cloudy Navigator — менеджер полноразмерных попапов окна.
//
// Один слой CnPopup и один набор панелей: у панели своё содержимое и свои вкладки, а оболочка отвечает только за
// затемнение, шапку и закрытие. Секции мода подключены целиком: задания, багаж, корабль, навыки (боевые и
// социальные), календарь и отношения.
//
// Попап — визуальный слой: он не владеет данными и не вызывает игровых методов. Действия панели уходят в CnActions,
// их результат показывается строкой «СЕЙЧАС» главного окна. Выбор корабля, вкладка корабля, фокус и сортировка
// багажа — состояние вида (CnViewState), а не игры.
using System;
using ProjectCCloudyNavigator.Actions;
using ProjectCCloudyNavigator.Data;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Слой попапов окна и переключение секций.</summary>
    public sealed class CnPopups
    {
        /// <summary>Секция попапа. None — попап закрыт.</summary>
        public enum Section
        {
            None = 0,
            Quests = 1,
            Ship = 2,
            Bag = 3,
            Skills = 4,
            Social = 5,
            Calendar = 6,
            Rel = 7,
            Courses = 8,
            Customisation = 9,
            Craft = 10,
            Dialog = 11,
            Market = 12,
            Repair = 13 // T-RCN01 P3
        }

        private readonly CnPopup _popup;
        private readonly CnActions _actions;
        private readonly CnViewState _view;
        private readonly CnTip _tip;
        private readonly CnHover _hover;
        private readonly CnMotion _motion;
        private readonly CnItemDrag _drag;

        private CnQuestsPanel _quests;
        private CnSkillsPanel _skills;
        private CnCalendarPanel _calendar;
        private CnRelPanel _rel;
        private CnShipPanel _ship;
        private CnBagPanel _bag;
        private CnCurrentRose _rose;
        private CnCustomisationPanel _customisation;
        private CnCraftPanel _craft;
        private CnDialogPanel _dialog;
        private CnMarketPanel _market;
        private CnRepairPanel _repair; // T-RCN01 P3

        private Section _section = Section.None;

        public bool RelationGraphActive => _section == Section.Rel && _rel.GraphActive && _popup.IsOpen;

        /// <summary>Отчёт о результате действия — ставит главное окно после своей постройки.</summary>
        public Action<CnActionResult> OnResult { get; set; }

        public CnPopups(CnActions actions, CnViewState view, CnTip tip, CnHover hover, CnMotion motion, CnItemDrag drag)
        {
            _actions = actions;
            _view = view != null ? view : new CnViewState();
            _tip = tip;
            _hover = hover;
            _motion = motion;
            _drag = drag;
            _popup = new CnPopup(tip, motion, OpenCourses);
        }

        public VisualElement Root => _popup.Root;
        public bool IsOpen => _popup.IsOpen;
        public Section Current => _section;

        public void Mount(VisualElement parent)
        {
            if (parent == null) return;
            parent.Add(_popup.Root);
            parent.RegisterCallback<FocusInEvent>(evt =>
            {
                if (_popup.IsOpen && evt.target is VisualElement target && !_popup.Root.Contains(target))
                    _popup.Root.Q<Button>(className: "cn-pop__x")?.Focus();
            });
        }

        public void OpenCourses()
        {
            _rose ??= new CnCurrentRose(route =>
            {
                switch (route)
                {
                    case Section.Quests: OpenQuests(null, false); break;
                    case Section.Ship: OpenShip(_view.selectedShip); break;
                    case Section.Bag: OpenBag(-1); break;
                    case Section.Skills: case Section.Social: OpenSkills(route == Section.Social); break;
                    case Section.Calendar: OpenCalendar(); break;
                    case Section.Rel: OpenRel(); break;
                    case Section.Craft: OpenCraft(null); break;
                    case Section.Dialog: OpenDialog(null); break;
                    case Section.Market: OpenMarket(null); break;
                    case Section.Repair: OpenRepair(null); break; // T-RCN01 P3
                }
            });
            _section = Section.Courses;
            _popup.Show("Роза течений", "Выберите назначение", _rose.Root, ResetSection, 0);
        }

        /// <summary>Окно «ЗАДАНИЯ». focusId — id линии («q:questId» / «c:contractId»), contracts — сразу вкладка контрактов.</summary>
        public void OpenQuests(string focusId, bool contracts)
        {
            _quests ??= new CnQuestsPanel(_actions, Report, _tip, _motion, () => OpenRepair(null)); // T-RCN01 P5
            _section = Section.Quests;
            // T-MCN01 P3 + T-MCN02 P13 (m7): свежий список своей зоны при КАЖДОМ открытии Журнала
            // (входы через Розу/Диалог тоже освежают контракты).
            _actions.RequestContractsHere();
            _quests.Focus(focusId);
            _popup.Show("Журнал заданий", "Квесты и контракты", _quests.Build(), ResetSection, 2);
        }

        /// <summary>Граф навыков. social = true — социальный раздел, иначе боевой.</summary>
        public void OpenSkills(bool social)
        {
            _skills ??= new CnSkillsPanel(_actions, Report, _tip, () => OpenRepair(null), _motion); // T-RCN01 P5; T-UI22 S3: +motion
            _section = social ? Section.Social : Section.Skills;
            _skills.Open(social);
            _popup.Show("Навыки", "Изучение и предпосылки", _skills.Build(), ResetSection, social ? 7 : 6);
        }

        /// <summary>Окно корабля: index — корабль, который надо показать первым, tab — сразу нужная вкладка.</summary>
        public void OpenShip(int index, int tab = CnViewState.TabOverview)
        {
            _ship ??= new CnShipPanel(_actions, _view, Report, focus => OpenBag(focus), _tip, _hover, _motion, _drag,
                keyId => OpenRepair(keyId.ToString())); // T-RCN01 P3: бирка «ремонт» в обзоре корабля
            _view.selectedShip = index < 0 ? 0 : index;
            _section = Section.Ship;
            _ship.Open();
            _view.shipTab = tab;   // после Open(): он сбрасывает вкладку на обзор
            _popup.Show("Корабль", "Телеметрия · модули · трюм", _ship.Build(), ResetSection, 5);
        }

        /// <summary>
        /// Окно багажа: focusShip −1 — багаж игрока, иначе трюм этого корабля.
        /// filter — отбор строк багажа игрока (FilterAll / FilterEquippable / ItemType).
        /// </summary>
        public void OpenBag(int focusShip, int filter = CnViewState.FilterAll)
        {
            _bag ??= new CnBagPanel(_actions, _view, Report, _tip, _hover, _drag, itemName => OpenCraft(itemName), _motion);
            _view.bagFocus = focusShip;
            _view.bagFilter = filter;
            _section = Section.Bag;
            _bag.Open();
            _popup.Show("Багаж", "Снаряжение и груз",
                _bag.Build(), ResetSection, 4);
        }

        /// <summary>Календарь года: сетка месяцев и сроки контрактов.</summary>
        public void OpenCalendar()
        {
            _calendar ??= new CnCalendarPanel(_tip);
            _section = Section.Calendar;
            _calendar.Open();
            _popup.Show("Календарь", "События · сроки · личные записи", _calendar.Build(), ResetSection, 3);
        }

        /// <summary>Отношения: репутация фракций, отношение людей и знания о заводах (T-KNFACT01).</summary>
        public void OpenRel()
        {
            _rel ??= new CnRelPanel(_tip, _actions, Report, _motion); // T-KNFACT01: доступ к CnActions; T-UI22 S3: +motion
            _section = Section.Rel;
            _rel.Open();
            _popup.Show("Атлас связей", "Открытые знания персонажа", _rel.Build(), ResetSection, 1);
        }

        /// <summary>
        /// Внешность персонажа из общего хаба. Своя вёрстка навигатора, но данные и сохранение — те же,
        /// что у легаси-окна из P (CustomisationWindow.CurrentSave / SetBodyType / SetProportions / SetSkinColor).
        /// </summary>
        public void OpenCustomisation()
        {
            _customisation ??= new CnCustomisationPanel(_tip);
            _section = Section.Customisation;
            _customisation.Open();
            _popup.Show("Внешность", "Пол · пропорции · цвет кожи", _customisation.Build(), ResetSection, 0);
        }

        /// <summary>T-CN01: окно «Крафт» — поиск рецептов по выходу, статусы знаний, переходы к столам и карте.</summary>
        public void OpenCraft(string focusItemName = null)
        {
            _craft ??= new CnCraftPanel(_actions, Report, _tip, _motion);
            _section = Section.Craft;
            _craft.Open(focusItemName);
            _popup.Show("Крафт", "Чертежи · станции · где скрафтить", _craft.Build(), ResetSection, 8);
        }

        /// <summary>T-DCN01 P4: окно «Диалог» — контекст последнего собеседника (фракция/квесты/переходы).</summary>
        public void OpenDialog(string focusNpcId = null)
        {
            _dialog ??= new CnDialogPanel(_actions, Report, _tip, _motion,
                focusQuest => OpenQuests(focusQuest, false), OpenRel);
            _section = Section.Dialog;
            _dialog.Open(focusNpcId);
            _popup.Show("Диалог", "Собеседник · фракция · задания", _dialog.Build(), ResetSection, 9);
        }

        /// <summary>T-MCN01 P2: окно «Рынок» — контекст зона-рынка (строки товаров/контрактов — P4).</summary>
        public void OpenMarket(string focusItemName = null)
        {
            _market ??= new CnMarketPanel(_actions, Report, _tip, _motion,
                focusContract => OpenQuests(focusContract, true));
            _section = Section.Market;
            _market.Open(focusItemName);
            _popup.Show("Рынок", "Цены · склад · контракты · торговцы", _market.Build(), ResetSection, 10);
        }

        /// <summary>T-RCN01 P3: окно «Ремонт» — доки · корпус · превью цены · квест/знание · диплинки в док.</summary>
        public void OpenRepair(string focus = null)
        {
            _repair ??= new CnRepairPanel(_actions, Report, _tip, _motion, _view,
                focusQuest => OpenQuests(focusQuest, false), () => OpenSkills(true),
                index => OpenShip(index), OpenRel);
            _section = Section.Repair;
            _repair.Open(focus);
            _popup.Show("Ремонт", "Корпус · док · модули", _repair.Build(), ResetSection, 11);
        }

        public void Refresh(CnDataFeed feed, float dt)
        {
            if (!_popup.IsOpen) return;
            _popup.Tick(dt);

            if (_section == Section.Quests) _quests.Refresh(feed);
            else if (_section == Section.Skills || _section == Section.Social)
            {
                _skills.Refresh(feed);
                var branch = _skills.Social ? Section.Social : Section.Skills;
                if (_section != branch) { _section = branch; _popup.SetCourse(_skills.Social ? 7 : 6); }
            }
            else if (_section == Section.Calendar) _calendar.Refresh(feed);
            else if (_section == Section.Rel) { _rel.Refresh(feed); _rel.TickTrace(dt, _motion.Reduced); }
            else if (_section == Section.Ship) _ship.Refresh(feed);
            else if (_section == Section.Bag) _bag.Refresh(feed);
            else if (_section == Section.Customisation) _customisation.Refresh();
            else if (_section == Section.Craft) _craft.Refresh(feed);
            else if (_section == Section.Dialog) _dialog.Refresh(feed);
            else if (_section == Section.Market) _market.Refresh(feed);
            else if (_section == Section.Repair) _repair.Refresh(feed); // T-RCN01 P3
        }

        public void Close() => _popup.Close();

        /// <summary>ПКМ в пустом месте и Backspace: закрыть полноэкранное окно и вернуться на главный экран навигатора.</summary>
        public bool BackToMain()
        {
            if (!_popup.IsOpen) return false;
            _popup.Close();
            return true;
        }

        /// <summary>Результат drag&drop: та же строка «СЕЙЧАС» и сигнал попапа, что у кнопок панелей.</summary>
        public void ReportResult(CnActionResult result) => Report(result);

        public void Dispose()
        {
            _section = Section.None;
            _popup.Dispose();
        }

        private void ResetSection() => _section = Section.None;

        private void Report(CnActionResult result)
        {
            _popup.Signal(result.message, result.ok);
            OnResult?.Invoke(result);
        }
    }
}
