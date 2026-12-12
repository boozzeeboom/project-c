// =====================================================================================
// InventoryTab.cs — вкладка ИНВЕНТАРЬ для CharacterWindow (Project C: The Clouds)
// =====================================================================================
// T-P19 refactor: вынесено из CharacterWindow.cs (монолит 3186 строк).
// Отвечает за список предметов, сортировку по ItemType, detail-panel,
// фильтрацию по типу, [НАДЕТЬ]-кнопку.
//
// Подписки:
//   • InventoryClientState.OnSnapshotUpdated — server-authoritative snapshot
//   • InventoryClientState.OnInventoryResult — результат операции
// =====================================================================================

using System;
using System.Collections.Generic;
using ProjectC.Items;
using ProjectC.Items.Client;
using ProjectC.Items.Dto;
using ProjectC.Ship.Client;  // T-KEY-07: ShipTelemetryClientState для имени корабля ключа
using ProjectC.Ship.Key;     // T-KEY-07: KeyRodInstanceWorld fallback
using ProjectC.Player;       // T-KEY-07: ShipController fallback
using UnityEngine;
using UnityEngine.UIElements;
using ProjectC.Localization;

namespace ProjectC.UI.Client
{
    /// <summary>
    /// Вкладка ИНВЕНТАРЬ для CharacterWindow. Создаётся CharacterWindow в EnsureBuilt.
    /// </summary>
    public class InventoryTab
    {
        // ============================================================
        // State
        // ============================================================
        private CharacterWindow _owner;
        private VisualElement _root;

        // Shared UI refs (владеет CharacterWindow, InventoryTab их конфигурирует)
        private DropdownField _filterSource;
        private DropdownField _filterState;
        private TextField _filterSearch;
        private Label _creditsLabel;
        private Label _messageLabel;
        private Label _statCredits;

        // Inventory-specific refs
        private VisualElement _inventorySection;
        private ListView _inventoryList; // Сессия 2 ROLLBACK: обратно на ListView
        private Label _invDetailName;
        private Label _invDetailType;
        private Label _invDetailWeight;
        private Label _invDetailStat;
        private Label _invDetailDesc;
        private VisualElement _invDetailIcon;
        private Label _invDetailQty;

        // T-INV-STACK01: кастомный попап наведения (иконка + вес + подсказки по жестам).
        private VisualElement _tooltip;
        private VisualElement _tooltipIcon;
        private Label _tooltipName;
        private Label _tooltipMeta;
        private Label _tooltipHints;
        private VisualElement _tooltipHost;

        // Caches
        private List<InventoryListItem> _inventoryCache = new List<InventoryListItem>();
        private readonly List<InventoryListItem> _filteredItems = new();
        private bool _projectionDirty = true;
        private static readonly Unity.Profiling.ProfilerMarker ProjectionMarker = new("Character.Inventory.ProjectSnapshot");
        public List<InventoryListItem> InventoryCache => _inventoryCache;

        private List<string> _inventoryFilterSourceOptionsCache; // динамически по ItemType
        // BUGFIX: Loc.Get() в field initializer — до OnEnable → LocalizationSettings может быть не готов.
        private List<string> _inventoryFilterStateOptions;

        private List<string> GetOrCreateInventoryFilterStateOptions()
        {
            return _inventoryFilterStateOptions ?? (_inventoryFilterStateOptions = new List<string> { Loc.Get("ui.character.filter.all_types") });
        }

        // Subscription flags
        private bool _isInventorySubscribed = false;

        // ============================================================
        // DTO-проекция для ListView
        // ============================================================
        public struct InventoryListItem
        {
            public string itemId;
            // T-KEY-08 fix: instanceId для уникальной идентификации Key-предметов.
            // 0 = не применимо (не Key или legacy item).
            public int instanceId;
            public string displayName;
            public ItemType type;
            public int quantity;
            public int maxStack;
            public int slotIndex;  // для RequestDrop / RequestSplit (slot в inventory server)
            public Sprite icon;
        }

        // ============================================================
        // API (вызывается из CharacterWindow)
        // ============================================================

        /// <summary>
        /// Инициализация: найти все UI-элементы в root, настроить ListView,
        /// подписаться на InventoryClientState.
        /// </summary>
        public void BuildUI(CharacterWindow owner, VisualElement root,
            DropdownField filterSource, DropdownField filterState, TextField filterSearch,
            Label creditsLabel, Label messageLabel, Label statCredits)
        {
            _owner = owner;
            _root = root;
            _filterSource = filterSource;
            _filterState = filterState;
            _filterSearch = filterSearch;
            _creditsLabel = creditsLabel;
            _messageLabel = messageLabel;
            _statCredits = statCredits;

            _inventorySection = root.Q<VisualElement>("inventory-section");

            // ---- ListView: Inventory ----
            _inventoryList = root.Q<ListView>("inventory-list");
            if (_inventoryList != null)
            {
                _inventoryList.makeItem = MakeInventoryRow;
                _inventoryList.bindItem = BindInventoryRow;
                _inventoryList.fixedItemHeight = 28;
                _inventoryList.selectionType = SelectionType.Single;
                _inventoryList.selectedIndex = -1;
                _inventoryList.selectionChanged += OnInventorySelectionChanged;
            }

            // ---- Detail labels ----
            _invDetailName = root.Q<Label>("inventory-detail-name");
            _invDetailType = root.Q<Label>("inventory-detail-type");
            _invDetailWeight = root.Q<Label>("inventory-detail-weight");
            _invDetailStat = root.Q<Label>("inventory-detail-stat");
            _invDetailDesc = root.Q<Label>("inventory-detail-desc");
            _invDetailIcon = root.Q<VisualElement>("inventory-detail-icon");
            _invDetailQty = root.Q<Label>("inventory-detail-qty");

            // ---- T-INV-STACK01: tooltip ----
            BuildTooltip(root);

            // ---- Subscribe ----
            SubscribeInventory();

            // T-P19: подписываемся на EquipmentClientState — чтобы кнопки НАДЕТЬ/СНЯТЬ
            // обновлялись при изменении экипировки (без переоткрытия таба).
            TrySubscribeEquipment();

            if (ProjectC.Items.Client.InventoryClientState.Instance == null)
            {
                // T-CONSOLE01: штатная lazy-подписка в Update() — не варнинг.
                Debug.Log("[InventoryTab] InventoryClientState.Instance == null на момент BuildUI — Update() lazy-подпишется");
            }
        }

