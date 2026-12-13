using System;
using System.Collections;
using System.Collections.Generic;
using ProjectC.Localization;
using ProjectC.UI.Client;
using ProjectC.Trade.Core;
using ProjectC.Trade.Dto;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectC.Trade.Client
{
    /// <summary>
    /// Контроллер вкладок РЫНОК и СКЛАД / ТРЮМ.
    /// Владеет market snapshot, trade feedback, warehouse/cargo selection,
    /// quantity controls и per-ship cargo cache projection.
    /// </summary>
    public sealed class MarketTabController
    {
        private readonly MarketWindowHost _host;

        private VisualElement _root;
        private MarketClientState _state;
        private Label _locationLabel;
        private Label _creditsLabel;
        private Label _warehouseInfoLabel;
        private Label _factionLabel; // T-MCN02 P11
        private Label _buyTotalLabel; // T-MCN02 P13
        private Label _sellTotalLabel; // T-MCN02 P13
        // T-MCN03 P2: единый экран — поиск, сегмент цены, чипы, карточка детали.
        private TextField _searchField;
        private Button _modeBuyBtn;
        private Button _modeSellBtn;
        private Button _chipAllBtn;
        private Button _chipNeededBtn;
        private VisualElement _detailCard;
        private string _detailShownItemId; // T-MCN03 P3: fade только при смене товара
        private Label _detailName;
        private Label _detailBuyLabel;
        private Label _detailSellLabel;
        private Label _detailStockLabel;
        private Label _detailWhLabel;
        private bool _buyMode = true;
        private bool _neededOnly;
        private string _searchQuery = string.Empty;
        private Label _timeInfoLabel;
        private Label _messageLabel;

        private VisualElement _itemSection;
        private VisualElement _warehouseSection;
        private VisualElement _cargoSection;
        private VisualElement _shipSelectorContainer;
        private CustomDropdown _shipSelector;
        private ListView _itemList;
        private ListView _warehouseList;
        private ListView _cargoList;
        private Button _buyBtn;
        private Button _sellBtn;
        private Button _loadBtn;
        private Button _unloadBtn;
        private Button _myItemsToggle;
        private Label _qtyLabel;
        private Label _warehouseQtyLabel;
        private Label _cargoWeightLabel;
        private Label _cargoSlotsLabel;
        private VisualElement _cargoBarFill;

        private Button _marketQtyMinus10;
        private Button _marketQtyMinus1;
        private Button _marketQtyPlus1;
        private Button _marketQtyPlus10;
        private Button _warehouseQtyMinus10;
        private Button _warehouseQtyMinus1;
        private Button _warehouseQtyPlus1;
        private Button _warehouseQtyPlus10;
        private Button _marketQtyMin;
        private Button _marketQtyMax;
        private Button _warehouseQtyMin;
        private Button _warehouseQtyMax;

        private int _marketQty = 1;
        private int _warehouseQty = 1;
        private int _selectedMarketItem = -1;
        private string _pendingFocusItemId; // T-MCN01 P2: отложенный фокус диплинка CN
        private int _selectedWarehouseItem = -1;
        private int _selectedCargoItem = -1;
        private int _selectedShipIndex;
        private bool _myItemsOnly;

        private ItemPriceDto[] _marketItemsCache = Array.Empty<ItemPriceDto>();
        private WarehouseEntryDto[] _marketWhCache = Array.Empty<WarehouseEntryDto>();
        private WarehouseEntryDto[] _cargoCache = Array.Empty<WarehouseEntryDto>();
        private bool _subscribed;

        public MarketClientState State => _state != null ? _state : MarketClientState.Instance;
        public string CurrentLocationId => State != null ? State.CurrentLocationId : null;

        public MarketTabController(MarketWindowHost host)
        {
            _host = host;
        }

        public void BuildUI(
            VisualElement root,
            Label locationLabel,
            Label creditsLabel,
            Label warehouseInfoLabel,
            Label timeInfoLabel,
            Label messageLabel)
        {
            _root = root;
            _locationLabel = locationLabel;
            _creditsLabel = creditsLabel;
            _warehouseInfoLabel = warehouseInfoLabel;
            _factionLabel = root.Q<Label>("faction-label"); // T-MCN02 P11
            _buyTotalLabel = root.Q<Label>("buy-total-label"); // T-MCN02 P13
            _sellTotalLabel = root.Q<Label>("sell-total-label");
            _timeInfoLabel = timeInfoLabel;
            _messageLabel = messageLabel;

            _itemSection = root.Q<VisualElement>("item-section");
            _warehouseSection = root.Q<VisualElement>("warehouse-section");
            _cargoSection = root.Q<VisualElement>("cargo-section");
            _shipSelectorContainer = root.Q<VisualElement>("ship-selector-container");
            _itemList = root.Q<ListView>("item-list");
            _warehouseList = root.Q<ListView>("warehouse-list");
            _cargoList = root.Q<ListView>("cargo-list");
            _buyBtn = root.Q<Button>("buy-btn");
            _sellBtn = root.Q<Button>("sell-btn");
            _loadBtn = root.Q<Button>("load-btn");
            _unloadBtn = root.Q<Button>("unload-btn");
            _myItemsToggle = root.Q<Button>("my-items-toggle");
            _qtyLabel = root.Q<Label>("qty-label-value");
            _warehouseQtyLabel = root.Q<Label>("warehouse-qty-label-value");
            _cargoWeightLabel = root.Q<Label>("cargo-weight-label");
            _cargoSlotsLabel = root.Q<Label>("cargo-slots-label");
            _cargoBarFill = root.Q<VisualElement>("cargo-weight-bar-fill");

            _marketQtyMinus10 = root.Q<Button>("market-qty-minus10");
            _marketQtyMinus1 = root.Q<Button>("market-qty-minus1");
            _marketQtyPlus1 = root.Q<Button>("market-qty-plus1");
            _marketQtyPlus10 = root.Q<Button>("market-qty-plus10");
            _warehouseQtyMinus10 = root.Q<Button>("warehouse-qty-minus10");
            _warehouseQtyMinus1 = root.Q<Button>("warehouse-qty-minus1");
            _warehouseQtyPlus1 = root.Q<Button>("warehouse-qty-plus1");
            _warehouseQtyPlus10 = root.Q<Button>("warehouse-qty-plus10");
            _marketQtyMin = root.Q<Button>("market-qty-min");
            _marketQtyMax = root.Q<Button>("market-qty-max");
            _warehouseQtyMin = root.Q<Button>("warehouse-qty-min");
            _warehouseQtyMax = root.Q<Button>("warehouse-qty-max");

            var selectorElement = root.Q<VisualElement>("ship-selector");
            if (selectorElement != null)
            {
                _shipSelector = new ProjectC.UI.Client.CustomDropdown();
                selectorElement.Add(_shipSelector);
                _shipSelector.OnSelectionChanged += OnShipSelectorChanged;
            }

            ConfigureLists();
            ConfigureButtons();
            SetupQtyRow();
            ConfigureUnifiedControls(root); // T-MCN03 P2
        }

        // T-MCN03 P2: поиск + сегмент Купить/Продать + чипы фильтров + карточка детали.
        private void ConfigureUnifiedControls(VisualElement root)
        {
            _searchField = root.Q<TextField>("market-search");
            if (_searchField != null)
            {
                _searchField.textEdition.placeholder = Loc.Get("ui.market.search_placeholder", "Поиск товара…");
                _searchField.RegisterValueChangedCallback(evt =>
                {
                    _searchQuery = (evt.newValue ?? string.Empty).Trim().ToLowerInvariant();
                    ApplyMarketFilter();
                });
            }

            _modeBuyBtn = root.Q<Button>("mode-buy-btn");
            _modeSellBtn = root.Q<Button>("mode-sell-btn");
            if (_modeBuyBtn != null) _modeBuyBtn.clicked += () => SetBuyMode(true);
            if (_modeSellBtn != null) _modeSellBtn.clicked += () => SetBuyMode(false);

            _chipAllBtn = root.Q<Button>("chip-all-btn");
            _chipNeededBtn = root.Q<Button>("chip-needed-btn");
            if (_chipAllBtn != null) _chipAllBtn.clicked += OnChipAllClicked;
            if (_chipNeededBtn != null) _chipNeededBtn.clicked += OnChipNeededClicked;

            _detailCard = root.Q<VisualElement>("item-detail-card");
            _detailName = root.Q<Label>("detail-name");
            _detailBuyLabel = root.Q<Label>("detail-buy-label");
            _detailSellLabel = root.Q<Label>("detail-sell-label");
            _detailStockLabel = root.Q<Label>("detail-stock-label");
            _detailWhLabel = root.Q<Label>("detail-wh-label");

            RefreshSegmentClasses();
        }

        private void SetBuyMode(bool buy)
        {
            if (_buyMode == buy) return;
            _buyMode = buy;
            RefreshSegmentClasses();
            ApplyMarketFilter(); // перебиндить цены строк под режим
        }

        private void RefreshSegmentClasses()
        {
            if (_modeBuyBtn != null) _modeBuyBtn.EnableInClassList("market-seg--on", _buyMode);
            if (_modeSellBtn != null) _modeSellBtn.EnableInClassList("market-seg--on", !_buyMode);
        }

        private void OnChipAllClicked()
        {
            _neededOnly = false;
            if (_chipNeededBtn != null) _chipNeededBtn.EnableInClassList("market-chip--on", false);
            if (_myItemsOnly)
            {
                _myItemsOnly = false;
                if (_myItemsToggle != null)
                {
                    _myItemsToggle.text = Loc.Get("ui.market.show_mine");
                    _myItemsToggle.EnableInClassList("market-chip--on", false);
                }
            }
            if (_searchField != null && !string.IsNullOrEmpty(_searchField.value))
                _searchField.SetValueWithoutNotify(string.Empty);
            _searchQuery = string.Empty;
            ApplyMarketFilter();
        }

        private void OnChipNeededClicked()
        {
            _neededOnly = !_neededOnly;
            if (_chipNeededBtn != null) _chipNeededBtn.EnableInClassList("market-chip--on", _neededOnly);
            ApplyMarketFilter();
        }

        // T-MCN03 P2: карточка детали выбранного товара (средняя колонка).
        private void UpdateDetailCard()
        {
            if (_detailName == null) return;
            bool hasItem = _selectedMarketItem >= 0 && _selectedMarketItem < _marketItemsCache.Length;
            if (!hasItem)
            {
                _detailName.text = Loc.Get("ui.market.detail_pick", "Выберите товар");
                if (_detailBuyLabel != null) _detailBuyLabel.text = string.Empty;
                if (_detailSellLabel != null) _detailSellLabel.text = string.Empty;
                if (_detailStockLabel != null) _detailStockLabel.text = string.Empty;
                if (_detailWhLabel != null) _detailWhLabel.text = string.Empty;
                if (_detailShownItemId != null) { _detailShownItemId = null; FadeDetailCard(); }
                return;
            }

            var item = _marketItemsCache[_selectedMarketItem];
            _detailName.text = item.displayName ?? item.itemId;
            float effBuy = item.effectiveBuyPrice > 0f ? item.effectiveBuyPrice : item.currentPrice;
            // T-ECON16: effectiveSellPrice=0 при allowSell=false — сервер честно сказал «не продаётся»
            // (buyAny без глобал-цены); фолбэк на currentPrice не воскрешаем.
            float effSell = item.effectiveSellPrice > 0f ? item.effectiveSellPrice : (item.allowSell ? item.currentPrice : 0f);
            if (_detailBuyLabel != null)
                _detailBuyLabel.text = string.Format(Loc.Get("ui.market.detail_buy", "Покупка: {0:F0} CR"), effBuy);
            if (_detailSellLabel != null)
                _detailSellLabel.text = string.Format(Loc.Get("ui.market.detail_sell", "Продажа: {0:F0} CR"), effSell);
            if (_detailStockLabel != null)
            {
                string mode = !item.allowBuy && !item.allowSell ? " · " + Loc.Get("ui.market.mode.unavailable", "недоступно")
                    : !item.allowBuy ? " · " + Loc.Get("ui.market.mode.sell_only", "только продажа")
                    : !item.allowSell ? " · " + Loc.Get("ui.market.mode.buy_only", "только покупка") : string.Empty;
                _detailStockLabel.text = string.Format(Loc.Get("ui.market.detail_stock", "Сток: {0:F0}"), item.availableStock) + mode;
            }
            if (_detailWhLabel != null)
            {
                int wh = FindWarehouseQty(_marketWhCache, item.itemId);
                _detailWhLabel.text = string.Format(Loc.Get("ui.market.detail_warehouse", "На складе: {0}"), wh);
            }

            if (!string.Equals(_detailShownItemId, item.itemId, StringComparison.Ordinal))
            {
                _detailShownItemId = item.itemId;
                FadeDetailCard();
            }
        }

        // T-MCN03 P3: fade карточки детали при смене товара (USS transition opacity .18s;
        // reduced-motion — тот же PlayerPrefs-ключ, что у CN/диалога).
        private void FadeDetailCard()
        {
            if (_detailCard == null) return;
            if (PlayerPrefs.GetInt("ProjectC.CloudyNavigator.ReducedMotion", 0) == 1)
            {
                _detailCard.style.opacity = 1f;
                return;
            }
            _detailCard.style.opacity = 0f;
            _detailCard.schedule.Execute(() =>
            {
                if (_detailCard != null) _detailCard.style.opacity = 1f;
            }).StartingIn(16);
        }

        public void Subscribe()
        {
            if (_subscribed) return;
            _subscribed = true;
            _state = MarketClientState.Instance;
            if (_state == null)
            {
                Debug.LogWarning("[MarketTabController] MarketClientState.Instance == null, вкладки рынка ждут state");
                return;
            }

            _state.OnSnapshotUpdated += HandleSnapshot;
            _state.OnTradeResult += HandleTradeResult;
            if (_state.CurrentSnapshot.HasValue)
                HandleSnapshot(_state.CurrentSnapshot.Value);
        }

        public void Unsubscribe()
        {
            if (_state != null)
            {
                _state.OnSnapshotUpdated -= HandleSnapshot;
                _state.OnTradeResult -= HandleTradeResult;
            }
            _subscribed = false;
            _state = null;
        }

        public void SetTabVisible(string tab)
        {
            // T-MCN03 P1: единый экран — секции всегда видимы; таб больше ничего не прячет.
            // (ship-selector показывается только по числу кораблей, см. HandleSnapshot.)
            if (_itemSection != null) _itemSection.style.display = DisplayStyle.Flex;
            if (_warehouseSection != null) _warehouseSection.style.display = DisplayStyle.Flex;
            if (_cargoSection != null) _cargoSection.style.display = DisplayStyle.Flex;
            if (_buyBtn != null) _buyBtn.style.display = DisplayStyle.Flex;
            if (_sellBtn != null) _sellBtn.style.display = DisplayStyle.Flex;
            if (_loadBtn != null) _loadBtn.style.display = DisplayStyle.Flex;
            if (_unloadBtn != null) _unloadBtn.style.display = DisplayStyle.Flex;
            if (_shipSelectorContainer != null)
                _shipSelectorContainer.style.display = IsShipSelectorVisible() ? DisplayStyle.Flex : DisplayStyle.None;
            if (_qtyLabel != null && _qtyLabel.parent != null)
                _qtyLabel.parent.style.display = DisplayStyle.Flex;
            if (_warehouseQtyLabel != null && _warehouseQtyLabel.parent != null)
                _warehouseQtyLabel.parent.style.display = DisplayStyle.Flex;
        }

        // T-MCN01 P2: фокус строки по itemId (диплинк из CN). Если снимок ещё не пришёл —
        // pending применится на следующем HandleSnapshot один раз.
        // T-MCN02 P13 (M2): pending НЕ чистится при немедленном успехе — иначе следующий свежий
        // снимок (SetListSource → selectedIndex=-1) стирал фокус до того, как он успел примениться.
        public void FocusItem(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return;
            _pendingFocusItemId = itemId;
            TryFocusItemNow(itemId); // мгновенный визуальный фокус по текущему кэшу (если есть)
        }

        public void ClearPendingFocus() => _pendingFocusItemId = null;

        private bool TryFocusItemNow(string itemId)
        {
            int found = -1;
            for (int i = 0; i < _marketItemsCache.Length; i++)
            {
                if (string.Equals(_marketItemsCache[i].itemId, itemId, StringComparison.OrdinalIgnoreCase)) { found = i; break; }
            }
            if (found < 0) return false; // T-MCN02 P13 (m4): фильтр «мои товары» сносим только при находке

            // Индекс выбора — в itemsSource; при фильтре «мои товары» он не совпадает с кэшем.
            if (_myItemsOnly)
            {
                _myItemsOnly = false;
                if (_myItemsToggle != null) _myItemsToggle.text = Loc.Get("ui.market.show_mine");
                SetListSource(_itemList, _marketItemsCache);
            }
            _selectedMarketItem = found;
            if (_itemList != null) _itemList.selectedIndex = found;
            UpdateActionButtons(); // программный выбор мог не стрельнуть selectionChanged
            return true;
        }

        // T-MCN02 P9: доступность КУПИТЬ/ПРОДАТЬ по allowBuy/allowSell выбранного товара и режиму рынка
        // (tradeMode: 0=BuyAndSell, 1=BuyOnly, 2=SellOnly — сервер enforced те же правила в TradeWorld).
        // T-MCN02 P13: + сток/склад (кнопка не активна при пустом), превью итогов по эффективным ценам.
        private void UpdateActionButtons()
        {
            bool hasItem = _selectedMarketItem >= 0 && _selectedMarketItem < _marketItemsCache.Length;
            byte tradeMode = 0;
            var snap = State != null ? State.CurrentSnapshot : null;
            if (snap.HasValue) tradeMode = snap.Value.tradeMode;
            bool modeAllowsBuy = tradeMode != 2;
            bool modeAllowsSell = tradeMode != 1;
            ItemPriceDto item = hasItem ? _marketItemsCache[_selectedMarketItem] : default;
            int warehouseQty = hasItem && snap.HasValue ? FindWarehouseQty(snap.Value.warehouse, item.itemId) : 0;
            if (_buyBtn != null) _buyBtn.SetEnabled(hasItem && item.allowBuy && modeAllowsBuy && item.availableStock > 0);
            if (_sellBtn != null) _sellBtn.SetEnabled(hasItem && item.allowSell && modeAllowsSell && warehouseQty > 0);
            UpdatePricePreview(hasItem ? item : default, hasItem, warehouseQty);
            UpdateDetailCard(); // T-MCN03 P2
        }

        // T-MCN02 P13: итог сделки за выбранное количество по эффективным ценам сервера
        // (без bulk-скидки ≥10 шт — сервер применит её при списании; в превью это завышение).
        private void UpdatePricePreview(ItemPriceDto item, bool hasItem, int warehouseQty)
        {
            if (_buyTotalLabel == null || _sellTotalLabel == null) return;
            if (!hasItem)
            {
                _buyTotalLabel.text = string.Empty;
                _sellTotalLabel.text = string.Empty;
                return;
            }
            float effBuy = item.effectiveBuyPrice > 0f ? item.effectiveBuyPrice : item.currentPrice;
            float effSell = item.effectiveSellPrice > 0f ? item.effectiveSellPrice : (item.allowSell ? item.currentPrice : 0f); // T-ECON16
            int buyQty = Mathf.Min(GetMarketQty(), Mathf.Max(0, item.availableStock));
            int sellQty = Mathf.Min(GetMarketQty(), Mathf.Max(0, warehouseQty));
            _buyTotalLabel.text = buyQty > 0
                ? Loc.Get("ui.market.btn.buy", "КУПИТЬ") + " ×" + buyQty + " = " + Mathf.FloorToInt(effBuy * buyQty) + " CR"
                : string.Empty;
            _sellTotalLabel.text = sellQty > 0
                ? Loc.Get("ui.market.btn.sell", "ПРОДАТЬ") + " ×" + sellQty + " = " + Mathf.FloorToInt(effSell * sellQty) + " CR"
                : string.Empty;
        }

        // T-MCN03 P1: поставщик множества itemId, нужных контрактам (ставит хост; чип-фильтр — P2).
        public Func<HashSet<string>> NeededItemsProvider;

        /// <summary>T-MCN01 P2: имя выбранного товара — фокус обратного диплинка в CN.</summary>
        public string SelectedItemName =>
            _selectedMarketItem >= 0 && _selectedMarketItem < _marketItemsCache.Length
                ? _marketItemsCache[_selectedMarketItem].displayName : null;

        private void ConfigureLists()
        {
            if (_itemList != null)
            {
                _itemList.makeItem = MakeMarketRow;
                _itemList.bindItem = BindMarketRow;
                _itemList.fixedItemHeight = 32;
                _itemList.selectionType = SelectionType.Single;
                _itemList.selectedIndex = -1;
                _itemList.selectionChanged += selectedItems =>
                {
                    _selectedMarketItem = FindSelectedItemIndex<ItemPriceDto>(_itemList, selectedItems);
                    UpdateActionButtons(); // T-MCN02 P9
                };
            }
            if (_warehouseList != null)
            {
                _warehouseList.makeItem = MakeWarehouseRow;
                _warehouseList.bindItem = BindWarehouseRow;
                _warehouseList.fixedItemHeight = 32;
                _warehouseList.selectionType = SelectionType.Single;
                _warehouseList.selectedIndex = -1;
                _warehouseList.selectionChanged += selectedItems =>
                {
                    _selectedWarehouseItem = FindSelectedItemIndex<WarehouseEntryDto>(_warehouseList, selectedItems);
                };
            }
            if (_cargoList != null)
            {
                _cargoList.makeItem = MakeCargoRow;
                _cargoList.bindItem = BindCargoRow;
                _cargoList.fixedItemHeight = 32;
                _cargoList.selectionType = SelectionType.Single;
                _cargoList.selectedIndex = -1;
                _cargoList.selectionChanged += selectedItems =>
                {
                    _selectedCargoItem = FindSelectedItemIndex<WarehouseEntryDto>(_cargoList, selectedItems);
                };
            }
        }

        private void ConfigureButtons()
        {
            if (_buyBtn != null)
            {
                _buyBtn.text = Loc.Get("ui.market.btn.buy");
                _buyBtn.clicked += OnBuyClicked;
            }
            if (_sellBtn != null)
            {
                _sellBtn.text = Loc.Get("ui.market.btn.sell");
                _sellBtn.clicked += OnSellClicked;
            }
            if (_loadBtn != null)
            {
                _loadBtn.text = Loc.Get("ui.market.btn.load");
                _loadBtn.clicked += OnLoadClicked;
            }
            if (_unloadBtn != null)
            {
                _unloadBtn.text = Loc.Get("ui.market.btn.unload");
                _unloadBtn.clicked += OnUnloadClicked;
            }
            if (_myItemsToggle != null)
            {
                _myItemsToggle.text = Loc.Get("ui.market.btn.show_mine");
                _myItemsToggle.clicked += OnMyItemsToggleClicked;
            }

            if (_marketQtyMinus10 != null) _marketQtyMinus10.clicked += () => AdjustMarketQty(-10);
            if (_marketQtyMinus1 != null) _marketQtyMinus1.clicked += () => AdjustMarketQty(-1);
            if (_marketQtyPlus1 != null) _marketQtyPlus1.clicked += () => AdjustMarketQty(1);
            if (_marketQtyPlus10 != null) _marketQtyPlus10.clicked += () => AdjustMarketQty(10);
            if (_warehouseQtyMinus10 != null) _warehouseQtyMinus10.clicked += () => AdjustWarehouseQty(-10);
            if (_warehouseQtyMinus1 != null) _warehouseQtyMinus1.clicked += () => AdjustWarehouseQty(-1);
            if (_warehouseQtyPlus1 != null) _warehouseQtyPlus1.clicked += () => AdjustWarehouseQty(1);
            if (_warehouseQtyPlus10 != null) _warehouseQtyPlus10.clicked += () => AdjustWarehouseQty(10);
            if (_marketQtyMin != null) _marketQtyMin.clicked += () => SetMarketQty(1);
            if (_marketQtyMax != null) _marketQtyMax.clicked += () => SetMarketQty(999);
            if (_warehouseQtyMin != null) _warehouseQtyMin.clicked += () => SetWarehouseQty(1);
            if (_warehouseQtyMax != null) _warehouseQtyMax.clicked += () => SetWarehouseQty(999);
        }

        private VisualElement MakeMarketRow()
        {
            var row = new VisualElement();
            row.AddToClassList("market-row");
            row.Add(new Label { name = "row-label" });
            return row;
        }

        private void BindMarketRow(VisualElement row, int index)
        {
            var source = _itemList != null ? _itemList.itemsSource : null;
            if (source == null || index < 0 || index >= source.Count) return;
            var item = (ItemPriceDto)source[index];
            var snapshot = State != null ? State.CurrentSnapshot : null;
            int warehouseQuantity = snapshot.HasValue ? FindWarehouseQty(snapshot.Value.warehouse, item.itemId) : 0;
            // T-MCN02 P9: честный режим товара (сервер enforced ещё до этого — клиент обязан показать заранее).
            string modeSuffix = !item.allowBuy && !item.allowSell ? "  (" + Loc.Get("ui.market.mode.unavailable", "недоступно") + ")"
                : !item.allowBuy ? "  (" + Loc.Get("ui.market.mode.sell_only", "только продажа") + ")"
                : !item.allowSell ? "  (" + Loc.Get("ui.market.mode.buy_only", "только покупка") + ")" : string.Empty;
            // T-MCN02 P13 + T-MCN03 P2: эффективная цена под сегмент (Купить — покупка, Продать — скупка).
            float shownPrice = _buyMode
                ? (item.effectiveBuyPrice > 0f ? item.effectiveBuyPrice : item.currentPrice)
                : (item.effectiveSellPrice > 0f ? item.effectiveSellPrice : (item.allowSell ? item.currentPrice : 0f)); // T-ECON16
            row.Q<Label>("row-label").text =
                $"{item.displayName}  —  {shownPrice:F0} CR  (сток: {item.availableStock})  (у вас: {warehouseQuantity}){modeSuffix}";
            row.style.backgroundColor = index == _selectedMarketItem
                ? new StyleColor(new Color(0.4f, 0.6f, 0.9f, 0.4f))
                : StyleKeyword.Null;
        }

        private static VisualElement MakeWarehouseRow()
        {
            var row = new VisualElement();
            row.AddToClassList("warehouse-row");
            row.Add(new Label { name = "row-label" });
            return row;
        }

        private void BindWarehouseRow(VisualElement row, int index)
        {
            var source = _warehouseList != null ? _warehouseList.itemsSource : null;
            if (source == null || index < 0 || index >= source.Count) return;
            var entry = (WarehouseEntryDto)source[index];
            row.Q<Label>("row-label").text = $"{entry.displayName}  —  {entry.quantity} ед.";
            row.style.backgroundColor = index == _selectedWarehouseItem
                ? new StyleColor(new Color(0.4f, 0.6f, 0.9f, 0.4f))
                : StyleKeyword.Null;
        }

        private static VisualElement MakeCargoRow()
        {
            var row = new VisualElement();
            row.AddToClassList("cargo-row");
            row.Add(new Label { name = "row-label" });
            return row;
        }

        private void BindCargoRow(VisualElement row, int index)
        {
            if (index < 0 || index >= _cargoCache.Length) return;
            var entry = _cargoCache[index];
            string ownershipLabel = entry.isContractOwned ? "[КОНТРАКТ] " : string.Empty;
            row.Q<Label>("row-label").text = $"{ownershipLabel}{entry.displayName}  —  {entry.quantity} ед.  ({GetSelectedShipName()})";
            row.style.backgroundColor = index == _selectedCargoItem
                ? new StyleColor(new Color(0.4f, 0.9f, 0.6f, 0.4f))
                : StyleKeyword.Null;
        }

        private void HandleSnapshot(MarketSnapshotDto snapshot)
        {
            // T-MCN02 P13 (M5): выбор сбрасываем здесь — SetListSource ниже ставит selectedIndex=-1,
            // но события selectionChanged может не быть; иначе кнопки/имя индексируют новый кэш старым индексом.
            _selectedMarketItem = -1;
            _selectedWarehouseItem = -1;
            _selectedCargoItem = -1;

            if (_locationLabel != null) _locationLabel.text = $"Рынок: {snapshot.displayName}";
            if (_creditsLabel != null) _creditsLabel.text = $"Кредиты: {snapshot.credits:F0} CR";
            if (_warehouseInfoLabel != null)
                _warehouseInfoLabel.text = $"Склад: {snapshot.warehouse?.Length ?? 0} типов / {snapshot.warehouseMaxTypes}";
            // T-MCN02 P11+P13: фракция-владелец и ваш standing (виден только у фракционных рынков);
            // имя — с фолбэком «Фракция #N» (P13 m10: сервер мог не найти имя в каталоге).
            if (_factionLabel != null)
            {
                if (snapshot.factionWireId > 0)
                {
                    string factionName = !string.IsNullOrEmpty(snapshot.factionDisplayName)
                        ? snapshot.factionDisplayName
                        : string.Format(Loc.Get("ui.market.faction_fallback", "Фракция #{0}"), snapshot.factionWireId);
                    string disc = snapshot.factionDiscountPercent < 0
                        ? string.Format(Loc.Get("ui.market.discount_percent", "скидка {0}%"), -snapshot.factionDiscountPercent)
                        : snapshot.factionDiscountPercent > 0
                            ? string.Format(Loc.Get("ui.market.markup_percent", "наценка +{0}%"), snapshot.factionDiscountPercent)
                            : Loc.Get("ui.market.no_discount", "без скидки");
                    _factionLabel.text = string.Format(
                        Loc.Get("ui.market.faction_line", "Фракция «{0}»: {1} · {2}"),
                        factionName, snapshot.factionReputation.ToString("+0;-0;0"), disc);
                    _factionLabel.style.display = DisplayStyle.Flex;
                }
                else _factionLabel.style.display = DisplayStyle.None;
            }
            if (_timeInfoLabel != null)
            {
                int seconds = Mathf.CeilToInt(snapshot.secondsUntilNextTick);
                _timeInfoLabel.text = $"Скорость рынка: x{snapshot.marketTimeMultiplier:F1} | Тик через: {seconds}с";
                // T-MCN02 P9: режим рынка в шапке (BuyOnly=1 / SellOnly=2).
                if (snapshot.tradeMode == 1) _timeInfoLabel.text += " | " + Loc.Get("ui.market.mode.buy_only", "только покупка");
                else if (snapshot.tradeMode == 2) _timeInfoLabel.text += " | " + Loc.Get("ui.market.mode.sell_only", "только продажа");
                if (snapshot.truncated) _timeInfoLabel.text += " · " + Loc.Get("ui.market.snapshot_truncated", "часть позиций скрыта");
            }

            ulong currentShipId = GetSelectedShipId();
            if (State != null && State.CurrentShipCargos != null && currentShipId != 0
                && State.CurrentShipCargos.TryGetValue(currentShipId, out var cachedCargo))
            {
                _cargoCache = cachedCargo ?? Array.Empty<WarehouseEntryDto>();
            }
            else
            {
                _cargoCache = snapshot.cargo ?? Array.Empty<WarehouseEntryDto>();
            }

            _marketItemsCache = snapshot.items ?? Array.Empty<ItemPriceDto>();
            _marketWhCache = snapshot.warehouse ?? Array.Empty<WarehouseEntryDto>();

            ApplyMarketFilter(); // T-MCN03 P2: фильтры (мои/нужные/поиск) едины, без фильтров — полный кэш
            SetListSource(_warehouseList, _marketWhCache);
            SetListSource(_cargoList, _cargoCache);
            RefreshCargoInfo();

            if (_shipSelector != null && snapshot.nearbyShips != null)
            {
                var choices = new List<string>();
                foreach (var ship in snapshot.nearbyShips) choices.Add(ship.displayName);
                _shipSelector.SetChoices(choices,
                    _selectedShipIndex >= 0 && _selectedShipIndex < choices.Count ? _selectedShipIndex : 0);
                if (choices.Count > 0 && _shipSelector.SelectedIndex < 0)
                    _shipSelector.SetSelectedIndex(0, fireEvent: true);
                if (_shipSelectorContainer != null)
                    _shipSelectorContainer.style.display = snapshot.nearbyShips.Length > 1 // T-MCN03 P1: без таб-гейта
                        ? DisplayStyle.Flex : DisplayStyle.None;
            }

            // T-MCN01 P2 + T-MCN02 P13 (M2/m3): pending потребляется ПЕРВЫМ свежим снимком после
            // FocusItem — успех или подтверждённое отсутствие (с честным сообщением), дальше не живёт.
            if (!string.IsNullOrEmpty(_pendingFocusItemId))
            {
                string pending = _pendingFocusItemId;
                _pendingFocusItemId = null;
                if (!TryFocusItemNow(pending))
                    _host.SetMessage(Loc.Get("ui.market.focus_not_found", "Товар не найден в этом рынке"), true);
            }

            UpdateActionButtons(); // T-MCN02 P9: кнопки под новый снимок/выбор
        }

        private void HandleTradeResult(TradeResultDto result)
        {
            if (result.IsSuccess)
            {
                string msg = $"{LocalizeOp(result.op)}: OK ({result.itemId} x{result.quantity})";
                // T-MCN02 P13: купленное падает на склад зоны, а не на корабль — подсказка пути новичка.
                if (result.op == TradeOp.Buy)
                    msg += " · " + Loc.Get("ui.market.bought_to_warehouse", "товар на складе — погрузите во вкладке «Склад/Трюм»");
                _host.SetMessage(msg);
            }
            else
            {
                _host.SetMessage($"Ошибка: {MarketClientState.LocalizeResultCode(result.code)}", true);
            }

            if (result.IsSuccess && (result.op == TradeOp.LoadToShip || result.op == TradeOp.UnloadFromShip))
            {
                _cargoCache = result.updatedCargoSnapshot ?? Array.Empty<WarehouseEntryDto>();
                SetListSource(_cargoList, _cargoCache);
                _selectedCargoItem = -1;
                if (result.shipNetworkObjectId != 0 && State != null)
                    State.UpdateShipCargo(result.shipNetworkObjectId, _cargoCache);
            }
        }

        private void OnShipSelectorChanged(int index)
        {
            var snapshot = State != null ? State.CurrentSnapshot : null;
            if (!snapshot.HasValue || snapshot.Value.nearbyShips == null
                || index < 0 || index >= snapshot.Value.nearbyShips.Length) return;

            _selectedShipIndex = index;
            ulong shipId = snapshot.Value.nearbyShips[index].shipNetworkObjectId;
            ApplySelectedShipCargoFromCache(shipId);
            RefreshCargoInfo();
            State?.RequestSetSelectedShip(snapshot.Value.locationId, shipId);
        }

        private void OnBuyClicked()
        {
            if (!TryGetSelectedItem(_itemList, _selectedMarketItem, out ItemPriceDto item)) return;
            // T-MCN02 P13 (m9): не полагаемся только на disabled-состояние кнопки.
            if (!item.allowBuy) return;
            var snapshot = State != null ? State.CurrentSnapshot : null;
            if (!snapshot.HasValue) return;
            int quantity = Mathf.Min(GetMarketQty(), item.availableStock);
            if (quantity <= 0) return;
            State.RequestBuy(snapshot.Value.locationId, item.itemId, quantity);
        }

        private void OnSellClicked()
        {
            if (!TryGetSelectedItem(_itemList, _selectedMarketItem, out ItemPriceDto item)) return;
            if (!item.allowSell) return; // T-MCN02 P13 (m9)
            var snapshot = State != null ? State.CurrentSnapshot : null;
            if (!snapshot.HasValue) return;
            int warehouseQuantity = FindWarehouseQty(snapshot.Value.warehouse, item.itemId);
            int quantity = Mathf.Min(GetMarketQty(), warehouseQuantity);
            if (quantity <= 0) return;
            State.RequestSell(snapshot.Value.locationId, item.itemId, quantity);
        }

        private void OnLoadClicked()
        {
            if (!TryGetSelectedItem(_warehouseList, _selectedWarehouseItem, out WarehouseEntryDto entry)) return;
            var snapshot = State != null ? State.CurrentSnapshot : null;
            if (!snapshot.HasValue) return;
            ulong shipId = GetSelectedShipId();
            if (shipId == 0)
            {
                _host.SetMessage(Loc.Get("ui.market.select_ship_first"), true);
                return;
            }
            State.RequestLoadToShip(snapshot.Value.locationId, entry.itemId,
                Mathf.Min(GetWarehouseQty(), entry.quantity), shipId);
        }

        private void OnUnloadClicked()
        {
            if (!TryGetSelectedItem(_cargoList, _selectedCargoItem, out WarehouseEntryDto entry)) return;
            if (entry.isContractOwned)
            {
                _host.SetMessage("Контрактный груз нельзя разгружать отдельно от сдачи контракта.", true);
                return;
            }
            var snapshot = State != null ? State.CurrentSnapshot : null;
            if (!snapshot.HasValue) return;
            ulong shipId = GetSelectedShipId();
            if (shipId == 0)
            {
                _host.SetMessage(Loc.Get("ui.market.select_ship_first"), true);
                return;
            }
            State.RequestUnloadFromShip(snapshot.Value.locationId, entry.itemId,
                Mathf.Min(GetWarehouseQty(), entry.quantity), shipId);
        }

        private void OnMyItemsToggleClicked()
        {
            _myItemsOnly = !_myItemsOnly;
            if (_myItemsToggle != null)
            {
                _myItemsToggle.text = _myItemsOnly
                    ? Loc.Get("ui.market.show_all")
                    : Loc.Get("ui.market.show_mine");
                _myItemsToggle.EnableInClassList("market-chip--on", _myItemsOnly); // T-MCN03 P2: чип-состояние
            }
            ApplyMarketFilter();
        }

        // T-MCN03 P2: единый фильтр списка — мои товары / нужные контрактам / поиск по имени и id.
        private void ApplyMarketFilter()
        {
            if (_itemList == null) return;
            _selectedMarketItem = -1;

            bool anyFilter = _myItemsOnly || _neededOnly || !string.IsNullOrEmpty(_searchQuery);
            if (_chipAllBtn != null) _chipAllBtn.EnableInClassList("market-chip--on", !anyFilter);
            if (_chipNeededBtn != null) _chipNeededBtn.EnableInClassList("market-chip--on", _neededOnly);

            if (!anyFilter)
            {
                SetListSource(_itemList, _marketItemsCache);
                UpdateActionButtons();
                return;
            }

            HashSet<string> needed = _neededOnly && NeededItemsProvider != null ? NeededItemsProvider() : null;
            var filtered = new List<ItemPriceDto>();
            for (int i = 0; i < _marketItemsCache.Length; i++)
            {
                var it = _marketItemsCache[i];
                if (_myItemsOnly && FindWarehouseQty(_marketWhCache, it.itemId) <= 0) continue;
                if (_neededOnly && (needed == null || !needed.Contains(it.itemId ?? string.Empty))) continue;
                if (_searchQuery.Length > 0)
                {
                    string nm = (it.displayName ?? string.Empty).ToLowerInvariant();
                    string idLower = (it.itemId ?? string.Empty).ToLowerInvariant();
                    if (!nm.Contains(_searchQuery) && !idLower.Contains(_searchQuery)) continue;
                }
                filtered.Add(it);
            }
            SetListSource(_itemList, filtered);
            UpdateActionButtons();
        }

        private void SetListSource(ListView list, IList source)
        {
            if (list == null) return;
            list.itemsSource = null;
            list.Rebuild();
            list.itemsSource = source;
            list.selectedIndex = -1;
            list.Rebuild();
        }

        private static bool TryGetSelectedItem<T>(ListView list, int index, out T value)
        {
            value = default;
            if (list == null || list.itemsSource == null || index < 0 || index >= list.itemsSource.Count)
                return false;
            if (!(list.itemsSource[index] is T selected)) return false;
            value = selected;
            return true;
        }

        private static int FindSelectedItemIndex<T>(ListView list, IEnumerable<object> selectedItems)
        {
            if (list == null || list.itemsSource == null || selectedItems == null) return -1;
            foreach (var selected in selectedItems)
            {
                for (int i = 0; i < list.itemsSource.Count; i++)
                {
                    if (selected is T && Equals(list.itemsSource[i], selected)) return i;
                }
                break;
            }
            return -1;
        }

        private static int FindWarehouseQty(WarehouseEntryDto[] warehouse, string itemId)
        {
            if (warehouse == null || string.IsNullOrEmpty(itemId)) return 0;
            for (int i = 0; i < warehouse.Length; i++)
                if (warehouse[i].itemId == itemId) return warehouse[i].quantity;
            return 0;
        }

        private void RefreshCargoInfo()
        {
            if (_cargoWeightLabel == null || _cargoSlotsLabel == null || _cargoBarFill == null) return;
            var snapshot = State != null ? State.CurrentSnapshot : null;
            if (!snapshot.HasValue || snapshot.Value.nearbyShips == null)
            {
                ResetCargoInfo();
                return;
            }
            // T-MCN02 P13: ноль кораблей в зоне — честная подсказка вместо «— / —».
            if (snapshot.Value.nearbyShips.Length == 0)
            {
                _cargoWeightLabel.text = Loc.Get("ui.market.no_ships_in_zone", "кораблей в зоне нет — подведите корабль");
                _cargoSlotsLabel.text = "— / —";
                _cargoBarFill.style.width = new StyleLength(Length.Percent(0f));
                return;
            }

            ulong shipId = GetSelectedShipId();
            for (int i = 0; i < snapshot.Value.nearbyShips.Length; i++)
            {
                var ship = snapshot.Value.nearbyShips[i];
                if (ship.shipNetworkObjectId != shipId) continue;
                float pct = ship.maxWeight > 0f ? Mathf.Clamp01(ship.currentWeight / ship.maxWeight) * 100f : 0f;
                _cargoWeightLabel.text = $"{ship.currentWeight:F1} / {ship.maxWeight:F0} кг";
                _cargoSlotsLabel.text = $"{ship.currentSlots} / {ship.maxSlots} слотов";
                _cargoBarFill.style.width = new StyleLength(Length.Percent(pct));
                return;
            }
            ResetCargoInfo();
        }

        private void ResetCargoInfo()
        {
            if (_cargoWeightLabel != null) _cargoWeightLabel.text = "— / — кг";
            if (_cargoSlotsLabel != null) _cargoSlotsLabel.text = "— / — слотов";
            if (_cargoBarFill != null) _cargoBarFill.style.width = new StyleLength(Length.Percent(0f));
        }

        private ulong GetSelectedShipId()
        {
            var snapshot = State != null ? State.CurrentSnapshot : null;
            if (!snapshot.HasValue || snapshot.Value.nearbyShips == null
                || _selectedShipIndex < 0 || _selectedShipIndex >= snapshot.Value.nearbyShips.Length) return 0;
            return snapshot.Value.nearbyShips[_selectedShipIndex].shipNetworkObjectId;
        }

        private string GetSelectedShipName()
        {
            var snapshot = State != null ? State.CurrentSnapshot : null;
            if (!snapshot.HasValue || snapshot.Value.nearbyShips == null
                || _selectedShipIndex < 0 || _selectedShipIndex >= snapshot.Value.nearbyShips.Length) return "—";
            return snapshot.Value.nearbyShips[_selectedShipIndex].displayName;
        }

        private bool IsShipSelectorVisible()
        {
            var snapshot = State != null ? State.CurrentSnapshot : null;
            return snapshot.HasValue && snapshot.Value.nearbyShips != null && snapshot.Value.nearbyShips.Length > 1;
        }

        private void ApplySelectedShipCargoFromCache(ulong shipId)
        {
            _cargoCache = Array.Empty<WarehouseEntryDto>();
            if (State != null && State.CurrentShipCargos != null
                && State.CurrentShipCargos.TryGetValue(shipId, out var cargo))
                _cargoCache = cargo ?? Array.Empty<WarehouseEntryDto>();
            SetListSource(_cargoList, _cargoCache);
            _selectedCargoItem = -1;
        }

        private void AdjustMarketQty(int delta) => SetMarketQty(_marketQty + delta);
        private void AdjustWarehouseQty(int delta) => SetWarehouseQty(_warehouseQty + delta);

        private void SetMarketQty(int value)
        {
            _marketQty = Mathf.Clamp(value, 1, 9999);
            if (_qtyLabel != null) _qtyLabel.text = _marketQty.ToString();
            UpdateActionButtons(); // T-MCN02 P13: превью итогов за количество
        }

        private void SetWarehouseQty(int value)
        {
            _warehouseQty = Mathf.Clamp(value, 1, 9999);
            if (_warehouseQtyLabel != null) _warehouseQtyLabel.text = _warehouseQty.ToString();
        }

        private int GetMarketQty() => Mathf.Clamp(_marketQty, 1, 9999);
        private int GetWarehouseQty() => Mathf.Clamp(_warehouseQty, 1, 9999);

        private void SetupQtyRow()
        {
            StyleQtyLabel(_qtyLabel);
            StyleQtyLabel(_warehouseQtyLabel);
            var qtyLabel = _root?.Q<Label>(className: "qty-label");
            if (qtyLabel != null)
            {
                qtyLabel.style.color = new StyleColor(new Color(0.78f, 0.78f, 0.86f));
                qtyLabel.style.fontSize = 11;
                qtyLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
                qtyLabel.style.marginLeft = 2;
                qtyLabel.style.marginRight = 2;
            }

            StyleQtyBtn(_marketQtyMinus10, true);
            StyleQtyBtn(_marketQtyMinus1, true);
            StyleQtyBtn(_marketQtyPlus1, false);
            StyleQtyBtn(_marketQtyPlus10, false);
            StyleQtyBtn(_warehouseQtyMinus10, true);
            StyleQtyBtn(_warehouseQtyMinus1, true);
            StyleQtyBtn(_warehouseQtyPlus1, false);
            StyleQtyBtn(_warehouseQtyPlus10, false);
            StyleQtyExtremeBtn(_marketQtyMin, "MIN");
            StyleQtyExtremeBtn(_marketQtyMax, "MAX");
            StyleQtyExtremeBtn(_warehouseQtyMin, "MIN");
            StyleQtyExtremeBtn(_warehouseQtyMax, "MAX");
        }

        private static void StyleQtyLabel(Label label)
        {
            if (label == null) return;
            label.style.width = 50;
            label.style.minWidth = 50;
            label.style.height = 24;
            // T-UI22 S2: тёмный veil-чип вместо белого поля (инлайн бьёт USS — правим здесь).
            label.style.backgroundColor = new StyleColor(new Color(12f / 255f, 20f / 255f, 32f / 255f, 0.95f));
            label.style.color = new StyleColor(new Color(237f / 255f, 243f / 255f, 251f / 255f));
            label.style.fontSize = 13;
            label.style.borderTopWidth = 1;
            label.style.borderBottomWidth = 1;
            label.style.borderLeftWidth = 1;
            label.style.borderRightWidth = 1;
            label.style.borderTopColor = new StyleColor(new Color(70f / 255f, 89f / 255f, 112f / 255f, 0.5f));
            label.style.borderBottomColor = new StyleColor(new Color(70f / 255f, 89f / 255f, 112f / 255f, 0.5f));
            label.style.borderLeftColor = new StyleColor(new Color(70f / 255f, 89f / 255f, 112f / 255f, 0.5f));
            label.style.borderRightColor = new StyleColor(new Color(70f / 255f, 89f / 255f, 112f / 255f, 0.5f));
            label.style.borderTopLeftRadius = 5;
            label.style.borderTopRightRadius = 5;
            label.style.borderBottomLeftRadius = 5;
            label.style.borderBottomRightRadius = 5;
            label.style.paddingLeft = 4;
            label.style.paddingRight = 4;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.marginLeft = 2;
            label.style.marginRight = 2;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
        }

        private static void StyleQtyBtn(Button button, bool isMinus)
        {
            if (button == null) return;
            button.style.width = 22;
            button.style.height = 22;
            button.style.minWidth = 22;
            button.style.minHeight = 22;
            button.style.borderTopLeftRadius = 11;
            button.style.borderTopRightRadius = 11;
            button.style.borderBottomLeftRadius = 11;
            button.style.borderBottomRightRadius = 11;
            button.style.borderTopWidth = 1;
            button.style.borderBottomWidth = 1;
            button.style.borderLeftWidth = 1;
            button.style.borderRightWidth = 1;
            button.style.fontSize = 10;
            button.style.unityFontStyleAndWeight = FontStyle.Bold;
            button.style.unityTextAlign = TextAnchor.MiddleCenter;
            button.style.paddingLeft = 0;
            button.style.paddingRight = 0;
            button.style.paddingTop = 0;
            button.style.paddingBottom = 0;
            button.style.marginLeft = 0;
            button.style.marginRight = 0;
            button.style.alignSelf = Align.Center;
            // T-UI22 S2: единые veil-пилюли вместо розово-зелёной семантики (инлайн бьёт USS).
            button.style.color = new StyleColor(new Color(178f / 255f, 194f / 255f, 216f / 255f));
            button.style.backgroundColor = new StyleColor(new Color(28f / 255f, 42f / 255f, 62f / 255f, 0.65f));
        }

        private static void StyleQtyExtremeBtn(Button button, string text)
        {
            if (button == null) return;
            button.text = text;
            button.style.width = 32;
            button.style.height = 22;
            button.style.minWidth = 32;
            button.style.minHeight = 22;
            button.style.borderTopLeftRadius = 3;
            button.style.borderTopRightRadius = 3;
            button.style.borderBottomLeftRadius = 3;
            button.style.borderBottomRightRadius = 3;
            button.style.borderTopWidth = 1;
            button.style.borderBottomWidth = 1;
            button.style.borderLeftWidth = 1;
            button.style.borderRightWidth = 1;
            button.style.fontSize = 9;
            button.style.unityFontStyleAndWeight = FontStyle.Bold;
            button.style.unityTextAlign = TextAnchor.MiddleCenter;
            button.style.paddingLeft = 2;
            button.style.paddingRight = 2;
            button.style.paddingTop = 0;
            button.style.paddingBottom = 0;
            button.style.marginLeft = 0;
            button.style.marginRight = 0;
            button.style.alignSelf = Align.Center;
            button.style.flexShrink = 0;
            button.style.color = new StyleColor(new Color(0.78f, 0.82f, 0.9f));
            // T-UI22 S2: veil-soft вместо синей заливки MIN/MAX.
            button.style.backgroundColor = new StyleColor(new Color(28f / 255f, 42f / 255f, 62f / 255f, 0.65f));
        }

        private static string LocalizeOp(TradeOp op)
        {
            switch (op)
            {
                case TradeOp.Buy: return Loc.Get("ui.market.op.buy");
                case TradeOp.Sell: return Loc.Get("ui.market.op.sell");
                case TradeOp.LoadToShip: return Loc.Get("ui.market.op.load");
                case TradeOp.UnloadFromShip: return Loc.Get("ui.market.op.unload");
                default: return op.ToString();
            }
        }
    }
}
