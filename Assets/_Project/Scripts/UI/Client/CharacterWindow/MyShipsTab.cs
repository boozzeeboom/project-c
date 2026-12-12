// =====================================================================================
// MyShipsTab.cs — вкладка "Мои корабли" в CharacterWindow (R2-SHIP-KEY-003, T-KEY-08)
// =====================================================================================
// Документация:
//   • docs/Ships/Key-subsystem/26_TKEY08_MYSHIPS_TAB_PLAN.md
//
// Назначение: отображает корабли, доступные игроку по ключам в инвентаре.
// Список кораблей получаем через scene-placed KeyRodInstanceBinding (стабильно
// между рестартами). Актуальное состояние — через ShipTelemetryClientState
// (NetworkVariable, синхронизируется NGO).
// =====================================================================================

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using ProjectC.Localization;
using ProjectC.World.FloatingOrigin;

namespace ProjectC.UI.Client
{
    /// <summary>UI вкладка "Мои корабли". Вызывается из CharacterWindow при SwitchTab("ship").</summary>
    public class MyShipsTab
    {
        // ===== UI элементы =====
        private CustomDropdown _selector;       // T-CARGO-UI-01-5: кастомный дропдаун (VisualElement)
        private Label _emptyLabel;
        private VisualElement _infoPanel;

        private Label _name;
        private Label _class;
        private Label _keyId;
        private Label _fuelText;
        private Label _cargoText;
        private Label _position;
        private Label _state;
        private Label _engineStatusLabel;    // ENGINE ON/OFF под топливной полоской

        private VisualElement _fuelBarFill;     // T-CARGO-UI-01-3: кастомный бар (bg+fill)
        private VisualElement _cargoBarFill;
        private VisualElement _hullBarFill;     // T-HULL: полоска прочности корпуса
        private Label _hullText;

        private VisualElement _modulesContainer;
        private VisualElement _modulesScroll;

        // T-CARGO-UI-01: детальный список items в трюме
        private VisualElement _cargoContainer;
        private VisualElement _cargoScroll;

        // ===== Данные =====
        /// <summary>Пары (displayName, itemId) для dropdown.</summary>
        private readonly List<string> _choices = new List<string>();
        /// <summary>Параллельный список itemId (choices[i] ↔ _itemIds[i]).</summary>
        private readonly List<int> _itemIds = new List<int>();
        /// <summary>ShipController, найденные через KeyRodInstanceBinding (по itemId).</summary>
        private readonly Dictionary<int, ProjectC.Player.ShipController> _shipByItemId = new Dictionary<int, ProjectC.Player.ShipController>();

        private int _selectedIndex = -1;
        private bool _isTelemetrySubscribed;
        private bool _isInventorySubscribed;
        private bool _isModulesSubscribed;

        // Кэш последнего telemetry snapshot (для throttle: не обновлять UI каждый кадр)
        private ProjectC.Ship.Network.ShipTelemetryState _lastDisplayed;
        private bool _hasLastDisplayed;

        // T-SHIP-FIX07: кэш деталей груза (отдельный NetworkVariable, свой throttle).
        private ProjectC.Ship.Network.CargoDetailDto[] _lastCargoDetail;

        // ===== Lifecycle =====

