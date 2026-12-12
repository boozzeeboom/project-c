// T-DOCK-07 / T-COMM-01: CommPanelWindow — UI Toolkit окно бортовой радиостанции (Диспетчер + Эфир пилотов).
// UIDocument singleton (как DialogWindow).
// Контур I: Диспетчерская связь порта (стыковка, подтверждение пада, таймер окна посадки, отстыковка, пеленг порта).
// Контур II: Межбортовой радиосканер кораблей в радиусе AwarenessRadius и прямой радиовызов капитана (DialogWindow).
//
// Q7 (принято 2026-06-19): AwaitingConfirmation state с кнопками [Хорошо]/[Отбой].
// Q9 (принято 2026-06-19): F закрывает CommPanel (стандартное boarding).
// Q10 (принято 2026-06-19): T игнорируется вне кресла (check в T-key handler, не здесь).
//
// Паттерн: см. Assets/_Project/Quests/UI/DialogWindow.cs.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using ProjectC.Docking.Client;  // DockingClientState, ShipRadioScanner
using ProjectC.Docking.Dto;     // DockingAssignmentDto, DockingStatusDto, DockingStatus
using ProjectC.Docking.Network; // DockingServer, DockingZoneRegistry
using ProjectC.Network;          // NetworkPlayerSpawner
using ProjectC.Player;          // NetworkPlayer, NetworkPlayerSpawner
using ProjectC.Localization;
using ProjectC.Quests.UI;       // DialogWindow
using ProjectC.UI;              // GameplayUiFont
using ProjectC.World;           // WorldNorth
using ProjectC.World.CommTowers; // T-COMMT10: реестр башен связи

namespace ProjectC.Docking.UI
{
    [RequireComponent(typeof(UIDocument))]
    public class CommPanelWindow : MonoBehaviour
    {
        public static CommPanelWindow Instance { get; private set; }

        [Header("UI Assets (можно Resources fallback)")]
        [SerializeField] private VisualTreeAsset commPanelUxml;
        [SerializeField] private StyleSheet commPanelUss;

        public bool IsOpen { get; private set; }

        // UI refs
        private UIDocument _doc;
        private VisualElement _root;
        private VisualElement _container;
        private VisualElement _panel;
        private IVisualElementScheduledItem _panelFade; // T-UI22 S2: кадр fade-in рации
        private Label _header;
        private Label _message;
        private ProgressBar _progressBar;
        private Button _primaryButton;
        private Button _secondaryButton;

        // T-COMM-01: новые элементы бортовой рации (Канал I + Канал II)
        private Label _radioLed;
        private Label _radioTitle;
        private Label _radioRangeBadge;
        private Button _closePanelButton;
        private Label _dispatcherChannelLabel;
        private Label _dispatcherStateBadge;
        private Label _dispatcherTelemetry;
        private Label _pilotsChannelLabel;
        private Button _scanPilotsButton;
        private Label _scannerSummaryLabel;
        private ScrollView _pilotsScroll;
        private VisualElement _pilotsListContainer;
        private Label _footerStatusLabel;

        // State
        private DockingStatus _currentStatus = DockingStatus.Idle;
        private string _currentStationId;
        private string _currentPadId;
        private float _windowExpireTime;
        // T-DOCKPAD02: полная длительность текущего окна для прогресс-бара
        // (раньше делили на хардкод 90с — бар врал при окне 300с).
        private float _windowTotalSeconds;

        // Q7: AwaitingConfirmation — отдельное состояние UI (между request и confirm)
        private DockingAssignmentDto? _awaitingConfirmation;

        // T-COMM-01: состояние радиосканера пилотов
        private readonly List<ShipRadioScanner.RadioContactInfo> _scannedContacts = new List<ShipRadioScanner.RadioContactInfo>(16);
        private readonly List<ShipRadioScanner.RadioContactInfo> _distantContacts = new List<ShipRadioScanner.RadioContactInfo>(8);
        private float _nextScanRefreshAt;
        private const float ScanRefreshIntervalSec = 0.5f;
        private string _lastRadioStatusText = "";
        private float _lastRadioStatusUntil;
        private string _activeHailedCaptainId = "";

        // T-COMMT10: башни связи в зоне (T — рация, диалог с башней)
        private readonly List<CommTowerInstance> _nearbyTowers =
            new List<CommTowerInstance>(16);
        private const int MaxTowerCards = 6;
        private int _towerStatusIndex;
        private string _towerStatusTowerId = "";

        private bool _built = false;
        private bool _subscribed = false;

        // ====================================================
        // LIFECYCLE (как DialogWindow.cs / CharacterWindow.cs)
        // ====================================================

        private void Awake()
                {
                    if (Instance == null) Instance = this;
                    else if (Instance != this) { Destroy(gameObject); return; }

                    _doc = GetComponent<UIDocument>();
                    if (_doc == null) _doc = gameObject.AddComponent<UIDocument>();

                    // Resources fallback для UXML только — Inspector-поле должно быть заполнено заранее.
                    // Для USS fallback НЕ делаем (Resources.Load<StyleSheet>("UI/...") может вернуть мусор).
                    if (commPanelUxml == null)
                        commPanelUxml = Resources.Load<VisualTreeAsset>("UI/CommPanel");
                }

private void OnEnable()
        {
            if (_doc == null) _doc = GetComponent<UIDocument>();
            if (_doc == null)
            {
                Debug.LogError("[CommPanelWindow] нет UIDocument на GameObject");
                return;
            }
            EnsureBuilt();
            TrySubscribe();
            SubscribeLocale();
        }

        private void Start()
        {
            // FIX: после всех OnEnable (включая UIDocument, который мог подвесить
            // свой UXML-auto-load поверх нашего дерева) — перепроверяем состояние.
            if (!_built || !IsLayoutValid())
            {
                EnsureBuilt();
            }
        }

private void OnDisable()
        {
            TryUnsubscribe();
            UnsubscribeLocale();
        }

private void OnDestroy()
        {
            TryUnsubscribe();
            UnsubscribeLocale();
            if (Instance == this) Instance = null;
        }

        private bool IsLayoutValid()
        {
            // Не полагаемся на resolvedStyle.width — на первом кадре после
            // Clear()+CloneTree() он бывает NaN/0 (USS layout не успел посчитаться).
            // Достаточно проверить, что дерево существует и panel на месте.
            return _built && _root != null && _panel != null;
        }

