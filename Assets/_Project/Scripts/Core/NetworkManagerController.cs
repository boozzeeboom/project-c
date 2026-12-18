using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using System;
using System.Collections;
using ProjectC.Items;
using ProjectC.Player;
using ProjectC.Stats;
using ProjectC.Equipment;
using ProjectC.Skills;
using ProjectC.World.FloatingOrigin.Network;
using ProjectC.World.FloatingOrigin.Persistence;
using ProjectC.Skills.UI;  // T-INP-09: SkillTreeWindow

namespace ProjectC.Core
{
    /// <summary>
    /// Менеджер сетевого соединения для Project C
    /// Управляет подключениями, отключениями, обработкой обрывов
    /// </summary>
    public class NetworkManagerController : MonoBehaviour
    {
        [Header("Настройки сервера")]
        [SerializeField] private string serverIp = "127.0.0.1";
        [SerializeField] private ushort serverPort = 7777;

        [Header("Reconnect")]
        [SerializeField] private bool enableAutoReconnect = true;
        [SerializeField] private float reconnectDelay = 3f;
        [SerializeField] private int maxReconnectAttempts = 5;

        private Unity.Netcode.NetworkManager networkManager;

        [Header("Global motion migration (leave unassigned in the legacy game)")]
        [SerializeField] private GlobalMotionNetworkProfile _globalMotionProfile;
        [SerializeField] private MonoBehaviour _globalSpawnBootstrap;
        private GlobalMotionNetworkStartup _globalMotionStartup;
        [SerializeField] private GlobalMotionSessionCoordinator _globalSessionCoordinator;
        private bool _lastSessionWasGlobal;
        private string _lastGlobalStopError;
        private bool HasGlobalSession => (_globalMotionStartup != null && !_globalMotionStartup.IsDisposed) ||
            (_globalSessionCoordinator != null && _globalSessionCoordinator.OwnsSession(networkManager));

        private bool PrepareGlobalMotionStart(GlobalMotionStartRole role)
        {
            if (_globalMotionStartup != null && !_globalMotionStartup.IsDisposed)
            {
                if (networkManager.IsListening || networkManager.ShutdownInProgress)
                {
                    UpdateStatus("Дождитесь полного завершения сетевой сессии");
                    return false;
                }
                if (!CancelPreparedGlobalStart()) return false;
            }
            if (_globalMotionProfile == null || !_globalMotionProfile.EnforceGlobalContracts)
            {
                if (!GlobalMotionNetworkContract.IsReservedProtocolVersion(networkManager.NetworkConfig.ProtocolVersion)) { _lastSessionWasGlobal = false; return true; }
                Debug.LogError("[T-FO04E] Reserved global protocol requires an enabled global profile.", this);
                UpdateStatus("Глобальный сетевой профиль не настроен"); return false;
            }
            if (_globalSessionCoordinator == null || _globalSessionCoordinator.gameObject != gameObject || !_globalSessionCoordinator.isActiveAndEnabled)
            { UpdateStatus("Глобальная сессия не подготовлена: отсутствует session coordinator"); return false; }
            if (!_globalSessionCoordinator.PrepareNetworkStart(networkManager, _globalSpawnBootstrap, role, out var error))
            { UpdateStatus("Глобальная сессия не готова: " + error); return false; }
            _lastSessionWasGlobal = true;
            if (GlobalMotionNetworkStartup.TryPrepare(networkManager, _globalMotionProfile, _globalSpawnBootstrap,
                role, out _globalMotionStartup, out error)) return true;
            if (!_globalSessionCoordinator.CancelBeforeStart()) error += ":session_cleanup_blocked";
            Debug.LogError("[T-FO04E] Network startup blocked: " + error, this);
            UpdateStatus("Сетевой контракт не готов: " + error); return false;
        }
        private bool StartWithGlobalCleanup(Func<bool> start)
        {
            try
            {
                bool started = start();
                if (!started) CancelPreparedGlobalStart();
                return started;
            }
            catch { CancelPreparedGlobalStart(); throw; }
        }
        private bool CancelPreparedGlobalStart()
        {
            _globalMotionStartup?.CancelBeforeStart();
            if (_globalSessionCoordinator != null && _globalSessionCoordinator.OwnsSession(networkManager) && !_globalSessionCoordinator.CancelBeforeStart())
            { UpdateStatus("Очистка global preparation заблокирована: " + _globalSessionCoordinator.LastError); return false; }
            return true;
        }
        private bool TryStopNetworkSession(bool explicitAbandonGlobalCheckpoint = false)
        {
            _lastGlobalStopError = null;
            if (networkManager == null) return true;
            if (networkManager.ShutdownInProgress) return true; // Teardown already began elsewhere; no false final-save claim.
            if (!networkManager.IsListening && !networkManager.IsConnectedClient) return true;
            if (HasGlobalSession)
            {
                string error = "global_session_stop_owner_missing";
                if (!explicitAbandonGlobalCheckpoint && (_globalSessionCoordinator == null || !_globalSessionCoordinator.PrepareStop(false, out error)))
                { _lastGlobalStopError = error; UpdateStatus("Выход заблокирован: checkpoint не подтверждён. " + error); return false; }
                if (explicitAbandonGlobalCheckpoint)
                {
                    _globalSessionCoordinator?.PrepareStop(true, out _);
                    Debug.LogWarning("[T-FO05E] Explicit shutdown without final global checkpoint.", this);
                }
            }
            Debug.LogWarning("[T-FO06G] NetworkManagerController requested Shutdown; explicitAbandon=" + explicitAbandonGlobalCheckpoint + ";stack=" + Environment.StackTrace, this);
            networkManager.Shutdown(); return true;
        }
        public void DisconnectWithoutGlobalCheckpoint()
        {
            CancelInvoke(nameof(TryReconnect)); _isReconnecting = false; _reconnectAttempts = 0;
            if (TryStopNetworkSession(true)) UpdateStatus("Отключено без финального global checkpoint");
        }