        /// <summary>
        /// T-P19: подписка на EquipmentClientState.OnEquipmentUpdated для обновления кнопок.
        /// </summary>
        private void TrySubscribeEquipment()
        {
            if (_isEquipmentSubscribed) return;
            var eq = ProjectC.Equipment.EquipmentClientState.Instance;
            if (eq == null) return;
            eq.OnEquipmentUpdated += OnEquipmentUpdated;
            _isEquipmentSubscribed = true;
            Debug.Log("[InventoryTab] Subscribed to EquipmentClientState.OnEquipmentUpdated");
        }

        private void OnEquipmentUpdated(ProjectC.Equipment.Dto.EquipmentSnapshotDto _snap)
        {
            // Обновляем кнопки НАДЕТЬ/СНЯТЬ в инвентаре при изменении экипировки
            if (_owner != null && _owner.IsVisible() && _owner.GetActiveTab() == "inventory")
                _inventoryList?.RefreshItems();
            else
                _projectionDirty = true;
        }

        private bool _isEquipmentSubscribed = false;

        /// <summary>
        /// Вызывается из CharacterWindow.SwitchTab когда активен "inventory".
        /// Обновляет display visibility, конфигурирует фильтры, триггерит refresh.
        /// </summary>
        public void OnTabShown()
        {
            if (_inventorySection != null)
                _inventorySection.style.display = DisplayStyle.Flex;

            // MarkDirtyRepaint — BUGFIX: display: none → flex не вызывает повторный layout
            if (_inventoryList != null)
                _inventoryList.MarkDirtyRepaint();

            // T-P19: schedule delayed repaint — UI Toolkit не пересчитывает layout
            // при display: none → flex на вложенных flex-контейнерах.
            // Без этого inventory-layout получает только 60% высоты от других табов.
            if (_inventorySection != null)
                _inventorySection.schedule.Execute(() =>
                {
                    if (_inventorySection != null) _inventorySection.MarkDirtyRepaint();
                    if (_inventoryList != null) _inventoryList.MarkDirtyRepaint();
                }).StartingIn(50);

            // Configure filters
            _projectionDirty = true;
            ConfigureInventoryFilters();

            // BUGFIX T-P19: RequestRefresh при каждом открытии таба.
            // InventoryClientState.CurrentSnapshot может быть пуст (ни один UI не запросил snapshot).
            // TAB-колесо (InventoryUI) это делает, но CharacterWindow должен сам.
            var invState = ProjectC.Items.Client.InventoryClientState.Instance;
            if (invState != null)
            {
                if (_isInventorySubscribed)
                {
                    invState.RequestRefresh();
                    if (ProjectC.Core.ProjectLog.Verbose) Debug.Log("[InventoryTab] OnTabShown: RequestRefresh");
                }
                else
                {
                    // Не подписаны — подписываемся и запрашиваем
                    SubscribeInventory();
                    invState.RequestRefresh();
                    if (ProjectC.Core.ProjectLog.Verbose) Debug.Log("[InventoryTab] OnTabShown: Subscribe + RequestRefresh");
                }
            }

            RefreshIfDirty();
        }

        /// <summary>
        /// Вызывается из CharacterWindow.SwitchTab когда "inventory" перестаёт быть активным.
        /// </summary>
        public void OnTabHidden()
        {
            HideTooltip();
            if (_inventorySection != null)
                _inventorySection.style.display = DisplayStyle.None;
        }

        /// <summary>
        /// Вызывается из CharacterWindow.OnDisable. Отписывается от всех событий.
        /// </summary>
        public void Unsubscribe()
        {
            if (_isInventorySubscribed)
            {
                var invState = ProjectC.Items.Client.InventoryClientState.Instance;
                if (invState != null)
                {
                    invState.OnSnapshotUpdated -= HandleInventorySnapshotUpdated;
                    invState.OnInventoryResult -= HandleInventoryResultReceived;
                }
                if (_inventoryList != null) _inventoryList.selectionChanged -= OnInventorySelectionChanged;
                _isInventorySubscribed = false;
            }

            // T-P19: отписка от EquipmentClientState
            if (_isEquipmentSubscribed)
            {
                var eq = ProjectC.Equipment.EquipmentClientState.Instance;
                if (eq != null) eq.OnEquipmentUpdated -= OnEquipmentUpdated;
                _isEquipmentSubscribed = false;
            }
        }

        /// <summary>
        /// Lazy-subscribe из CharacterWindow.Update (если Instance был null при BuildUI).
        /// Также дозапрашиваем EquipmentClientState.
        /// </summary>
        public void TryLazySubscribe()
        {
            if (!_isInventorySubscribed)
            {
                var invState = ProjectC.Items.Client.InventoryClientState.Instance;
                if (invState == null) return;
                SubscribeInventory();
                invState.RequestRefresh();
                Debug.Log("[InventoryTab] Lazy-subscribed to InventoryClientState");
            }

            // T-P19: lazy-subscribe для EquipmentClientState
            if (!_isEquipmentSubscribed)
            {
                TrySubscribeEquipment();
            }
        }