        private void EnsureBuilt()
                        {
                            if (_doc == null) _doc = GetComponent<UIDocument>();
                            if (_doc == null || _doc.rootVisualElement == null) return;
                    // UI Toolkit refactor 2026-06-20: НЕ делаем Resources.Load fallback для StyleSheet.
                    // Inspector-ссылка уже есть и валидна. Resources.Load может вернуть мусор
                    // (например `inlineStyle` из Default Runtime Theme — см. character-window
                    // refactor log 2026-06-05 §2.2).
                    // UXML fallback на Resources допустим только если Inspector-поле null.
                    if (commPanelUxml == null)
                        commPanelUxml = Resources.Load<VisualTreeAsset>("UI/CommPanel");
                    if (commPanelUxml == null)
                    {
                        Debug.LogError("[CommPanelWindow] UXML не найден ни в Inspector, ни в Resources/UI/");
                        return;
                    }

                    // UI Toolkit refactor 2026-06-20: НЕ делаем Clear()+CloneTree() вручную.
                    // UIDocument сам подгружает visualTreeAsset на Start/Enable.
                    // Вручную добавляем styleSheets (один раз).
                    _root = _doc.rootVisualElement;
                    if (_root.Q<VisualElement>("panel") == null && commPanelUxml != null)
                    {
                        _root.Clear();
                        commPanelUxml.CloneTree(_root);
                    }
                    if (commPanelUss != null && !_root.styleSheets.Contains(commPanelUss))
                    {
                        _root.styleSheets.Add(commPanelUss);
                    }

                    // FIX T-DOCK-07: sortingOrder
                    // T-UI22 S1: единая таблица sorting (окна — 100).
                    _doc.sortingOrder = 100;
                    GameplayUiFont.ApplyTree(_root);

                    // TemplateContainer(CloneTree результат) или rootVE — оба имеют класс .comm-panel-root.
                    // Ищем "panel" внутри UXML-дерева.
                    _panel = _root.Q<VisualElement>("panel");
                    // T-UI22 S2: стеклянный объём приборной панели рации.
                    ProjectC.UI.LiquidGlass.ApplyWindow(_panel);
                    _container = _root.Q<VisualElement>("root");
                    _header = _root.Q<Label>("header");
                    _message = _root.Q<Label>("dispatcher-message");
                    _progressBar = _root.Q<ProgressBar>("landing-window-bar");
                    _primaryButton = _root.Q<Button>("primary-action-button");
                    _secondaryButton = _root.Q<Button>("secondary-action-button");

                    // T-COMM-01: элементы радиостанции и сканера пилотов
                    _radioLed = _root.Q<Label>("radio-led");
                    _radioTitle = _root.Q<Label>("radio-title");
                    _radioRangeBadge = _root.Q<Label>("radio-range-badge");
                    _closePanelButton = _root.Q<Button>("close-panel-button");
                    _dispatcherChannelLabel = _root.Q<Label>("dispatcher-channel-label");
                    _dispatcherStateBadge = _root.Q<Label>("dispatcher-state-badge");
                    _dispatcherTelemetry = _root.Q<Label>("dispatcher-telemetry");
                    _pilotsChannelLabel = _root.Q<Label>("pilots-channel-label");
                    _scanPilotsButton = _root.Q<Button>("scan-pilots-button");
                    _scannerSummaryLabel = _root.Q<Label>("scanner-summary-label");
                    _pilotsScroll = _root.Q<ScrollView>("pilots-scroll");
                    _pilotsListContainer = _root.Q<VisualElement>("pilots-list-container");
                    _footerStatusLabel = _root.Q<Label>("radio-footer-status");

                    if (_primaryButton != null)
                    {
                        _primaryButton.clicked -= OnPrimaryClicked;  // avoid double-subscribe
                        _primaryButton.clicked += OnPrimaryClicked;
                    }
                    if (_secondaryButton != null)
                    {
                        _secondaryButton.clicked -= OnSecondaryClicked;
                        _secondaryButton.clicked += OnSecondaryClicked;
                    }
                    if (_closePanelButton != null)
                    {
                        _closePanelButton.clicked -= OnCloseButtonClicked;
                        _closePanelButton.clicked += OnCloseButtonClicked;
                    }
                    if (_scanPilotsButton != null)
                    {
                        _scanPilotsButton.clicked -= OnManualScanClicked;
                        _scanPilotsButton.clicked += OnManualScanClicked;
                    }

                    // Localize UXML text
                    if (_primaryButton != null) _primaryButton.text = Loc.Get("ui.docking.btn.request_landing", "Запросить посадку");
                    if (_secondaryButton != null) _secondaryButton.text = Loc.Get("ui.docking.btn.cancel", "Отмена");

                    _built = true;
                    // Изначально скрыто — Show()/SetOpen(true) переключит на Flex
                    if (_container != null) _container.style.display = DisplayStyle.None;
                    else if (_root != null) _root.style.display = DisplayStyle.None;

                    if (Debug.isDebugBuild)
                        Debug.Log($"[CommPanelWindow] Built: rootVE.children={_doc.rootVisualElement.childCount}, styleSheets={_doc.rootVisualElement.styleSheets.count}, panel={(_panel!=null)}, container={(_container!=null)}");
                }

        // ====================================================
        // SUBSCRIPTIONS (как DialogWindow)
        // ====================================================        
        private bool _localeSubscribed;

        private void SubscribeLocale()
        {
            if (_localeSubscribed) return;
            Loc.OnLocaleChanged += HandleLocaleChanged;
            _localeSubscribed = true;
            if (_built) HandleLocaleChanged();
        }

        private void UnsubscribeLocale()
        {
            if (!_localeSubscribed) return;
            Loc.OnLocaleChanged -= HandleLocaleChanged;
            _localeSubscribed = false;
        }

        private void HandleLocaleChanged()
        {
            if (!_built) return;
            UpdateUI();
            _doc?.rootVisualElement?.MarkDirtyRepaint();
        }


        private void TrySubscribe()
        {
            if (_subscribed) return;
            if (DockingClientState.Instance == null) return;

            DockingClientState.Instance.OnAwaitingConfirmation += HandleAwaitingConfirmation;
            DockingClientState.Instance.OnAssignmentFailed += HandleAssignmentFailed;
            DockingClientState.Instance.OnStatusReceived += HandleStatusReceived;
            DockingClientState.Instance.OnTakeoffApproved += HandleTakeoffApproved;
            DockingClientState.Instance.OnTouchedDown += HandleTouchedDown;

            _subscribed = true;
        }

        private void TryUnsubscribe()
        {
            if (!_subscribed) return;
            if (DockingClientState.Instance != null)
            {
                DockingClientState.Instance.OnAwaitingConfirmation -= HandleAwaitingConfirmation;
                DockingClientState.Instance.OnAssignmentFailed -= HandleAssignmentFailed;
                DockingClientState.Instance.OnStatusReceived -= HandleStatusReceived;
                DockingClientState.Instance.OnTakeoffApproved -= HandleTakeoffApproved;
                DockingClientState.Instance.OnTouchedDown -= HandleTouchedDown;
            }
            _subscribed = false;
        }

        // ====================================================
        // OPEN/CLOSE
        // ====================================================

        public void SetOpen(bool open)
                {
                    if (!_built) EnsureBuilt();
                    if (!_built) return;
                    IsOpen = open;
                    // T-DOCK-UI-1 v2: управляем .comm-panel-root (он же _container).
                    // _container — это VisualElement с name="root" в UXML, который имеет
                    // класс .comm-panel-root (полноэкранный overlay с flex-center).
                    var target = _container != null ? _container : _root;
                    if (target != null)
                    {
                        target.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                        target.pickingMode = open ? PickingMode.Position : PickingMode.Ignore;
                    }
                    if (open)
                    {
                        _nextScanRefreshAt = 0f;
                        UpdateUI();
                        RefreshPilotScanner(forceRebuild: true);
                        PlayPanelIn(); // T-UI22 S2: fade+slide справа (раньше мгновенный display-тоггл)
                        // USS .comm-panel-root сам делает flex-center на panel'е через align-items/justify-content.
                        // ApplyInlineFallbackStyles НЕ нужен — USS с !important перебивает всё (см. AUDIT §1.5).
                    }

                    // Cursor — flight-режим держит курсор залоченным. При открытом UI отпускаем.
                    if (open)
                    {
                        UnityEngine.Cursor.lockState = CursorLockMode.None;
                        UnityEngine.Cursor.visible = true;
                        // Frame-1 repaint fix: USS не успел примениться → принудительный repaint
                        _doc?.rootVisualElement?.MarkDirtyRepaint();
                        if (_doc?.rootVisualElement != null)
                        {
                            _doc.rootVisualElement.schedule.Execute(() => _doc.rootVisualElement.MarkDirtyRepaint()).StartingIn(50);
                        }
                    }
                    else
                    {
                        // T-COMMT10: закрытие рации обрывает канал с башней.
                        CommTowerComms.HangUp();
                        var nm = Unity.Netcode.NetworkManager.Singleton;
                        bool dialogOpen = DialogWindow.Instance != null && DialogWindow.Instance.IsOpen;
                        if (nm != null && nm.IsListening && !dialogOpen)
                        {
                            UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                            UnityEngine.Cursor.visible = false;
                        }
                    }
                }

        public void ToggleOpen()
        {
            SetOpen(!IsOpen);
        }

