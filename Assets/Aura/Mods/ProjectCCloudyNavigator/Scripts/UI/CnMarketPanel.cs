// Cloudy Navigator — окно «Рынок» (T-MCN01): контекст зона-рынка без открытия окна.
// P2 — минимальная секция (статус зоны + диплинк в окно); P4 наполняет строками товаров,
// контрактов здесь и последним NPC-торговцем. Действия — только через CnActions;
// игровые вызовы напрямую запрещены (как у CnCraftPanel/CnDialogPanel).
using System;
using ProjectCCloudyNavigator.Actions;
using ProjectCCloudyNavigator.Data;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Контекст рынка: зона · кредиты · переход в окно маркета. Строки — фаза P4.</summary>
    public sealed class CnMarketPanel
    {
        private readonly CnActions _actions;
        private readonly Action<CnActionResult> _onResult;

        private readonly VisualElement _root;
        private readonly Label _status;
        private readonly Label _credits;
        private string _signature = string.Empty;
        private string _focusItemName = string.Empty;

        public CnMarketPanel(CnActions actions, Action<CnActionResult> onResult, CnTip tip, CnMotion motion)
        {
            _actions = actions;
            _onResult = onResult;

            _root = CnStyle.Box("cn-market");
            _status = CnStyle.Label(string.Empty, "cn-market__status");
            _root.Add(_status);
            _credits = CnStyle.Label(string.Empty, "cn-market__credits");
            _root.Add(_credits);

            var open = CnStyle.Control("ОТКРЫТЬ РЫНОК", "cn-market__open", () =>
                _onResult(_actions.OpenMarket("market", null, null)));
            _root.Add(open);
        }

        public VisualElement Build() => _root;

        /// <summary>Открыть с фокусом на товаре (имя для поиска; из окна маркета — выбранный товар).</summary>
        public void Open(string focusItemName)
        {
            _focusItemName = focusItemName ?? string.Empty;
            _signature = string.Empty;
            // T-MCN01 P3: снимок зоны без открытия окна маркета (результат молча — секция открывается
            // и вне зоны, статус ниже честно это покажет).
            _actions.SubscribeMarketHere();
            _actions.RequestContractsHere();
        }

        public void Refresh(CnDataFeed feed)
        {
            string zoneLabel = _actions.Zone.label ?? string.Empty;
            string sig = zoneLabel + "|" + (feed != null && feed.hasCredits ? feed.credits.ToString("0") : "-");
            if (sig == _signature) return;
            _signature = sig;

            _status.text = zoneLabel;
            _credits.text = feed != null && feed.hasCredits
                ? "Кредиты: " + UnityEngine.Mathf.FloorToInt(feed.credits) + " CR"
                : "Кредиты: нет данных — подпишитесь на рынок зоны";
        }
    }
}