        /// <summary>
        /// HandleInventorySnapshotUpdated вызывается из CharacterWindow при cross-tab
        /// (credits update) + из InventoryTab подписки на OnSnapshotUpdated.
        /// </summary>
        public void HandleSnapshotUpdated(InventorySnapshotDto snap)
        {
            // DIAG: логируем
            if (ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[InventoryTab] HandleSnapshotUpdated: items={(snap.items!=null?snap.items.Length:0)}, cacheBefore={_inventoryCache.Count}");

            // Cross-tab: обновляем credits в header
            if (_creditsLabel != null)
                _creditsLabel.text = Loc.Format("ui.character.credits_label", snap.credits);
            if (_statCredits != null)
                _statCredits.text = $"{snap.credits:F0} CR";

            _projectionDirty = true;
            if (_owner != null && _owner.IsVisible() && _owner.GetActiveTab() == "inventory")
                RefreshIfDirty();
        }

        internal void RefreshIfDirty()
        {
            if (!_projectionDirty) return;
            using var marker = ProjectionMarker.Auto();
            _projectionDirty = false;
            RefreshInventoryCache();
            ApplyInventoryFilters();
        }

        /// <summary>
        /// Применить фильтры (вызывается из CharacterWindow при изменении фильтра поиска/типа).
        /// </summary>
        public void ApplyFilters()
        {
            ApplyInventoryFilters();
        }

public void RefreshLocalization()
        {
            _inventoryFilterSourceOptionsCache = null;
            _inventoryFilterStateOptions = null;
            ConfigureInventoryFilters();

            if (_inventoryList != null)
                _inventoryList.Rebuild();

            if (_inventoryList != null && _inventoryList.selectedIndex >= 0 && _inventoryList.selectedIndex < _inventoryCache.Count)
                UpdateInventoryDetail(_inventoryCache[_inventoryList.selectedIndex]);
            else
                ClearInventoryDetail();
        }


        /// <summary>
        /// HandleInventoryResultReceived — показываем feedback.
        /// </summary>
        public void HandleResultReceived(InventoryResultDto result)
        {
            if (_messageLabel == null) return;
            if (_owner != null && !_owner.IsVisible()) return;

            string msg = !string.IsNullOrEmpty(result.message)
                ? result.message
                : InventoryClientState.LocalizeResultCode((InventoryResultCode)result.code);

            _messageLabel.text = msg;
            _messageLabel.style.color = result.IsSuccess
                ? new StyleColor(new Color(0.4f, 0.95f, 0.4f))
                : new StyleColor(new Color(0.95f, 0.4f, 0.4f));
        }

        // ============================================================
        // Subscriptions
        // ============================================================

        private void SubscribeInventory()
        {
            if (_isInventorySubscribed) return;
            var invState = ProjectC.Items.Client.InventoryClientState.Instance;
            if (invState == null) return;
            invState.OnSnapshotUpdated += HandleInventorySnapshotUpdated;
            invState.OnInventoryResult += HandleInventoryResultReceived;
            _isInventorySubscribed = true;
        }

        private void UnsubscribeInventory()
        {
            if (!_isInventorySubscribed) return;
            var invState = ProjectC.Items.Client.InventoryClientState.Instance;
            if (invState == null) { _isInventorySubscribed = false; return; }
            invState.OnSnapshotUpdated -= HandleInventorySnapshotUpdated;
            invState.OnInventoryResult -= HandleInventoryResultReceived;
            if (_inventoryList != null) _inventoryList.selectionChanged -= OnInventorySelectionChanged;
            _isInventorySubscribed = false;
        }

        // ============================================================
        // Refresh + Sort
        // ============================================================

        private void RefreshInventoryCache()
        {
            _inventoryCache.Clear();

            var invState = ProjectC.Items.Client.InventoryClientState.Instance;
            if (invState == null || !invState.CurrentSnapshot.HasValue)
            {
                // Данных ещё нет — пустой кэш. UI покажет пустой список.
                return;
            }

            var snap = invState.CurrentSnapshot.Value;
            var items = snap.items;
            if (items == null)
            {
                return;
            }

            // T-INV-STACK01: одна строка = один слот/стек. Группировка по itemId больше
            // не нужна — сервер сам держит одинаковые предметы в одном стеке.
            foreach (var dto in items)
            {
                if (dto.itemId <= 0) continue;
                if (dto.quantity <= 0) continue;

                // R2-fix: itemName идёт прямо в DTO — не нужен GetItemDefinition для имени
                string baseName = !string.IsNullOrEmpty(dto.itemName) ? dto.itemName : $"Item#{dto.itemId}";
                string displayName = (ItemType)dto.type == ItemType.Key
                    ? ResolveKeyItemNameForType(baseName, dto)
                    : baseName;

                ItemData def = ItemIconResolver.GetDefinition(dto.itemId, baseName);
                var type = (ItemType)dto.type;
                _inventoryCache.Add(new InventoryListItem
                {
                    itemId = dto.itemId.ToString(),
                    instanceId = dto.instanceId,
                    displayName = displayName,
                    type = type,
                    quantity = dto.quantity,
                    maxStack = def != null ? Mathf.Max(1, def.maxStack) : 1,
                    slotIndex = dto.slotIndex,
                    icon = ItemIconResolver.GetIcon(dto.itemId, type, baseName),
                });
            }

            // T-P19: in-place Sort — категории сгруппированы, внутри категории по имени,
            // затем по слоту (стабильный порядок стеков одного предмета).
            _inventoryCache.Sort((a, b) =>
            {
                int typeCmp = ((int)a.type).CompareTo((int)b.type);
                if (typeCmp != 0) return typeCmp;
                int nameCmp = string.Compare(a.displayName, b.displayName, System.StringComparison.OrdinalIgnoreCase);
                if (nameCmp != 0) return nameCmp;
                return a.slotIndex.CompareTo(b.slotIndex);
            });

            // DIAG T-P19: выводим порядок сортировки
            if (ProjectC.Core.ProjectLog.Verbose && _inventoryCache.Count > 0)
            {
                var diag = new System.Text.StringBuilder();
                diag.Append("[InventoryTab] Sorted stacks: ");
                for (int i = 0; i < _inventoryCache.Count && i < 20; i++)
                {
                    var it = _inventoryCache[i];
                    diag.Append($"#{i}={it.displayName}×{it.quantity}(slot={it.slotIndex}) ");
                }
                Debug.Log(diag.ToString());
            }
        }

        /// <summary>T-KEY-07: для Key-предметов с instanceId подставляет имя корабля из телепатрии.</summary>
        /// <summary>T-KEY-07: для Key-предметов с instanceId подставляет имя корабля из телепатрии.
        /// Fallback при рассинхронизации instanceId (после перезагрузки persistence) — ищет
        /// по itemId + ownership в KeyRodInstanceWorld.</summary>
        private string ResolveKeyItemDisplayName(ItemData def, InventoryItemDto first)
        {
            string baseName = def != null ? def.itemName : $"Item#{first.itemId}";
            if ((ItemType)first.type != ItemType.Key) return baseName;

            // Priority 1: ShipTelemetryClientState (все клиенты, instanceId должен совпадать)
            string telemetryName = TryGetShipNameFromTelemetry(first.instanceId);
            if (telemetryName != null) return $"🚀 {telemetryName}";

            // Priority 2: KeyRodInstanceWorld Host fallback по instanceId (работает в сессии)
            string hostName = TryGetShipNameFromKeyWorld(first.instanceId);
            if (hostName != null) return $"🚀 {hostName}";

            // Priority 3: KeyRodInstanceWorld по itemId (после перезагрузки persistence)
            string persistedName = TryGetShipNameByItemId(first.itemId);
            if (persistedName != null) return $"🚀 {persistedName}";

            return baseName;
        }

        /// <summary>R2-fix: упрощённая версия — baseName уже из DTO, не нужен ItemData.</summary>
        private string ResolveKeyItemNameForType(string baseName, InventoryItemDto first)
        {
            if ((ItemType)first.type != ItemType.Key) return baseName;
            string telemetryName = TryGetShipNameFromTelemetry(first.instanceId);
            if (telemetryName != null) return $"🚀 {telemetryName}";
            string hostName = TryGetShipNameFromKeyWorld(first.instanceId);
            if (hostName != null) return $"🚀 {hostName}";
            string persistedName = TryGetShipNameByItemId(first.itemId);
            if (persistedName != null) return $"🚀 {persistedName}";
            return baseName;
        }

        private string TryGetShipNameFromTelemetry(int instanceId)
        {
            if (instanceId <= 0) return null;
            var telemetry = ProjectC.Ship.Client.ShipTelemetryClientState.Instance;
            if (telemetry == null) return null;
            foreach (var ship in telemetry.MyShips)
            {
                if (ship.Value.keyInstanceId == instanceId)
                {
                    string n = ship.Value.displayName.ToString();
                    if (!string.IsNullOrEmpty(n)) return n;
                }
            }
            return null;
        }

        private string TryGetShipNameFromKeyWorld(int instanceId)
        {
            if (instanceId <= 0) return null;
            if (!ProjectC.Ship.Key.KeyRodInstanceWorld.IsInitialized) return null;
            var inst = ProjectC.Ship.Key.KeyRodInstanceWorld.GetInstance(instanceId);
            if (inst == null) return null;
            return FindShipNameByNetworkId(inst.registeredShipId);
        }

                private string TryGetShipNameByItemId(int itemId)
        {
            if (itemId <= 0) return null;
            // Ищем в KeyRodInstanceWorld любой Active instance с этим itemId.
            // Не используем KeyRodInstanceBinding — его может не быть (server-spawned pickup).
            if (!ProjectC.Ship.Key.KeyRodInstanceWorld.IsInitialized) return null;
            var all = ProjectC.Ship.Key.KeyRodInstanceWorld.GetAllInstances();
            if (all == null) return null;
            foreach (var inst in all)
            {
                if (inst.itemId == itemId
                    && inst.state == ProjectC.Ship.Key.KeyRodInstanceState.Active
                    && inst.registeredShipId != 0)
                {
                    return FindShipNameByNetworkId(inst.registeredShipId);
                }
            }
            return null;
        }

        private static string FindShipNameByNetworkId(ulong shipNetId)
        {
            if (shipNetId == 0) return null;
            foreach (var sc in UnityEngine.Object.FindObjectsByType<ProjectC.Player.ShipController>(
                UnityEngine.FindObjectsInactive.Include))
            {
                if (sc.NetworkObjectId == shipNetId)
                {
                    string n = sc.CustomDisplayName;
                    if (!string.IsNullOrEmpty(n)) return n;
                }
            }
            return null;
        }


        // ============================================================
        // Filters
        // ============================================================

        private void ConfigureInventoryFilters()
        {
            // Build dynamic options: "Все типы" + все 8 ItemType
            if (_inventoryFilterSourceOptionsCache == null)
            {
                _inventoryFilterSourceOptionsCache = new List<string> { Loc.Get("ui.character.filter.all_types") };
                foreach (ItemType t in Enum.GetValues(typeof(ItemType)))
                {
                    _inventoryFilterSourceOptionsCache.Add(ItemTypeNames.GetDisplayName(t));
                }
            }
            if (_filterSource != null)
            {
                _filterSource.choices = _inventoryFilterSourceOptionsCache;
                if (!_inventoryFilterSourceOptionsCache.Contains(_filterSource.value))
                    _filterSource.value = Loc.Get("ui.character.filter.all_types");
            }
            if (_filterState != null)
            {
                _filterState.style.display = DisplayStyle.None;
            }
        }

        private void ApplyInventoryFilters()
        {
            if (_inventoryList == null) return;
            string allTypesLabel = Loc.Get("ui.character.filter.all_types");
            string source = _filterSource != null ? _filterSource.value : allTypesLabel;
            string search = _filterSearch?.value;
            var visibleItems = _inventoryCache;
            if (source != allTypesLabel || !string.IsNullOrEmpty(search))
            {
                _filteredItems.Clear();
                foreach (var item in _inventoryCache)
                {
                    if (source != allTypesLabel && ItemTypeNames.GetDisplayName(item.type) != source) continue;
                    if (!string.IsNullOrEmpty(search) && (item.displayName ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    _filteredItems.Add(item);
                }
                visibleItems = _filteredItems;
            }
            if (!ReferenceEquals(_inventoryList.itemsSource, visibleItems))
                _inventoryList.itemsSource = visibleItems;
            _inventoryList.RefreshItems();
        }

        // ============================================================
        // Row factories
        // ============================================================

        private VisualElement MakeInventoryRow()
        {
            var row = new VisualElement();
            row.AddToClassList("inventory-row");
            var icon = new VisualElement { name = "row-icon" };
            icon.AddToClassList("inventory-icon");
            icon.pickingMode = PickingMode.Ignore;
            row.Add(icon);
            var name = new Label { name = "row-name" };
            name.AddToClassList("inventory-name");
            name.pickingMode = PickingMode.Ignore;
            row.Add(name);
            var type = new Label { name = "row-type" };
            type.AddToClassList("inventory-type");
            type.pickingMode = PickingMode.Ignore;
            row.Add(type);
            var qty = new Label { name = "row-qty" };
            qty.AddToClassList("inventory-qty");
            qty.pickingMode = PickingMode.Ignore;
            row.Add(qty);
            var equipBtn = new VisualElement { name = "row-equip-btn" };
            equipBtn.AddToClassList("inventory-equip-btn");
            var equipLabel = new Label { name = "row-equip-label", text = Loc.Get("ui.character.equip") };
            equipLabel.AddToClassList("inventory-equip-label");
            equipBtn.Add(equipLabel);
            row.Add(equipBtn);
            // Кнопка БРОСИТЬ — аналог drop-btn из TAB-колеса (InventoryUI.OnDropClicked)
            var dropBtn = new VisualElement { name = "row-drop-btn" };
            dropBtn.AddToClassList("inventory-drop-btn");
            var dropLabel = new Label { name = "row-drop-label", text = Loc.Get("ui.character.drop") };
            dropLabel.AddToClassList("inventory-drop-label");
            dropBtn.Add(dropLabel);
            row.Add(dropBtn);

            // T-INV-STACK01: hover-попап + жесты разделения стека.
            row.RegisterCallback<PointerEnterEvent>(evt => ShowTooltipForRow(row, evt.position));
            row.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (_tooltip != null && _tooltip.resolvedStyle.display == DisplayStyle.Flex)
                    PositionTooltip(evt.position);
            });
            row.RegisterCallback<PointerLeaveEvent>(_ => HideTooltip());
            row.RegisterCallback<MouseDownEvent>(evt => HandleRowMouseDown(row, evt));

            return row;
        }

        private void BindInventoryRow(VisualElement row, int index)
        {
            if (_inventoryList == null) return;
            var src = _inventoryList.itemsSource;
            if (src is List<InventoryListItem> list)
            {
                if (index < 0 || index >= list.Count) return;
                var item = list[index];
                row.userData = item;

                var icon = row.Q<VisualElement>("row-icon");
                if (icon != null)
                {
                    // T-INV-ICON01: единый резолвер — не зависит от InventoryServer.
                    if (item.icon != null) ItemIconResolver.Apply(icon, item.icon);
                    else ItemIconResolver.Apply(icon, int.TryParse(item.itemId, out int iconId) ? iconId : 0,
                        item.type, item.displayName);
                }

                row.Q<Label>("row-name").text = item.displayName;
                row.Q<Label>("row-type").text = ItemTypeNames.GetDisplayName(item.type);
                // T-INV-STACK01: ×1 не показываем (шум), для стеков — ×N.
                row.Q<Label>("row-qty").text = item.quantity > 1 ? $"×{item.quantity}" : "";

                // [НАДЕТЬ] / [СНЯТЬ] — только для Equipment
                var equipBtn = row.Q<VisualElement>("row-equip-btn");
                if (equipBtn == null) return;

                bool isEquipable = item.type == ItemType.Equipment;
                if (isEquipable)
                {
                    equipBtn.style.display = DisplayStyle.Flex;

                    // T-P19: проверяем — предмет уже надет?
                    bool isEquipped = IsItemEquipped(item.itemId);
                    var label = equipBtn.Q<Label>("row-equip-label");
                    if (label != null) label.text = isEquipped ? Loc.Get("ui.character.unequip") : Loc.Get("ui.character.equip");
                    equipBtn.RemoveFromClassList("equipped");
                    if (isEquipped) equipBtn.AddToClassList("equipped");

                    string capturedDisplayName = item.displayName;
                        string capturedItemId = item.itemId;
                        bool capturedIsEquipped = isEquipped;

                        // T-EV-002 (2026-06-29): идемпотентный unregister через userData.
                        // Раньше здесь было UnregisterCallback<ClickEvent>(OnInventoryEquipBtnClick)
                        // — но это unregister'ило placeholder-метод, не реальный lambda. При каждом
                        // refresh ListView добавлялся новый callback, старый оставался → один клик
                        // вызывал N handlers → N RequestEquipRpc → rate limit "Слишком быстро".
                        // Fix: храним callback в userData, unregister'им именно его перед register.
                        var prevCb = equipBtn.userData as UnityEngine.UIElements.EventCallback<UnityEngine.UIElements.ClickEvent>;
                        if (prevCb != null)
                        {
                        equipBtn.UnregisterCallback<UnityEngine.UIElements.ClickEvent>(prevCb);
                        }
                        UnityEngine.UIElements.EventCallback<UnityEngine.UIElements.ClickEvent> newCb = evt =>
                        {
                        if (capturedIsEquipped)
                        OnUnequipFromInventoryClicked(capturedItemId, capturedDisplayName);
                        else
                        OnEquipFromInventoryClicked(capturedItemId, capturedDisplayName);
                        evt.StopPropagation();
                        };
                        equipBtn.userData = newCb;
                        equipBtn.RegisterCallback<UnityEngine.UIElements.ClickEvent>(newCb);
                }
                else
                {
                    equipBtn.style.display = DisplayStyle.None;
                }

                // [БРОСИТЬ] — для ВСЕХ предметов (аналог drop-btn из TAB-колеса)
                var dropBtn = row.Q<VisualElement>("row-drop-btn");
                if (dropBtn != null)
                {
                    dropBtn.style.display = DisplayStyle.Flex;
                    int capturedSlotIndex = item.slotIndex;
                    string capturedDropDisplayName = item.displayName;

                    var prevDropCb = dropBtn.userData as UnityEngine.UIElements.EventCallback<UnityEngine.UIElements.ClickEvent>;
                    if (prevDropCb != null)
                        dropBtn.UnregisterCallback<UnityEngine.UIElements.ClickEvent>(prevDropCb);

                    UnityEngine.UIElements.EventCallback<UnityEngine.UIElements.ClickEvent> dropCb = evt =>
                    {
                        OnDropFromInventoryClicked(capturedSlotIndex, capturedDropDisplayName);
                        evt.StopPropagation();
                    };
                    dropBtn.userData = dropCb;
                    dropBtn.RegisterCallback<UnityEngine.UIElements.ClickEvent>(dropCb);
                }
            }
        }

        // ============================================================
        // T-INV-STACK01: стаки — жесты разделения
        // ============================================================

        private void HandleRowMouseDown(VisualElement row, MouseDownEvent evt)
        {
            if (evt.button != 0) return;
            if (!evt.shiftKey && !evt.ctrlKey && !evt.commandKey) return;
            if (IsActionButtonTarget(evt.target as VisualElement)) return;
            if (!(row.userData is InventoryListItem item)) return;

            if (item.type == ItemType.Key || item.quantity <= 1 || item.maxStack <= 1)
            {
                // Делить нечего — подсказка в message label.
                if (_messageLabel != null)
                {
                    _messageLabel.text = Loc.Get("ui.character.inv.split_not_stackable",
                        "Этот предмет нельзя разделить");
                    _messageLabel.style.color = new StyleColor(new Color(0.95f, 0.8f, 0.4f));
                }
                evt.StopPropagation();
                return;
            }

            // Shift — половина, Ctrl — 1 шт.
            int amount = evt.shiftKey ? Mathf.Max(1, item.quantity / 2) : 1;
            var state = ProjectC.Items.Client.InventoryClientState.Instance;
            if (state == null) return;
            state.RequestSplit(item.slotIndex, amount);
            HideTooltip();
            if (_messageLabel != null)
            {
                string splitMsg = Loc.Get("ui.character.inv.split_request",
                    "Отделено: {0} шт. (запрос отправлен...)");
                _messageLabel.text = string.Format(splitMsg, amount);
                _messageLabel.style.color = new StyleColor(new Color(0.6f, 0.8f, 1f));
            }
            evt.StopPropagation();
        }

        private static bool IsActionButtonTarget(VisualElement target)
        {
            while (target != null)
            {
                if (target.ClassListContains("inventory-equip-btn") ||
                    target.ClassListContains("inventory-drop-btn"))
                    return true;
                target = target.parent;
            }
            return false;
        }

        // ============================================================
        // T-INV-STACK01: tooltip наведения
        // ============================================================

        private void BuildTooltip(VisualElement root)
        {
            _tooltipHost = root.Q<VisualElement>("main-container") ?? root;
            if (_tooltipHost == null) return;

            _tooltip = new VisualElement { name = "inventory-tooltip" };
            _tooltip.AddToClassList("inv-tooltip");
            _tooltip.pickingMode = PickingMode.Ignore;
            _tooltip.style.display = DisplayStyle.None;

            _tooltipIcon = new VisualElement { name = "inventory-tooltip-icon" };
            _tooltipIcon.AddToClassList("inv-tooltip-icon");
            _tooltipIcon.pickingMode = PickingMode.Ignore;
            _tooltip.Add(_tooltipIcon);

            var text = new VisualElement();
            text.AddToClassList("inv-tooltip-text");
            text.pickingMode = PickingMode.Ignore;
            _tooltipName = new Label();
            _tooltipName.AddToClassList("inv-tooltip-name");
            _tooltipName.pickingMode = PickingMode.Ignore;
            text.Add(_tooltipName);
            _tooltipMeta = new Label();
            _tooltipMeta.AddToClassList("inv-tooltip-meta");
            _tooltipMeta.pickingMode = PickingMode.Ignore;
            text.Add(_tooltipMeta);
            _tooltipHints = new Label();
            _tooltipHints.AddToClassList("inv-tooltip-hints");
            _tooltipHints.pickingMode = PickingMode.Ignore;
            text.Add(_tooltipHints);
            _tooltip.Add(text);

            _tooltipHost.Add(_tooltip);
        }

        private void ShowTooltipForRow(VisualElement row, Vector2 panelPosition)
        {
            if (_tooltip == null) return;
            if (!(row.userData is InventoryListItem item)) return;

            var def = ItemIconResolver.GetDefinition(
                int.TryParse(item.itemId, out int itemId) ? itemId : 0, item.displayName);
            ItemIconResolver.Apply(_tooltipIcon, item.icon);

            _tooltipName.text = item.displayName;

            float unitWeight = def != null ? def.weightKg : 0f;
            string qtyText = item.quantity > 1 ? $"×{item.quantity}" : "1 шт.";
            string weightText = unitWeight > 0f
                ? $"вес {unitWeight:F1} кг" + (item.quantity > 1 ? $" → {unitWeight * item.quantity:F1} кг" : "")
                : "вес —";
            string typeText = ItemTypeNames.GetDisplayName(item.type);
            string stackText = item.maxStack > 1 ? $" · стек до {item.maxStack}" : "";
            _tooltipMeta.text = $"{typeText} · {qtyText} · {weightText}{stackText}";

            if (item.type != ItemType.Key && item.quantity > 1 && item.maxStack > 1)
            {
                _tooltipHints.text = Loc.Get("ui.character.inv.hint_split",
                    "ЛКМ — выбрать\nShift + ЛКМ — разделить пополам\nCtrl + ЛКМ — отделить 1 шт.");
            }
            else
            {
                _tooltipHints.text = Loc.Get("ui.character.inv.hint_single",
                    "ЛКМ — выбрать\nДелить можно только стопки (×2 и больше)");
            }

            _tooltip.style.display = DisplayStyle.Flex;
            _tooltip.BringToFront();
            PositionTooltip(panelPosition);
        }

        private void PositionTooltip(Vector2 panelPosition)
        {
            if (_tooltip == null || _tooltipHost == null) return;
            Vector2 local = _tooltipHost.WorldToLocal(panelPosition);
            const float offsetX = 16f;
            const float offsetY = 12f;
            const float approxTooltipWidth = 320f;
            const float approxTooltipHeight = 140f;

            float hostW = _tooltipHost.resolvedStyle.width;
            float hostH = _tooltipHost.resolvedStyle.height;
            if (hostW <= 0f) hostW = 1280f;
            if (hostH <= 0f) hostH = 720f;

            float x = local.x + offsetX;
            float y = local.y + offsetY;
            if (x + approxTooltipWidth > hostW) x = Mathf.Max(0f, local.x - approxTooltipWidth - 8f);
            if (y + approxTooltipHeight > hostH) y = Mathf.Max(0f, hostH - approxTooltipHeight - 8f);

            _tooltip.style.left = x;
            _tooltip.style.top = y;
        }

        private void HideTooltip()
        {
            if (_tooltip == null) return;
            _tooltip.style.display = DisplayStyle.None;
        }

        private void OnInventoryEquipBtnClick(ClickEvent evt) { /* placeholder for Unregister */ }

        /// <summary>
        /// БРОСИТЬ предмет из инвентаря в мир (аналог InventoryUI.OnDropClicked из TAB-колеса).
        /// Сервер уберёт из инвентаря + заспавнит PickupItem в 1.5м перед игроком.
        /// </summary>
        private void OnDropFromInventoryClicked(int slotIndex, string displayName)
        {
            if (slotIndex < 0)
            {
                Debug.LogWarning("[InventoryTab] OnDropFromInventoryClicked: invalid slotIndex");
                return;
            }
            var state = ProjectC.Items.Client.InventoryClientState.Instance;
            if (state == null)
            {
                Debug.LogWarning("[InventoryTab] InventoryClientState not available");
                return;
            }
            var localPlayer = UnityEngine.Object.FindAnyObjectByType<ProjectC.Player.NetworkPlayer>();
            if (localPlayer == null)
            {
                Debug.LogWarning("[InventoryTab] NetworkPlayer not found");
                return;
            }
            // T-ITEM-VIS01: на корабле GetEffectivePosition() — корень корабля,
            // из-за чего дроп уходил под палубу. Берём реальную позицию игрока.
            Vector3 playerPos = localPlayer.transform.position;
            Vector3 dropPos = localPlayer.GetDropPoint();
            // В корабле точка дропа — верх корпуса; range-check должен пройти.
            Vector3 rangeCheckPos = localPlayer.IsInShip ? dropPos : playerPos;
            state.RequestDrop(slotIndex, 1, dropPos, rangeCheckPos);
            Debug.Log($"[InventoryTab] RequestDrop: slot={slotIndex} '{displayName}' at {dropPos}");
        }

        /// <summary>
        /// T-P19: проверяет, надет ли предмет с inventory itemId.
        /// Смотрит EquipmentClientState.CurrentSnapshot — все 13 слотов.
        /// </summary>
        private bool IsItemEquipped(string itemIdStr)
        {
            if (!int.TryParse(itemIdStr, out int itemId)) return false;
            var eq = ProjectC.Equipment.EquipmentClientState.Instance;
            if (eq == null || !eq.CurrentSnapshot.HasValue) return false;
            var equip = eq.CurrentSnapshot.Value.equip;
            if (equip.slotItemIds == null) return false;
            for (int i = 0; i < equip.slotItemIds.Length; i++)
            {
                if (equip.slotOccupied[i] == 1 && equip.slotItemIds[i] == itemId)
                    return true;
            }
            return false;
        }

        // ============================================================
        // Equip/Unequip from inventory
        // ============================================================

        private void OnEquipFromInventoryClicked(string itemIdStr, string displayName)
        {
            try
            {
                if (!int.TryParse(itemIdStr, out int itemId)) return;

                ProjectC.Items.ItemData def = ProjectC.Items.InventoryWorld.Instance?.GetItemDefinition(itemId);
                if (def == null)
                {
                    Debug.LogWarning("[InventoryTab] item not found in db");
                    return;
                }

                // Слот определяется самим предметом (поле equipSlot в базовом ItemData).
                // Для ClothingItemData/ModuleItemData — приоритет у их собственного поля slot.
                ProjectC.Equipment.EquipSlot slot;
                if (def is ProjectC.Equipment.ClothingItemData c) slot = c.slot;
                else if (def is ProjectC.Equipment.ModuleItemData m) slot = m.slot;
                else slot = def.equipSlot;
                if (slot == ProjectC.Equipment.EquipSlot.None)
                {
                    Debug.LogWarning($"[InventoryTab] item not equipable: type={def.GetType().Name}, name='{def.itemName}', slot={slot}");
                    return;
                }

                // Resolve itemId in _itemDatabase (InventoryWorld uses definition IDs)
                int dbItemId = ResolveDbItemId(def);
                if (dbItemId <= 0) return;

                CallEquipRpc(dbItemId, slot, def.itemName);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[InventoryTab] OnEquipFromInventoryClicked error: {ex.Message}");
            }
        }

        /// <summary>
        /// T-P19: снять предмет. Находит слот в котором предмет надет,
        /// вызывает RequestUnequipRpc.
        /// </summary>
        private void OnUnequipFromInventoryClicked(string itemIdStr, string displayName)
        {
            try
            {
                if (!int.TryParse(itemIdStr, out int itemId)) return;

                // Находим слот в котором надет предмет
                ProjectC.Equipment.EquipSlot slot = FindEquippedSlot(itemId);
                if (slot == ProjectC.Equipment.EquipSlot.None)
                {
                    Debug.LogWarning("[InventoryTab] item not equipped in any slot");
                    return;
                }

                CallUnequipRpc(slot, displayName);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[InventoryTab] OnUnequipFromInventoryClicked error: {ex.Message}");
            }
        }

        /// <summary>
        /// T-P19: найти слот в котором надет itemId.
        /// </summary>
        private ProjectC.Equipment.EquipSlot FindEquippedSlot(int itemId)
        {
            var eq = ProjectC.Equipment.EquipmentClientState.Instance;
            if (eq == null || !eq.CurrentSnapshot.HasValue) return ProjectC.Equipment.EquipSlot.None;
            var equip = eq.CurrentSnapshot.Value.equip;
            if (equip.slotItemIds == null) return ProjectC.Equipment.EquipSlot.None;
            for (int i = 0; i < equip.slotItemIds.Length; i++)
            {
                if (equip.slotOccupied[i] == 1 && equip.slotItemIds[i] == itemId)
                    return ProjectC.Equipment.EquipmentData.IndexToSlot(i);
            }
            return ProjectC.Equipment.EquipSlot.None;
        }

        // Shared helpers

        private int ResolveDbItemId(ProjectC.Items.ItemData def)
        {
            var invDbField = typeof(ProjectC.Items.InventoryWorld).GetField("_itemDatabase",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var invDb = invDbField?.GetValue(ProjectC.Items.InventoryWorld.Instance)
                as System.Collections.Generic.Dictionary<int, ProjectC.Items.ItemData>;
            if (invDb != null)
            {
                foreach (var kvp in invDb)
                {
                    if (kvp.Value == def) return kvp.Key;
                }
            }
            Debug.LogWarning("[InventoryTab] item not found in db");
            return -1;
        }

        private void CallEquipRpc(int dbItemId, ProjectC.Equipment.EquipSlot slot, string itemName)
        {
            var t = System.Type.GetType("ProjectC.Equipment.EquipmentServer, Assembly-CSharp");
            if (t == null) { Debug.LogWarning("[InventoryTab] EquipmentServer type not found"); return; }
            var inst = t.GetProperty("Instance",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null);
            if (inst == null) { Debug.LogWarning("[InventoryTab] EquipmentServer.Instance is null"); return; }
            var mi = t.GetMethod("RequestEquipRpc");
            if (mi == null) { Debug.LogWarning("[InventoryTab] RequestEquipRpc not found"); return; }
            var rpcParams = System.Activator.CreateInstance(typeof(Unity.Netcode.RpcParams));
            mi.Invoke(inst, new object[] { dbItemId, slot, rpcParams });
            Debug.Log($"[InventoryTab] RequestEquipRpc: itemId={dbItemId} slot={slot} name={itemName}");
        }

        private void CallUnequipRpc(ProjectC.Equipment.EquipSlot slot, string itemName)
        {
            var t = System.Type.GetType("ProjectC.Equipment.EquipmentServer, Assembly-CSharp");
            if (t == null) { Debug.LogWarning("[InventoryTab] EquipmentServer type not found"); return; }
            var inst = t.GetProperty("Instance",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null);
            if (inst == null) { Debug.LogWarning("[InventoryTab] EquipmentServer.Instance is null"); return; }
            var mi = t.GetMethod("RequestUnequipRpc");
            if (mi == null) { Debug.LogWarning("[InventoryTab] RequestUnequipRpc not found"); return; }
            var rpcParams = System.Activator.CreateInstance(typeof(Unity.Netcode.RpcParams));
            mi.Invoke(inst, new object[] { slot, rpcParams });
            Debug.Log($"[InventoryTab] RequestUnequipRpc: slot={slot} name={itemName}");
        }

        // ============================================================
        // Detail panel
        // ============================================================

        private void OnInventorySelectionChanged(System.Collections.Generic.IEnumerable<object> selectedItems)
        {
            if (selectedItems == null) return;
            if (_inventoryList == null) return;
            int selectedIdx = _inventoryList.selectedIndex;
            // T-INV-STACK01: индекс берём из фактического itemsSource (с учётом фильтров).
            if (_inventoryList.itemsSource is List<InventoryListItem> source)
            {
                if (selectedIdx < 0 || selectedIdx >= source.Count)
                {
                    ClearInventoryDetail();
                    return;
                }
                UpdateInventoryDetail(source[selectedIdx]);
                return;
            }

            if (selectedIdx < 0 || selectedIdx >= _inventoryCache.Count)
            {
                ClearInventoryDetail();
                return;
            }
            UpdateInventoryDetail(_inventoryCache[selectedIdx]);
        }

        private void ClearInventoryDetail()
        {
            if (_invDetailName != null) _invDetailName.text = Loc.Get("ui.character.select_item_left");
            if (_invDetailType != null) _invDetailType.text = Loc.Get("ui.character.no_data");
            if (_invDetailWeight != null) _invDetailWeight.text = Loc.Get("ui.character.no_data");
            if (_invDetailStat != null) _invDetailStat.text = "—";
            if (_invDetailDesc != null) _invDetailDesc.text = "—";
            if (_invDetailQty != null) _invDetailQty.text = "";
            ItemIconResolver.Apply(_invDetailIcon, (Sprite)null);
        }

        private void UpdateInventoryDetail(InventoryListItem item)
        {
            // Резолвим ItemData
            ProjectC.Items.ItemData def = null;
            int numericId = 0;
            if (int.TryParse(item.itemId, out int parsedId))
            {
                numericId = parsedId;
                def = ItemIconResolver.GetDefinition(parsedId, item.displayName);
            }
            else
            {
                def = ItemIconResolver.GetDefinition(0, item.displayName);
            }

            ItemIconResolver.Apply(_invDetailIcon, item.icon ?? ItemIconResolver.GetIcon(numericId, item.type, item.displayName));

            if (_invDetailName != null) _invDetailName.text = item.displayName;
            if (_invDetailQty != null)
                _invDetailQty.text = item.quantity > 1 ? $"×{item.quantity}" : "1 шт.";
            if (_invDetailType != null) _invDetailType.text = $"Тип: {ItemTypeNames.GetDisplayName(item.type)}";
            if (_invDetailWeight != null)
            {
                float unitWeight = def != null ? def.weightKg : 0f;
                _invDetailWeight.text = item.quantity > 1
                    ? $"Вес: {unitWeight:F1} кг × {item.quantity} = {unitWeight * item.quantity:F1} кг"
                    : $"Вес: {unitWeight:F1} кг";
            }
            if (_invDetailDesc != null)
                _invDetailDesc.text = def != null && !string.IsNullOrEmpty(def.description) ? def.description : "—";

            // Stat bonuses для ClothingItemData / ModuleItemData
            if (_invDetailStat != null)
            {
                if (def is ProjectC.Equipment.ClothingItemData c)
                {
                    string sb = Loc.Get("ui.character.bonuses");
                    if (c.strengthBonus != 0) sb += $"STR {(c.strengthBonus >= 0 ? "+" : "")}{c.strengthBonus:F0} ";
                    if (c.dexterityBonus != 0) sb += $"DEX {(c.dexterityBonus >= 0 ? "+" : "")}{c.dexterityBonus:F0} ";
                    if (c.intelligenceBonus != 0) sb += $"INT {(c.intelligenceBonus >= 0 ? "+" : "")}{c.intelligenceBonus:F0} ";
                    if (c.strengthMultiplier != 0) sb += $"\nSTR ×{c.strengthMultiplier:F2} ";
                    if (c.dexterityMultiplier != 0) sb += $"\nDEX ×{c.dexterityMultiplier:F2} ";
                    if (c.intelligenceMultiplier != 0) sb += $"\nINT ×{c.intelligenceMultiplier:F2} ";
                    _invDetailStat.text = sb;
                }
                else if (def is ProjectC.Equipment.ModuleItemData m)
                {
                    string sb = Loc.Get("ui.character.bonuses");
                    if (m.strengthBonus != 0) sb += $"STR {(m.strengthBonus >= 0 ? "+" : "")}{m.strengthBonus:F0} ";
                    if (m.dexterityBonus != 0) sb += $"DEX {(m.dexterityBonus >= 0 ? "+" : "")}{m.dexterityBonus:F0} ";
                    if (m.intelligenceBonus != 0) sb += $"INT {(m.intelligenceBonus >= 0 ? "+" : "")}{m.intelligenceBonus:F0} ";
                    if (m.weaponDamageBonus != 0) sb += $"\nWeapon DMG +{m.weaponDamageBonus:F0}";
                    if (m.sensorRangeBonus != 0) sb += $"\nSensor +{m.sensorRangeBonus:F0}";
                    if (m.craftingSpeedMultiplier != 0) sb += $"\nCraft ×{m.craftingSpeedMultiplier:F2}";
                    _invDetailStat.text = sb;
                }
                else
                {
                    _invDetailStat.text = "—";
                }
            }
        }

        // ============================================================
        // Snapshot/Result handlers (для подписки)
        // ============================================================

        private void HandleInventorySnapshotUpdated(InventorySnapshotDto snap)
        {
            HandleSnapshotUpdated(snap);
        }

        private void HandleInventoryResultReceived(InventoryResultDto result)
        {
            HandleResultReceived(result);
        }
    }
}