        // Состояние reconnect
        private string _lastServerIp = "127.0.0.1";
        private ushort _lastServerPort = 7777;
        private int _reconnectAttempts = 0;
        private bool _isReconnecting = false;

        // События для UI
        public event Action<string> OnConnectionStatusChanged;
        public event Action<ulong> OnPlayerConnected;
        public event Action<ulong> OnPlayerDisconnected;
        public event Action OnReconnectRequested; // Для UI кнопки Reconnect

        private void Awake()
        {
            // Получаем или создаём NetworkManager
            networkManager = GetComponent<Unity.Netcode.NetworkManager>();
            if (networkManager == null)
            {
                Debug.Log("[NMC] Creating new NetworkManager component");
                networkManager = gameObject.AddComponent<Unity.Netcode.NetworkManager>();
            }

            // Принудительная инициализация NetworkConfig через создание свойства
            var netConfig = networkManager.NetworkConfig;
            Debug.Log($"[NMC] Awake: NM={networkManager}, NetConfig={netConfig}");

            // Проверяем и добавляем UnityTransport если нужно
            var transport = GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
            if (transport == null)
            {
                Debug.Log("[NMC] Creating UnityTransport in Awake");
                transport = gameObject.AddComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
            }

            // Настраиваем NetworkConfig на использование UnityTransport
            if (netConfig != null && netConfig.NetworkTransport == null)
            {
                Debug.Log("[NMC] Setting transport in NetworkConfig");
                netConfig.NetworkTransport = transport;
            }

            DontDestroyOnLoad(gameObject);

            // C1-cleanup (2026-06-05): CreateTradeDebugTools() удалён — TradeDebugTools.cs мёртв.
            // Окно TradeWindow/MarketWindow + dev-консоль достаточно для отладки.

            // FIX (2026-06-04): Создаём MarketClientState программно как root GO —
            // см. подробности в docs/Markets/FIXES_HISTORY.md 2026-06-04
            // и singleton теряется при выгрузке Bootstrap. Раньше [MarketClientState] в
            // BootstrapScene был child — DontDestroyOnLoad на child упадёт, singleton
            // теряется при выгрузке Bootstrap. Программный root гарантирует переживание стриминга.
            CreateMarketClientState();

            // C2-этап миграции контрактов: ContractClientState тоже auto-spawn
            // (аналогично MarketClientState, чтобы выживал при стриминге сцен).
            CreateContractClientState();

            // Phase 1 (INVENTORY_V2_REFACTOR.md): InventoryClientState тоже auto-spawn.
            // Создаётся root GO сразу, чтобы AddComponent→Awake→DontDestroyOnLoad отработали
            // (см. FIX 2026-06-04 — на child DontDestroyOnLoad падает, singleton теряется).
            CreateInventoryClientState();

            // T-UI23: HUD уведомлений о получении/списании предметов (радиальные кружки).
            CreatePickupNotificationHud();

            // T-KEY-07: ShipTelemetryClientState — клиентский агрегатор ship telemetry + ownership.
                        CreateShipTelemetryClientState();

            // MetaRequirement Subsystem (docs/MetaRequirement/00_OVERVIEW.md, R2-META-REQ-001):
            // MetaRequirementClientState — клиентская проекция требований для ЛЮБЫХ
            // interactable'ов (корабли, блоки, двери, NPC и т.д.).
            // P1-refactor: ShipKeyClientState удалён — больше не нужен.
            CreateMetaRequirementClientState();

            // T-G04: GatheringClientState — клиентская проекция сбора ресурсов.
            // Подписывается на ReceiveGatherResultTargetRpc (NetworkPlayer.cs), эмитит events
            // для GatheringToastController.
            CreateGatheringClientState();

            // T-C05: CraftingClientState — клиентская проекция крафта.
            // Подписывается на ReceiveCraftingResultTargetRpc + ReceiveCraftingSnapshotTargetRpc,
            // эмитит events для CraftingProgressController + CraftingWindow.
            CreateCraftingClientState();

            // T-E03: ExchangeClientState — клиентская проекция обменника.
            // Принимает результат Pack/Unpack от ExchangeServer.
            CreateExchangeClientState();

            // T-CARGO-UI-02: ShipCargoClientState — клиентская проекция cargo-операций.
            // Принимает ShipCargoResultDto от ShipCargoServer.
            CreateShipCargoClientState();

            // T-P06: StatsClientState — клиентская проекция Character Progression stats.
            // Принимает StatsSnapshotDto от StatsServer (T-P05) через NetworkPlayer.ReceiveStatsSnapshotTargetRpc.
            // Подписка в CharacterWindow (T-P16) на event OnStatsUpdated.
            CreateStatsClientState();

            // T-P10: EquipmentClientState — клиентская проекция одежды/модулей.
            // Принимает EquipmentSnapshotDto + EquipResultDto от EquipmentServer (T-P09).
            // Подписка в CharacterWindow (T-P17) на events OnEquipmentUpdated/OnEquipResult.
            CreateEquipmentClientState();

            // T-P13: SkillsClientState — клиентская проекция изученных навыков.
            // Принимает SkillsSnapshotDto + SkillResultDto от SkillsServer (T-P13).
            // Подписка в CharacterWindow (T-P14) на events OnSkillsUpdated/OnSkillResult.
            CreateSkillsClientState();

            // T-KNOWLEDGE-V2: RecipeKnowledgeClientState — клиентский кеш известных рецептов
            CreateRecipeKnowledgeClientState();

            // T-KNOWLEDGE-V3: FactionCatalog — клиентский каталог определений фракций
            if (ProjectC.Knowledge.FactionCatalog.Instance == null)
                new ProjectC.Knowledge.FactionCatalog();

            // T-DOCK-03: DockingClientState — клиентская проекция DockingServer.
            // Принимает DockingAssignmentDto + DockingStatusDto от DockingServer (T-DOCK-01).
            // Подписка в CommPanelWindow (T-DOCK-07) на events OnAwaitingConfirmation/OnStatusReceived.
            CreateDockingClientState();

            // T-RTC07: CombatClientState — клиентский event-bus для combat UI/notifications.
            // Принимает DamageResultDto от CombatServer (T-RTC06) через AttackLandedTargetRpc.
            // Подписка на events OnAttackLanded/OnDamageDealt/OnEntityKilled — будущий T-RTC10 (UI).
            CreateCombatClientState();
            // T-HIGHLIGHT-01: TargetHighlightService — client-side outline highlighting for locked targets.
            CreateTargetHighlightService();
            // T-LOCK-01: TargetLockService — client-side persistent target lock with Q/E cycling.
            CreateTargetLockService();
            // T-DMGNUM-01: DamageNumberService — client-side floating damage numbers.
            CreateDamageNumberService();
            // T-VFX01: SkillVfxService — client-side VFX (cast/projectile/impact).
            CreateSkillVfxService();
            // T-INP-09: SkillTreeWindow overlay
            CreateSkillTreeWindow();
            // T-SOC-01: SocialSkillTreeWindow overlay
            CreateSocialSkillTreeWindow();
            // T-INP-13: InputBindingsRuntime singleton (нужен ДО SkillInputService.Update polling)
            CreateInputBindingsRuntime();
            // T-INP-14: EscMenu + KeybindingsWindow (Phase 2.1)
            CreateEscMenuWindow();
            // T-CUS-06: CustomisationWindow overlay (вызывается по кнопке в CharacterWindow header)
            CreateCustomisationWindow();
            CreateKeybindingsWindow();
            // T-INP-14: UIManager — глобальный Esc-handler (DefaultExecutionOrder = -100).
            CreateUIManager();

            // T-ESC02: Применить все настройки при старте
            SettingsManager.ApplyAll();
            // Автоматический запуск Dedicated Server
            if (IsDedicatedServerMode())
            {
                Debug.Log("[Network] Запуск в режиме Dedicated Server");
                Invoke(nameof(StartServer), 0.5f);
            }
        }