        // T-UI22 S2: появление рации — opacity + slide слева 12px, .18с ease-out, без scale;
        // reduced-motion — мгновенно (норма окон).
        private void PlayPanelIn()
        {
            if (_panel == null) return;
            _panelFade?.Pause();
            if (ProjectC.UI.UiMotion.Reduced || _panel.panel == null)
            {
                _panel.style.opacity = 1f;
                _panel.style.translate = new StyleTranslate(new Translate(0f, 0f, 0f));
                return;
            }
            _panel.style.opacity = 0f;
            _panel.style.translate = new StyleTranslate(new Translate(12f, 0f, 0f));
            float t = 0f;
            const float duration = 0.18f;
            _panelFade = _panel.schedule.Execute(() =>
            {
                t += 0.016f;
                float k = Mathf.Clamp01(t / duration);
                float e = 1f - (1f - k) * (1f - k) * (1f - k);
                _panel.style.opacity = e;
                _panel.style.translate = new StyleTranslate(new Translate(Mathf.Lerp(12f, 0f, e), 0f, 0f));
                if (k >= 1f)
                {
                    _panelFade?.Pause();
                    _panel.style.opacity = 1f;
                    _panel.style.translate = new StyleTranslate(new Translate(0f, 0f, 0f));
                }
            }).Every(16);
        }

        // ====================================================
        // STATE HANDLERS
        // ====================================================

        private void HandleAwaitingConfirmation(DockingAssignmentDto assignment, bool isSuccess)
        {
            if (!isSuccess) return;
            _awaitingConfirmation = assignment;
            _currentStationId = assignment.stationId;
            _currentPadId = assignment.padId;
            // T-DOCKPAD02: дедлайн подтверждения = pending-TTL сервера (30с), а не окно посадки.
            _windowTotalSeconds = assignment.pendingConfirmSeconds > 0f ? assignment.pendingConfirmSeconds : 30f;
            _windowExpireTime = Time.time + _windowTotalSeconds;
            UpdateUI();
        }

        private void HandleAssignmentFailed(DockingAssignmentDto assignment)
        {
            if (_message == null) return;
            string msg = assignment.failReason switch
            {
                "NO_SUITABLE_PAD" => Loc.Get("ui.docking.fail.no_suitable_pad", "Dispatcher: «No free pads, try later»."),
                "RATE_LIMITED"    => Loc.Get("ui.docking.fail.rate_limited", "Dispatcher: «Too many requests, wait»."),
                "STATION_FULL"    => Loc.Get("ui.docking.fail.station_full", "Dispatcher: «Station full, try later»."),
                "STATION_NOT_FOUND" => Loc.Get("ui.docking.fail.station_not_found", "Dispatcher: «Connection lost, repeat»."),
                "SHIP_NOT_FOUND"  => Loc.Get("ui.docking.fail.ship_not_found", "Dispatcher: «Ship not found, come closer»."),
                "NOT_YOUR_SHIP"   => Loc.Get("ui.docking.fail.not_your_ship", "Dispatcher: «This is not your ship»."),
                _                 => Loc.Format("ui.docking.fail.unknown", assignment.failReason)
            };
            _message.text = msg;
            _currentStatus = DockingStatus.Idle;
            UpdateUI();
        }

        private void HandleStatusReceived(DockingStatusDto status)
                {
                    _currentStatus = status.status;
                    _currentStationId = status.stationId;
                    _currentPadId = status.padId;

                    if (status.status == DockingStatus.Assigned)
                    {
                        // T-DOCKPAD02: окно посадки стартует с подтверждения (сервер так считает) —
                        // раньше _windowExpireTime оставался от pending и бар съедал время подтверждения.
                        if (_awaitingConfirmation.HasValue)
                        {
                            _windowTotalSeconds = Mathf.Max(1f, _awaitingConfirmation.Value.landingWindowSeconds);
                            _windowExpireTime = Time.time + _windowTotalSeconds;
                        }
                        _awaitingConfirmation = null;
                    }
                    else if (status.status == DockingStatus.Cancelled)
                    {
                        _awaitingConfirmation = null;
                        _windowTotalSeconds = 0f;
                    }
                    // T-DOCK-UI-4: WrongPad → toast. После рефакторинга ConfirmTouchdown
                    // НЕ возвращает WrongPad без assignment — этот toast только для
                    // "есть assignment, но коснулся другого pad'а".
                    else if (status.status == DockingStatus.WrongPad)
                    {
                        if (_message != null)
                        {
                            _message.text = Loc.Format("ui.docking.wrong_pad", _currentPadId);
                        }
                    }
                    UpdateUI();
                }

        private void HandleTouchedDown(DockingStatusDto status)
        {
            // Зарезервировано для визуальных эффектов (Phase 3)
            UpdateUI();
        }

        private void HandleTakeoffApproved(ulong shipNetId)
                {
                    // T-DOCK-UI-5 v2: после отстыковки — закрыть окно автоматически.
                    // Двигатель разблокирован, игрок может лететь. Окно оставаться открытым
                    // не должно — иначе игрок видит Idle state с кнопкой "Запросить посадку"
                    // и случайно повторно запрашивает стыковку (баг репорта 2026-06-20).
                    _currentStatus = DockingStatus.Idle;
                    _currentStationId = null;
                    _currentPadId = null;
                    _awaitingConfirmation = null;
                    // Закрываем + снимаем курсор-locking
                    SetOpen(false);
                    Debug.Log("[CommPanelWindow] Takeoff approved — окно закрыто, двигатели разблокированы");
                }

        // ====================================================
        // UI UPDATE
        // ====================================================