        /// <summary>Привязывает UI элементы. Вызывается из CharacterWindow.EnsureBuilt().</summary>
        public void BuildUI(CharacterWindow owner, VisualElement root)
        {
            // T-CARGO-UI-01-5: DropdownField заменён на CustomDropdown (создаётся ниже)
            _emptyLabel   = root.Q<Label>("ship-empty-label");
            _infoPanel    = root.Q<VisualElement>("ship-info");

            _keyId        = root.Q<Label>("ship-info-key-id");
            _fuelText     = root.Q<Label>("ship-fuel-text");
            _cargoText    = root.Q<Label>("ship-cargo-text");
            _position          = root.Q<Label>("ship-info-position");
            _state             = root.Q<Label>("ship-info-state");
            _engineStatusLabel = root.Q<Label>("ship-engine-status");

            // "Состояние: Active" больше не нужно — скрываем
            if (_state != null)
                _state.style.display = DisplayStyle.None;

            _modulesScroll     = root.Q<VisualElement>("ship-modules-scroll");
            _modulesContainer  = root.Q<VisualElement>("ship-modules-container");

            // T-CARGO-UI-01: bind cargo detail list
            _cargoScroll       = root.Q<VisualElement>("ship-cargo-scroll");
            _cargoContainer    = root.Q<VisualElement>("ship-cargo-container");

            // T-CARGO-UI-01-3: bind кастомные бары (bg+fill) — стиль как MarketWindow
            _fuelBarFill       = root.Q<VisualElement>("ship-fuel-bar-fill");
            _cargoBarFill      = root.Q<VisualElement>("ship-cargo-bar-fill");
            _hullBarFill       = root.Q<VisualElement>("ship-hull-bar-fill");
            _hullText          = root.Q<Label>("ship-hull-text");

            // T-CARGO-UI-01-5: кастомный дропдаун — вставляем в #ship-selector-container
            var containerEl = root.Q<VisualElement>("ship-selector-container");
            if (containerEl != null)
            {
                _selector = new CustomDropdown();
                containerEl.Add(_selector);
                _selector.OnSelectionChanged += OnSelectorChanged;
            }

            UpdateVisibility();
        }

        /// <summary>Вызывается из CharacterWindow.SwitchTab когда вкладка становится активной.</summary>
        public void OnTabShown()
        {
            if (_infoPanel != null)
                _infoPanel.style.display = DisplayStyle.Flex;

            if (_infoPanel != null) _infoPanel.MarkDirtyRepaint();

            // Подписка на telemetry (lazy)
            TrySubscribeTelemetry();
            // T-KEY-08 fix: подписка на inventory changes
            TrySubscribeInventory();
            TrySubscribeModules();

            // Перечитать список кораблей (мог измениться инвентарь)
            RefreshShipList();

            Debug.Log("[MyShipsTab] OnTabShown");
        }

        /// <summary>Вызывается из CharacterWindow.SwitchTab когда вкладка скрывается.</summary>
        public void OnTabHidden()
        {
            // Не отписываемся от telemetry — дешёво и нужно для обновления UI при возврате.
        }

        /// <summary>Вызывается из CharacterWindow.OnDisable. Полная отписка.</summary>
        public void Unsubscribe()
        {
            if (_isTelemetrySubscribed)
            {
                var t = ProjectC.Ship.Client.ShipTelemetryClientState.Instance;
                if (t != null)
                    t.OnShipStateChanged -= HandleShipStateChanged;
                _isTelemetrySubscribed = false;
            }
            if (_isInventorySubscribed)
            {
                var inv = ProjectC.Items.Client.InventoryClientState.Instance;
                if (inv != null)
                    inv.OnSnapshotUpdated -= HandleInventorySnapshotUpdated;
                _isInventorySubscribed = false;
            }
            if (_isModulesSubscribed)
            {
                ProjectC.Ship.ShipModuleServer.OnModuleChanged -= HandleModuleChanged;
                _isModulesSubscribed = false;
            }

            // T-CARGO-UI-01-5: закрыть popup при уничтожении окна
            if (_selector != null)
                _selector.Cleanup();
        }

        private void TrySubscribeTelemetry()
        {
            if (_isTelemetrySubscribed) return;
            var t = ProjectC.Ship.Client.ShipTelemetryClientState.Instance;
            if (t == null) return;
            t.OnShipStateChanged += HandleShipStateChanged;
            _isTelemetrySubscribed = true;
        }

        /// <summary>T-KEY-08 fix: подписка на изменения инвентаря — обновляет dropdown
        /// при подборе/выбросе ключа в реальном времени, без перезахода во вкладку.</summary>
        private void TrySubscribeInventory()
        {
            if (_isInventorySubscribed) return;
            var inv = ProjectC.Items.Client.InventoryClientState.Instance;
            if (inv == null) return;
            inv.OnSnapshotUpdated += HandleInventorySnapshotUpdated;
            _isInventorySubscribed = true;
        }