        /// <summary>
        /// FIX (2026-06-04): Создать MarketClientState как root GameObject.
        /// AddComponent запускает MarketClientState.Awake, который делает
        /// DontDestroyOnLoad(gameObject) — это работает ТОЛЬКО если GO root.
        /// Если в сцене уже есть root-инстанс — ничего не делаем.
        /// Если в сцене есть child-инстанс — создаём root (DontDestroyOnLoad
        /// на child упадёт), старый child в сцене остаётся как «мёртвый» компонент
        /// (MarketClientState.Instance = null в нём, т.к. Instance уже занят нашим root).
        /// </summary>
        private void CreateMarketClientState()
        {
            var existing = FindObjectsByType<ProjectC.Trade.Client.MarketClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] MarketClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root MarketClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[MarketClientState]");
            go.AddComponent<ProjectC.Trade.Client.MarketClientState>();
            Debug.Log("[NMC] Created [MarketClientState] as root GameObject");
        }

        /// <summary>
        /// FIX (C2-этап миграции контрактов): Создать ContractClientState как root GameObject.
        /// Паттерн идентичен CreateMarketClientState — см. FIX 2026-06-04 в MarketClientState.
        /// </summary>
        private void CreateContractClientState()
        {
            var existing = FindObjectsByType<ProjectC.Trade.Client.ContractClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] ContractClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root ContractClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[ContractClientState]");
            go.AddComponent<ProjectC.Trade.Client.ContractClientState>();
            Debug.Log("[NMC] Created [ContractClientState] as root GameObject");
        }

        /// <summary>
        /// Phase 1 (INVENTORY_V2_REFACTOR.md): Создать InventoryClientState как root GameObject.
        /// Паттерн идентичен CreateMarketClientState / CreateContractClientState.
        /// InventoryClientState — проекция server-state инвентаря; UI (TAB-колесо + P-таб
        /// CharacterWindow) подписывается на её события, как MarketClientState для рынка.
        /// </summary>
        private void CreateInventoryClientState()
        {
            var existing = FindObjectsByType<ProjectC.Items.Client.InventoryClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] InventoryClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root InventoryClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[InventoryClientState]");
            go.AddComponent<ProjectC.Items.Client.InventoryClientState>();
            Debug.Log("[NMC] Created [InventoryClientState] as root GameObject");
        }

        /// <summary>
        /// T-UI23: HUD уведомлений о подборе/списании предметов.
        /// Root GO + UIDocument (общий GatheringPanelSettings) + DontDestroyOnLoad.
        /// Создаётся выключенным, чтобы UIDocument.OnEnable сработал уже с назначенным
        /// PanelSettings; контроллер сам подписывается на InventoryClientState.
        /// </summary>
        private void CreatePickupNotificationHud()
        {
            var existing = FindObjectsByType<ProjectC.UI.PickupNotification.PickupNotificationController>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] PickupNotificationHud already root, skipping creation");
                    return;
                }
            }
            var go = new GameObject("[PickupNotificationHud]");
            go.SetActive(false);
            DontDestroyOnLoad(go);
            var doc = go.AddComponent<UnityEngine.UIElements.UIDocument>();
            doc.panelSettings = Resources.Load<UnityEngine.UIElements.PanelSettings>("UI/GatheringPanelSettings");
            doc.sortingOrder = 2;
            go.AddComponent<ProjectC.UI.PickupNotification.PickupNotificationController>();
            go.SetActive(true);
            Debug.Log("[NMC] Created [PickupNotificationHud] as root GameObject");
        }

        /// <summary>
        /// P1-refactor: ShipTelemetryClientState — клиентский агрегатор ship telemetry.
        /// Ownership из ShipTelemetryState.ownerClientId (ShipOwnershipRegistry удалён).
        /// </summary>
        private void CreateShipTelemetryClientState()
        {
            var existing = FindObjectsByType<ProjectC.Ship.Client.ShipTelemetryClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] ShipTelemetryClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root ShipTelemetryClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[ShipTelemetryClientState]");
            go.AddComponent<ProjectC.Ship.Client.ShipTelemetryClientState>();
            DontDestroyOnLoad(go);
            Debug.Log("[NMC] Created [ShipTelemetryClientState] as root GameObject (DontDestroyOnLoad)");
        }

        /// <summary>
        /// MetaRequirement Subsystem (docs/MetaRequirement/00_OVERVIEW.md, R2-META-REQ-001):
        /// Создать MetaRequirementClientState как root GameObject.
        /// Паттерн идентичен CreateShipKeyClientState.
        /// </summary>
        private void CreateMetaRequirementClientState()
        {
            var existing = FindObjectsByType<ProjectC.MetaRequirement.MetaRequirementClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] MetaRequirementClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root MetaRequirementClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[MetaRequirementClientState]");
            go.AddComponent<ProjectC.MetaRequirement.MetaRequirementClientState>();
            Debug.Log("[NMC] Created [MetaRequirementClientState] as root GameObject");
        }

        /// <summary>
        /// T-G04: GatheringClientState singleton. Паттерн идентичен CreateMetaRequirementClientState.
        /// </summary>
        private void CreateGatheringClientState()
        {
            var existing = FindObjectsByType<ProjectC.ResourceNode.GatheringClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    EnsureGatherSfx(inst.gameObject);
                    Debug.Log("[NMC] GatheringClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root GatheringClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[GatheringClientState]");
            go.AddComponent<ProjectC.ResourceNode.GatheringClientState>();
            EnsureGatherSfx(go);
            Debug.Log("[NMC] Created [GatheringClientState] as root GameObject");
        }

        /// <summary>3D-пул звуков добычи живёт на том же DontDestroyOnLoad-корне.</summary>
        private static void EnsureGatherSfx(GameObject host)
        {
            if (host == null || Application.isBatchMode) return;
            if (host.GetComponent<ProjectC.Audio.GatherSfxController>() == null)
                host.AddComponent<ProjectC.Audio.GatherSfxController>();
        }

        /// <summary>
        /// T-C05: CraftingClientState singleton. Паттерн идентичен CreateGatheringClientState.
        /// </summary>
        private void CreateCraftingClientState()
        {
            var existing = FindObjectsByType<ProjectC.Crafting.CraftingClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] CraftingClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root CraftingClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[CraftingClientState]");
            go.AddComponent<ProjectC.Crafting.CraftingClientState>();
            Debug.Log("[NMC] Created [CraftingClientState] as root GameObject");
        }

        /// <summary>
        /// T-E03: ExchangeClientState singleton. Паттерн идентичен CreateCraftingClientState.
        /// </summary>
        private void CreateExchangeClientState()
        {
            var existing = FindObjectsByType<ProjectC.Trade.Client.ExchangeClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] ExchangeClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root ExchangeClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[ExchangeClientState]");
            go.AddComponent<ProjectC.Trade.Client.ExchangeClientState>();
            Debug.Log("[NMC] Created [ExchangeClientState] as root GameObject");
        }

        /// <summary>
        /// T-CARGO-UI-02: ShipCargoClientState singleton. Паттерн идентичен CreateExchangeClientState.
        /// </summary>
        private void CreateShipCargoClientState()
        {
            var existing = FindObjectsByType<ProjectC.Trade.Client.ShipCargoClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] ShipCargoClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root ShipCargoClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[ShipCargoClientState]");
            go.AddComponent<ProjectC.Trade.Client.ShipCargoClientState>();
            Debug.Log("[NMC] Created [ShipCargoClientState] as root GameObject");
        }

        /// <summary>
        /// T-P06: StatsClientState singleton (Character Progression, M1).
        /// Паттерн идентичен CreateExchangeClientState — root GO + AddComponent.
        /// </summary>
        private void CreateStatsClientState()
        {
            var existing = FindObjectsByType<ProjectC.Stats.StatsClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] StatsClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root StatsClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[StatsClientState]");
            go.AddComponent<ProjectC.Stats.StatsClientState>();
            Debug.Log("[NMC] Created [StatsClientState] as root GameObject");
        }

        /// <summary>
        /// T-P10: EquipmentClientState singleton (Character Progression, M2).
        /// Паттерн идентичен CreateStatsClientState — root GO + AddComponent.
        /// </summary>
        private void CreateEquipmentClientState()
        {
            var existing = FindObjectsByType<ProjectC.Equipment.EquipmentClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] EquipmentClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root EquipmentClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[EquipmentClientState]");
            go.AddComponent<ProjectC.Equipment.EquipmentClientState>();
            Debug.Log("[NMC] Created [EquipmentClientState] as root GameObject");
        }

        /// <summary>
        /// T-P13: SkillsClientState singleton (Character Progression, M3).
        /// Паттерн идентичен CreateStatsClientState — root GO + AddComponent.
        /// </summary>
        private void CreateSkillsClientState()
        {
            var existing = FindObjectsByType<ProjectC.Skills.SkillsClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] SkillsClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root SkillsClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[SkillsClientState]");
            go.AddComponent<ProjectC.Skills.SkillsClientState>();
            Debug.Log("[NMC] Created [SkillsClientState] as root GameObject");
        }

        /// <summary>
        /// T-KNOWLEDGE-V2: Создать RecipeKnowledgeClientState как root GameObject.
        /// Паттерн идентичен CreateSkillsClientState.
        /// </summary>
        private void CreateRecipeKnowledgeClientState()
        {
            var existing = FindObjectsByType<ProjectC.Crafting.RecipeKnowledgeClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] RecipeKnowledgeClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root RecipeKnowledgeClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[RecipeKnowledgeClientState]");
            go.AddComponent<ProjectC.Crafting.RecipeKnowledgeClientState>();
            Debug.Log("[NMC] Created [RecipeKnowledgeClientState] as root GameObject");
        }

        /// <summary>
        /// T-DOCK-03: Создать DockingClientState как root GameObject.
        /// Паттерн идентичен CreateSkillsClientState — см. комментарий выше.
        /// </summary>
        private void CreateDockingClientState()
        {
            var existing = FindObjectsByType<ProjectC.Docking.Client.DockingClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] DockingClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root DockingClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[DockingClientState]");
            go.AddComponent<ProjectC.Docking.Client.DockingClientState>();
            Debug.Log("[NMC] Created [DockingClientState] as root GameObject");
        }

        /// <summary>
        /// T-RTC07: Создать CombatClientState как root GameObject.
        /// Паттерн идентичен CreateSkillsClientState — см. комментарий выше.
        /// </summary>
        private void CreateCombatClientState()
        {
            var existing = FindObjectsByType<ProjectC.Combat.Client.CombatClientState>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] CombatClientState already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root CombatClientState in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[CombatClientState]");
            go.AddComponent<ProjectC.Combat.Client.CombatClientState>();
            Debug.Log("[NMC] Created [CombatClientState] as root GameObject");
        }

        /// <summary>
        /// T-HIGHLIGHT-01: Создать TargetHighlightService как root GameObject.
        /// Client-side singleton для подсветки целей outline'ом.
        /// Паттерн идентичен CreateCombatClientState.
        /// </summary>
        private void CreateTargetHighlightService()
        {
            var existing = FindObjectsByType<ProjectC.Combat.Client.TargetHighlightService>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] TargetHighlightService already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root TargetHighlightService in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[TargetHighlightService]");
            go.AddComponent<ProjectC.Combat.Client.TargetHighlightService>();
            Debug.Log("[NMC] Created [TargetHighlightService] as root GameObject");
        }

        /// <summary>
        /// T-LOCK-01: Создать TargetLockService как root GameObject.
        /// Client-side singleton для persistent target lock и Q/E cycling.
        /// Паттерн идентичен CreateTargetHighlightService.
        /// </summary>
        private void CreateTargetLockService()
        {
            var existing = FindObjectsByType<ProjectC.Combat.Client.TargetLockService>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] TargetLockService already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root TargetLockService in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[TargetLockService]");
            go.AddComponent<ProjectC.Combat.Client.TargetLockService>();
            Debug.Log("[NMC] Created [TargetLockService] as root GameObject");
        }

        /// <summary>
        /// T-DMGNUM-01: Создать DamageNumberService как root GameObject.
        /// Client-side singleton для всплывающих цифр урона.
        /// Паттерн идентичен CreateTargetLockService.
        /// </summary>
        private void CreateDamageNumberService()
        {
            var existing = FindObjectsByType<ProjectC.Combat.Client.DamageNumberService>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] DamageNumberService already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root DamageNumberService in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[DamageNumberService]");
            go.AddComponent<ProjectC.Combat.Client.DamageNumberService>();
            Debug.Log("[NMC] Created [DamageNumberService] as root GameObject");
        }

        /// <summary>
        /// T-VFX01: Создать SkillVfxService как root GameObject.
        /// Client-side singleton для VFX скилов (cast/projectile/impact).
        /// Паттерн идентичен CreateDamageNumberService.
        /// </summary>
        private void CreateSkillVfxService()
        {
            var existing = FindObjectsByType<ProjectC.Skills.Vfx.SkillVfxService>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] SkillVfxService already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root SkillVfxService in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[SkillVfxService]");
            go.AddComponent<ProjectC.Skills.Vfx.SkillVfxService>();
            Debug.Log("[NMC] Created [SkillVfxService] as root GameObject");
        }

        /// <summary>
        /// T-INP-09: Создать SkillTreeWindow как root GameObject с UIDocument.
        /// Scene-placed GO в BootstrapScene предпочтительнее, но auto-spawn fallback
        /// на случай если scene load минует этот шаг.
        /// </summary>
        private void CreateSkillTreeWindow()
        {
            var existing = FindObjectsByType<SkillTreeWindow>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] SkillTreeWindow already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root SkillTreeWindow in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[SkillTreeWindow]");
            var doc = go.AddComponent<UnityEngine.UIElements.UIDocument>();
            doc.panelSettings = Resources.Load<UnityEngine.UIElements.PanelSettings>("UI/SkillTreePanelSettings");
            // T-INP-09 fix: НЕ ставим visualTreeAsset — UIDocument auto-load конфликтует с CloneTree()
            // в SkillTreeWindow.EnsureBuilt(). Let SkillTreeWindow клонирует сам через CloneTree + Add.
            go.AddComponent<SkillTreeWindow>();
            Debug.Log("[NMC] Created [SkillTreeWindow] as root GameObject");
        }

        /// <summary>
        /// T-SOC-01: Создать SocialSkillTreeWindow как root GameObject с UIDocument.
        /// Упрощённый аналог CreateSkillTreeWindow — только социальные навыки, без биндов.
        /// </summary>
        private void CreateSocialSkillTreeWindow()
        {
            var existing = FindObjectsByType<SocialSkillTreeWindow>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] SocialSkillTreeWindow already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root SocialSkillTreeWindow in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[SocialSkillTreeWindow]");
            var doc = go.AddComponent<UnityEngine.UIElements.UIDocument>();
            doc.panelSettings = Resources.Load<UnityEngine.UIElements.PanelSettings>("UI/SkillTreePanelSettings");
            go.AddComponent<SocialSkillTreeWindow>();
            Debug.Log("[NMC] Created [SocialSkillTreeWindow] as root GameObject");
        }

        /// <summary>
        /// T-INP-13: InputBindingsRuntime — singleton loader для InputBindingsConfig.
        /// Без него SkillInputService.Update не найдёт Config и скиллы не сработают.
        /// </summary>
        private void CreateInputBindingsRuntime()
        {
            // Idempotency check (тот же шаблон что для SkillTreeWindow).
            var existing = FindObjectsByType<ProjectC.Input.InputBindingsRuntime>(FindObjectsInactive.Include);
            if (existing != null && existing.Length > 0)
            {
                Debug.Log("[NMC] InputBindingsRuntime already exists, skipping creation");
                return;
            }
            var go = new GameObject("[InputBindingsRuntime]");
            DontDestroyOnLoad(go);
            go.AddComponent<ProjectC.Input.InputBindingsRuntime>();
            Debug.Log("[NMC] Created [InputBindingsRuntime] as root GameObject");
        }

        /// <summary>
        /// T-INP-14: EscMenuWindow — главное меню по Esc (когда нет открытых окон).
        /// </summary>
        /// <summary>
        /// T-INP-14: EscMenuWindow — главное меню по Esc.
        /// </summary>
        private void CreateEscMenuWindow()
        {
            var existing = FindObjectsByType<ProjectC.UI.EscMenu.EscMenuWindow>(FindObjectsInactive.Include);
            foreach (var inst in existing) { if (inst != null) DestroyImmediate(inst.gameObject); }
            var go = new GameObject("[EscMenuWindow]");
            DontDestroyOnLoad(go);
            var doc = go.AddComponent<UnityEngine.UIElements.UIDocument>();
            doc.panelSettings = UnityEngine.Resources.Load<UnityEngine.UIElements.PanelSettings>("UI/EscMenuPanelSettings");
            go.AddComponent<ProjectC.UI.EscMenu.EscMenuWindow>();
            Debug.Log("[NMC] Created [EscMenuWindow]");
        }

        /// <summary>
        /// T-CUS-06: CustomisationWindow overlay — вызывается из CharacterWindow по кнопке "ИЗМЕНИТЬ ВНЕШНОСТЬ".
        /// Variant A (client-only persistence): окно создаётся в DontDestroyOnLoad для удобства lifecycle.
        /// </summary>
        private void CreateCustomisationWindow()
        {
            var existing = FindObjectsByType<ProjectC.Customisation.UI.CustomisationWindow>(FindObjectsInactive.Include);
            foreach (var inst in existing)
            {
                if (inst != null && inst.transform.parent == null)
                {
                    Debug.Log("[NMC] CustomisationWindow already root, skipping creation");
                    return;
                }
            }
            if (existing.Length > 0)
            {
                Debug.LogWarning($"[NMC] Found {existing.Length} non-root CustomisationWindow in scene — DontDestroyOnLoad would fail. Creating root replacement.");
            }
            var go = new GameObject("[CustomisationWindow]");
            DontDestroyOnLoad(go);
            var doc = go.AddComponent<UnityEngine.UIElements.UIDocument>();
            doc.panelSettings = UnityEngine.Resources.Load<UnityEngine.UIElements.PanelSettings>("UI/CustomisationPanelSettings");
            // T-CUS-06: не ставим visualTreeAsset — UIDocument auto-load конфликтует с CloneTree() в EnsureBuilt.
            go.AddComponent<ProjectC.Customisation.UI.CustomisationWindow>();
            Debug.Log("[NMC] Created [CustomisationWindow]");
        }

        /// <summary>
        /// T-INP-14: KeybindingsWindow — окно настроек клавиш.
        /// </summary>
        private void CreateKeybindingsWindow()
        {
            var existing = FindObjectsByType<ProjectC.UI.Settings.KeybindingsWindow>(FindObjectsInactive.Include);
            foreach (var inst in existing) { if (inst != null) DestroyImmediate(inst.gameObject); }
            var go = new GameObject("[KeybindingsWindow]");
            DontDestroyOnLoad(go);
            var doc = go.AddComponent<UnityEngine.UIElements.UIDocument>();
            doc.panelSettings = UnityEngine.Resources.Load<UnityEngine.UIElements.PanelSettings>("UI/KeybindingsPanelSettings");
            go.AddComponent<ProjectC.UI.Settings.KeybindingsWindow>();
            Debug.Log("[NMC] Created [KeybindingsWindow]");
        }

        /// <summary>
        /// T-INP-14: UIManager с DefaultExecutionOrder(-100).
        /// Без него Esc-handler не работает.
        /// </summary>
        private void CreateUIManager()
        {
            var existing = FindObjectsByType<ProjectC.UI.UIManager>(FindObjectsInactive.Include);
            foreach (var inst in existing) { if (inst != null) DestroyImmediate(inst.gameObject); }
            var go = new GameObject("[UIManager]");
            DontDestroyOnLoad(go);
            go.AddComponent<ProjectC.UI.UIManager>();
            Debug.Log("[NMC] Created [UIManager]");
        }

        private void Start()
        {
            // NetworkManager.Singleton устанавливается в Start()
        }

        /// <summary>
        /// Проверка режима Dedicated Server (аргумент командной строки -server)
        /// </summary>
        private bool IsDedicatedServerMode()
        {
            string[] args = Environment.GetCommandLineArgs();
            foreach (var arg in args)
            {
                if (arg.ToLower() == "-server" || arg.ToLower() == "-dedicatedserver")
                    return true;
            }
            return false;
        }

        private void OnEnable()
        {
            if (networkManager != null)
            {
                networkManager.OnClientConnectedCallback += HandleClientConnected;
                networkManager.OnClientDisconnectCallback += HandleClientDisconnected;
                networkManager.OnServerStarted += HandleServerStarted;
                networkManager.OnTransportFailure += HandleTransportFailure;
            }
        }

        private void OnDisable()
        {
            if (networkManager != null)
            {
                networkManager.OnClientConnectedCallback -= HandleClientConnected;
                networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
                networkManager.OnServerStarted -= HandleServerStarted;
                networkManager.OnTransportFailure -= HandleTransportFailure;
            }
        }

        private void HandleClientConnected(ulong clientId)
        {
            Debug.Log($"[NMC] HandleClientConnected: clientId={clientId}, IsServer={networkManager.IsServer}, IsClient={networkManager.IsClient}");
            Debug.Log($"[NMC] ConnectedClients.Count={networkManager.ConnectedClients.Count}");
            
            OnPlayerConnected?.Invoke(clientId);

            if (IsHost)
                UpdateStatus($"Хост запущен. Игроков: {networkManager.ConnectedClients.Count}");
            else
                UpdateStatus("Подключено к серверу");
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            OnPlayerDisconnected?.Invoke(clientId);

            if (IsHost)
                UpdateStatus($"Хост запущен. Игроков: {networkManager.ConnectedClients.Count}");
        }

        private void HandleServerStarted()
        {
            UpdateStatus($"Сервер запущен на порту {serverPort}");
        }

        private void HandleTransportFailure()
        {
            Debug.LogError("[Network] Ошибка транспорта!");
            UpdateStatus("Ошибка подключения");

            // Запускаем авто-реконнект
            if (enableAutoReconnect && !_isReconnecting)
            {
                StartAutoReconnect();
            }
        }

        /// <summary>
        /// Запустить автоматический реконнект
        /// </summary>
        private void StartAutoReconnect()
        {
            _isReconnecting = true;
            _reconnectAttempts = 0;
            UpdateStatus($"Попытка восстановления соединения...");
            Invoke(nameof(TryReconnect), reconnectDelay);
        }

        /// <summary>
        /// Попытка реконнекта
        /// </summary>
        private void TryReconnect()
        {
            _reconnectAttempts++;

            if (_reconnectAttempts > maxReconnectAttempts)
            {
                _isReconnecting = false;
                UpdateStatus("Не удалось подключиться. Используйте кнопку Reconnect.");
                OnReconnectRequested?.Invoke();
                return;
            }

            Debug.Log($"[Network] Попытка реконнекта {_reconnectAttempts}/{maxReconnectAttempts}");
            UpdateStatus($"Реконнект... ({_reconnectAttempts}/{maxReconnectAttempts})");

            if (networkManager.IsListening || networkManager.IsConnectedClient)
            {
                if (!TryStopNetworkSession()) return;
            }

            ConnectToServer(_lastServerIp, _lastServerPort);
        }

        /// <summary>
        /// Ручной реконнект (по кнопке UI)
        /// </summary>
        public void Reconnect()
        {
            if (_lastServerIp == null)
            {
                UpdateStatus("Нет сохранённого сервера для реконнекта");
                return;
            }

            Debug.Log($"[Network] Ручной реконнект к {_lastServerIp}:{_lastServerPort}");
            UpdateStatus($"Подключение к {_lastServerIp}:{_lastServerPort}...");

            _isReconnecting = false;
            _reconnectAttempts = 0;

            // Просто Shutdown + reconnect
            if (networkManager.IsListening || networkManager.IsConnectedClient)
            {
                if (!TryStopNetworkSession()) return;
            }

            ConnectToServer(_lastServerIp, _lastServerPort);
        }

        public void StartHost()
        {
            Debug.Log("[NMC] StartHost() called");

            // Get NetworkManager
            if (networkManager == null)
            {
                networkManager = GetComponent<Unity.Netcode.NetworkManager>();
            }

            if (networkManager == null)
            {
                Debug.LogError("[NMC] NetworkManager component not found!");
                return;
            }

            Debug.Log($"[NMC] Using local NM: {networkManager}, IsListening: {networkManager.IsListening}");

            // Get or create UnityTransport on THIS GameObject
            var transport = GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
            if (transport == null)
            {
                Debug.Log("[NMC] Creating UnityTransport component");
                transport = gameObject.AddComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
            }

            // Configure transport connection data
            transport.SetConnectionData("127.0.0.1", serverPort);
            Debug.Log($"[NMC] Transport configured: {serverIp}:{serverPort}");

            // Check if already listening
            if (networkManager.IsListening)
            {
                Debug.LogWarning("[NMC] Already listening! Shutting down first...");
                if (!TryStopNetworkSession()) return;
            }

            if (!PrepareGlobalMotionStart(GlobalMotionStartRole.Host)) return;

            // Reset persistence BEFORE NGO spawns the new NetworkPlayer. Otherwise
            // the player can consume DataLoaded/RestoreCompleted from the previous host session.
            if (!HasGlobalSession) ProjectC.Core.ShipPosition.ShipPositionServer.Instance?.PrepareForServerStart();

            // Start host - NGO handles NetworkConfig internally
            Debug.Log("[NMC] Calling StartHost()...");
            if (!StartWithGlobalCleanup(networkManager.StartHost)) { UpdateStatus("Не удалось запустить Host"); return; }
            Debug.Log($"[NMC] StartHost() completed. IsHost={networkManager.IsHost}, IsServer={networkManager.IsServer}");
        }


        /// <summary>
        /// Запустить сервер (dedicated, без клиента)
        /// </summary>
        public void StartServer()
        {
            Debug.Log("[NMC] StartServer() called");

            // Get NetworkManager
            if (networkManager == null)
            {
                networkManager = GetComponent<Unity.Netcode.NetworkManager>();
            }

            if (networkManager == null)
            {
                Debug.LogError("[NMC] NetworkManager component not found!");
                return;
            }

            // Get or create UnityTransport
            var transport = GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
            if (transport == null)
            {
                Debug.Log("[NMC] Creating UnityTransport component");
                transport = gameObject.AddComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
            }

            // Configure transport - server listens on all interfaces
            transport.SetConnectionData("0.0.0.0", serverPort);
            Debug.Log($"[NMC] Transport configured for server: 0.0.0.0:{serverPort}");

            // Check if already listening
            if (networkManager.IsListening)
            {
                Debug.LogWarning("[NMC] Already listening! Shutting down first...");
                if (!TryStopNetworkSession()) return;
            }

            if (!PrepareGlobalMotionStart(GlobalMotionStartRole.Server)) return;

            // Reset persistence BEFORE NGO starts the new server session.
            if (!HasGlobalSession) ProjectC.Core.ShipPosition.ShipPositionServer.Instance?.PrepareForServerStart();

            // Start server - NGO handles NetworkConfig internally
            Debug.Log("[NMC] Calling StartServer()...");
            if (!StartWithGlobalCleanup(networkManager.StartServer)) { UpdateStatus("Не удалось запустить сервер"); return; }
            Debug.Log($"[NMC] StartServer() completed. IsServer={networkManager.IsServer}");
            UpdateStatus($"Сервер запущен на порту {serverPort}");
        }

        /// <summary>
        /// Подключиться к серверу как клиент
        /// </summary>
        public void ConnectToServer(string ipAddress = null, ushort port = 0)
        {
            StartCoroutine(ConnectToServerCoroutine(ipAddress, port));
        }

        private IEnumerator ConnectToServerCoroutine(string ipAddress = null, ushort port = 0)
        {
            string targetIp = string.IsNullOrEmpty(ipAddress) ? serverIp : ipAddress;
            ushort targetPort = port == 0 ? serverPort : port;

            // Save for reconnect
            _lastServerIp = targetIp;
            _lastServerPort = targetPort;
            _isReconnecting = false;
            _reconnectAttempts = 0;

            // If already listening, shutdown first
            if (networkManager.IsListening)
            {
                Debug.LogWarning("[NMC] Already listening! Shutting down before connect...");
                if (!TryStopNetworkSession()) yield break;
                yield return new WaitForSecondsRealtime(0.25f);
            }

            // Get or create UnityTransport
            var transport = GetComponent<UnityTransport>();
            if (transport == null)
            {
                Debug.LogWarning("[NMC] Creating UnityTransport for client");
                transport = gameObject.AddComponent<UnityTransport>();
            }

            // Configure transport with server address
            transport.SetConnectionData(targetIp, targetPort);
            Debug.Log($"[NMC] Client transport configured: {targetIp}:{targetPort}");

            if (!PrepareGlobalMotionStart(GlobalMotionStartRole.Client)) yield break;
            UpdateStatus($"Подключение к {targetIp}:{targetPort}...");

            try
            {
                Debug.Log("[NMC] Starting client...");
                if (!StartWithGlobalCleanup(networkManager.StartClient)) { UpdateStatus("Не удалось запустить клиент"); yield break; }
                Debug.Log($"[NMC] StartClient() completed. IsClient={networkManager.IsClient}, IsListening={networkManager.IsListening}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[NMC] Failed to start client: {ex.Message}");
                UpdateStatus("Ошибка подключения");
            }
        }

        /// <summary>
        /// Отключиться от сервера
        /// </summary>
        public void Disconnect()
        {
            if (networkManager.IsConnectedClient || networkManager.IsListening)
            {
                // Отменяем реконнект
                CancelInvoke(nameof(TryReconnect));
                _isReconnecting = false;
                _reconnectAttempts = 0;

                // NOTE (cleanup Phase 9, 2026-06-05): legacy _inventory.SaveToPrefs() убран —
                // v2 серверный инвентарь авторитативен, persistence = ответственность сервера.

                if (!TryStopNetworkSession()) return;
                UpdateStatus("Отключено");
            }
        }

                /// <summary>
        /// Корректно завершает текущую host/client сессию и возвращает UI в BootstrapScene.
        /// Не перезагружает BootstrapScene: это предотвращает дублирование DontDestroyOnLoad
        /// NetworkManagerController и сбрасывает ClientSceneLoader перед следующим StartHost.
        /// </summary>
        public void ShutdownForMainMenu(Action onComplete = null, Action<string> onBlocked = null)
        {
            CancelInvoke(nameof(TryReconnect));
            _isReconnecting = false;
            _reconnectAttempts = 0;
            StartCoroutine(ShutdownForMainMenuCoroutine(onComplete, false, onBlocked));
        }

        public void ShutdownForMainMenuWithoutGlobalCheckpoint(Action onComplete = null)
        {
            CancelInvoke(nameof(TryReconnect)); _isReconnecting = false; _reconnectAttempts = 0;
            StartCoroutine(ShutdownForMainMenuCoroutine(onComplete, true));
        }