        private void UpdateUI()
        {
            if (!_built) return;

            var localPlayer = FindLocalPlayer();
            var localShip = localPlayer != null && localPlayer.IsInShip ? localPlayer.CurrentShip : null;
            float shipCommRange = ShipRadioScanner.GetShipCommRange(localShip);

            if (_radioTitle != null)
                _radioTitle.text = Loc.Get("ui.comm.radio_title", "БОРТОВАЯ РАЦИЯ // T-COMM");
            if (_radioRangeBadge != null)
                _radioRangeBadge.text = FormatLoc("ui.comm.range_badge", "РАДИУС {0}", ShipRadioScanner.FormatRange(shipCommRange));
            if (_dispatcherChannelLabel != null)
                _dispatcherChannelLabel.text = Loc.Get("ui.comm.ch_dispatcher", "КАНАЛ I • 121.5 МГц • УВД ПОРТА");
            if (_pilotsChannelLabel != null)
                _pilotsChannelLabel.text = Loc.Get("ui.comm.ch_pilots", "КАНАЛ II • 130.0 МГц • ЭФИР ПИЛОТОВ");
            if (_scanPilotsButton != null)
                _scanPilotsButton.text = Loc.Get("ui.comm.btn.scan", "Сканировать");

            UpdateFooterStatus();

            // Q7: AwaitingConfirmation — кнопки [Хорошо]/[Отбой]
            if (_awaitingConfirmation.HasValue)
            {
                if (_header != null)
                {
                    string stName = Loc.Get("ui.docking.dispatcher", "Dispatcher");
                    var st = DockingZoneRegistry.GetStation(_awaitingConfirmation.Value.stationId);
                    if (st != null) stName = Loc.Format("ui.docking.station_dispatcher", st.DisplayName);
                    _header.text = stName;
                }
                if (_dispatcherStateBadge != null)
                {
                    _dispatcherStateBadge.text = Loc.Get("ui.comm.state.confirm", "ПОДТВЕРЖДЕНИЕ");
                    _dispatcherStateBadge.style.backgroundColor = new Color(0.75f, 0.52f, 0.15f, 0.9f);
                }
                if (_dispatcherTelemetry != null)
                {
                    var a = _awaitingConfirmation.Value;
                    _dispatcherTelemetry.text = FormatLoc("ui.comm.telemetry.assigned",
                        "Назначен Pad #{0} • Высота {1} м • Курс {2}° • Окно {3} с",
                        string.IsNullOrEmpty(a.padId) ? "?" : a.padId,
                        Mathf.RoundToInt(a.approachAltitude),
                        Mathf.RoundToInt(a.approachHeading),
                        Mathf.RoundToInt(a.landingWindowSeconds));
                }
                if (_message != null)
                {
                    var a = _awaitingConfirmation.Value;
                    _message.text = Loc.Format("ui.docking.assignment", a.voiceLine ?? "", (int)a.approachAltitude, (int)a.approachHeading, (int)a.landingWindowSeconds);
                }
                if (_progressBar != null) _progressBar.RemoveFromClassList("is-active");
                if (_primaryButton != null)
                {
                    _primaryButton.SetEnabled(true);
                    _primaryButton.text = Loc.Get("ui.docking.btn.ok", "OK");
                    _primaryButton.style.display = DisplayStyle.Flex;
                }
                if (_secondaryButton != null)
                {
                    _secondaryButton.text = Loc.Get("ui.docking.btn.abort", "Abort");
                    _secondaryButton.style.display = DisplayStyle.Flex;
                }
                return;
            }

            // T-DOCK-SRV-7: если статус Idle, но корабль физически пристыкован
            // (через ScanExistingOccupants на старте сервера), переключаем UI
            // в Docked state, чтобы игрок видел кнопку «Отстыковка», а не «Запросить посадку».
            if (_currentStatus == DockingStatus.Idle || _currentStatus == DockingStatus.Cancelled)
            {
                if (localPlayer != null && localPlayer.IsInShip && localPlayer.CurrentShip != null
                    && localPlayer.CurrentShip.IsDocked)
                {
                    _currentStatus = DockingStatus.Docked;
                    // Определяем станцию через DockingZoneRegistry
                    var station = DockingZoneRegistry.LocalPlayerStation
                                  ?? DockingZoneRegistry.LocalPlayerShipStation;
                    if (station != null)
                    {
                        _currentStationId = station.StationId;
                        // Ищем padId — у нас нет точного, но можем найти через
                        // ближайший DockingPadTriggerBox к кораблю
                        _currentPadId = GetNearestPadId(station);
                    }
                    if (Debug.isDebugBuild)
                        Debug.Log($"[CommPanelWindow] IsDocked detected from ship state → Docked. station={_currentStationId} pad={_currentPadId}");
                }
            }
            else if (_currentStatus == DockingStatus.Docked && localShip != null && !localShip.IsDocked)
            {
                _currentStatus = DockingStatus.Idle;
            }

            var activeZoneStation = DockingZoneRegistry.LocalPlayerShipStation
                                    ?? DockingZoneRegistry.LocalPlayerStation;
            bool inStationZone = activeZoneStation != null && !string.IsNullOrEmpty(activeZoneStation.StationId);

            // T-COMM-02: антенна держит диспетчера на связи и вне OuterCommZone.
            var dispatcherStation = activeZoneStation;
            if (dispatcherStation == null && localShip != null
                && ShipRadioScanner.TryResolveDispatcherStation(localShip, out var radioStation, out _, out _))
            {
                dispatcherStation = radioStation;
            }
            bool dispatcherLinked = dispatcherStation != null && !string.IsNullOrEmpty(dispatcherStation.StationId);

            // Header
            if (_header != null)
            {
                string stationName = Loc.Get("ui.docking.dispatcher", "Dispatcher");
                if (!string.IsNullOrEmpty(_currentStationId))
                {
                    var st = DockingZoneRegistry.GetStation(_currentStationId);
                    if (st != null) stationName = Loc.Format("ui.docking.station_dispatcher", st.DisplayName);
                }
                else if (dispatcherStation != null)
                {
                    stationName = Loc.Format("ui.docking.station_dispatcher", dispatcherStation.DisplayName);
                }
                else if (localShip != null && ShipRadioScanner.TryFindNearestStation(
                             localShip.transform.position, out var nearestSt, out float stDist, out float stBearing, out string stCard))
                {
                    string distStr = stDist >= 1000f ? $"{stDist / 1000f:F1} км" : $"{stDist:F0} м";
                    stationName = $"{nearestSt.DisplayName} ({distStr} • {stBearing:F0}° {stCard})";
                }
                else
                {
                    stationName = Loc.Get("ui.comm.no_station_in_range", "Вне радиуса УКВ порта");
                }
                _header.text = stationName;
            }

            UpdateDispatcherTelemetryAndBadge(localShip, dispatcherStation, inStationZone);

            // Message
            if (_message != null)
                _message.text = GetMessageForStatus(dispatcherLinked, inStationZone, localShip, dispatcherStation);

            // Progress bar
            if (_progressBar != null)
            {
                bool active = _currentStatus == DockingStatus.Assigned;
                _progressBar.EnableInClassList("is-active", active);
                if (active)
                {
                    float remain = Mathf.Max(0f, _windowExpireTime - Time.time);
                    // T-DOCKPAD02: реальная длительность окна вместо хардкода 90с.
                    float total = Mathf.Max(1f, _windowTotalSeconds);
                    _progressBar.value = (remain / total) * 100f;
                    _progressBar.title = $"{(int)remain / 60}:{(int)remain % 60:D2}";
                }
            }

            // Buttons
            ConfigureButtons(dispatcherLinked);
        }

        private void UpdateDispatcherTelemetryAndBadge(
            ShipController localShip,
            DockStationController activeStation,
            bool inStationZone)
        {
            if (_dispatcherStateBadge != null)
            {
                if (_currentStatus == DockingStatus.Docked)
                {
                    _dispatcherStateBadge.text = Loc.Get("ui.comm.state.docked", "В ДОКЕ");
                    _dispatcherStateBadge.style.backgroundColor = new Color(0.18f, 0.55f, 0.42f, 0.9f);
                }
                else if (_currentStatus == DockingStatus.Assigned)
                {
                    _dispatcherStateBadge.text = FormatLoc("ui.comm.state.pad", "PAD #{0}", string.IsNullOrEmpty(_currentPadId) ? "?" : _currentPadId);
                    _dispatcherStateBadge.style.backgroundColor = new Color(0.22f, 0.48f, 0.78f, 0.9f);
                }
                else if (_currentStatus == DockingStatus.WrongPad)
                {
                    _dispatcherStateBadge.text = Loc.Get("ui.comm.state.wrong_pad", "ЧУЖОЙ ПАД");
                    _dispatcherStateBadge.style.backgroundColor = new Color(0.75f, 0.25f, 0.25f, 0.9f);
                }
                else if (inStationZone)
                {
                    _dispatcherStateBadge.text = Loc.Get("ui.comm.state.in_zone", "В ЗОНЕ УКВ");
                    _dispatcherStateBadge.style.backgroundColor = new Color(0.20f, 0.55f, 0.32f, 0.9f);
                }
                else if (activeStation != null)
                {
                    _dispatcherStateBadge.text = Loc.Get("ui.comm.state.radio_link", "ДАЛЬНЯЯ СВЯЗЬ");
                    _dispatcherStateBadge.style.backgroundColor = new Color(0.20f, 0.45f, 0.62f, 0.9f);
                }
                else
                {
                    _dispatcherStateBadge.text = Loc.Get("ui.comm.state.out_of_zone", "ДАЛЬНИЙ ПЕЛЕНГ");
                    _dispatcherStateBadge.style.backgroundColor = new Color(0.32f, 0.38f, 0.48f, 0.85f);
                }
            }

            if (_dispatcherTelemetry == null) return;

            if (localShip == null)
            {
                _dispatcherTelemetry.text = "";
                return;
            }

            string classLabel = ShipRadioScanner.FormatFlightClassShort(localShip.ShipFlightClass);
            if (activeStation != null)
            {
                float dist = Vector3.Distance(localShip.transform.position, activeStation.transform.position);
                Vector3 toSt = activeStation.transform.position - localShip.transform.position;
                toSt.y = 0f;
                float bearing = toSt.sqrMagnitude > 0.01f ? WorldNorth.GetHeadingDegrees(toSt) : 0f;
                string card = WorldNorth.GetCardinalLabel(bearing);
                string padPart = !string.IsNullOrEmpty(_currentPadId) ? $" • Pad #{_currentPadId}" : "";
                string linkPart = inStationZone ? "" : " • Дальняя радиосвязь";
                _dispatcherTelemetry.text = $"Дистанция: {dist:F0} м • Пеленг: {bearing:F0}° {card} • Борт: {classLabel}{padPart}{linkPart}";
            }
            else if (ShipRadioScanner.TryFindNearestStation(localShip.transform.position, out var nearest, out float nDist, out float nBear, out string nCard))
            {
                string dStr = nDist >= 1000f ? $"{nDist / 1000f:F1} км" : $"{nDist:F0} м";
                _dispatcherTelemetry.text = $"Ближайший порт: {nearest.DisplayName} • {dStr} • Курс {nBear:F0}° {nCard}";
            }
            else
            {
                _dispatcherTelemetry.text = $"Класс судна: {classLabel} • Диспетчерские станции не обнаружены";
            }
        }