        private void TrySubscribeModules()
        {
            if (_isModulesSubscribed) return;
            ProjectC.Ship.ShipModuleServer.OnModuleChanged += HandleModuleChanged;
            _isModulesSubscribed = true;
        }

        private void HandleModuleChanged(ulong shipNetId)
        {
            if (_selectedIndex < 0 || _selectedIndex >= _itemIds.Count) return;
            int itemId = _itemIds[_selectedIndex];
            if (!_shipByItemId.TryGetValue(itemId, out var sc) || sc == null) return;
            if (sc.NetworkObjectId != shipNetId) return;
            RenderSelectedShip();
        }

        private void HandleInventorySnapshotUpdated(ProjectC.Items.Dto.InventorySnapshotDto snapshot)
        {
            // Снимок обновился — перечитать список кораблей
            RefreshShipList();
        }

        // ===== Ship List Resolution =====

                /// <summary>Обновляет dropdown: перечитывает Key-слоты → находит ShipController
        /// через KeyRodInstanceWorld. Без reflection — прямые вызовы.</summary>
        public void RefreshShipList()
        {
            _choices.Clear();
            _itemIds.Clear();
            _shipByItemId.Clear();

            ulong myId = Unity.Netcode.NetworkManager.Singleton != null
                ? Unity.Netcode.NetworkManager.Singleton.LocalClientId : 0;

            // Priority 1: прямые серверные данные (Host)
            var invWorld = ProjectC.Items.InventoryWorld.Instance;
            if (invWorld != null)
            {
                // Используем public метод GetMyShips
                var myShips = invWorld.GetMyShips(myId);
                foreach (var (instanceId, shipNetId) in myShips)
                {
                    // Найти ShipController по NetworkObjectId
                    if (!Unity.Netcode.NetworkManager.Singleton.SpawnManager.SpawnedObjects
                        .TryGetValue(shipNetId, out var netObj)) continue;
                    var sc = netObj.GetComponent<ProjectC.Player.ShipController>();
                    if (sc == null) continue;

                    string displayName = ResolveShipDisplayName(sc);
                    _choices.Add($"🚀 {displayName}");
                    _itemIds.Add(instanceId);
                    _shipByItemId[instanceId] = sc;

                    Debug.Log($"[MyShipsTab] Корабль добавлен: {displayName} (instanceId={instanceId}, shipNetId={shipNetId})");
                }

                if (_choices.Count > 0)
                {
                    Debug.Log($"[MyShipsTab] Got {_choices.Count} ships from GetMyShips()");
                }
            }

            // Priority 2: если нет серверных данных — snapshot клиента
            if (_choices.Count == 0)
            {
                var invState = ProjectC.Items.Client.InventoryClientState.Instance;
                if (invState != null && invState.CurrentSnapshot.HasValue)
                {
                    var snapshot = invState.CurrentSnapshot.Value;
                    if (snapshot.items != null)
                    {
                        foreach (var it in snapshot.items)
                        {
                            if ((ProjectC.Items.ItemType)it.type != ProjectC.Items.ItemType.Key) continue;
                            if (it.instanceId <= 0) continue;

                            // Найти ShipController через KeyRodInstanceWorld
                            if (ProjectC.Ship.Key.KeyRodInstanceWorld.IsInitialized)
                            {
                                var inst = ProjectC.Ship.Key.KeyRodInstanceWorld.GetInstance(it.instanceId);
                                if (inst != null && inst.state == ProjectC.Ship.Key.KeyRodInstanceState.Active
                                    && inst.registeredShipId != 0)
                                {
                                    if (Unity.Netcode.NetworkManager.Singleton.SpawnManager.SpawnedObjects
                                        .TryGetValue(inst.registeredShipId, out var netObj))
                                    {
                                        var sc = netObj.GetComponent<ProjectC.Player.ShipController>();
                                        if (sc != null)
                                        {
                                            string displayName = ResolveShipDisplayName(sc);
                                            _choices.Add($"🚀 {displayName}");
                                            _itemIds.Add(it.instanceId);
                                            _shipByItemId[it.instanceId] = sc;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }

            // T-CARGO-UI-01-5: обновить CustomDropdown choices
            if (_selector != null)
            {
                int defaultIdx = (_choices.Count > 0 && _selectedIndex >= 0 && _selectedIndex < _choices.Count)
                    ? _selectedIndex : (_choices.Count > 0 ? 0 : -1);
                _selector.SetChoices(_choices, defaultIdx);
                // Синхронизируем _selectedIndex обратно — SetChoices мог изменить его внутри
                _selectedIndex = _selector.SelectedIndex;
            }

            UpdateVisibility();

            if (_selectedIndex >= 0)
                RenderSelectedShip();

            // Устанавливаем placeholder если пусто
            if (_emptyLabel != null && _choices.Count == 0)
                _emptyLabel.text = Loc.Get("ui.ship.no_ships");

            Debug.Log($"[MyShipsTab] RefreshShipList: {_choices.Count} кораблей");
        }

public void RefreshLocalization()
        {
            if (_selectedIndex >= 0 && _selectedIndex < _itemIds.Count)
                RenderSelectedShip();
            else if (_emptyLabel != null && _choices.Count == 0)
                _emptyLabel.text = Loc.Get("ui.ship.no_ships");
        }
private void UpdateVisibility()
        {
            bool hasShips = _choices.Count > 0;

            if (_selector != null)
                _selector.style.display = hasShips ? DisplayStyle.Flex : DisplayStyle.None;
            if (_emptyLabel != null)
                _emptyLabel.style.display = hasShips ? DisplayStyle.None : DisplayStyle.Flex;
            if (_infoPanel != null)
                _infoPanel.style.display = hasShips ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void OnSelectorChanged(int index)
        {
            _selectedIndex = index;
            RenderSelectedShip();
        }

        // ===== Render =====

        private void RenderSelectedShip()
        {
            if (_selectedIndex < 0 || _selectedIndex >= _itemIds.Count) return;
            int itemId = _itemIds[_selectedIndex];
            if (!_shipByItemId.TryGetValue(itemId, out var sc) || sc == null) return;

            // ShipController.TelemetryState getter returns NetworkVariable.Value
            var telemetry = sc.TelemetryState;
            _lastDisplayed = telemetry;
            _lastCargoDetail = sc.TelemetryCargoState.cargoDetail; // T-SHIP-FIX07: детали — отдельный NV
            _hasLastDisplayed = true;

            // T-CARGO-UI-01-3: имя только в селекторе, дублирующийся header удалён.
            // key-id (единственная header-информация, если нужно)
            if (_keyId != null)
                _keyId.text = $"🔑 Key itemId={itemId}, instanceId={telemetry.keyInstanceId}";

            // T-HULL: полоска прочности корпуса (над топливом)
            if (_hullBarFill != null)
            {
                if (telemetry.hullMax > 0)
                {
                    float hullPct = Mathf.Clamp01((float)telemetry.hullCurrent / telemetry.hullMax);
                    _hullBarFill.style.width = new StyleLength(new Length(hullPct * 100f, LengthUnit.Percent));

                    // Цвет по %: зелёный > 0.5, жёлтый > 0.25, красный ≤ 0.25
                    Color hullColor;
                    if (hullPct > 0.5f) hullColor = new Color(0.47f, 0.86f, 0.59f, 0.9f);
                    else if (hullPct > 0.25f) hullColor = new Color(0.94f, 0.78f, 0.31f, 0.9f);
                    else hullColor = new Color(0.86f, 0.31f, 0.31f, 0.9f);
                    _hullBarFill.style.backgroundColor = hullColor;
                }
                else
                {
                    _hullBarFill.style.width = new StyleLength(new Length(0f, LengthUnit.Percent));
                }
            }
            if (_hullText != null)
            {
                if (telemetry.hullMax > 0)
                {
                    _hullText.text = telemetry.hullCurrent <= 0
                        ? Loc.Get("ui.ship.hull_broken")
                        : $"Прочность: {telemetry.hullCurrent}/{telemetry.hullMax}";
                }
                else
                {
                    _hullText.text = Loc.Get("ui.ship.hull_empty");
                }
            }

            // T-CARGO-UI-01-3: кастомный fuel bar (bg+fill) — стиль как MarketWindow
            if (_fuelBarFill != null)
            {
                float fuelPct = telemetry.fuelMax > 0f
                    ? Mathf.Clamp01(telemetry.fuelNormalized) * 100f
                    : 0f;
                _fuelBarFill.style.width = new StyleLength(new Length(fuelPct, LengthUnit.Percent));
            }
            if (_fuelText != null)
            {
                _fuelText.text = telemetry.fuelMax > 0f
                    ? $"Топливо: {telemetry.fuelNormalized * 100f:F1}% ({telemetry.fuelMax:F0} max)"
                    : Loc.Get("ui.ship.fuel_empty");
            }

            // T-CARGO-UI-01-3: кастомный cargo bar (bg+fill)
            if (_cargoBarFill != null && telemetry.cargoMax > 0)
            {
                float cargoPct = (float)telemetry.cargoUsed / telemetry.cargoMax * 100f;
                _cargoBarFill.style.width = new StyleLength(new Length(cargoPct, LengthUnit.Percent));
            }
            if (_cargoText != null)
            {
                _cargoText.text = telemetry.cargoMax > 0
                    ? $"Груз: {telemetry.cargoUsed}/{telemetry.cargoMax}"
                    : Loc.Get("ui.ship.cargo_empty");
            }

            // T-CARGO-UI-01: детальный список items (T-SHIP-FIX07: из отдельного NV, не 5 Hz)
            RenderCargoDetail(sc.TelemetryCargoState.cargoDetail);

            // Modules
            RenderModules(sc);

            // Position
            if (_position != null)
                _position.text = $"📍 ({telemetry.position.x:F1}, {WorldAltitude.FromRuntimeY(telemetry.position.y):F1}, {telemetry.position.z:F1})";

            // Engine status — зелёный ON / красный OFF (данные из ShipController.IsEngineRunning)
            if (_engineStatusLabel != null)
            {
                bool engineRunning = sc != null && sc.IsEngineRunning;
                _engineStatusLabel.text = engineRunning ? "ENGINE ON" : "ENGINE OFF";
                _engineStatusLabel.style.color = engineRunning
                    ? new StyleColor(new Color(0.3f, 1f, 0.3f))   // зелёный
                    : new StyleColor(new Color(1f, 0.3f, 0.3f));  // красный
            }
        }



        /// <summary>
        /// T-CARGO-UI-01: рендер детального списка items в трюме.
        /// Источник — ShipCargoDetailState (сервер-pushed по событиям смены груза, T-SHIP-FIX07).
        /// </summary>

        private void RenderModules(ProjectC.Player.ShipController sc)
        {
            if (_modulesContainer == null) return;
            _modulesContainer.Clear();

            var mm = sc != null ? sc.ShipModuleManager : null;
            if (mm == null || mm.slots == null || mm.slots.Count == 0)
            {
                var row = new Label(Loc.Get("ui.ship.modules_zero"));
                row.AddToClassList("ship-info-row");
                _modulesContainer.Add(row);
                return;
            }

            var slots = mm.slots;
            int installedCount = 0;

            // Сводка энергобюджета корабля (T-MOD05)
            var powerHeader = new Label($"⚡ Энергосеть корабля: {mm.currentPowerUsage} / {mm.availablePower} ЕЭ");
            powerHeader.AddToClassList("ship-info-row");
            powerHeader.style.color = new StyleColor(new Color(0.55f, 0.85f, 1f, 0.95f));
            _modulesContainer.Add(powerHeader);

            foreach (var slot in slots)
            {
                if (slot == null) continue;

                bool occupied = slot.isOccupied;
                var mod = slot.installedModule;
                string moduleName = "пусто";
                if (occupied && mod != null)
                {
                    string rawName = string.IsNullOrEmpty(mod.displayName) ? mod.moduleId : mod.displayName;
                    moduleName = $"[T{mod.tier}·{mod.GetRarityDisplayName()}] {rawName} ({mod.powerConsumption}⚡) — {mod.BuildEffectsSummary()}";
                }

                if (occupied) installedCount++;

                var row = new VisualElement();
                row.AddToClassList("ship-module-row");
                if (occupied && mod != null)
                    row.tooltip = $"{mod.displayName}\n{mod.BuildEffectsSummary()}\n{mod.description}";

                // T-INV-ICON01: иконка модуля (если модуль есть в ItemData-базе).
                var moduleIcon = new VisualElement { name = "ship-module-icon" };
                moduleIcon.AddToClassList("ship-module-icon");
                moduleIcon.pickingMode = PickingMode.Ignore;
                if (occupied && mod != null)
                    ItemIconResolver.Apply(moduleIcon, ItemIconResolver.GetIconByName(mod.displayName));
                row.Add(moduleIcon);

                var slotLbl = new Label(slot.gameObject.name);
                slotLbl.AddToClassList("ship-module-slot");
                row.Add(slotLbl);

                var modLbl = new Label(moduleName);
                modLbl.AddToClassList("ship-module-name");
                if (!occupied)
                    modLbl.AddToClassList("ship-module-empty");
                else if (mod != null)
                    modLbl.style.color = new StyleColor(mod.GetRarityColor());
                row.Add(modLbl);

                _modulesContainer.Add(row);
            }

#if PROJECTC_DEBUG_UI
            Debug.Log($"[MyShipsTab] Modules: {slots.Count} slots, {installedCount} installed");
#endif
        }

        private void OpenRepairManager()
        {
            if (_selectedIndex < 0 || _selectedIndex >= _itemIds.Count) return;
            int keyInstanceId = _itemIds[_selectedIndex];

            var window = ProjectC.Ship.UI.RepairManagerWindow.Instance;
            if (window == null)
            {
                Debug.LogWarning("[MyShipsTab] RepairManagerWindow.Instance is null.");
                return;
            }

            window.PreselectShip(keyInstanceId);
            // T-RCN01 P1: раньше Show(null) давал repaintCost=0 (покраска «бесплатно» в UI, сервер спишет 500).
            window.Show(null, 500, 500, 300);
        }

        private void RenderCargoDetail(ProjectC.Ship.Network.CargoDetailDto[] items)
        {
            if (_cargoContainer == null) return;
            _cargoContainer.Clear();

            // Скрыть ScrollView если вообще нет данных (trully empty, не null)
            bool isEmpty = items == null || items.Length == 0;
            if (_cargoScroll != null)
            {
                _cargoScroll.style.display = isEmpty ? DisplayStyle.None : DisplayStyle.Flex;
            }

            if (isEmpty)
            {
                var empty = new Label(Loc.Get("ui.ship.hold_empty"));
                empty.AddToClassList("ship-cargo-empty");
                _cargoContainer.Add(empty);
                return;
            }

            foreach (var it in items)
            {
                var row = new VisualElement();
                row.AddToClassList("ship-cargo-row");

                // Имя (с префиксом ⚠ для dangerous / ❄ для fragile — лёгкий визуал без иконок)
                string rawName = it.displayName.ToString();
                if (string.IsNullOrEmpty(rawName)) rawName = it.itemId;
                string dn = rawName;
                if (it.IsDangerous) dn = "⚠ " + dn;
                else if (it.IsFragile) dn = "❄ " + dn;

                // T-INV-ICON01: иконка предмета по имени (CargoDetailDto хранит строковый id).
                var cargoIcon = new VisualElement { name = "ship-cargo-icon" };
                cargoIcon.AddToClassList("ship-cargo-icon");
                cargoIcon.pickingMode = PickingMode.Ignore;
                ItemIconResolver.Apply(cargoIcon, ItemIconResolver.GetIconByName(rawName));
                row.Add(cargoIcon);

                var nameLbl = new Label(dn);
                nameLbl.AddToClassList("ship-cargo-name");
                row.Add(nameLbl);

                // qty + суммарный вес (если unitWeight > 0)
                string qtyStr = it.unitWeight > 0f
                    ? $"×{it.quantity} ({it.quantity * it.unitWeight:F0} кг)"
                    : $"×{it.quantity}";
                var qtyLbl = new Label(qtyStr);
                qtyLbl.AddToClassList("ship-cargo-qty");
                row.Add(qtyLbl);

                // Warning-цвет фона для опасного/хрупкого
                if (it.IsDangerous) row.AddToClassList("dangerous");
                else if (it.IsFragile) row.AddToClassList("fragile");

                _cargoContainer.Add(row);
            }
        }



        private void HandleShipStateChanged(ulong shipNetId)
        {
            // Если выбран другой корабль — игнор
            if (_selectedIndex < 0 || _selectedIndex >= _itemIds.Count) return;
            int itemId = _itemIds[_selectedIndex];
            if (!_shipByItemId.TryGetValue(itemId, out var sc) || sc == null) return;
            if (sc.NetworkObjectId != shipNetId) return;

            // Получить текущее состояние через ShipController (NetworkVariable.Value)
            var currentState = sc.TelemetryState;
            var currentCargo = sc.TelemetryCargoState.cargoDetail;

            // Throttle: если fuel/cargo изменились незначительно — пропускаем.
            // T-SHIP-FIX07: детали груза сравниваем отдельно (свой NetworkVariable).
            if (_hasLastDisplayed
                && ShipTelemetryStateEqualsApprox(_lastDisplayed, currentState)
                && CargoDetailEquals(_lastCargoDetail, currentCargo)) return;
            _lastDisplayed = currentState;
            _lastCargoDetail = currentCargo;
            _hasLastDisplayed = true;

            RenderSelectedShip();
        }

        private static bool ShipTelemetryStateEqualsApprox(
            ProjectC.Ship.Network.ShipTelemetryState a,
            ProjectC.Ship.Network.ShipTelemetryState b)
        {
            const float eps = 0.01f;
            if (Mathf.Abs(a.fuelNormalized - b.fuelNormalized) >= eps) return false;
            if (Mathf.Abs(a.fuelMax - b.fuelMax) >= eps) return false;
            if (a.hullCurrent != b.hullCurrent) return false;
            if (a.hullMax != b.hullMax) return false;
            if (a.cargoUsed != b.cargoUsed) return false;
            if (a.cargoMax != b.cargoMax) return false;
            if (a.moduleCount != b.moduleCount) return false;
            if (a.state != b.state) return false;
            if (Vector3.Distance(a.position, b.position) >= 0.1f) return false;
            return true;
        }

        /// <summary>
        /// T-SHIP-FIX07: сравнение деталей груза (qty может измениться без изменения slots).
        /// Если длина разная — кто-то добавил/убрал item.
        /// </summary>
        private static bool CargoDetailEquals(
            ProjectC.Ship.Network.CargoDetailDto[] a,
            ProjectC.Ship.Network.CargoDetailDto[] b)
        {
            int aLen = a != null ? a.Length : 0;
            int bLen = b != null ? b.Length : 0;
            if (aLen != bLen) return false;
            for (int i = 0; i < aLen; i++)
            {
                if (!a[i].Equals(b[i])) return false;
            }
            return true;
        }

        // ===== Helpers =====

        /// <summary>Имя корабля с fallback через ShipController.CustomDisplayName.</summary>
        private static string ResolveShipDisplayName(ProjectC.Player.ShipController sc)
        {
            if (sc == null) return "—";
            string n = sc.CustomDisplayName;
            if (!string.IsNullOrEmpty(n)) return n;
            return $"{sc.GetType().Name}";
        }

        /// <summary>Декодирует state byte в читаемое имя.</summary>
        private static string ResolveShipState(byte state)
        {
            // ShipState enum (если есть) — пробуем через Enum.ToObject
            var t = System.Type.GetType("ProjectC.Ship.ShipState, Assembly-CSharp");
            if (t != null && System.Enum.IsDefined(t, state))
                return System.Enum.GetName(t, state);
            // Generic byte fallback
            return state == 0 ? "Active" : $"State({state})";
        }
    }
}