private IEnumerator ShutdownForMainMenuCoroutine(Action onComplete, bool explicitAbandonGlobalCheckpoint = false, Action<string> onBlocked = null)
        {
            bool wasGlobal = HasGlobalSession || _lastSessionWasGlobal;
            if (networkManager != null && (networkManager.IsListening || networkManager.IsConnectedClient || (wasGlobal && networkManager.ShutdownInProgress)))
            {
                Debug.Log("[NMC] ShutdownForMainMenu: stopping network session");

                // Save while the host and player objects are still alive. NGO.Shutdown()
                // despawns the player before the next persistence tick can collect it.
                if (!wasGlobal)
                {
                    var shipPositionServer = ProjectC.Core.ShipPosition.ShipPositionServer.Instance;
                    if (shipPositionServer != null) shipPositionServer.SaveNow();
                }
                if (!TryStopNetworkSession(explicitAbandonGlobalCheckpoint))
                {
                    onBlocked?.Invoke(_lastGlobalStopError ?? "global_checkpoint_not_confirmed");
                    yield break;
                }

                // NGO завершает часть teardown в следующем кадре.
                yield return null;

                float timeout = 2f;
                while (networkManager.IsListening || networkManager.IsConnectedClient || (wasGlobal && networkManager.ShutdownInProgress))
                {
                    if (timeout <= 0f)
                    {
                        Debug.LogWarning("[NMC] ShutdownForMainMenu: timeout while waiting for NGO shutdown");
                        if (wasGlobal)
                        {
                            UpdateStatus("Завершение global-сессии ещё не подтверждено");
                            onBlocked?.Invoke("global_shutdown_not_completed");
                            yield break; // Never report successful return while a global teardown is still running.
                        }
                        break;
                    }

                    timeout -= Time.unscaledDeltaTime;
                    yield return null;
                }
            }

            var sceneLoader = ProjectC.World.Scene.ClientSceneLoader.Instance;
            if (!wasGlobal && sceneLoader != null)
            {
                bool resetComplete = false;
                sceneLoader.ResetForMainMenu(() => resetComplete = true);
                while (!resetComplete)
                    yield return null;
            }

            UpdateStatus("Отключено");
            onComplete?.Invoke();
        }

private void UpdateStatus(string status)
        {
            OnConnectionStatusChanged?.Invoke(status);
        }

        public bool IsServer => networkManager != null && networkManager.IsServer;
        public bool IsClient => networkManager != null && networkManager.IsClient;
        public bool IsHost => networkManager != null && networkManager.IsHost;
        public bool IsConnected => networkManager != null && networkManager.IsListening;
        public int ConnectedPlayers => networkManager != null ? networkManager.ConnectedClients.Count : 0;
    }
}