        private string GetMessageForStatus(
            bool dispatcherLinked,
            bool inStationZone,
            ShipController localShip,
            DockStationController dispatcherStation)
        {
            if (_currentStatus == DockingStatus.Idle)
            {
                if (!dispatcherLinked)
                {
                    if (localShip != null && ShipRadioScanner.TryFindNearestStation(
                            localShip.transform.position, out var nearest, out float dist, out float bearing, out string card))
                    {
                        string dStr = dist >= 1000f ? $"{dist / 1000f:F1} км" : $"{dist:F0} м";
                        return FormatLoc("ui.comm.msg.out_of_station_range_nearest",
                            "Эфир УВД: «Вы вне зоны связи порта. Ближайшая диспетчерская — {0} ({1}, курс {2}° {3}). Для связи с другими бортами используйте Канал II ниже».",
                            nearest.DisplayName, dStr, Mathf.RoundToInt(bearing), card);
                    }
                    return Loc.Get("ui.comm.msg.out_of_station_range",
                        "Радиоэфир порта: «Вы вне радиуса УКВ диспетчерской. Подлетите ближе к станции для запроса посадки или используйте Канал II для связи с кораблями».");
                }
                if (!inStationZone && dispatcherStation != null)
                {
                    float dist = Vector3.Distance(localShip.transform.position, dispatcherStation.transform.position);
                    return FormatLoc("ui.comm.msg.radio_link",
                        "Эфир УВД: «{0} на связи по дальней радиосвязи ({1}). Можете запросить посадку».",
                        dispatcherStation.DisplayName, ShipRadioScanner.FormatRange(dist));
                }
                return Loc.Get("ui.docking.msg.idle", "Dispatcher: «On standby, waiting for your orders».");
            }
            if (_currentStatus == DockingStatus.Assigned)
                return Loc.Format("ui.docking.msg.assigned", string.IsNullOrEmpty(_currentPadId) ? "?" : _currentPadId);
            if (_currentStatus == DockingStatus.Docked)
                return Loc.Get("ui.docking.msg.docked", "Dispatcher: «Docking confirmed. Engines locked. Happy trading».");
            if (_currentStatus == DockingStatus.WrongPad)
                return Loc.Format("ui.docking.msg.wrong_pad", _currentPadId);
            if (_currentStatus == DockingStatus.Cancelled)
                return Loc.Get("ui.docking.msg.cancelled", "Dispatcher: «Landing window expired. Repeat request».");
            return "";
        }

        private void ConfigureButtons(bool dispatcherLinked)
        {
            if (_primaryButton == null || _secondaryButton == null) return;

            if (_currentStatus == DockingStatus.Idle || _currentStatus == DockingStatus.Cancelled)
            {
                _primaryButton.style.display = DisplayStyle.Flex;
                _primaryButton.SetEnabled(dispatcherLinked);
                _primaryButton.text = dispatcherLinked
                    ? Loc.Get("ui.docking.btn.request_landing", "Запросить посадку")
                    : Loc.Get("ui.comm.btn.out_of_station_range", "Вне зоны порта");
                _secondaryButton.text = Loc.Get("ui.docking.btn.close", "Закрыть");
                _secondaryButton.style.display = DisplayStyle.Flex;
            }
            else if (_currentStatus == DockingStatus.Assigned)
            {
                _primaryButton.style.display = DisplayStyle.None;
                _secondaryButton.text = Loc.Get("ui.docking.btn.cancel_request", "Cancel Request");
                _secondaryButton.style.display = DisplayStyle.Flex;
            }
            else if (_currentStatus == DockingStatus.Docked)
                                    {
                                        _primaryButton.SetEnabled(true);
                                        _primaryButton.text = Loc.Get("ui.docking.btn.undock", "Undock");
                                        _primaryButton.style.display = DisplayStyle.Flex;
                                        _secondaryButton.text = Loc.Get("ui.docking.btn.close", "Close");
                                        _secondaryButton.style.display = DisplayStyle.Flex;
                                    }
                        else if (_currentStatus == DockingStatus.WrongPad)
                        {
                            _primaryButton.SetEnabled(dispatcherLinked);
                            _primaryButton.text = Loc.Get("ui.docking.btn.repark", "Repark");
                            _primaryButton.style.display = DisplayStyle.Flex;
                            _secondaryButton.text = Loc.Get("ui.docking.btn.close", "Close");
                            _secondaryButton.style.display = DisplayStyle.Flex;
                        }
        }

        // ====================================================
        // КАНАЛ II: СКАНЕР ЭФИРА ПИЛОТОВ И РАДИОСВЯЗЬ С КАПИТАНАМИ
        // ====================================================

        private void OnCloseButtonClicked()
        {
            SetOpen(false);
        }

        private void OnManualScanClicked()
        {
            RefreshPilotScanner(forceRebuild: true);
            SetRadioStatusMessage(FormatLoc("ui.comm.status.scanned", "Эфир просканирован: бортов на частоте — {0}", _scannedContacts.Count), 4f);
        }

        private void RefreshPilotScanner(bool forceRebuild = false)
        {
            if (!_built || _pilotsListContainer == null) return;

            var localPlayer = FindLocalPlayer();
            var localShip = localPlayer != null && localPlayer.IsInShip ? localPlayer.CurrentShip : null;
            float commRange = ShipRadioScanner.GetShipCommRange(localShip);

            ShipRadioScanner.ScanNearbyShips(localShip, _scannedContacts, includeOutOfRange: false);

            if (_scannerSummaryLabel != null)
            {
                string rangeStr = ShipRadioScanner.FormatRange(commRange);
                _scannerSummaryLabel.text = _scannedContacts.Count > 0
                    ? FormatLoc("ui.comm.scanner_summary_found", "Бортов в радиусе связи ({1}): {0}", _scannedContacts.Count, rangeStr)
                    : FormatLoc("ui.comm.scanner_summary_empty", "Бортов в радиусе связи ({0}): 0", rangeStr);
            }

            if (_radioLed != null)
            {
                bool hasStation = ResolveDispatcherStation(localShip) != null;
                if (hasStation || _scannedContacts.Count > 0)
                    _radioLed.style.color = new Color(0.28f, 0.90f, 0.48f, 1f);
                else
                    _radioLed.style.color = new Color(0.90f, 0.65f, 0.25f, 0.9f);
            }

            bool dialogOpen = DialogWindow.Instance != null && DialogWindow.Instance.IsOpen;
            if (!dialogOpen) _activeHailedCaptainId = "";

            _pilotsListContainer.Clear();

            // T-COMMT10: башни связи идут первыми — это наземные ориентиры.
            BuildTowerSection(localPlayer);

            if (_scannedContacts.Count == 0)
            {
                string emptyText = FormatLoc("ui.comm.empty_contacts",
                    "В радиусе корабельной связи ({0}) других судов не обнаружено.",
                    ShipRadioScanner.FormatRange(commRange));
                // Если рядом никого, подскажем ближайший дальний пеленг корабля (если есть в мире)
                if (localShip != null)
                {
                    ShipRadioScanner.ScanNearbyShips(localShip, _distantContacts, includeOutOfRange: true);
                    if (_distantContacts.Count > 0)
                    {
                        var nearestFar = _distantContacts[0];
                        string farDist = nearestFar.DistanceMeters >= 1000f
                            ? $"{nearestFar.DistanceMeters / 1000f:F1} км"
                            : $"{nearestFar.DistanceMeters:F0} м";
                        emptyText += "\n" + FormatLoc("ui.comm.distant_beacon_hint",
                            "Дальний радиомаяк (вне зоны голосовой связи): «{0}» • {1} • {2}° {3}",
                            nearestFar.ShipDisplayName, farDist, Mathf.RoundToInt(nearestFar.BearingDegrees), nearestFar.CardinalLabel);
                    }
                }

                var emptyLabel = new Label(emptyText);
                emptyLabel.AddToClassList("comm-empty-contacts");
                GameplayUiFont.Apply(emptyLabel);
                _pilotsListContainer.Add(emptyLabel);
                return;
            }

            for (int i = 0; i < _scannedContacts.Count; i++)
            {
                var contact = _scannedContacts[i];
                _pilotsListContainer.Add(BuildContactCard(contact, dialogOpen));
            }
        }

