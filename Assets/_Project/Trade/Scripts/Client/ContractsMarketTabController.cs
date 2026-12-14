using System;
using System.Collections;
using System.Collections.Generic;
using ProjectC.Localization;
using ProjectC.Trade.Core;
using ProjectC.Trade.Dto;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectC.Trade.Client
{
    /// <summary>
    /// Контроллер вкладки КОНТРАКТЫ внутри MarketWindow.
    /// Владеет offer/active projection, selection и accept/complete/fail actions.
    /// После каждого результата явно запрашивает свежий список, поэтому UI не
    /// зависит от переключения вкладок или от порядка доставки snapshot/result.
    /// </summary>
    public sealed class ContractsMarketTabController
    {
        private readonly MarketWindowHost _host;
        private VisualElement _contractsSection;
        private ListView _contractsList;
        private Button _acceptBtn;
        private Button _receiveBtn;
        private Button _completeBtn;
        private Button _failBtn;
        private bool _contractsTabVisible;
        private Label _creditsLabel;
        private Label _messageLabel;
        private Label _statusLabel; // T-MCN03 P1: статус контрактов отдельным лейблом колонки
        private Label _contractDetailLabel; // T-MCN03 P2: мини-деталь выбранного контракта
        private string _detailShownContractId; // T-MCN03 P3: fade только при смене контракта
        private ContractClientState _state;
        private ContractDto[] _contractsCache = Array.Empty<ContractDto>();
        private int _selectedContractItem = -1;
        private string _pendingFocusContractId; // T-MCN01 P2: отложенный фокус диплинка CN
        private bool _canAcceptContracts = true; // T-MCN02 P13: долг/гейт приёма из снимка
        private float _debtAmount; // T-MCN02 P13
        private bool _subscribed;
        private IVisualElementScheduledItem _timerTick; // T-CON02: живой отсчёт таймеров раз в секунду

        public ContractsMarketTabController(MarketWindowHost host)
        {
            _host = host;
        }

        public void BuildUI(VisualElement root, Label creditsLabel, Label messageLabel)
        {
            _creditsLabel = creditsLabel;
            _messageLabel = messageLabel;
            _contractsSection = root.Q<VisualElement>("contracts-section");
            _statusLabel = root.Q<Label>("contracts-status-label"); // T-MCN03 P1
            _contractDetailLabel = root.Q<Label>("contract-detail-label"); // T-MCN03 P2
            _contractsList = root.Q<ListView>("contracts-list");
            _acceptBtn = root.Q<Button>("accept-btn");
            _receiveBtn = root.Q<Button>("receive-btn");
            _completeBtn = root.Q<Button>("complete-btn");
            _failBtn = root.Q<Button>("fail-btn");

            if (_contractsList != null)
            {
                _contractsList.makeItem = MakeContractRow;
                _contractsList.bindItem = BindContractRow;
                _contractsList.fixedItemHeight = 32;
                _contractsList.selectionType = SelectionType.Single;
                _contractsList.selectedIndex = -1;
                _contractsList.selectionChanged += selectedItems =>
                {
                    _selectedContractItem = FindSelectedItemIndex(_contractsList, selectedItems);
                    UpdateActionButtons();
                };
            }

            // T-CON02: периодический тик таймеров (1 с — серверный шаг ContractWorld.Tick).
            // Создаём в паузе: оживляет Subscribe(), ставит на паузу Unsubscribe().
            var tickHost = _contractsList != null ? (VisualElement)_contractsList : _contractsSection;
            if (tickHost != null)
            {
                _timerTick = tickHost.schedule.Execute(TickContractTimers).Every(1000);
                _timerTick.Pause();
            }

            if (_acceptBtn != null)
            {
                _acceptBtn.text = Loc.Get("ui.market.btn.accept");
                _acceptBtn.clicked += OnAcceptClicked;
            }
            if (_receiveBtn != null)
            {
                _receiveBtn.text = Loc.Get("ui.market.btn.receive_cargo", "ПОЛУЧИТЬ ГРУЗ");
                _receiveBtn.clicked += OnReceiveClicked;
            }
            if (_completeBtn != null)
            {
                _completeBtn.text = Loc.Get("ui.market.btn.complete");
                _completeBtn.clicked += OnCompleteClicked;
            }
            if (_failBtn != null)
            {
                _failBtn.text = Loc.Get("ui.market.btn.fail");
                _failBtn.clicked += OnFailClicked;
            }
        }

        public void Subscribe()
        {
            if (_subscribed) return;
            _subscribed = true;
            _state = ContractClientState.Instance;
            if (_state == null)
            {
                Debug.LogWarning("[ContractsMarketTabController] ContractClientState.Instance == null, вкладка ждёт state");
                return;
            }

            _state.OnSnapshotUpdated += HandleSnapshot;
            _state.OnContractResult += HandleResult;
            _timerTick?.Resume(); // T-CON02
            if (_state.CurrentSnapshot.HasValue)
                HandleSnapshot(_state.CurrentSnapshot.Value);
        }

        public void Unsubscribe()
        {
            _timerTick?.Pause(); // T-CON02
            if (_state != null)
            {
                _state.OnSnapshotUpdated -= HandleSnapshot;
                _state.OnContractResult -= HandleResult;
            }
            _state = null;
            _subscribed = false;
        }

        // T-CON02: живой отсчёт — перебиндить строки с эффективным остатком (1 с).
        // Работаем только если есть активный контракт со сроком; иначе нулевая стоимость.
        private void TickContractTimers()
        {
            if (_contractsList == null || _contractsCache.Length == 0) return;

            bool anyTimedActive = false;
            for (int i = 0; i < _contractsCache.Length; i++)
            {
                var c = _contractsCache[i];
                if (c.state == (byte)ContractState.Active && c.timeLimit > 0f)
                {
                    anyTimedActive = true;
                    break;
                }
            }

            if (!anyTimedActive) return;

            _contractsList.Rebuild();
            UpdateContractDetail();
        }

        public void SetTabVisible(bool visible)
        {
            // T-MCN03 P1: единый экран — секция всегда видима; RequestList переехал в RefreshContracts()
            // (зовёт Host.Show), здесь только перерисовка/кнопки.
            if (_contractsSection != null)
                _contractsSection.style.display = DisplayStyle.Flex;
            _contractsTabVisible = true;
            if (_acceptBtn != null) _acceptBtn.style.display = DisplayStyle.Flex;
            if (_receiveBtn != null) _receiveBtn.style.display = DisplayStyle.Flex;
            if (_completeBtn != null) _completeBtn.style.display = DisplayStyle.Flex;
            if (_failBtn != null) _failBtn.style.display = DisplayStyle.Flex;

            if (_contractsList != null) _contractsList.MarkDirtyRepaint();
            RefreshFromCurrentSnapshot();
            UpdateActionButtons();
        }

        // T-MCN03 P1: свежий список контрактов при открытии окна (раньше — только вход на вкладку).
        public void RefreshContracts()
        {
            RefreshFromCurrentSnapshot();
            RequestList();
        }

        private void RefreshFromCurrentSnapshot()
        {
            var state = State;
            if (state != null && state.CurrentSnapshot.HasValue)
                HandleSnapshot(state.CurrentSnapshot.Value);
        }

        private ContractClientState State => _state != null ? _state : ContractClientState.Instance;

        private void HandleSnapshot(ContractSnapshotDto snapshot)
        {
            _canAcceptContracts = snapshot.canAcceptContracts; // T-MCN02 P13
            _debtAmount = snapshot.debtAmount;
            string locationId = _host.CurrentLocationId;
            var available = new List<ContractDto>();
            if (!string.IsNullOrEmpty(locationId) && snapshot.available != null)
            {
                for (int i = 0; i < snapshot.available.Length; i++)
                {
                    var contract = snapshot.available[i];
                    if (contract.state != (byte)ContractState.Pending) continue;
                    if (!string.Equals(contract.fromLocationId, locationId, StringComparison.OrdinalIgnoreCase)) continue;
                    available.Add(contract);
                }
            }

            var active = new List<ContractDto>();
            var activeSource = snapshot.active ?? Array.Empty<ContractDto>();
            for (int i = 0; i < activeSource.Length; i++)
            {
                if (activeSource[i].state == (byte)ContractState.Active)
                    active.Add(activeSource[i]);
            }

            var combined = new List<ContractDto>(active.Count + available.Count);
            combined.AddRange(active);
            combined.AddRange(available);
            _contractsCache = combined.ToArray();
            SetListSource(_contractsList, _contractsCache);
            _selectedContractItem = -1;
            // T-MCN01 P2 + T-MCN02 P13 (M2/m3): pending потребляется первым свежим снимком —
            // успех или подтверждённое отсутствие в этом рынке (честное сообщение), дальше не живёт.
            if (!string.IsNullOrEmpty(_pendingFocusContractId))
            {
                string pending = _pendingFocusContractId;
                _pendingFocusContractId = null;
                if (!TryFocusContractNow(pending))
                    _host.SetMessage(Loc.Get("ui.market.contract_not_found", "Контракт не найден в этом рынке"), true);
            }
            UpdateActionButtons();

            // T-MCN03 P1: статус — в выделенный лейбл колонки (без таб-гейта; раньше общий message-label).
            var statusTarget = _statusLabel != null ? _statusLabel : _messageLabel;
            if (statusTarget != null && _host.IsVisible())
            {
                statusTarget.text = active.Count == 0 && available.Count == 0
                    ? Loc.Get("ui.market.no_contracts_here")
                    : Loc.Format("ui.character.active_available", active.Count, available.Count);
                // T-MCN02 P13: долг виден до отказа, а не после (E2E major).
                if (_debtAmount > 0f)
                    statusTarget.text += " · " + string.Format(
                        Loc.Get("ui.market.contract_debt", "Долг: {0:F0} CR — приём новых ограничен"), _debtAmount);
                if (snapshot.truncated)
                    statusTarget.text += " · " + Loc.Get("ui.market.snapshot_truncated", "часть позиций скрыта");
                statusTarget.style.color = new StyleColor(new Color(0.9f, 0.9f, 0.9f));
            }
        }

        private void HandleResult(ContractResultDto result)
        {
            if (result.IsSuccess)
            {
                _host.SetMessage(result.message ?? "OK");
                if (_host.MarketState != null && !string.IsNullOrEmpty(_host.MarketState.CurrentLocationId))
                    _host.MarketState.RequestSubscribeMarket(_host.MarketState.CurrentLocationId);
            }
            else
            {
                _host.SetMessage(result.message ?? ContractClientState.LocalizeResultCode((ContractResultCode)result.code), true);
            }

            if (_creditsLabel != null && result.newCredits > 0f)
                _creditsLabel.text = $"Кредиты: {result.newCredits:F0} CR";

            // Ключевой UI-фикс MKT-UI-003: result не считается достаточным для
            // проекции. Всегда запрашиваем новый contract snapshot после accept,
            // complete и fail, включая failure result.
            RequestList();
        }

        // T-MCN01 P2: фокус строки по contractId (диплинк из CN/Журнала). Если снимок ещё не пришёл
        // или контракт не из этой зоны — pending применится на следующем HandleSnapshot один раз.
        // T-MCN02 P13 (M2): pending не чистится при немедленном успехе (см. MarketTabController).
        public void FocusContract(string contractId)
        {
            if (string.IsNullOrEmpty(contractId)) { _pendingFocusContractId = null; return; }
            _pendingFocusContractId = contractId;
            TryFocusContractNow(contractId);
        }

        public void ClearPendingFocus() => _pendingFocusContractId = null;

        private bool TryFocusContractNow(string contractId)
        {
            for (int i = 0; i < _contractsCache.Length; i++)
            {
                if (!string.Equals(_contractsCache[i].contractId, contractId, StringComparison.OrdinalIgnoreCase)) continue;
                _selectedContractItem = i;
                if (_contractsList != null) _contractsList.selectedIndex = i;
                UpdateActionButtons(); // T-MCN02 P13: программный выбор мог не стрельнуть selectionChanged
                return true;
            }
            return false;
        }

        // T-MCN02 P13 (blocker): RequestReceiveCargo без корабля молча умирает в ContractClientState
        // (shipId=0 → только warning в лог). Пре-чек пилотирования — в обоих UI сразу.
        internal static bool IsPilotingShip()
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            var playerObj = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
            var player = playerObj != null ? playerObj.GetComponent<ProjectC.Player.NetworkPlayer>() : null;
            return player != null && player.IsInShip && player.CurrentShip != null && player.CurrentShip.IsSpawned;
        }

        /// <summary>T-MCN01 P2: contractId выбранной строки — фокус обратного диплинка в Журнал CN.</summary>
        public string SelectedContractId => TryGetSelected(out var contract) ? contract.contractId : null;

        private void RequestList()
        {
            var state = State;
            if (state == null) return;
            string locationId = _host.CurrentLocationId;
            if (string.IsNullOrEmpty(locationId)) locationId = state.CurrentLocationId;
            if (string.IsNullOrEmpty(locationId)) return;
            state.RequestList(locationId);
        }

        private void OnAcceptClicked()
        {
            if (!TryGetSelected(out var contract))
            {
                _host.SetMessage(Loc.Get("ui.character.select_contract"));
                return;
            }
            if (contract.state != (byte)ContractState.Pending)
            {
                _host.SetMessage(Loc.Get("ui.character.contract_unavailable"));
                return;
            }
            if (!_canAcceptContracts)
            {
                _host.SetMessage(string.Format(
                    Loc.Get("ui.market.contract_debt_block", "Приём ограничен долгом: {0:F0} CR"), _debtAmount), true);
                return;
            }
            State?.RequestAccept(contract.contractId);
            _host.SetMessage(Loc.Get("ui.character.request_sent"));
        }

        private void OnReceiveClicked()
        {
            if (!TryGetSelected(out var contract))
            {
                _host.SetMessage(Loc.Get("ui.character.select_contract"));
                return;
            }
            if (contract.state != (byte)ContractState.Active || !contract.isReceiptContract)
            {
                _host.SetMessage(Loc.Get("ui.character.contract_not_active"));
                return;
            }
            if (contract.receiptCargoIssued)
            {
                _host.SetMessage(Loc.Get("ui.market.receipt_already_issued", "Груз по расписке уже выдан."));
                return;
            }
            if (!IsPilotingShip())
            {
                _host.SetMessage(Loc.Get("ui.market.receipt_needs_ship", "Получить груз можно только из кабины своего корабля"), true);
                return;
            }
            State?.RequestReceiveCargo(contract.contractId);
            // T-MCN02 P13: предупреждение о привязке к кораблю выдачи (результат придёт позже и перезапишет).
            _host.SetMessage(Loc.Get("ui.market.receipt_ship_bound", "Груз по расписке уйдёт в трюм вашего корабля и не переносится на другой"));
        }

        private void OnCompleteClicked()
        {
            if (!TryGetSelected(out var contract))
            {
                _host.SetMessage(Loc.Get("ui.character.select_contract"));
                return;
            }
            if (contract.state != (byte)ContractState.Active)
            {
                _host.SetMessage(Loc.Get("ui.character.contract_not_active"));
                return;
            }
            State?.RequestComplete(contract.contractId);
            _host.SetMessage(Loc.Get("ui.character.request_sent"));
        }

        private void OnFailClicked()
        {
            if (!TryGetSelected(out var contract))
            {
                _host.SetMessage(Loc.Get("ui.character.select_contract"));
                return;
            }
            if (contract.state != (byte)ContractState.Active)
            {
                _host.SetMessage(Loc.Get("ui.character.contract_not_active"));
                return;
            }
            State?.RequestFail(contract.contractId);
            // T-MCN02 P13: цена провала расписки видна ДО результата (долг ×1.5 стоимости груза).
            _host.SetMessage(contract.isReceiptContract && !contract.receiptCargoIssued
                ? string.Format(Loc.Get("ui.market.receipt_fail_debt", "Провал расписки: долг {0:F0} CR (×1.5 стоимости груза)"),
                    contract.cargoValue * 1.5f)
                : Loc.Get("ui.character.request_sent"));
        }

        private void UpdateActionButtons()
        {
            if (!_contractsTabVisible) return;
            bool hasSelection = TryGetSelected(out var contract);
            bool isPending = hasSelection && contract.state == (byte)ContractState.Pending;
            bool isActive = hasSelection && contract.state == (byte)ContractState.Active;
            bool canReceive = isActive && contract.isReceiptContract && !contract.receiptCargoIssued;

            if (_acceptBtn != null)
            {
                _acceptBtn.SetEnabled(isPending && _canAcceptContracts);
                _acceptBtn.tooltip = isPending && !_canAcceptContracts
                    ? string.Format(Loc.Get("ui.market.contract_debt_block", "Приём ограничен долгом: {0:F0} CR"), _debtAmount)
                    : null;
            }
            if (_receiveBtn != null) _receiveBtn.style.display = canReceive ? DisplayStyle.Flex : DisplayStyle.None;
            if (_completeBtn != null) _completeBtn.SetEnabled(isActive && (!contract.isReceiptContract || contract.receiptCargoIssued));
            if (_failBtn != null) _failBtn.SetEnabled(isActive);
            UpdateContractDetail(); // T-MCN03 P2
        }

        // T-MCN03 P2: мини-деталь выбранного контракта под списком (маршрут/награда/термин + расписка).
        private void UpdateContractDetail()
        {
            if (_contractDetailLabel == null) return;
            if (!TryGetSelected(out var c))
            {
                _contractDetailLabel.text = string.Empty;
                _detailShownContractId = null;
                return;
            }
            float shownReward = c.rewardEffective > 0f ? c.rewardEffective : c.reward;
            // T-CON01: у Pending GetContractTimeRemainingString уже возвращает готовую фразу
            // «срок N мин после взятия» — обёртка форматом давала дубль «срок срок …».
            string term = c.timeLimit <= 0f
                ? Loc.Get("ui.market.contract_no_term", "без срока")
                : c.state == (byte)ContractState.Pending
                    ? GetContractTimeRemainingString(c)
                    : string.Format(Loc.Get("ui.market.contract_left_fmt", "осталось {0}"), GetContractTimeRemainingString(c));
            string text = $"{c.fromLocationId} → {c.toLocationId}"
                + (c.distanceKm > 0f ? $" · {c.distanceKm:F0} км" : string.Empty)
                + $" · +{shownReward:F0} CR · {term}";
            if (c.isReceiptContract && !c.receiptCargoIssued)
                text += "\n" + string.Format(Loc.Get("ui.market.receipt_fail_debt_line", "Провал: долг {0:F0} CR"),
                    c.cargoValue * 1.5f);
            _contractDetailLabel.text = text;

            if (!string.Equals(_detailShownContractId, c.contractId, StringComparison.Ordinal))
            {
                _detailShownContractId = c.contractId;
                FadeContractDetail();
            }
        }

        // T-MCN03 P3: fade мини-детали при смене контракта (reduced-motion — общий ключ CN).
        private void FadeContractDetail()
        {
            if (_contractDetailLabel == null) return;
            if (UnityEngine.PlayerPrefs.GetInt("ProjectC.CloudyNavigator.ReducedMotion", 0) == 1)
            {
                _contractDetailLabel.style.opacity = 1f;
                return;
            }
            _contractDetailLabel.style.opacity = 0f;
            _contractDetailLabel.schedule.Execute(() =>
            {
                if (_contractDetailLabel != null) _contractDetailLabel.style.opacity = 1f;
            }).StartingIn(16);
        }

        private bool TryGetSelected(out ContractDto contract)
        {
            contract = default;
            if (_selectedContractItem < 0 || _selectedContractItem >= _contractsCache.Length) return false;
            contract = _contractsCache[_selectedContractItem];
            return true;
        }

        private static VisualElement MakeContractRow()
        {
            var row = new VisualElement();
            row.AddToClassList("contract-row");
            var typeLabel = new Label { name = "type" };
            typeLabel.AddToClassList("contract-type");
            row.Add(typeLabel);
            var itemLabel = new Label { name = "item" };
            itemLabel.AddToClassList("contract-item");
            row.Add(itemLabel);
            var rewardLabel = new Label { name = "reward" };
            rewardLabel.AddToClassList("contract-reward");
            row.Add(rewardLabel);
            var timerLabel = new Label { name = "timer" };
            timerLabel.AddToClassList("contract-timer");
            row.Add(timerLabel);
            return row;
        }

        private void BindContractRow(VisualElement row, int index)
        {
            if (index < 0 || index >= _contractsCache.Length) return;
            var contract = _contractsCache[index];
            bool active = contract.state == (byte)ContractState.Active;
            if (active) row.AddToClassList("contract-row-active");
            else row.RemoveFromClassList("contract-row-active");

            var typeLabel = row.Q<Label>("type");
            if (typeLabel != null)
            {
                var contractType = (ContractType)contract.type;
                typeLabel.text = active
                    ? $"{ContractTypePresentation.GetDisplayName(contractType, contract.typeLocalizationKey)} [ВЗЯТ]"
                    : ContractTypePresentation.GetDisplayName(contractType, contract.typeLocalizationKey);
                string previousTypeClass = typeLabel.userData as string;
                if (!string.IsNullOrWhiteSpace(previousTypeClass))
                    typeLabel.RemoveFromClassList(previousTypeClass);

                string typeClass = ContractTypePresentation.GetUiClass(contractType, contract.typeUiClass);
                typeLabel.AddToClassList(typeClass);
                typeLabel.userData = typeClass;
            }

            var itemLabel = row.Q<Label>("item");
            if (itemLabel != null)
            {
                // T-MCN02 P10: дистанция маршрута, если каталог её задал.
                string distSuffix = contract.distanceKm > 0f ? $" · {contract.distanceKm:F0} км" : string.Empty;
                itemLabel.text = $"{contract.displayName} x{contract.quantity} ({contract.fromLocationId}→{contract.toLocationId}){distSuffix}";
            }

            var rewardLabel = row.Q<Label>("reward");
            if (rewardLabel != null)
            {
                float shownReward = contract.rewardEffective > 0f ? contract.rewardEffective : contract.reward; // T-MCN02 P13
                rewardLabel.text = active ? "" : $"{shownReward:F0} CR";
            }

            var timerLabel = row.Q<Label>("timer");
            if (timerLabel != null)
            {
                timerLabel.text = GetContractTimeRemainingString(contract);
                timerLabel.RemoveFromClassList("timer-ok");
                timerLabel.RemoveFromClassList("timer-warn");
                timerLabel.RemoveFromClassList("timer-danger");
                timerLabel.AddToClassList(GetContractTimerClass(contract));
            }

            row.style.backgroundColor = index == _selectedContractItem
                ? new StyleColor(new Color(0.4f, 0.6f, 0.9f, 0.4f))
                : StyleKeyword.Null;
        }

        private static void SetListSource(ListView list, IList source)
        {
            if (list == null) return;
            list.itemsSource = null;
            list.Rebuild();
            list.itemsSource = source;
            list.selectedIndex = -1;
            list.Rebuild();
        }

        private static int FindSelectedItemIndex(ListView list, IEnumerable<object> selectedItems)
        {
            if (list == null || list.itemsSource == null || selectedItems == null) return -1;
            foreach (var selected in selectedItems)
            {
                for (int i = 0; i < list.itemsSource.Count; i++)
                    if (Equals(list.itemsSource[i], selected)) return i;
                break;
            }
            return -1;
        }


        // T-CON02: остаток «на сейчас» от момента получения снапшота (Pending не тикает).
        private float GetEffectiveRemaining(ContractDto contract)
        {
            var state = State;
            return state != null ? state.GetEffectiveTimeRemaining(contract) : contract.timeRemaining;
        }

        private string GetContractTimeRemainingString(ContractDto contract)
        {
            if (contract.timeLimit <= 0f) return "∞";
            // T-MCN02 P13: у Pending таймер на сервере не тикает — не показываем фальшивый отсчёт.
            if (contract.state == (byte)ContractState.Pending)
            {
                int mins = Mathf.FloorToInt(contract.timeLimit / 60f);
                return Loc.Get("ui.market.contract_term_after_take", "срок {0} мин после взятия")
                    .Replace("{0}", mins.ToString());
            }
            float remaining = GetEffectiveRemaining(contract); // T-CON02
            int minutes = Mathf.FloorToInt(remaining / 60f);
            int seconds = Mathf.FloorToInt(remaining % 60f);
            return $"{minutes}:{seconds:D2}";
        }

        private string GetContractTimerClass(ContractDto contract)
        {
            if (contract.timeLimit <= 0f) return "timer-ok";
            float pct = GetEffectiveRemaining(contract) / contract.timeLimit; // T-CON02
            if (pct < 0.1f) return "timer-danger";
            if (pct < 0.3f) return "timer-warn";
            return "timer-ok";
        }
    }
}
