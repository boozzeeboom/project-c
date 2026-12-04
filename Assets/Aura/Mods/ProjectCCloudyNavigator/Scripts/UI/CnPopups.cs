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
            Rel = 7
        }

        private readonly CnPopup _popup;
        private readonly CnActions _actions;
        private readonly CnViewState _view;
        private readonly CnTip _tip;
        private readonly CnHover _hover;
        private readonly CnMotion _motion;

        private CnQuestsPanel _quests;
        private CnSkillsPanel _skills;
        private CnCalendarPanel _calendar;
        private CnRelPanel _rel;
        private CnShipPanel _ship;
        private CnBagPanel _bag;

        private Section _section = Section.None;

        public bool RelationGraphActive => _section == Section.Rel && _rel.GraphActive && _popup.IsOpen;

        /// <summary>Отчёт о результате действия — ставит главное окно после своей постройки.</summary>
        public Action<CnActionResult> OnResult { get; set; }

        public CnPopups(CnActions actions, CnViewState view, CnTip tip, CnHover hover, CnMotion motion)
        {
            _actions = actions;
            _view = view != null ? view : new CnViewState();
            _tip = tip;
            _hover = hover;
            _motion = motion;
            _popup = new CnPopup(tip);
        }

        public VisualElement Root => _popup.Root;
        public bool IsOpen => _popup.IsOpen;
        public Section Current => _section;

        public void Mount(VisualElement parent)
        {
            if (parent != null) parent.Add(_popup.Root);
        }

        /// <summary>Окно «ЗАДАНИЯ». focusId — id линии («q:questId» / «c:contractId»), contracts — сразу вкладка контрактов.</summary>
        public void OpenQuests(string focusId, bool contracts)
        {
            _quests ??= new CnQuestsPanel(_actions, Report, _tip, _motion);
            _section = Section.Quests;
            _quests.Focus(focusId);
            _popup.Show("Журнал заданий", "Квесты и контракты", _quests.Build(), ResetSection);
        }

        /// <summary>Граф навыков. social = true — социальный раздел, иначе боевой.</summary>
        public void OpenSkills(bool social)
        {
            _skills ??= new CnSkillsPanel(_actions, Report, _tip);
            _section = social ? Section.Social : Section.Skills;
            _skills.Open(social);
            _popup.Show("Навыки", "Изучение и предпосылки", _skills.Build(), ResetSection);
        }

        /// <summary>Окно корабля: index — корабль, который надо показать первым, tab — сразу нужная вкладка.</summary>
        public void OpenShip(int index, int tab = CnViewState.TabOverview)
        {
            _ship ??= new CnShipPanel(_actions, _view, Report, focus => OpenBag(focus), _tip, _hover, _motion);
            _view.selectedShip = index < 0 ? 0 : index;
            _section = Section.Ship;
            _ship.Open();
            _view.shipTab = tab;   // после Open(): он сбрасывает вкладку на обзор
            _popup.Show("Корабль", "Телеметрия · модули · трюм", _ship.Build(), ResetSection);
        }

        /// <summary>
        /// Окно багажа: focusShip −1 — багаж игрока, иначе трюм этого корабля.
        /// filter — отбор строк багажа игрока (FilterAll / FilterEquippable / ItemType).
        /// </summary>
        public void OpenBag(int focusShip, int filter = CnViewState.FilterAll)
        {
            _bag ??= new CnBagPanel(_actions, _view, Report, _tip, _hover);
            _view.bagFocus = focusShip;
            _view.bagFilter = filter;
            _section = Section.Bag;
            _bag.Open();
            _popup.Show("Багаж", "Снаряжение и груз",
                _bag.Build(), ResetSection);
        }

        /// <summary>Календарь года: сетка месяцев и сроки контрактов.</summary>
        public void OpenCalendar()
        {
            _calendar ??= new CnCalendarPanel(_tip);
            _section = Section.Calendar;
            _calendar.Open();
            _popup.Show("Календарь", "События · сроки · личные записи", _calendar.Build(), ResetSection);
        }

        /// <summary>Отношения: репутация фракций и отношение людей.</summary>
        public void OpenRel()
        {
            _rel ??= new CnRelPanel(_tip);
            _section = Section.Rel;
            _rel.Open();
            _popup.Show("Атлас связей", "Открытые знания персонажа", _rel.Build(), ResetSection);
        }

        public void Refresh(CnDataFeed feed, float dt)
        {
            if (!_popup.IsOpen) return;

            if (_section == Section.Quests) _quests.Refresh(feed);
            else if (_section == Section.Skills || _section == Section.Social) _skills.Refresh(feed);
            else if (_section == Section.Calendar) _calendar.Refresh(feed);
            else if (_section == Section.Rel) _rel.Refresh(feed);
            else if (_section == Section.Ship) _ship.Refresh(feed);
            else if (_section == Section.Bag) _bag.Refresh(feed);
        }

        public void Close() => _popup.Close();

        public void Dispose()
        {
            _section = Section.None;
            _popup.Dispose();
        }

        private void ResetSection() => _section = Section.None;

        private void Report(CnActionResult result)
        {
            OnResult?.Invoke(result);
        }
    }
}