        // ====================================================
        // T-COMMT10: БАШНИ СВЯЗИ (канал III)
        // ====================================================

        private void BuildTowerSection(NetworkPlayer localPlayer)
        {
            var header = new Label(Loc.Get("ui.comm.towers_header", "БАШНИ СВЯЗИ"));
            header.AddToClassList("comm-contact-ship-name");
            header.style.marginTop = 6f;
            GameplayUiFont.Apply(header);
            _pilotsListContainer.Add(header);

            var localShip = localPlayer != null && localPlayer.IsInShip
                ? localPlayer.CurrentShip
                : null;
            if (localShip == null)
            {
                var footHint = new Label(Loc.Get("ui.comm.towers_ship_only",
                    "Связь с башнями доступна из кресла пилота."));
                footHint.AddToClassList("comm-empty-contacts");
                GameplayUiFont.Apply(footHint);
                _pilotsListContainer.Add(footHint);
                return;
            }

            Vector3 shipPos = localShip.transform.position;
            var active = CommTowerComms.Active;
            if (active != null)
            {
                _pilotsListContainer.Add(BuildActiveTowerCard(active, localPlayer, shipPos));
                return;
            }

            CommTowerRegistry.CollectInZone(shipPos, _nearbyTowers);
            if (_nearbyTowers.Count == 0)
            {
                var nearest = CommTowerRegistry.FindNearest(shipPos, out float nearestDistance);
                string hintText = nearest != null
                    ? FormatLoc("ui.comm.towers_none_in_zone",
                        "В зоне связи башен нет. Ближайшая — «{0}», {1} (вне зоны).",
                        nearest.Callsign, CommTowerComms.FormatDistance(nearestDistance))
                    : Loc.Get("ui.comm.towers_none", "В этом секторе башни связи не обнаружены.");
                var hint = new Label(hintText);
                hint.AddToClassList("comm-empty-contacts");
                GameplayUiFont.Apply(hint);
                _pilotsListContainer.Add(hint);
                return;
            }

            int shown = Mathf.Min(_nearbyTowers.Count, MaxTowerCards);
            for (int i = 0; i < shown; i++)
                _pilotsListContainer.Add(BuildTowerCard(_nearbyTowers[i], shipPos));

            if (_nearbyTowers.Count > shown)
            {
                var more = new Label(FormatLoc("ui.comm.towers_more",
                    "…и ещё {0} башен в зоне связи.", _nearbyTowers.Count - shown));
                more.AddToClassList("comm-empty-contacts");
                GameplayUiFont.Apply(more);
                _pilotsListContainer.Add(more);
            }
        }

        private VisualElement BuildTowerCard(CommTowerInstance tower, Vector3 shipPos)
        {
            float distance = tower.DistanceTo(shipPos);
            float signal = CommTowerComms.SignalQuality01(tower, shipPos);

            var card = new VisualElement();
            card.AddToClassList("comm-contact-card");

            var topRow = new VisualElement();
            topRow.AddToClassList("comm-contact-row-top");
            var nameLbl = new Label($"«{tower.Callsign}»  {tower.Frequency}");
            nameLbl.AddToClassList("comm-contact-ship-name");
            GameplayUiFont.Apply(nameLbl);
            var signalLbl = new Label(ShipRadioScanner.FormatSignalBars(signal));
            signalLbl.AddToClassList("comm-contact-signal");
            GameplayUiFont.Apply(signalLbl);
            topRow.Add(nameLbl);
            topRow.Add(signalLbl);
            card.Add(topRow);

            var bottomRow = new VisualElement();
            bottomRow.AddToClassList("comm-contact-row-bottom");
            var bearingLbl = new Label(FormatBearing(tower, shipPos, distance));
            bearingLbl.AddToClassList("comm-contact-bearing");
            GameplayUiFont.Apply(bearingLbl);

            var hailBtn = new Button(() => ContactTower(tower))
            {
                text = Loc.Get("ui.comm.btn.hail_tower", "Связаться")
            };
            hailBtn.AddToClassList("comm-hail-btn");
            GameplayUiFont.Apply(hailBtn);

            bottomRow.Add(bearingLbl);
            bottomRow.Add(hailBtn);
            card.Add(bottomRow);
            return card;
        }

        private VisualElement BuildActiveTowerCard(CommTowerInstance tower,
            NetworkPlayer localPlayer, Vector3 shipPos)
        {
            float distance = tower.DistanceTo(shipPos);
            float signal = CommTowerComms.SignalQuality01(tower, shipPos);
            if (_towerStatusTowerId != tower.TowerId)
            {
                _towerStatusTowerId = tower.TowerId;
                _towerStatusIndex = 0;
            }

            var card = new VisualElement();
            card.AddToClassList("comm-contact-card");
            card.AddToClassList("comm-contact-card-active");

            var topRow = new VisualElement();
            topRow.AddToClassList("comm-contact-row-top");
            var nameLbl = new Label(FormatLoc("ui.comm.towers_on_channel",
                "● НА СВЯЗИ: «{0}»  {1}", tower.Callsign, tower.Frequency));
            nameLbl.AddToClassList("comm-contact-ship-name");
            GameplayUiFont.Apply(nameLbl);
            var signalLbl = new Label(ShipRadioScanner.FormatSignalBars(signal));
            signalLbl.AddToClassList("comm-contact-signal");
            GameplayUiFont.Apply(signalLbl);
            topRow.Add(nameLbl);
            topRow.Add(signalLbl);
            card.Add(topRow);

            if (!string.IsNullOrEmpty(tower.OperatorName))
            {
                var operatorLbl = new Label(FormatLoc("ui.comm.towers_operator",
                    "Оператор: {0}", tower.OperatorName));
                operatorLbl.AddToClassList("comm-contact-captain");
                GameplayUiFont.Apply(operatorLbl);
                card.Add(operatorLbl);
            }

            if (!string.IsNullOrEmpty(tower.Greeting))
            {
                var greetingLbl = new Label(tower.Greeting);
                greetingLbl.AddToClassList("comm-contact-bearing");
                greetingLbl.style.whiteSpace = WhiteSpace.Normal;
                greetingLbl.style.marginTop = 4f;
                GameplayUiFont.Apply(greetingLbl);
                card.Add(greetingLbl);
            }

            var statusLines = tower.StatusLines;
            if (statusLines != null && statusLines.Length > 0)
            {
                int index = Mathf.Clamp(_towerStatusIndex, 0, statusLines.Length - 1);
                var statusLbl = new Label("▸ " + statusLines[index]);
                statusLbl.AddToClassList("comm-contact-bearing");
                statusLbl.style.whiteSpace = WhiteSpace.Normal;
                GameplayUiFont.Apply(statusLbl);
                card.Add(statusLbl);
            }

            var telemetryLbl = new Label(FormatBearing(tower, shipPos, distance));
            telemetryLbl.AddToClassList("comm-contact-bearing");
            GameplayUiFont.Apply(telemetryLbl);
            card.Add(telemetryLbl);

            var actions = new VisualElement();
            actions.style.flexDirection = FlexDirection.Row;
            actions.style.flexWrap = Wrap.Wrap;

            var summaryBtn = new Button(() =>
            {
                if (tower.StatusLines != null && tower.StatusLines.Length > 0)
                    _towerStatusIndex = (_towerStatusIndex + 1) % tower.StatusLines.Length;
                RefreshPilotScanner(forceRebuild: true);
            })
            {
                text = Loc.Get("ui.comm.btn.tower_summary", "Сводка")
            };
            summaryBtn.AddToClassList("comm-hail-btn");
            GameplayUiFont.Apply(summaryBtn);
            actions.Add(summaryBtn);

            if (tower.HasNpcDialogue)
            {
                var dialogBtn = new Button(() => OpenTowerDialogue(tower, localPlayer))
                {
                    text = Loc.Get("ui.comm.btn.tower_dialog", "Разговор")
                };
                dialogBtn.AddToClassList("comm-hail-btn");
                GameplayUiFont.Apply(dialogBtn);
                actions.Add(dialogBtn);
            }

            var travelBtn = new Button(() => TravelToTower(tower))
            {
                text = Loc.Get("ui.comm.btn.tower_travel", "Переход")
            };
            travelBtn.AddToClassList("comm-hail-btn");
            GameplayUiFont.Apply(travelBtn);
            actions.Add(travelBtn);

            var hangUpBtn = new Button(() =>
            {
                CommTowerComms.HangUp();
                RefreshPilotScanner(forceRebuild: true);
            })
            {
                text = Loc.Get("ui.comm.btn.tower_hangup", "Отбой")
            };
            hangUpBtn.AddToClassList("comm-hail-btn");
            GameplayUiFont.Apply(hangUpBtn);
            actions.Add(hangUpBtn);

            card.Add(actions);
            return card;
        }

        private static string FormatBearing(CommTowerInstance tower, Vector3 shipPos, float distance)
        {
            Vector3 dir = tower.WorldPosition - shipPos;
            dir.y = 0f;
            float bearing = dir.sqrMagnitude > 0.01f
                ? WorldNorth.GetHeadingDegrees(dir)
                : 0f;
            string cardinal = WorldNorth.GetCardinalLabel(bearing);
            return FormatLoc("ui.comm.towers_bearing", "{0} • {1}° {2}",
                CommTowerComms.FormatDistance(distance), bearing, cardinal);
        }

        private void ContactTower(CommTowerInstance tower)
        {
            if (tower == null) return;
            CommTowerComms.Contact(tower);
            SetRadioStatusMessage(FormatLoc("ui.comm.status.tower_hailing",
                "Вызов башни «{0}»...", tower.Callsign), 4f);
            RefreshPilotScanner(forceRebuild: true);
        }

        private void OpenTowerDialogue(CommTowerInstance tower, NetworkPlayer localPlayer)
        {
            if (tower == null || !tower.HasNpcDialogue) return;
            if (localPlayer == null) return;
            localPlayer.RequestTalkToNpc(tower.NpcDialogueId, null);
            SetRadioStatusMessage(FormatLoc("ui.comm.status.tower_dialog",
                "Башня «{0}» переводит на оператора.", tower.Callsign), 4f);
        }

        private void TravelToTower(CommTowerInstance tower)
        {
            if (!CommTowerComms.TryTravel(tower, out string error))
            {
                SetRadioStatusMessage(error, 4f);
                return;
            }
            SetRadioStatusMessage(FormatLoc("ui.comm.status.tower_travel",
                "Переход к башне «{0}» подтверждён.", tower.Callsign), 4f);
        }

        private VisualElement BuildContactCard(ShipRadioScanner.RadioContactInfo contact, bool dialogOpen)
        {
            bool isCurrentHail = dialogOpen && !string.IsNullOrEmpty(_activeHailedCaptainId)
                                 && string.Equals(_activeHailedCaptainId, contact.CaptainNpcId, System.StringComparison.Ordinal);

            var card = new VisualElement();
            card.AddToClassList("comm-contact-card");
            if (isCurrentHail)
                card.AddToClassList("comm-contact-card-active");

            // Верхняя строка: Борт + Класс + Уровень сигнала
            var topRow = new VisualElement();
            topRow.AddToClassList("comm-contact-row-top");

            string classShort = ShipRadioScanner.FormatFlightClassShort(contact.FlightClass);
            var shipNameLbl = new Label($"«{contact.ShipDisplayName}» [{classShort}]");
            shipNameLbl.AddToClassList("comm-contact-ship-name");
            GameplayUiFont.Apply(shipNameLbl);

            var signalLbl = new Label(ShipRadioScanner.FormatSignalBars(contact.SignalQuality01));
            signalLbl.AddToClassList("comm-contact-signal");
            GameplayUiFont.Apply(signalLbl);

            topRow.Add(shipNameLbl);
            topRow.Add(signalLbl);
            card.Add(topRow);

            // Средняя строка: Капитан + Навигационный статус
            var midRow = new VisualElement();
            midRow.AddToClassList("comm-contact-row-mid");

            var captainLbl = new Label(contact.CaptainDisplayName);
            captainLbl.AddToClassList("comm-contact-captain");
            GameplayUiFont.Apply(captainLbl);

            var navStateLbl = new Label(ShipRadioScanner.FormatNavModeStatus(contact.NavMode, contact.IsDocked));
            navStateLbl.AddToClassList("comm-contact-nav-state");
            GameplayUiFont.Apply(navStateLbl);

            midRow.Add(captainLbl);
            midRow.Add(navStateLbl);
            card.Add(midRow);

            // Нижняя строка: Дистанция / Пеленг + Кнопка вызова капитана
            var bottomRow = new VisualElement();
            bottomRow.AddToClassList("comm-contact-row-bottom");

            var bearingLbl = new Label($"{contact.DistanceMeters:F0} м • Курс {contact.BearingDegrees:F0}° {contact.CardinalLabel}");
            bearingLbl.AddToClassList("comm-contact-bearing");
            GameplayUiFont.Apply(bearingLbl);

            string capturedNpcId = contact.CaptainNpcId;
            string capturedShipName = contact.ShipDisplayName;
            string capturedCaptainName = contact.CaptainDisplayName;

            var hailBtn = new Button(() => HailShipCaptain(capturedNpcId, capturedShipName, capturedCaptainName))
            {
                text = isCurrentHail
                    ? Loc.Get("ui.comm.btn.on_channel", "● На связи")
                    : Loc.Get("ui.comm.btn.hail", "Связаться")
            };
            hailBtn.AddToClassList("comm-hail-btn");
            hailBtn.SetEnabled(contact.CanHailCaptain);
            GameplayUiFont.Apply(hailBtn);

            bottomRow.Add(bearingLbl);
            bottomRow.Add(hailBtn);
            card.Add(bottomRow);

            return card;
        }

        private void HailShipCaptain(string captainNpcId, string shipDisplayName, string captainDisplayName)
        {
            if (string.IsNullOrEmpty(captainNpcId))
            {
                SetRadioStatusMessage(Loc.Get("ui.comm.status.no_captain", "На этом борту нет отвечающего капитана."), 4f);
                return;
            }

            var localPlayer = FindLocalPlayer();
            if (localPlayer == null || !localPlayer.IsInShip)
                return;

            _activeHailedCaptainId = captainNpcId;
            localPlayer.RequestTalkToNpc(captainNpcId, null);
            SetRadioStatusMessage(FormatLoc("ui.comm.status.hailing", "Вызов борта «{0}» ({1})...", shipDisplayName, captainDisplayName), 5f);
            RefreshPilotScanner(forceRebuild: true);
        }

        private static string FormatLoc(string key, string fallbackTemplate, params object[] args)
        {
            string template = Loc.Get(key, fallbackTemplate);
            if (args == null || args.Length == 0) return template;
            try { return string.Format(template, args); }
            catch { return template; }
        }

        private void SetRadioStatusMessage(string text, float durationSec = 4f)
        {
            _lastRadioStatusText = text ?? "";
            _lastRadioStatusUntil = Time.time + durationSec;
            UpdateFooterStatus();
        }

        private void UpdateFooterStatus()
        {
            if (_footerStatusLabel == null) return;
            if (!string.IsNullOrEmpty(_lastRadioStatusText) && Time.time < _lastRadioStatusUntil)
            {
                _footerStatusLabel.text = "● " + _lastRadioStatusText;
                _footerStatusLabel.style.color = new Color(0.45f, 0.90f, 0.62f, 1f);
            }
            else
            {
                _footerStatusLabel.text = Loc.Get("ui.comm.footer_hint", "[T / ESC] Закрыть рацию • [F] Покинуть кресло");
                _footerStatusLabel.style.color = new Color(0.51f, 0.61f, 0.73f, 0.9f);
            }
        }

        // ====================================================
        // BUTTON HANDLERS
        // ====================================================

        private void OnPrimaryClicked()
        {
            // Q7: AwaitingConfirmation → [Хорошо]
            if (_awaitingConfirmation.HasValue)
            {
                ConfirmAssignment(true);
                return;
            }

            if (_currentStatus == DockingStatus.Idle || _currentStatus == DockingStatus.Cancelled)
                        {
                            RequestDocking();
                        }
                        else if (_currentStatus == DockingStatus.Docked)
                        {
                            // T-DOCK-UI-3: в Docked primary = "Отстыковка" → CancelAssignment()
                            // шлёт RequestTakeoffRpc на сервер → ReleaseAssignment → ExitDocked.
                            // Раньше тут был SetOpen(false) — баг: кнопка ничего не делала (см. AUDIT §1.4).
                            CancelAssignment();
                        }
                        else if (_currentStatus == DockingStatus.WrongPad)
                        {
                            RequestDocking();
                        }
        }

        private void OnSecondaryClicked()
        {
            // Q7: AwaitingConfirmation → [Отбой]
            if (_awaitingConfirmation.HasValue)
            {
                ConfirmAssignment(false);
                return;
            }

            if (_currentStatus == DockingStatus.Idle
                || _currentStatus == DockingStatus.WrongPad
                || _currentStatus == DockingStatus.Cancelled
                || _currentStatus == DockingStatus.Docked)
            {
                SetOpen(false);
            }
            else if (_currentStatus == DockingStatus.Assigned)
            {
                CancelAssignment();
            }
        }

        private void RequestDocking()
                {
                    var server = DockingServer.Instance;
                    if (server == null || !server.IsSpawned) return;

                    var localPlayer = FindLocalPlayer();
                    var localShip = localPlayer != null && localPlayer.IsInShip ? localPlayer.CurrentShip : null;
                    var station = ResolveDispatcherStation(localShip);
                    // T-DOCK-RPC-2: guard на пустой StationId — иначе сервер не найдёт
                    // станцию и ответит failure (см. AUDIT_AND_REFACTOR.md §1.2)
                    if (station == null || string.IsNullOrEmpty(station.StationId)) return;

                    ulong shipNetId = GetLocalShipNetworkObjectId();
                    if (shipNetId == 0) return;

                    server.RequestDockingRpc(station.StationId, shipNetId);
                }

        private void ConfirmAssignment(bool accept)
        {
            ulong shipNetId = GetLocalShipNetworkObjectId();
            if (shipNetId == 0) return;

            var server = DockingServer.Instance;
            if (server == null || !server.IsSpawned) return;

            server.RequestConfirmAssignmentRpc(shipNetId, accept);
        }

        private void CancelAssignment()
        {
            ulong shipNetId = GetLocalShipNetworkObjectId();
            if (shipNetId == 0) return;

            var server = DockingServer.Instance;
            if (server == null || !server.IsSpawned) return;

            server.RequestTakeoffRpc(shipNetId);
        }

        private ulong GetLocalShipNetworkObjectId()
        {
            var localPlayer = FindLocalPlayer();
            if (localPlayer == null) return 0;
            if (!localPlayer.IsInShip) return 0;
            return localPlayer.CurrentShip != null ? localPlayer.CurrentShip.NetworkObjectId : 0;
        }

        private static NetworkPlayer FindLocalPlayer()
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            var localObj = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
            if (localObj != null && localObj.TryGetComponent<NetworkPlayer>(out var fastPlayer))
                return fastPlayer;

            var players = FindObjectsByType<NetworkPlayer>(FindObjectsInactive.Exclude);
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] == null || !players[i].IsOwner) continue;
                if (players[i].GetComponent<NetworkPlayerSpawner>() != null) continue;
                return players[i];
            }
            return null;
        }

        /// <summary>
        /// T-COMM-02: станция УВД для запроса — штатная зона OuterCommZone или
        /// ближайшая станция в радиусе установленной антенны.
        /// </summary>
        private static DockStationController ResolveDispatcherStation(ShipController localShip)
        {
            var zoneStation = DockingZoneRegistry.LocalPlayerShipStation ?? DockingZoneRegistry.LocalPlayerStation;
            if (zoneStation != null && !string.IsNullOrEmpty(zoneStation.StationId))
                return zoneStation;

            if (localShip != null
                && ShipRadioScanner.TryResolveDispatcherStation(localShip, out var radioStation, out _, out _))
            {
                return radioStation;
            }
            return null;
        }

        // ====================================================
        // UPDATE LOOP (прогресс-бар)
        // ====================================================

        private void Update()
        {
            if (!IsOpen || !_built) return;

            // Закрытие по ESC, если сейчас не открыт DialogWindow (иначе ESC сначала закроет диалог)
            if (UnityEngine.InputSystem.Keyboard.current != null
                && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame
                && (DialogWindow.Instance == null || !DialogWindow.Instance.IsOpen))
            {
                SetOpen(false);
                return;
            }

            // Автозакрытие, если игрок вышел из корабля
            if (!DockingClientState.IsLocalPlayerPilotingShip())
            {
                SetOpen(false);
                return;
            }

            // AwaitingConfirmation — если время подтверждения истекло
            if (_awaitingConfirmation.HasValue && Time.time > _windowExpireTime)
            {
                // Сервер сам отправит Cancelled, но UI должен отреагировать
                _awaitingConfirmation = null;
                _currentStatus = DockingStatus.Cancelled;
                UpdateUI();
                return;
            }

            // Assigned — прогресс-бар
            if (_currentStatus == DockingStatus.Assigned && _progressBar != null)
            {
                float remain = Mathf.Max(0f, _windowExpireTime - Time.time);
                // T-DOCKPAD02: длительность окна из состояния, не хардкод 90с.
                float total = Mathf.Max(1f, _windowTotalSeconds);
                _progressBar.value = (remain / total) * 100f;
                _progressBar.title = $"{(int)remain / 60}:{(int)remain % 60:D2}";

                if (remain <= 0f)
                {
                    // Сервер пришлёт Cancelled, но обновим для отзывчивости
                    _currentStatus = DockingStatus.Cancelled;
                    UpdateUI();
                }
            }

            // Периодическое обновление радиосканера эфира и телеметрии диспетчера
            if (Time.time >= _nextScanRefreshAt)
            {
                _nextScanRefreshAt = Time.time + ScanRefreshIntervalSec;
                UpdateUI();
                RefreshPilotScanner();
            }
        }

        // ====================================================
        // Helpers
        // ====================================================

        /// <summary>
        /// T-DOCK-SRV-7: находит ближайший DockingPadTriggerBox к позиции корабля
        /// и возвращает его padId. Для сканированных при старте кораблей — определяет,
        /// на каком паде стоит корабль.
        /// </summary>
        private static string GetNearestPadId(ProjectC.Docking.Network.DockStationController station)
        {
            if (station == null) return "";
            var localPlayer = FindLocalPlayer();
            if (localPlayer == null || !localPlayer.IsInShip || localPlayer.CurrentShip == null)
                return "";
            Vector3 shipPos = localPlayer.CurrentShip.transform.position;

            var triggerBoxes = station.GetComponentsInChildren<ProjectC.Docking.Stations.DockingPadTriggerBox>();
            float bestDist = float.MaxValue;
            string bestPadId = "";
            foreach (var tb in triggerBoxes)
            {
                float d = Vector3.Distance(tb.transform.position, shipPos);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestPadId = tb.PadId;
                }
            }
            return bestPadId;
        }

        // T-DOCK-UI-1: ApplyInlineFallbackStyles удалён — см. AUDIT_AND_REFACTOR.md §1.5.
        // USS .comm-panel-root сам делает flex-center; inline-стили ломали верстку.
    }
}
