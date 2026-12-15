// T-NS02: NpcShipController — scene-placed NetworkBehaviour на корне NPC-корабля.
// Pattern: ShipController (Player/ShipController.cs), DockStationController (Docking/Network/).
//
// Требует на корне GameObject:
//   - NetworkObject (auto-spawn через ScenePlacedObjectSpawner)
//   - ShipController (для EnterDocked/ExitDocked + ApplyServerInput)
//   - Rigidbody (RequireComponent у ShipController)
//
// Сервер-only:
//   - OnNetworkSpawn → EnableNpcPilot(true), NpcShipZoneRegistry.Register, NpcShipWorld.RegisterNpc
//   - OnNetworkDespawn → EnableNpcPilot(false), Unregister
//   - ApplyMovementInput, ServerTeleport, AntiGravityBoostAfterExitDocked
//
// Q3: NpcInstanceId = FNV1a64(stable economy key) | 0x8000_0000_0000_0000UL (sentinel bit) — T-ECON06:
// бюджет NPC привязан к стабильной идентичности корабля, а не к сетевому NetworkObjectId.
// Q8: anti-gravity boost на 5 сек после ExitDocked (см. docs/.../04_LIVING_BEHAVIOR.md §2.3)

using System.Collections;
using System.Collections.Generic; // T-NS-NAV11: цепочка точек маршрута
using ProjectC.Core.ShipPosition; // T-PERSIST: ShipPositionSaveData
using ProjectC.Docking.Stations;
using ProjectC.Docking.Zones;
using ProjectC.PeacefulShip.Core;
using ProjectC.PeacefulShip.Network;
using ProjectC.Player;
using ProjectC.Trade.Config; // MARKET-ID-REFACTOR: MarketConfigCollector.NormalizeLocationId
using ProjectC.Trade.Core; // T-CARGO-NPC-01 fix #5: TradeWorld.Instance post-check
using Unity.Netcode;
using UnityEngine;
using Unity.Profiling;

namespace ProjectC.PeacefulShip.Stations
{
    /// <summary>
    /// Scene-placed контроллер мирного NPC-корабля.
    /// Автоматически спавнится через ScenePlacedObjectSpawner (как DockStation).
    /// См. docs/NPC_others_peacfull/pc_ship/03_V2_ARCHITECTURE.md §2.5.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    [RequireComponent(typeof(ShipController))]
    public class NpcShipController : NetworkBehaviour
    {
        [Header("Schedule (SO)")]
        [Tooltip("NpcShipSchedule с маршрутами и параметрами Gaussian shaping. " +
                 "Создаётся через Assets > Create > ProjectC > PeacefulShip > NpcShipSchedule.")]
        [SerializeField] private NpcShipSchedule schedule;

        [Header("Identity (Q3)")]
        [Tooltip("Если 0 — генерируется автоматически: FNV1a64(ResolveEconomyKey корабля) | 0x8000...UL (T-ECON06). " +
                 "Для стабильности между scene reloads рекомендуется оставить 0.")]
        [SerializeField] private ulong npcInstanceId = 0;

        [Header("Movement (server-only)")]
        [Tooltip("Множитель тяги для NPC (обычно < 1.0 — NPC летит медленнее игрока).")]
        [Range(0.1f, 1.5f)] [SerializeField] private float npcThrustMult = 0.6f;

        [Tooltip("Множитель рыскания для NPC (более плавные повороты).")]
        [Range(0.1f, 1.5f)] [SerializeField] private float npcYawMult = 0.4f;

        [Tooltip("Дистанция до цели (м), при которой считаем что прибыли.")]
#pragma warning disable 0414  // used in T-NS03 via NpcShipWorld (future refactor — direct read)
        [Min(1f)] [SerializeField] private float npcArrivalToleranceMeters = 50f;
#pragma warning restore 0414

        // ── M3.2.N: Class-based speed profile with designer override ──
        // По умолчанию: эффективная скорость = ClassBaseSpeed × multiplier (множители ниже).
        // Если overrideClassSpeeds = true — дизайнер задаёт абсолютные значения напрямую,
        // игнорируя класс и множители. Позволяет создавать уникальные корабли.

        [Header("   Speed config")]
        [Tooltip("Вкл: использовать абсолютные значения ниже (игнорируя класс и множители).\nВыкл: авто из класса × множители.")]
        [SerializeField] private bool overrideClassSpeeds = false;

        [Header("   ── Multipliers (× class base) ──")]
        [Tooltip("Множитель скорости взлёта. База зависит от класса корабля.")]
        [Range(0.1f, 3f)] [SerializeField] private float liftSpeedMult = 1f;

        [Tooltip("Множитель крейсерской скорости. База зависит от класса корабля.")]
        [Range(0.1f, 3f)] [SerializeField] private float cruiseSpeedMult = 1f;

        [Tooltip("Множитель скорости подлёта. База зависит от класса корабля.")]
        [Range(0.1f, 3f)] [SerializeField] private float approachSpeedMult = 1f;

        [Tooltip("Множитель скорости поворота. База зависит от класса корабля.")]
        [Range(0.1f, 3f)] [SerializeField] private float maxYawRateMult = 1f;

        [Header("   ── Absolute override (если Override = true) ──")]
        [Tooltip("Скорость взлёта (м/с). Используется только при overrideClassSpeeds=true.")]
        [Min(0.1f)] [SerializeField] private float customLiftSpeed = 8f;

        [Tooltip("Крейсерская скорость (м/с). Используется только при overrideClassSpeeds=true.")]
        [Min(0.1f)] [SerializeField] private float customCruiseSpeed = 12f;

        [Tooltip("Скорость подлёта (м/с). Используется только при overrideClassSpeeds=true.")]
        [Min(0.1f)] [SerializeField] private float customApproachSpeed = 5f;

        [Tooltip("Скорость поворота (°/с). Используется только при overrideClassSpeeds=true.")]
        [Min(1f)] [SerializeField] private float customMaxYawRate = 45f;

        // ── Effective speeds (computed in OnNetworkSpawn) ──
        public float LiftSpeed { get; private set; }
        public float CruiseSpeed { get; private set; }
        public float ApproachSpeed { get; private set; }
        public float MaxYawRate { get; private set; }

        /// <summary>Базовые скорости по классу корабля (lift, cruise, approach, yaw).</summary>
        public static (float lift, float cruise, float approach, float yaw) GetClassBaseSpeeds(ShipFlightClass cls) => cls switch
        {
            ShipFlightClass.Light   => (10f, 18f, 7f,  60f),
            ShipFlightClass.Medium  => (8f,  12f, 5f,  45f),
            ShipFlightClass.Heavy   => (6f,  8f,  3f,  30f),
            ShipFlightClass.HeavyII => (5f,  6f,  2f,  20f),
            _ => (8f, 12f, 5f, 45f),
        };

        void ResolveClassSpeeds()
        {
            if (overrideClassSpeeds)
            {
                LiftSpeed     = customLiftSpeed;
                CruiseSpeed   = customCruiseSpeed;
                ApproachSpeed = customApproachSpeed;
                MaxYawRate    = customMaxYawRate;
            }
            else
            {
                var ship = Ship;
                var cls = ship != null ? ship.ShipFlightClass : ShipFlightClass.Medium;
                var (baseLift, baseCruise, baseApproach, baseYaw) = GetClassBaseSpeeds(cls);
                LiftSpeed     = baseLift     * liftSpeedMult;
                CruiseSpeed   = baseCruise   * cruiseSpeedMult;
                ApproachSpeed = baseApproach * approachSpeedMult;
                MaxYawRate    = baseYaw      * maxYawRateMult;
            }
        }

        [Header("Anti-gravity boost (Q8)")]
        [Tooltip("Длительность boost после ExitDocked (сек). 0 = отключить.")]
        [Min(0f)] [SerializeField] private float antiGravityBoostDuration = 5f;

        [Tooltip("Значение AntiGravity во время boost (1.0 = норма, 1.5 = полная компенсация).")]
        [Range(0f, 1.5f)] [SerializeField] private float antiGravityBoostValue = 1.5f;

        [Header("Debug")]
        [SerializeField] private bool debugMode = false;

        // === Public API ===
        public NpcShipSchedule Schedule => schedule;
        public ulong NpcInstanceId => npcInstanceId;

        // T-PERF10: компоненты корня неизменны, не ищем их заново в каждом NavTick.
        private ShipController _ship;
        private Rigidbody _rigidbody;
        public ShipController Ship => _ship != null ? _ship : (_ship = GetComponent<ShipController>());
        private Rigidbody Body => _rigidbody != null ? _rigidbody : (_rigidbody = GetComponent<Rigidbody>());

        // === Private ===
        private Coroutine _antiGravityRoutine;

        // === Lifecycle ===

        private void Awake()
        {
            if (schedule == null)
            {
                Debug.LogError($"[NpcShipController:{gameObject.name}] schedule is null! " +
                               "Назначь NpcShipSchedule SO в инспекторе.", this);
            }
        }

        // T-ECON06: FNV-1a 64 по UTF-8 байтам стабильного ключа (коллизия между ~23 кораблями пренебрежима).
        private static ulong ComputeStableNpcHash(string stableKey)
        {
            ulong hash = 14695981039346656037UL;
            if (!string.IsNullOrEmpty(stableKey))
            {
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(stableKey);
                for (int i = 0; i < bytes.Length; i++)
                {
                    hash ^= bytes[i];
                    hash *= 1099511628211UL;
                }
            }
            return hash;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            // Q3 + T-ECON06: sentinel id generation — если не задан вручную.
            // Кошелёк NPC ключуется от стабильного economy-ключа корабля (GUID инстанса сцены),
            // чтобы сдвиг NetworkObjectId при правке сцены не пересаживал бюджет на другой hull.
            if (npcInstanceId == 0)
            {
                string stableKey = Ship != null ? Ship.ResolveEconomyKey() : gameObject.name;
                npcInstanceId = ComputeStableNpcHash(stableKey) | 0x8000_0000_0000_0000UL;
                if (debugMode)
                    Debug.Log($"[NpcShipController:{gameObject.name}] Generated NpcInstanceId = {npcInstanceId} (stableKey='{stableKey}', NetworkObjectId={NetworkObjectId})");
            }

            // T-COMM-01: регистрируем в NpcShipZoneRegistry и на сервере, и на клиенте
            // для работы бортового радиосканера (ShipRadioScanner) без FindObjectsByType.
            NpcShipZoneRegistry.Register(this);

            if (!IsServer)
            {
                // Клиенты не нуждаются в логике NPC-pilot
                enabled = false;
                return;
            }

            // Q2: enable NPC-pilot на ShipController — теперь FixedUpdate применяет вход
            var ship = Ship;
            if (ship != null)
            {
                ship.EnableNpcPilot(true);
                // ENGINE-STATE: NPC всегда с включённым двигателем
                ship.SetEngineRunning(true);
            }

            // M3.2.N: resolve class-based speeds (LiftSpeed, CruiseSpeed, etc.)
            ResolveClassSpeeds();

            // T-NS-ALT01: рантайм-копии границ (сдвигаются при F8, см. ApplyRebaseTranslation).
            // T-NS-LOG02: спавн ПОСЛЕ ребейса (персистентная загрузка!) — инициализируем
            // сразу со сдвинутым базисом, иначе ProfileY clamp висит в редакторном кадре
            // до следующего сдвига. Базис: сериализованные значения + кумулятив сессии.
            _altFloor = altFloorY + ProjectC.World.FloatingOrigin.Network.GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset.y;
            _altCeil = altCeilY + ProjectC.World.FloatingOrigin.Network.GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset.y;

            // FIX: гарантируем что detectCollisions включён — иначе платформа не работает
            var rb = Body;
            if (rb != null)
            {
                rb.detectCollisions = true;
                if (debugMode) Debug.Log($"[NpcShipController:{gameObject.name}] detectCollisions forced to TRUE on spawn");
            }
            else
            {
                Debug.LogError($"[NpcShipController:{gameObject.name}] no ShipController on root!", this);
            }

            // Регистрация в локальном registry (нужно для DockingWorld.AssignPadForNpc)
            NpcShipZoneRegistry.Register(this);

            // Регистрация в server-side state machine (NpcShipWorld создаётся позже в T-NS03,
            // здесь только ленивая регистрация — OnNetworkSpawn может произойти раньше CreateAndInitialize)
            if (NpcShipWorld.Instance != null)
            {
                NpcShipWorld.Instance.RegisterNpc(npcInstanceId, ship, schedule);
            }

            if (debugMode)
                Debug.Log($"[NpcShipController:{gameObject.name}] OnNetworkSpawn — registered (id={npcInstanceId})");
        }

        public override void OnNetworkDespawn()
        {
            CancelRestoredRoute();
            NpcShipZoneRegistry.Unregister(this);
            base.OnNetworkDespawn();

            if (IsServer)
            {
                // Stop anti-gravity routine если запущена
                if (_antiGravityRoutine != null)
                {
                    StopCoroutine(_antiGravityRoutine);
                    _antiGravityRoutine = null;
                }

                // Q2: disable NPC-pilot
                var ship = Ship;
                if (ship != null)
                {
                    ship.EnableNpcPilot(false);
                    ship.AntiGravity = 1f; // restore default
                }

                // T-NS-WF10: не оставлять висячий слот теснины (экспайри 180 с есть,
                // но чистим сразу).
                NpcShipTrafficManager.Instance?.ReleaseWallSlot(npcInstanceId);

                if (NpcShipWorld.Instance != null)
                {
                    NpcShipWorld.Instance.UnregisterNpc(npcInstanceId);
                }

                if (debugMode)
                    Debug.Log($"[NpcShipController:{gameObject.name}] OnNetworkDespawn — unregistered");
            }
        }

        // === Movement API (server-only) ===

        /// <summary>
        /// Применить движение к ShipController через новый ApplyServerInput (T-NS01).
        /// Резерв/v2-хук (автопилот игрока): живой NavTick-путь использует прямой
        /// Rigidbody-контроль, а не этот метод (TickNpc удалён в T-NS-P2).
        /// </summary>
        public void ApplyMovementInput(float thrust, float yaw, float pitch, float vertical)
        {
            if (!IsServer) return;
            var ship = Ship;
            if (ship == null) return;
            ship.ApplyServerInput(
                thrust * npcThrustMult,
                yaw * npcYawMult,
                pitch * npcThrustMult,
                vertical * npcThrustMult
            );
        }

        /// <summary>
        /// Server-only snap к позиции (для финального позиционирования на pad).
        /// В M1 используется редко — обычно NPC долетает через ApplyMovementInput.
        /// </summary>
        public void ServerTeleport(Vector3 worldPos, Quaternion worldRot)
        {
            if (!IsServer) return;
            var rb = Body;
            if (rb != null)
            {
                rb.position = worldPos;
                rb.rotation = worldRot;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
        }

        /// <summary>
        /// Q8: Запускает anti-gravity boost на N сек.
        /// Вызывается после ExitDocked (Docked → Undocking → Departing).
        /// Предотвращает "падение" корабля пока NPC-pilot не подаст thrust.
        /// </summary>
        public void StartAntiGravityBoost()
        {
            if (!IsServer) return;
            if (antiGravityBoostDuration <= 0f) return;
            if (_antiGravityRoutine != null) StopCoroutine(_antiGravityRoutine);
            _antiGravityRoutine = StartCoroutine(AntiGravityBoostRoutine());
        }

        private IEnumerator AntiGravityBoostRoutine()
        {
            var ship = Ship;
            if (ship == null) yield break;

            float originalAntiGrav = ship.AntiGravity;
            ship.AntiGravity = antiGravityBoostValue;
            if (debugMode)
                Debug.Log($"[NpcShipController:{gameObject.name}] AntiGravity boost START ({antiGravityBoostDuration}s, value={antiGravityBoostValue})");

            yield return new WaitForSeconds(antiGravityBoostDuration);

            // Restore только если корабль ещё под NPC-pilot (не перехвачен игроком)
            if (ship != null && NpcShipZoneRegistry.Get(npcInstanceId) == this)
            {
                ship.AntiGravity = originalAntiGrav;
                if (debugMode)
                    Debug.Log($"[NpcShipController:{gameObject.name}] AntiGravity boost END (restored to {originalAntiGrav})");
            }

            _antiGravityRoutine = null;
        }


        // === M3.2: NavTick — прямой Rigidbody control (минуя ShipController.ApplyServerInput) ===
        // Корневая причина переделки: ApplyServerInput -> SmoothDamp -> AddTorque(ForceMode.Force)
        // с mass=2000, inertiaTensor~50000 даёт angular accel ~0.02°/с² → NPC не вращаются.
        // Решение: MoveRotation (прямое вращение за кадр) + linearVelocity assignment.

        public NavMode CurrentMode { get; private set; } = NavMode.Docked;
        public float LiftStartY { get; set; }
        public Vector3 CruiseTargetPos { get; set; }
        public float DwellTime = 5f;      // s — время на паде перед стартом (5s для теста, потом route.dwellTimeSec)
        public float DockedSinceTime { get; private set; } = -1000f;
        private bool _scheduleAdvancedAfterDock = true; // true = первый Docked не двигаем schedule
        public string AssignedPadId { get; set; }
        public bool useNewNavTick = true;
        // T-CARGO-NPC-01: флаг одноразового выполнения dwell-trade (unload+load) за docking.
        // Сбрасывается в false при lift (см. NavTick Docked-блок).
        private bool _cargoTradeDone = true;

        // T-PERSIST: internal getters для ShipPositionServer
        internal bool ScheduleAdvancedAfterDock => _scheduleAdvancedAfterDock;
        internal bool CargoTradeDone => _cargoTradeDone;

        // === Control authority (handoff): игрок vs NPC-автопилот (см. 08_CONTROL_AUTHORITY_AND_PHYSICS.md) ===
        public enum ControlAuthority : byte { None, NpcAutopilot, HumanPilot }
        private bool _playerControlled;
        /// <summary>true, пока управление у живого пилота (NavTick уступает силовому конвейеру).</summary>
        public bool IsPlayerControlled => _playerControlled;
        /// <summary>Кто сейчас управляет кораблём.</summary>
        public ControlAuthority Authority
        {
            get
            {
                var ship = Ship;
                return (ship != null && ship.PilotCount > 0) ? ControlAuthority.HumanPilot : ControlAuthority.NpcAutopilot;
            }
        }

        // === T-NS-AV02: ship-to-ship proximity avoidance (07_SHIP_PROXIMITY_AVOIDANCE.md) ===
        [Header("Ship avoidance maneuver (server-only)")]
        [Tooltip("Скорость расхождения от соседа (м/с).")]
        [SerializeField] private float avoidSeparateSpeed = 8f;
        [Tooltip("Длительность фазы расхождения (с).")]
        [SerializeField] private float avoidSeparateTime = 1.5f;
        [Tooltip("Пауза после расхождения (с).")]
        [SerializeField] private float avoidStopTime = 0.7f;
        [Tooltip("Скорость отъезда (м/с).")]
        [SerializeField] private float avoidBackOffSpeed = 5f;
        [Tooltip("Длительность отъезда (с).")]
        [SerializeField] private float avoidBackOffTime = 1.0f;
        [Tooltip("Предохранитель: максимум времени в манёвре (с).")]
        [SerializeField] private float avoidTimeout = 8f;
        // T-NS-WF04: раздельный кулдаун (лог показал 20/21 выходов по таймауту —
        // чистого расхождения в куче не бывает, короткий кулдаун даёт пинг-понг).
        [Tooltip("Пауза после выхода по ТАЙМАУТУ (с): корабль уходит прямо из кучи. Длиннее обычного.")]
        [Min(0f)] [SerializeField] private float avoidTimeoutCooldownSec = 9f;
        // T-NS-WF04b: escape вдоль стены (манёвр из WallFollow сохраняет прогресс
        // вдоль склона вместо отскока назад в кучу).
        [Tooltip("Вес касательной стены в escape-векторе, если Avoiding вызван из WallFollow (0=только away).")]
        [Range(0f, 1f)] [SerializeField] private float avoidWallBlend = 0.6f;

        // T-NS-AVOID4: разрыв петли Avoiding↔Cruising + эскалация
        [Header("Avoidance loop-breaker (server-only)")]
        [Tooltip("Пауза после выхода из манёвра (с): новые конфликты игнорируются, корабль летит прямо.")]
        [Min(0f)] [SerializeField] private float avoidCooldownSec = 2.5f;
        [Tooltip("Сколько входов в avoidance подряд (внутри окна ниже) терпим, прежде чем уйти вверх.")]
        [Min(2)] [SerializeField] private int avoidEscalateAfter = 3;
        [Tooltip("Окно (с): входы в avoidance чаще этого считаются одной серией затора.")]
        [Min(1f)] [SerializeField] private float avoidEscalationWindowSec = 10f;

        [Tooltip("Интервал поиска конфликтов, с. Фазы NPC разнесены, чтобы не собирать все проверки в один FixedUpdate.")]
        [Min(0.02f)] [SerializeField] private float avoidanceCheckInterval = 0.1f;
        [Tooltip("Горизонт прогноза сближения (с). Ноль отключает упреждающий манёвр.")]
        [Range(0f, 15f)] [SerializeField] private float trafficLookAheadSec = 8f;
        // T-NS-DEPART6: фиксация traffic-манёвра + slew команды скорости.
        // Без коммита оптимум дискретной сетки (±25/55/85°) прыгает каждый сэмпл (0.1 с) —
        // нос корабля не успевает за сменой команды («змейка»).
        [Tooltip("T-NS-DEPART6: сколько секунд удерживаем выбранный traffic-курс/скорость (0 = пересчёт каждый сэмпл, как раньше).")]
        [Min(0f)] [SerializeField] private float trafficCommitSec = 2f;
        [Tooltip("T-NS-DEPART6: макс. изменение горизонтальной скорости (м/с²); 0 = мгновенная команда, как раньше.")]
        [Min(0f)] [SerializeField] private float trafficVelocitySlew = 12f;
        private bool _trafficSampleDue;
        private float _trafficTurn;
        private float _trafficScale = 1f;
        private float _trafficCommitUntil;
        private Vector3 _trafficIntent;

        private float _avoidCooldownUntil;
        private float _nextAvoidanceCheckAt;
        private int _avoidCycles;
        private float _lastAvoidResumeAt = -1000f;

        // T-NS-BZ07: raycast escape corridor — поиск выхода из Π-доков
        [Header("Escape corridor (raycast)")]
        [Tooltip("Количество лучей для поиска выхода из тесного пространства.")]
        [Range(4, 36)] [SerializeField] private int avoidEscapeRays = 16;
        [Tooltip("Максимальная дистанция луча (м).")]
        [Min(10f)] [SerializeField] private float avoidEscapeMaxDist = 200f;
        [Tooltip("Вес направления выхода: 0 = только away, 1 = только escape.")]
        [Range(0f, 1f)] [SerializeField] private float avoidEscapeBlend = 0.6f;

        private enum AvoidPhase : byte { Separate, Stop, BackOff }
        private AvoidPhase _avoidPhase;
        private float _avoidPhaseEnteredAt;
        private float _avoidStartedAt;
        private NavMode _resumeMode = NavMode.Cruising;
        private NpcShipController _avoidOther;
        private NpcProximityZoneBuilds _avoidBuild;
        private Vector3 _avoidFromPos;
        // T-NS-WF04b: запомненная касательная стены на входе в Avoiding из WallFollow
        // (направление, не позиция — FO-хук не нужен).
        private Vector3 _avoidWallDir;
        private bool _avoidHasWallDir;
        private Vector3 _escapeDir; // T-NS-BZ07: raycast-computed escape direction
        private static readonly float[] SeparationAngles = { 0f, 40f, -40f, 75f, -75f, 90f, -90f };
        private Vector3 _separationVelocity;
        private float _nextSeparationAt;

        // PAD-ASSIGN-THROTTLE: не долбим диспетчер каждый FixedUpdate
        private float _lastPadAssignAttemptTime = float.MinValue;
        private const float PAD_ASSIGN_RETRY_SEC = 3f;
        // T-NS-PADS1: последняя дистанция до пада в Berthing (для progress-refresh окна посадки)
        private float _lastBerthDist = float.MaxValue;

        // === T-NS-BERTH2: Berthing watchdog + holding-точка (без новых NavMode) ===
        [Header("Berthing watchdog (server-only)")]
        [Tooltip("Сколько секунд без сближения с падом терпим, прежде чем прервать заход.")]
        [Min(1f)] [SerializeField] private float berthWatchdogSec = 20f;
        [Tooltip("Минимальное сближение (м), которое считается прогрессом захода.")]
        [Min(0.1f)] [SerializeField] private float berthMinProgressMeters = 2f;
        [Tooltip("Сколько прерванных заходов подряд терпим, прежде чем уйти на другую станцию.")]
        [Min(1)] [SerializeField] private int berthMaxAttempts = 3;
        [Tooltip("Относительный набор высоты (м) при прерывании захода перед повторной попыткой.")]
        [Min(5f)] [SerializeField] private float abortClimbMeters = 60f;
        [Tooltip("Высота holding-зависания над станцией (м над station.position.y), пока нет пада.")]
        [Min(10f)] [SerializeField] private float holdClearanceMeters = 60f;
        [Tooltip("Сколько неудачных запросов пада подряд терпим в holding, прежде чем уйти. 3 с/попытка.")]
        [Min(1)] [SerializeField] private int holdingMaxRetries = 20;

        // === T-NS-CORRIDOR6: Berthing-коридор (заход сверху, без новых NavMode) ===
        [Header("Berthing corridor (server-only)")]
        [Tooltip("Высота overhead-ворот над падом (м). Подход идёт к точке pad + clearance, " +
                 "спуск — строго вертикально. Одно семейство с holding/departure (60 м).")]
        [Min(10f)] [SerializeField] private float overheadClearanceMeters = 60f;
        [Tooltip("Радиус «трубы» (м): внутри него по горизонтали — вертикальный спуск на пад.")]
        [Min(5f)] [SerializeField] private float corridorRadiusMeters = 25f;
        [Tooltip("Допуск ворот (м): считаем что на высоте overhead, если |dy| меньше.")]
        [Min(1f)] [SerializeField] private float corridorGateToleranceMeters = 5f;
        [Tooltip("Макс. горизонтальная коррекция (м/с) при вертикальном спуске — держит «трубу».")]
        [Min(0.5f)] [SerializeField] private float descendLateralCap = 2f;
        // T-NS-DOCK01: зонд в Overhead — ранний go-around вместо 20 с гринда в стену.
        // Лидар в Descend выключен (труба вертикальна), в Overhead — только детект.
        [Tooltip("ВКЛ: в Overhead проверять прямую до ворот зондом и уходить на go-around сразу.")]
        [SerializeField] private bool berthOverheadProbe = true;
        [Tooltip("Дистанция зонда в Overhead (м): стена ближе — прерываем заход сразу.")]
        [Min(20f)] [SerializeField] private float berthOverheadProbeDist = 120f;
        private float _berthProbeNextAt;

        // Подфаза захода — приватная, наружу виден только NavMode.Berthing:
        // IsAvoidable/RestoreFromSave/переключатель режимов не трогаем.
        // После загрузки сейва — всегда Overhead (сверху безопасно). F8-безопасно (enum).
        private enum BerthPhase : byte { Overhead, Descend }
        private BerthPhase _berthPhase = BerthPhase.Overhead;

        // === T-NS-DEPART3: Departure-Chimney — уход от города вверх ===
        [Header("Departure chimney (server-only)")]
        [Tooltip("Относительный набор высоты над падом (м) перед уходом в Cruising. " +
                 "Замена хардкода +5 м: корабль выходит из «чаши» порта вертикально, " +
                 "где по замеру R11 300 м+ свободного неба, и только потом летит горизонтально.")]
        [Min(5f)] [SerializeField] private float departClimbMeters = 60f;
        // T-NS-LOG02g: chimney без watchdog — пад под козырьком = вечный набор
        // в потолок (лог 172716, 0009: 5 мин в Lifting, y const). Набора нет дольше
        // окна → прерываем chimney и уходим divert (низом разберутся probe/стена).
        [Tooltip("Сколько секунд без набора высоты терпим в chimney → divert.")]
        [Min(10f)] [SerializeField] private float liftStuckSec = 40f;
        [Tooltip("Мин. набор высоты (м), который считается прогрессом chimney.")]
        [Min(2f)] [SerializeField] private float liftStuckMin = 10f;
        private float _liftProgY;
        private float _liftProgAt; // 0 = не armed
        // T-NS-DEPART4: адаптивный chimney + удержание ориентации на взлёте.
        [Tooltip("T-NS-DEPART4: запас (м) над крышами соседей при расчёте высоты chimney.")]
        [Min(0f)] [SerializeField] private float departClearanceMargin = 20f;
        [Tooltip("T-NS-DEPART4: потолок адаптивного chimney (м над падом).")]
        [Min(5f)] [SerializeField] private float departClimbMaxMeters = 250f;
        [Tooltip("T-NS-DEPART4: скорость выравнивания тангажа/крена на взлёте (°/с). " +
                 "Гасит накопленный от контактов наклон (хвост вверх / нос вниз).")]
        [Min(1f)] [SerializeField] private float liftLevelRateDeg = 60f;
        [Tooltip("T-NS-DEPART4: макс. скорость возврата по XZ в колодец над падом (м/с).")]
        [Min(0f)] [SerializeField] private float liftHoldXZSpeed = 2f;
        private float _liftClimb; // относительный (от LiftStartY), 0 = departClimbMeters
        private static readonly List<NpcShipController> _departNeighborScratch = new List<NpcShipController>(16);

        // Состояние watchdog/holding — всё относительное (дистанции, таймеры, счётчики),
        // мировых Vector3 не храним: FO-хук не нужен, F8 не роняет заход.
        private float _berthNoProgressSince;
        private int _berthAttempts;
        private int _holdingRetries;
        private float _abortClimbRemaining; // м, >0 = идёт аварийный набор высоты

        // === T-NS-WF01: Terrain wall-follow — латеральный обход гор/скал (server-only) ===
        // Лор: пики ОБЛЕТАЮТ вокруг, не перелетают. Вертикаль в обходе заморожена
        // на высоте входа; возврат к профилю — пологой глиссадой (returnVerticalCap).
        // См. docs/NPC_others_peacfull/npc_ship/12_TERRAIN_WALLFOLLOW_NAV.md.
        [Header("Wall-follow terrain avoidance (server-only)")]
        [Tooltip("Радиус forward-SphereCast (м) — примерно полугабарит корпуса.")]
        [Min(1f)] [SerializeField] private float wallProbeRadius = 12f;
        [Tooltip("Дальность зонда: CruiseSpeed × это время (с).")]
        [Min(1f)] [SerializeField] private float wallLookAheadSec = 8f;
        [Tooltip("Мин. дальность зонда (м).")]
        [Min(10f)] [SerializeField] private float wallLookAheadMin = 150f;
        [Tooltip("Макс. дальность зонда (м).")]
        [Min(50f)] [SerializeField] private float wallLookAheadMax = 600f;
        [Tooltip("Держать склон на этом боковом отступе (м).")]
        [Min(5f)] [SerializeField] private float wallClearance = 40f;
        [Tooltip("Интервал проб зонда/LOS (с). Stagger по NpcInstanceId — задел на 200+.")]
        [Min(0.05f)] [SerializeField] private float wallProbeIntervalSec = 0.2f;
        [Tooltip("Предохранитель: максимум времени в обходе (с) → divert.")]
        [Min(10f)] [SerializeField] private float wallTimeoutSec = 120f;
        [Tooltip("Сколько секунд без смещения терпим (притирание к склону) → divert.")]
        [Min(3f)] [SerializeField] private float wallNoProgressSec = 15f;
        [Tooltip("Мин. смещение (м), которое считается прогрессом обхода.")]
        [Min(1f)] [SerializeField] private float wallMinProgressMeters = 5f;
        [Tooltip("Макс. вертикальная скорость возврата к профилю после LOS (м/с).")]
        [Min(0.5f)] [SerializeField] private float returnVerticalCap = 2f;
        // T-NS-DEPART9: набор высоты к профилю маршрута — отдельный, быстрый кап.
        // Раньше набор шёл тем же returnVerticalCap=2: эшелон +450 м — 225 с ползка,
        // а горизонталь схлопывалась (направление бралось из 3D-нормы) — «змейка вверх».
        [Tooltip("T-NS-DEPART9: скорость набора высоты к профилю маршрута (м/с); снижение — returnVerticalCap.")]
        [Min(0.5f)] [SerializeField] private float cruiseClimbCap = 8f;
        private int _wpHoldLoggedIdx = -1; // T-NS-DEPART9: одноразовый лог hold над точкой
        [Tooltip("Хит ближе этого к цели (м) — геометрия станции, не стена (LOS чист).")]
        [Min(10f)] [SerializeField] private float wallArriveMargin = 100f;
        // T-NS-WF01b: антидребезг на кромке скалы (лево-право-стояние носом).
        [Tooltip("Подряд забитых проб для входа в обход (скользящий зацеп кромки не триггерит).")]
        [Min(1)] [SerializeField] private int wallEnterStrikes = 2;
        [Tooltip("Подряд чистых LOS для выхода (мерцание кромки не выпускает).")]
        [Min(1)] [SerializeField] private int wallExitStrikes = 3;
        // T-NS-WF08: wallForwardClearStrikes удалён — курсом рулит скоринг лидара.
        [Tooltip("Пауза после выхода из обхода: летим прямо, зонд молчит (с).")]
        [Min(0f)] [SerializeField] private float wallResumeCooldownSec = 5f;
        // T-NS-WF05: cruise-stuck — корабль втёрся в склон (зонд изнутри корпуса
        // слеп: SphereCast не видит перекрывающий коллайдер) и давит в Cruising вечно.
        [Tooltip("Мин. смещение (м), которое считается прогрессом круиза.")]
        [Min(1f)] [SerializeField] private float cruiseStuckDist = 10f;
        [Tooltip("Сколько секунд без прогресса терпим вдали от цели → recovery.")]
        [Min(3f)] [SerializeField] private float cruiseStuckSec = 10f;
        [Tooltip("Длительность recovery-отката назад+вбок (с).")]
        [Min(1f)] [SerializeField] private float cruiseRecoverSec = 3f;
        [Tooltip("Скорость отката (м/с).")]
        [Min(1f)] [SerializeField] private float cruiseRecoverSpeed = 6f;
        [Tooltip("Сколько recovery подряд терпим, прежде чем уйти на другую станцию.")]
        [Min(1)] [SerializeField] private int cruiseMaxRecoveries = 2;
        // T-NS-LOG02: contour-grind — корабль ДВИЖЕТСЯ (displacement-watchdog молчит),
        // но к цели не приближается (лог 233351: 0010 +182 м за 130 с, 002B +51 м —
        // огибают склон по горизонтали к слепой точке, advance по 3D не сходится).
        [Tooltip("Мин. скорость сближения с целью (м/с): ползём медленнее — контурный гринд.")]
        [Min(0.1f)] [SerializeField] private float cruiseGoalCloseMin = 1f;
        [Tooltip("Сколько секунд гринда терпим → replan с места, потом scatter/divert.")]
        [Min(10f)] [SerializeField] private float cruiseGoalStuckSec = 45f;
        [Tooltip("Сколько медленных replan подряд терпим за leg, потом scatter/divert.")]
        [Min(1)] [SerializeField] private int cruiseGoalMaxReplans = 2;
        // T-NS-WF06a: min-dwell обхода (фликер Гиганта: вход-выход за 0.6 с ×10/мин —
        // толстый SphereCast цепляет кромку, тонкий LOS-луч чист).
        [Tooltip("Мин. время в обходе (с): LOS-выход раньше игнорируется.")]
        [Min(0f)] [SerializeField] private float wallMinDwellSec = 2.5f;
        // === T-NS-WF08: «лидар» вместо бампера — веер лучей + VFH-скоринг ===
        // Один forward-луч = робот-пылесос без лидара: тыкается в кромку и дёргается.
        // Веер видит склон заранее и ведёт через просветы, а не бьётся в лоб.
        [Header("Lidar terrain sensing (server-only)")]
        [Tooltip("Полуширина веера (град): лучи 0, ±step … ±half.")]
        [Range(15f, 90f)] [SerializeField] private float lidarHalfAngle = 60f;
        [Tooltip("Шаг веера (град).")]
        [Range(5f, 30f)] [SerializeField] private float lidarStepDeg = 15f;
        [Tooltip("Вес клиренса в скоринге (0..1), остальное — держание курса к цели.")]
        [Range(0f, 1f)] [SerializeField] private float lidarClearWeight = 0.7f;
        [Tooltip("Вес инерции курса (0..1): держит сторону обхода, анти-флип.")]
        [Range(0f, 1f)] [SerializeField] private float lidarKeepWeight = 0.5f;
        // T-NS-DEPART7: команда лидара не прыгает через весь веер за один скан (0.2 с) —
        // при двух просветах лучший сектор флипал, и нос каждый скан целился в новую сторону.
        [Tooltip("T-NS-DEPART7: макс. доворот команды обхода за один скан лидара (град); 0 = мгновенный курс, как раньше.")]
        [Range(0f, 90f)] [SerializeField] private float wallCourseMaxTurnPerScanDeg = 12f;
        // T-NS-DEPART8: замок стороны обхода. Лимит доворота (DEPART7) не убирал флип команды
        // между сторонами: keep-член слабее клиренса, нос отставал → alignScale резал скорость («ползёт»).
        [Tooltip("T-NS-DEPART8: штраф секторов противоположной стороны обхода (0 = без замка, как раньше).")]
        [Range(0f, 3f)] [SerializeField] private float wallSideLockPenalty = 1.2f;
        // T-NS-DEPART10: курс лидара не перевыбирается каждый скан, если текущий ещё безопасен
        // и лучший вариант не лучше на этот margin (доля клиренса). 0 = перевыбор как раньше.
        [Tooltip("T-NS-DEPART10: запас (доля клиренса) в пользу текущего курса обхода; 0 = перевыбор каждый скан.")]
        [Range(0f, 1f)] [SerializeField] private float wallCourseKeepMargin = 0.25f;
        private int _wallSideSign; // T-NS-DEPART8: +1 starboard от курса к цели, −1 port, 0 нет замка
        [Tooltip("Бок вплотную (м): немедленный вход в обход (зацеп кромки).")]
        [Min(10f)] [SerializeField] private float lidarSideTrigger = 80f;
        // T-NS-WF12: слепота вниз — горизонтальные лучи идут по касательной над
        // восходящим склоном, корпус скребёт ниже линии лучей (Берег: Y→0, dist стоит).
        [Tooltip("Наклон нижнего луча (град вниз): видит склон/землю впереди-снизу.")]
        [Range(5f, 60f)] [SerializeField] private float lidarDownPitchDeg = 25f;
        [Tooltip("Крит. дистанция нижнего луча (м): ниже — аварийный набор (не в скалу же).")]
        [Min(10f)] [SerializeField] private float downCriticalDist = 60f;
        // T-NS-WF14: нижний луч входит отдельно (ближе, чем боковой): земля далеко
        // внизу — не повод для обхода (фликер Странника), земля вплотную — повод.
        [Tooltip("Триггер входа нижнего луча (м): должен быть < lidarSideTrigger.")]
        [Min(5f)] [SerializeField] private float lidarDownTrigger = 40f;
        private float _downClear = float.MaxValue; // между тактами скана
        // === T-NS-WF09: жадный вход + гриндеры (лог 000043) ===
        // Входов 44/76с: центр цепляет дальние скалы на краю lookahead → эпизоды
        // ровно min-dwell. Вход по центру — только внутренняя половина.
        [Tooltip("Доля lookahead: центр считается забитым только внутри неё (0..1).")]
        [Range(0.1f, 1f)] [SerializeField] private float lidarCenterFraction = 0.35f;
        // === T-NS-WF10: слот теснины — только один обход в радиусе (server-only) ===
        [Header("Wall slot (server-only)")]
        [Tooltip("Радиус слота: чужой обход ближе — висим в hover-wait, не лезем в кучу.")]
        [Min(50f)] [SerializeField] private float wallSlotRadius = 300f;
        [Tooltip("Сколько ждём слот в hover (с), потом divert.")]
        [Min(10f)] [SerializeField] private float wallWaitTimeoutSec = 60f;
        private float _wallWaitStartedAt; // 0 = не ждём
        // T-NS-WF10b: анти-фликер ожидания (спам wall-slot-wait): «чисто» засчитываем
        // только серией, иначе дребезг 0/2 на границе слота.
        private int _wallWaitClearStrikes;
        // === T-NS-NAV12a: scatter-jailbreak — выход из кучу (server-only) ===
        // Первый stuck-диагноз за leg (клин/гриндер) — не divert, а радиальный
        // разлёт с чистого места; второй — divert. Счётчик живёт один leg.
        [Header("Scatter jailbreak (server-only)")]
        [Tooltip("Скорость разлёта (м/с).")]
        [Min(1f)] [SerializeField] private float scatterSpeed = 10f;
        [Tooltip("Длительность разлёта (с): дистанция ≈ speed × sec.")]
        [Min(3f)] [SerializeField] private float scatterSec = 12f;
        private float _scatterUntil; // 0 = не разлетаемся
        private Vector3 _scatterDir;
        private int _legStuckCount; // stuck-диагнозов за текущий leg
        // Жук 42 с / Летучий 59 с в обходе без LOS: displacement-watchdog их не ловит
        // (ёрзают ±5 м). Ловит прогресс к ЦЕЛИ с момента входа.
        [Tooltip("Сколько секунд в обходе ждём приближения к цели → divert.")]
        [Min(10f)] [SerializeField] private float wallProgressSec = 35f;
        [Tooltip("Мин. приближение к цели за wallProgressSec (м), иначе divert.")]
        [Min(10f)] [SerializeField] private float wallProgressMin = 100f;
        [Tooltip("Слои препятствий для зонда (террейн, скалы, город). Триггеры игнорятся всегда.")]
        [SerializeField] private LayerMask wallObstacleMask = -1;

        // T-PERF43: эффективная маска зонда. Сериализованный -1 («все слои», стоит во всех
        // префабах кораблей) на практике тянет лишних кандидатов broadphase: 13 131 коллайдер
        // дверных створок (PRIMUM_DOORS) в WorldScene_0_0 и коллайдеры палуб (ShipDeck, 6) —
        // это не стены для кораблей. Явная маска в префабе уважается как есть.
        // T-PERF53: + PRIMUM (8, дома): лидар по домам не работает — на маршруте их заменяют
        // HLOD-боксы (AvoidCityBlocks), на посадке/взлёте дома игнорируются по дизайну.
        // Террейн/скалы (Default) лидар видит как раньше.
        private const int WallProbeIgnoredLayers =
            (1 << ProjectC.World.DoorVisibilityBudget.DoorLayer) | (1 << 6) | (1 << 8); // 6 = ShipDeck, 8 = PRIMUM
        private int EffectiveWallMask
            => wallObstacleMask.value == -1 ? ~WallProbeIgnoredLayers : wallObstacleMask.value;

        // === T-NS-WF06b: эшелоны круиза — вертикальная развязка стаи (server-only) ===
        // Высота круиза = профиль + (id % N) × step, зажато в активный коридор.
        // Коридор святой: эшелон внутри min/max, не над ними. F8-безопасно (offset).
        // См. docs/NPC_others_peacfull/npc_ship/13_NAV_COORDINATOR_RESEARCH.md §3B.
        // T-NS-COORD01: дефолты ВКЛ по данным лога (стая — доминанта 2/3 прерываний).
        // Внимание: у scene-инстансов сериализовано старое false — выставить руками или Reset.
        [Header("Cruise echelons (server-only)")]
        [Tooltip("ВКЛ: эшелон высоты круиза по NpcInstanceId внутри активного коридора.")]
        [SerializeField] private bool useEchelons = true;
        // T-NS-WF07: шаг 150 м (было 15): лог показал max разнос 45 м при радиусах
        // avoidance 90–180 м — эшелоны не развязывали (3 корабля на ech=45 в шаре 200 м).
        // Коридор 1200–4450 — места хватает (4 × 150 = 600 м).
        [Tooltip("Шаг эшелона (м): должен превышать типичный avoidanceRadius (90-180).")]
        [Min(1f)] [SerializeField] private float echelonStep = 150f;
        [Tooltip("Число эшелонов (id % N).")]
        [Min(1)] [SerializeField] private int echelonCount = 4;
        [Tooltip("Запас эшелона от границ коридора (м).")]
        [Min(0f)] [SerializeField] private float echelonCorridorMargin = 50f;
        private float _echelonOffset;

        // Состояние обхода — F8-безопасно: таймеры/азимут, мировых Vector3 нет.
        // Высота входа (_wallEntryY) и CruiseTargetPos сдвигаются через ApplyRebaseTranslation.
        // T-NS-WF08: сторону держит keep-член скоринга лидара (rule-of-side удалён).
        private float _wallEntryY;
        private float _wallStartedAt;
        private float _wallTurnAccum; // накопленный разворот азимута на цель (петля 360° → divert)
        private float _wallLastBearing;
        private Vector3 _wallLastPos;
        private float _wallLastProgressAt;
        private float _wallProbeNextAt;
        // T-PERF17: медленный зонд промежуточной точки и кэш компонента зоны связи.
        private float _wpApproachProbeNextAt;
        private bool _wpApproachBlocked;
        private string _commZoneLocationId;
        private OuterCommZone _commZone;
        // T-PERF21: proximity к станции не требует lookup на каждом physics-тике.
        private float _nextCommZoneCheckAt;
        // T-PERF22: медленные cruise-watchdog также работают на 5 Гц с фазовым разносом.
        private float _nextCruiseWatchdogCheckAt;
        private float _wallCooldownUntil;
        // T-NS-WF18: мин. клиренс с прошлого скана (для скорости по просвету).
        private float _wallCourseClear = float.MaxValue;
        // T-NS-WF17: retreat из вогнутой ловушки (server-only, относительное — F8-safe).
        [Tooltip("Разворот азимута в обходе (град), при котором без приближения — ловушка, идём назад.")]
        [Min(90f)] [SerializeField] private float wallRetreatTurnDeg = 180f;
        [Tooltip("Длительность retreat-полёта назад по входу (с).")]
        [Min(3f)] [SerializeField] private float wallRetreatSec = 8f;
        private Vector3 _wallEntryDir;
        private Vector3 _retreatDir;
        private float _retreatUntil; // 0 = не отходим
        // T-NS-WF09: дистанция до цели на входе (прогресс-watchdog, относительна — F8-безопасно).
        private float _wallEntryDist;
        // T-NS-WF01b: состояние антидребезга (сброс — новый leg/divert).
        private int _wallBlockStrikes;
        private int _wallLosStrikes;
        private float _logBeatNextAt; // T-NS-LOG01: следующий heartbeat в глобальный лог
        // T-NS-WF05: состояние cruise-stuck (только относительные данные — F8-безопасно).
        private Vector3 _cruiseLastPos;
        private Vector3 _recoverStartPos; // T-NS-WF11: откуда начался recovery
        private bool _recoverArmed; // T-NS-WF11: ждём конца recovery для зачёта
        private float _cruiseLastProgressAt;
        private float _cruiseRecoverUntil;
        private Vector3 _cruiseRecoverDir;
        private int _cruiseRecoveries;
        // T-NS-LOG02: окно замера сближения с NavGoal (contour-grind).
        private float _goalProgDist;
        private float _goalProgAt; // 0 = не armed
        private int _goalProgIdx = -1;
        private int _goalSlowReplans;
        private bool _graphParityFlip; // T-NS-LOG02d: зеркало развода графа после slow-replan

        // === T-NS-GATE04: процедурные ворота городов (kill-switch useCityGates) ===
        // Выключено = старое поведение бит-в-бит. Код gates — отдельная область внизу,
        // одна точка входа из TickCruise. Удаление тикета = удалить область + 1 if.
        // === T-NS-WF06c: departure spacing — разнос вылетов пачкой (server-only) ===
        [Header("Departure spacing (server-only)")]
        [Tooltip("ВКЛ: ждать свободного взлёта у своей станции (не более одного Lifting рядом).")]
        [SerializeField] private bool useDepartureSpacing = true;
        [Tooltip("Радиус мьютекса взлёта от позиции корабля в доке (м).")]
        [Min(50f)] [SerializeField] private float departureMutexRadius = 300f;
        private float _departWaitNextAt;
        // T-PERF64 (C1/C8): децимация далёких кораблей и опрос дока не чаще 2 Гц.
        private int _farTickSkip;
        private float _farAccumDt;
        private float _nextDockPollAt;
        // T-NS-DEPART4: очередь вылетов + удержание слота до выхода из дока
        // (дока 20_DEPARTURE_COORDINATION.md). Мьютекс WF06c ждал ровно один тик.
        [Tooltip("T-NS-DEPART4: период опроса очереди вылета (с). Между опросами корабль ждёт.")]
        [Min(0.2f)] [SerializeField] private float departurePollSec = 1f;
        [Tooltip("T-NS-DEPART4: пауза (с) после освобождения соседнего слота перед следующим вылетом.")]
        [Min(0f)] [SerializeField] private float departureMinGapSec = 4f;
        [Tooltip("T-NS-DEPART4: слот держится, пока корабль не отошёл по горизонтали от точки старта " +
                 "на эту дистанцию (м) + собственный габарит.")]
        [Min(20f)] [SerializeField] private float departureClearDistance = 120f;
        [Tooltip("T-NS-DEPART4: страховка — слот не держится дольше (с).")]
        [Min(10f)] [SerializeField] private float departureHoldMaxSec = 150f;
        private bool _departureActive;
        // T-NS-DEPART6: станционный коридор вылета — окно координации пары вылетающих
        // до кольца гейтов, независимо от того, назначен ли гейт и был ли replan.
        // Центр коридора — _departStartPos (FO-хук уже есть), новых кэшей нет.
        private bool _departCorridorActive;
        private Vector3 _departStartPos; // мировой: сдвигается в ApplyRebaseTranslation
        private float _departStartAt;
        private float _departReleasedAt = -1000f;
        private string _departWaitReason;

        /// <summary>T-NS-DEPART4: держит ли корабль слот вылета (с учётом страховочного таймаута).</summary>
        public bool IsDepartureActive => _departureActive && Time.time - _departStartAt <= departureHoldMaxSec;
        /// <summary>T-NS-DEPART4: точка старта текущего/последнего вылета (мировая, FO-сдвигаемая).</summary>
        public Vector3 DepartureStartPos => _departStartPos;
        /// <summary>T-NS-DEPART4: Time.time освобождения последнего слота.</summary>
        public float DepartureReleasedAt => _departReleasedAt;

        // T-NS-DEPART5: выходные курс-гейты — точка выхода из дока на кольце вокруг пада.
        // Курс из дока — радиально к своему свободному гейту на высоте chimney (без снижения
        // над городом), дальше — обычный план. Гейт = первая точка _navPlan (FO-сдвиг уже есть).
        [Tooltip("T-NS-DEPART5: ВКЛ — выход из дока через свободный курс-гейт на кольце.")]
        [SerializeField] private bool useDepartGates = true;
        [Tooltip("T-NS-DEPART5: радиус кольца гейтов от точки старта (м). Не меньше clear-дистанции + 2 габарита.")]
        [Min(100f)] [SerializeField] private float departGateRadius = 500f;
        [Tooltip("T-NS-DEPART5: число гейтов на кольце (гейт 0 — по курсу на цель).")]
        [Range(4, 16)] [SerializeField] private int departGateCount = 8;
        [Tooltip("T-NS-DEPART5: мин. расстояние между занятыми гейтами (м) + габариты кораблей.")]
        [Min(0f)] [SerializeField] private float departGateSeparation = 150f;
        private bool _departGateActive;
        private static readonly List<NpcShipController> _gateNeighborScratch = new List<NpcShipController>(16);

        /// <summary>T-NS-DEPART5: корабль летит к своему курс-гейту (гейт = _navPlan[0]).</summary>
        public bool HasDepartGate => _departGateActive && _navIdx == 0 && _navPlan.Count > 0
            && Time.time - _departStartAt <= departureHoldMaxSec;
        /// <summary>T-NS-DEPART5: точка занятого гейта (валидна при HasDepartGate).</summary>
        public Vector3 DepartGatePos => _navPlan.Count > 0 ? _navPlan[0] : Vector3.zero;
        /// <summary>T-NS-DEPART5/6: вылет под координатором (слот, гейт или коридор вылета до кольца) —
        /// расход ведёт очередь/гейты/коридор; пара под координатором друг от друга не маневрирует.</summary>
        public bool IsDepartureCoordinated => IsDepartureActive || HasDepartGate
            || (_departCorridorActive && CurrentMode != NavMode.Docked && CurrentMode != NavMode.Berthing
                && Time.time - _departStartAt <= departureHoldMaxSec);
        /// <summary>T-NS-DEPART6: эффективный радиус мьютекса вылета — очередь не уже кольца гейтов,
        /// иначе пады дальше 300 м от корабля взлетают параллельно без очереди.</summary>
        public float DepartureMutexRadiusEffective => Mathf.Max(departureMutexRadius, useDepartGates ? departGateRadius : 0f);
        /// <summary>T-NS-DEPART6: радиус коридора вылета от точки старта (кольцо гейтов).</summary>
        public float DepartureCorridorRadius => DepartureMutexRadiusEffective;
        /// <summary>T-NS-DEPART5: полудиагональ XZ корпуса (м) — для расчётов соседей.</summary>
        public float HullFootprint => HorizontalFootprint();

        [Header("City gates (procedural, server-only)")]
        [Tooltip("ВКЛ: заход через ворота на границе cityRadius. ВЫКЛ: старый прямой заход.")]
        [SerializeField] private bool useCityGates = false;
        [Tooltip("Дистанция до станции (м), ближе которой ищем ворота.")]
        [Min(100f)] [SerializeField] private float gateTriggerDist = 1500f;
        [Tooltip("Запас за границей города для точки ворот (м).")]
        [Min(0f)] [SerializeField] private float gateMargin = 100f;
        [Tooltip("Допуск прибытия в ворота (м).")]
        [Min(5f)] [SerializeField] private float gateArrivalTol = 60f;
        [Tooltip("Сколько азимутальных вариантов ворот (разнос трафика по NpcInstanceId).")]
        [Min(1)] [SerializeField] private int gateVariants = 4;
        [Tooltip("Угловой шаг варианта ворот (град).")]
        [Min(1f)] [SerializeField] private float gateVariantStepDeg = 20f;

        /// <summary>
        /// Приоритет расхождения: выше → делает полный манёвр, ниже → yield (ждёт).
        /// Авто-назначается из NpcInstanceId (детерминированно, без сетевой коммуникации).
        /// Здания имеют виртуальный приоритет 0 (ниже любого корабля).
        /// </summary>
        public uint AvoidancePriority => (uint)npcInstanceId;
        internal Vector3 TrafficVelocityFor(NpcShipController observer) {
            if (!IsPlayerControlled && observer != null && npcInstanceId > observer.NpcInstanceId
                && (_trafficScale < 1f || _trafficTurn != 0f) && _trafficIntent.sqrMagnitude > 0.01f
                && Vector3.Dot(_trafficIntent, observer._trafficIntent) <= 0f) return _trafficIntent;
            var body = Body;
            return body != null ? body.linearVelocity : Vector3.zero;
        }
        private bool IsTravelMode => CurrentMode == NavMode.Cruising || CurrentMode == NavMode.WallFollow
            || CurrentMode == NavMode.GateApproach || CurrentMode == NavMode.CorridorLeg;
        private bool CanSeparateFor(NpcShipController requester) => !IsPlayerControlled && useNewNavTick
            && ((IsTravelMode && _wallWaitStartedAt <= 0f && Time.time >= _avoidCooldownUntil)
                || (CurrentMode == NavMode.Avoiding && _avoidOther == requester));

        private NpcProximityZone _proximityZone;
        private bool _proximityZoneResolved;
        /// <summary>Ленивая ссылка на зону расхождения (может отсутствовать — тогда манёвр выключен).</summary>
        public NpcProximityZone ProximityZone
        {
            get
            {
                if (!_proximityZoneResolved)
                {
                    _proximityZone = GetComponent<NpcProximityZone>();
                    _proximityZoneResolved = true;
                }
                return _proximityZone;
            }
        }

        // T-NS-WF01: WallFollow — латеральный обход гор/скал (правило стены, выход по LOS).
        // T-NS-GATE04: GateApproach/CorridorLeg — процедурные ворота городов (useCityGates).
        // Значения добавлены в конец: CurrentMode не сериализуется напрямую, порядок безопасен.
        // Transient для сейвов — RestoreFromSave маппит их в Cruising.
        public enum NavMode : byte { Docked, Lifting, Yawing, Cruising, Berthing, Avoiding, AvoidYield, WallFollow, GateApproach, CorridorLeg }

        // T-PERF18: стабильная атрибуция стоимости NavTick по режимам без включения Deep Profile.
        private static readonly ProfilerMarker[] NavModeMarkers = {
            new("NPC.Nav.Docked"), new("NPC.Nav.Lifting"), new("NPC.Nav.Yawing"),
            new("NPC.Nav.Cruising"), new("NPC.Nav.Berthing"), new("NPC.Nav.Avoiding"),
            new("NPC.Nav.AvoidYield"), new("NPC.Nav.WallFollow"), new("NPC.Nav.GateApproach"),
            new("NPC.Nav.CorridorLeg")
        };
        private static readonly ProfilerMarker DockedScheduleMarker = new("NPC.Nav.Docked.AdvanceSchedule");
        private static readonly ProfilerMarker DockedKinematicMarker = new("NPC.Nav.Docked.SetKinematic");
        private static readonly ProfilerMarker DockedCargoMarker = new("NPC.Nav.Docked.CargoTrade");
        private static readonly ProfilerMarker RestoreRouteMarker = new("NPC.Nav.RestoreFlightRoute");
        private static readonly ProfilerMarker PlanRouteMarker = new("NPC.Nav.PlanRoute");
        private static readonly ProfilerMarker PlanDirectProbeMarker = new("NPC.Nav.PlanRoute.DirectProbe");
        private static readonly ProfilerMarker PlanGraphMarker = new("NPC.Nav.PlanRoute.Graph");
        private static readonly ProfilerMarker WallHitBufferGrowMarker = new("NPC.Nav.ColliderQuery.HitBufferGrow");
        private static readonly ProfilerMarker LidarProbeMarker = new("NPC.Nav.Lidar.Probe");
        private static readonly ProfilerMarker LidarCourseMarker = new("NPC.Nav.Lidar.Course");

        /// <summary>Вызывается из NpcShipWorld.Update каждый FixedUpdate.</summary>
        // T-PERF64: квадрат дистанции до ближайшей геймплейной камеры; MaxValue, если камер нет.
        private static float NearestGameplayCameraSqr(Vector3 pos)
        {
            var cams = ProjectC.World.GameplayCameraProvider.GameCameras;
            float best = float.MaxValue;
            for (int i = 0; i < cams.Count; i++)
            {
                if (cams[i] == null) continue;
                float d = (cams[i].transform.position - pos).sqrMagnitude;
                if (d < best) best = d;
            }
            return best;
        }

        public void NavTick(float dt) {
            if (!IsServer || !useNewNavTick) return;
            var ship = Ship;
            if (ship == null || !ship.CanSimulateInCurrentCoordinates) return;
            using var navModeScope = NavModeMarkers[(int)CurrentMode].Auto();
            // M3.2.10: guard — если спавн тайминг или IsDocked до NavMode, синхронизируем.
            // НО НЕ делаем return — Docked handler должен дойти до dwell-check.
            // Control authority: живой пилот на борту → NPC уступает управление силовому конвейеру игрока.
            if (ship.PilotCount > 0)
            {
                if (!_playerControlled)
                {
                    CancelRestoredRoute();
                    _playerControlled = true;
                    // T-NS-LOG02e: yield виден в Nav-логе (молчание стоило 3 сессии
                    // гаданий, лог 000914: корабль «не слушается», а им рулит игрок).
                    NpcShipNavLog.Transition(gameObject.name, npcInstanceId,
                        CurrentMode.ToString(), CurrentMode.ToString(), "player-yield", "");
                    if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Player took control — NPC autopilot yielding");
                }
                return; // ничего не пишем в Rigidbody — рулит игрок
            }
            if (_playerControlled)
            {
                // Игрок только что вышел — возвращаем NPC-автопилот
                _playerControlled = false;
                // ENGINE-STATE: NPC всегда восстанавливает включённый двигатель
                ship.SetEngineRunning(true);
                NpcShipNavLog.Transition(gameObject.name, npcInstanceId,
                    CurrentMode.ToString(), CurrentMode.ToString(), "player-release", "");
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Player released control — NPC autopilot resuming");
                if (CurrentMode == NavMode.Docked && !ship.IsDocked) SetMode(NavMode.Cruising, "player-release");
                var resumeStation = ResolveTargetStation();
                if (resumeStation.HasValue) SetCruiseTarget(resumeStation.Value);
                _avoidOther = null;
            }

            if (ship.IsDocked && CurrentMode != NavMode.Docked) {
                SetMode(NavMode.Docked, "isDocked-sync");
                return;
            }
            var rb = Body;
            if (rb == null) return;

            // M3.2.6: isKinematic guard — пропускаем только если НЕ в Docked.
            // В Docked mode сами ставим isKinematic; без этого guard выходит до dwell-check.
            if (rb.isKinematic && CurrentMode != NavMode.Docked) return;

            if (_restoreRoutePending)
            {
                if (rb.linearVelocity != Vector3.zero) rb.linearVelocity = Vector3.zero;
                if (rb.angularVelocity != Vector3.zero) rb.angularVelocity = Vector3.zero;
                LevelPlatformAttitude(rb); // T-NS-STAB01
                if (rb.useGravity && !rb.IsSleeping()) rb.AddForce(-Physics.gravity, ForceMode.Acceleration);
                return;
            }

            // T-PERF64 (C8): далёкие корабли (>2 км от геймплейной камеры) — NavTick раз в 5
            // фикс-тиков с накопленным dt; ближние — каждый тик как раньше.
            if (CurrentMode != NavMode.Docked)
            {
                if (NearestGameplayCameraSqr(rb.position) > 2000f * 2000f)
                {
                    _farAccumDt += dt;
                    if (++_farTickSkip < 5) return;
                    _farTickSkip = 0;
                    dt = _farAccumDt;
                    _farAccumDt = 0f;
                }
                else
                {
                    _farTickSkip = 0;
                    _farAccumDt = 0f;
                }
            }

            // Dwell logic: после touchdown начать dwell, после dwell -> lift
            if (CurrentMode == NavMode.Docked) {
                if (DockedSinceTime < 0) DockedSinceTime = Time.time;
                // При первом входе в Docked после завершения полёта — advance schedule
                if (DockedSinceTime > 1f && !_scheduleAdvancedAfterDock) {
                    using (DockedScheduleMarker.Auto())
                        AdvanceScheduleForCurrentNpc();
                    _scheduleAdvancedAfterDock = true;
                }
                if (!rb.isKinematic)
                {
                    using var marker = DockedKinematicMarker.Auto();
                    rb.isKinematic = true;
                }
                // T-CARGO-NPC-01: dwell trade (unload + load) выполняется ОДИН раз за docking.
                // Запускаем сразу после schedule advance (~1s в Docked), чтобы не задерживать lift.
                if (DockedSinceTime > 1f && !_cargoTradeDone) {
                    using (DockedCargoMarker.Auto())
                        RunDwellCargoTrade();
                    _cargoTradeDone = true;
                }
                if (Time.time - DockedSinceTime > DwellTime) {
                    // T-PERF64 (C1): опрос слота вылета не чаще 2 Гц (dwell внутри и так секундный).
                    if (Time.time < _nextDockPollAt) return;
                    _nextDockPollAt = Time.time + 0.5f;
                    // T-NS-WF06c → T-NS-DEPART4: очередь вылетов. Между опросами — ЖДЁМ
                    // (раньше блок пропускался и корабль взлетал на следующем тике).
                    if (useDepartureSpacing) {
                        if (Time.time < _departWaitNextAt) return;
                        _departWaitNextAt = Time.time + departurePollSec;
                        var tm = NpcShipTrafficManager.Instance;
                        if (tm != null && !tm.TryAcquireDeparture(this, departureMutexRadius,
                                departureMinGapSec, out string waitReason)) {
                            if (waitReason != _departWaitReason) {
                                _departWaitReason = waitReason;
                                if (NpcShipNavLog.Enabled) // T-NS-LOG03
                                    NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Docked", "Docked",
                                        "depart-wait", waitReason);
                            }
                            return;
                        }
                    }
                    BeginDeparture(rb, ship);
                    return;
                }
                return;
            }

            // T-NS-DEPART4: слот вылета держим, пока не вышли из воздушного пространства дока.
            // T-NS-DEPART5: и гейт — его держим до взятия точки, слот может уйти раньше.
            if (_departureActive || _departGateActive || _departCorridorActive) UpdateDepartureHold(rb.position);

            // T-NS-AV02: расхождение NPC-кораблей (только в круизе) и зданий (во всех свободных режимах).
            // Berthing/Docked исключены: корабль на финальном заходе игнорирует билд-коллайдеры
            // (позже переосмыслим подход к заходу в док).
            // T-NS-AVOID4: cooldown после манёвра — летим прямо, не дребезжим Avoiding↔Cruising.
            // T-NS-WF02: ship-to-ship проверка расширена на WallFollow (расход за хребтом).
            // Корабль важнее горы: EnterAvoid из WallFollow, _resumeMode помнит WallFollow.
            if ((CurrentMode == NavMode.Lifting || CurrentMode == NavMode.Yawing || IsTravelMode)
                && Time.time >= _nextAvoidanceCheckAt)
            {
                // T-PERF12: 10 Гц вместо 50 Гц на NPC, с небольшой детерминированной фазой.
                _nextAvoidanceCheckAt = Time.time + avoidanceCheckInterval + (npcInstanceId % 10) * 0.002f;
                var pz = ProximityZone;
                if (pz != null)
                {
                    // Ship-to-ship: в Cruising и WallFollow
                    NpcShipController intruder = null;
                    float shipDist = float.MaxValue;
                    if (IsTravelMode) {
                        intruder = pz.FindClosestConflict(out shipDist);
                        _trafficSampleDue = true;
                    }

                    // T-PERF53: ship-to-build avoidance отключено. Домами на маршруте рулят
                    // HLOD-боксы (AvoidCityBlocks в TickCruise), на посадке/взлёте дома
                    // игнорируются (пады вне зданий) — остаётся только ship-to-ship.
                    bool canInterrupt = Time.time >= _avoidCooldownUntil;
                    if (canInterrupt && _wallWaitStartedAt <= 0f && intruder != null)
                    {
                        EnterAvoid(rb, intruder);
                    }
                }
            }

            // T-NS-LOG01: heartbeat 1/5с — видно «стоит носом» (spd≈0 вне Docked)
            // и залипание в режиме без переходов.
            // T-NS-PERF02: при выключенном NavLog пропускаем целиком (иначе
            // интерполяция строк/дистанции считается впустую каждый тик).
            if (NpcShipNavLog.Enabled && Time.time >= _logBeatNextAt) {
                _logBeatNextAt = Time.time + 5f + ProbePhaseOffset();
                float distBT = CruiseTargetPos == Vector3.zero
                    ? -1f : Vector3.Distance(rb.position, CruiseTargetPos);
                string beatDetail = $"ech={_echelonOffset:F0}" + (CurrentMode == NavMode.WallFollow
                    ? $";losStrikes={_wallLosStrikes};turn={_wallTurnAccum:F0}"
                    : "");
                NpcShipNavLog.Heartbeat(gameObject.name, npcInstanceId, CurrentMode.ToString(),
                    rb.linearVelocity.magnitude, distBT, rb.position, beatDetail);
            }

            _trafficIntent = Vector3.zero;
            switch (CurrentMode) {
                case NavMode.Lifting: TickLift(rb); break;
                case NavMode.Yawing: TickYaw(rb); break;
                case NavMode.Cruising: TickCruise(rb); break;
                case NavMode.Berthing: TickBerth(rb); break;
                case NavMode.Avoiding: TickAvoid(rb); break;
                case NavMode.AvoidYield: TickAvoidYield(rb); break;
                case NavMode.WallFollow: TickWallFollow(rb); break;
                case NavMode.GateApproach: TickGateApproach(rb); break;
                case NavMode.CorridorLeg: TickCorridorLeg(rb); break;
            }
        }

        /// <summary>
        /// T-NS-LOG01: reason пишется в глобальный Nav-лог (файл сессии).
        /// По счётчикам переходов видно дребезг (WallFollow↔Cruising, Avoiding-петли).
        /// </summary>
        public void SetMode(NavMode m, string reason = null, string detail = "") {
            if (CurrentMode == m) return;
            CancelRestoredRoute();
            var old = CurrentMode;
            CurrentMode = m;
            _trafficScale = 1f;
            _trafficTurn = 0f;
            _trafficSampleDue = false;
            _trafficCommitUntil = 0f; // T-NS-DEPART6: смена режима снимает коммит трафика
            _cityBlockIdx = -1; _cityBlockClearSince = 0f; _citySideSign = 0; _citySideMemoryUntil = 0f; // T-NS-DEPART7+8: и коммит объезда бокса
            _wpHoldLoggedIdx = -1; // T-NS-DEPART9
            _trafficIntent = Vector3.zero;
            _nextAvoidanceCheckAt = 0f;
            // T-NS-LOG03: при выключенном NavLog не платим 2× enum.ToString() на каждый переход.
            if (NpcShipNavLog.Enabled)
                NpcShipNavLog.Transition(gameObject.name, npcInstanceId, old.ToString(), m.ToString(),
                    reason ?? "", detail ?? "");
            if (m == NavMode.Docked) {
                DockedSinceTime = Time.time;
                // T-NS-BERTH2: успешный док — сбрасываем счётчики захода/holding.
                _berthAttempts = 0;
                _holdingRetries = 0;
                _abortClimbRemaining = 0f;
                // T-CARGO-NPC-01: сбрасываем _cargoTradeDone в false при КАЖДОМ входе в Docked.
                _cargoTradeDone = false;
                // T-NS-DEPART4: сели — слот вылета (если вдруг держали) отпускаем, новая очередь.
                ReleaseDeparture();
                _departCorridorActive = false; // T-NS-DEPART6: коридор вылета не переживает посадку
                _departWaitReason = null;
                _departWaitNextAt = 0f;
                if (old == NavMode.Berthing) {
                    _scheduleAdvancedAfterDock = false; // после полёта — advance на след тике
                    AdvanceScheduleForCurrentNpc();
                }
                // M3.2.15: вычислить DwellTime из schedule + случайная добавка.
                // base = route.dwellTimeSec + Random(dwellRandomAddMinSec, dwellRandomAddMaxSec)
                // clamped to schedule.minDwellTimeSec..maxDwellTimeSec.
                ResolveDwellTime();
            }
            if (m == NavMode.Lifting) {
                // T-NS-BERTH2: новый leg — сбрасываем счётчики захода/holding.
                _berthAttempts = 0;
                _holdingRetries = 0;
                _abortClimbRemaining = 0f;
                // T-NS-WF01b: новый leg — сбрасываем strikes обхода.
                _wallBlockStrikes = 0;
                _wallLosStrikes = 0;
                // T-NS-NAV15: новый leg — сбрасываем счётчик одной точки.
                _wallSameSpotCount = 0;
                _lastWallEntryPos = Vector3.zero;
                // T-NS-WF05: новый leg — сбрасываем cruise-stuck.
                _cruiseRecoveries = 0;
                _cruiseLastProgressAt = 0f;
                _cruiseRecoverUntil = 0f;
                // T-NS-LOG02: новый leg — сбрасываем goal-watchdog.
                _goalProgAt = 0f;
                _goalSlowReplans = 0;
                _graphParityFlip = false;
                // T-NS-LOG02g: новый leg — сбрасываем chimney-watchdog.
                _liftProgAt = 0f;
                // T-NS-NAV12a: новый leg — сбрасываем счётчик затора и scatter.
                _legStuckCount = 0;
                _scatterUntil = 0f;
                // M3.2.14: освободить старый пад (если был) перед взлётом
                if (Docking.Core.DockingWorld.Instance != null) {
                    var ship = Ship;
                    if (ship != null) Docking.Core.DockingWorld.Instance.ReleaseNpcAssignment(npcInstanceId, ship.NetworkObjectId);
                }
                AssignedPadId = null; // новый лег — новый пад
                var rb = Body;
                if (rb != null) {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    // FIX: НЕ отключаем detectCollisions — это ломает коллайдер платформы,
                    // из-за чего игрок проваливается, NPC не спавнятся на палубе,
                    // и raycast/spherecast не находят платформу.
                    rb.MoveRotation(Quaternion.Euler(0, rb.rotation.eulerAngles.y, 0));
                }
            }
            // T-NS-LOG02: вход в Cruising — свежий замер сближения (манёвр кончился).
            if (m == NavMode.Cruising) _goalProgAt = 0f;
            if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] NavMode {old} → {m}");
        }

        // === T-NS-DEPART4: вылет из дока ===

        /// <summary>Разрешение получено: снять с дока, занять слот, начать chimney.</summary>
        void BeginDeparture(Rigidbody rb, ShipController ship) {
            LiftStartY = ship.transform.position.y;
            _departureActive = true;
            // T-NS-DEPART6: коридор вылета живёт дольше слота (слот — пропускная способность
            // очереди, коридор — окно взаимной невидимости пары вылетающих до кольца).
            _departCorridorActive = useDepartureSpacing || useDepartGates;
            _departStartPos = rb.position;
            _departStartAt = Time.time;
            _departWaitReason = null;
            _liftClimb = ComputeDepartClimb(rb.position);
            rb.isKinematic = false;
            ship.ExitDocked();
            _scheduleAdvancedAfterDock = false;
            // _cargoTradeDone сбрасывается в SetMode(Docked) — здесь не нужно.
            SetMode(NavMode.Lifting, "dwell-done", $"climb={_liftClimb:F0}");
        }

        /// <summary>
        /// T-NS-DEPART4: высота chimney над падом — выше крыш соседей, чьи XZ-габариты
        /// (+margin) перекрывают наш (разворот в Yawing тоже в этом круге).
        /// Результат относительный (от LiftStartY), кап departClimbMaxMeters.
        /// </summary>
        float ComputeDepartClimb(Vector3 myPos) {
            float climb = departClimbMeters;
            var pz = ProximityZone;
            if (pz == null) return climb;
            Bounds mine = pz.GetShipBounds();
            float myFoot = HorizontalFootprint(mine);
            float bottomOffset = myPos.y - mine.min.y;
            // T-NS-DEPART5: плечо к гейту идёт над доком — учитываем всех внутри кольца.
            float gateReach = useDepartGates ? Mathf.Max(departGateRadius, departureClearDistance + 2f * myFoot) : 0f;
            NpcShipZoneRegistry.QueryNearby(myPos, Mathf.Max(departureMutexRadius, gateReach), _departNeighborScratch);
            for (int i = 0; i < _departNeighborScratch.Count; i++) {
                var other = _departNeighborScratch[i];
                if (other == null || other == this) continue;
                var oz = other.ProximityZone;
                if (oz == null) continue;
                Bounds ob = oz.GetShipBounds();
                float nearReach = myFoot + HorizontalFootprint(ob) + departClearanceMargin;
                // По кольцу гейтов — только стоящие в доке (пролётные уйдут сами, не задираем chimney).
                float reach = other.CurrentMode == NavMode.Docked
                    ? Mathf.Max(nearReach, gateReach + HorizontalFootprint(ob)) : nearReach;
                float dx = ob.center.x - mine.center.x;
                float dz = ob.center.z - mine.center.z;
                if (dx * dx + dz * dz > reach * reach) continue;
                float need = ob.max.y + departClearanceMargin + bottomOffset - myPos.y;
                if (need > climb) climb = need;
            }
            _departNeighborScratch.Clear();
            return Mathf.Min(climb, Mathf.Max(departClimbMeters, departClimbMaxMeters));
        }

        /// <summary>
        /// Слот держится в Lifting/Yawing всегда, дальше — пока не отошли по XZ от старта
        /// на departureClearDistance + свой габарит. Docked/Berthing/таймаут — отпуск.
        /// </summary>
        void UpdateDepartureHold(Vector3 position) {
            var m = CurrentMode;
            // T-NS-DEPART5: гейт взят (план ушёл дальше) или таймаут — гейт свободен.
            if (_departGateActive && (_navIdx > 0 || Time.time - _departStartAt > departureHoldMaxSec)) {
                _departGateActive = false;
                if (NpcShipNavLog.Enabled) // T-NS-LOG03
                    NpcShipNavLog.Transition(gameObject.name, npcInstanceId, m.ToString(), m.ToString(),
                        "depart-gate-done", _navIdx > 0 ? "reached" : "timeout");
            }
            if (m == NavMode.Docked || m == NavMode.Berthing
                || Time.time - _departStartAt > departureHoldMaxSec) {
                _departGateActive = false;
                _departCorridorActive = false; // T-NS-DEPART6
                ReleaseDeparture();
                return;
            }
            if (m == NavMode.Lifting || m == NavMode.Yawing) return;
            float clear = departureClearDistance + HorizontalFootprint();
            float dx = position.x - _departStartPos.x;
            float dz = position.z - _departStartPos.z;
            if (dx * dx + dz * dz >= clear * clear) ReleaseDeparture();
            // T-NS-DEPART6: коридор отпускаем на кольце гейтов (+габарит), не на clear-дистанции слота.
            if (_departCorridorActive) {
                float corridorReach = DepartureCorridorRadius + HorizontalFootprint();
                if (dx * dx + dz * dz >= corridorReach * corridorReach) {
                    _departCorridorActive = false;
                    if (NpcShipNavLog.Enabled) // T-NS-LOG03
                        NpcShipNavLog.Transition(gameObject.name, npcInstanceId, m.ToString(), m.ToString(),
                            "depart-corridor-clear", $"t={Time.time - _departStartAt:F0}s");
                }
            }
        }

        void ReleaseDeparture() {
            if (!_departureActive) return;
            _departureActive = false;
            _departReleasedAt = Time.time;
            if (NpcShipNavLog.Enabled) // T-NS-LOG03
                NpcShipNavLog.Transition(gameObject.name, npcInstanceId, CurrentMode.ToString(),
                    CurrentMode.ToString(), "depart-clear", $"t={Time.time - _departStartAt:F0}s");
        }

        /// <summary>Полудиагональ XZ коллайдера корпуса (м). Без зоны — 0.</summary>
        float HorizontalFootprint() {
            var pz = ProximityZone;
            return pz != null ? HorizontalFootprint(pz.GetShipBounds()) : 0f;
        }

        static float HorizontalFootprint(Bounds b) {
            var e = b.extents;
            return Mathf.Sqrt(e.x * e.x + e.z * e.z);
        }

        /// <summary>
        /// T-NS-DEPART5: выбрать свободный курс-гейт и вставить его первой точкой плана.
        /// Гейт 0 — по курсу на первую точку плана, дальше ±1, ±2… шага кольца; занят —
        /// рядом (departGateSeparation + габариты) чужой активный гейт. Все заняты — наименее
        /// занятый. Высота гейта — текущая (верх chimney): над доком не снижаемся.
        /// </summary>
        void TryAssignDepartGate(Rigidbody rb) {
            _departGateActive = false;
            if (!useDepartGates || !_departureActive || _navPlan.Count == 0) return;
            Vector3 pos = rb.position;
            Vector3 goal = _navPlan[0];
            Vector3 toGoal = new Vector3(goal.x - _departStartPos.x, 0f, goal.z - _departStartPos.z);
            float myFoot = HorizontalFootprint();
            float radius = Mathf.Max(departGateRadius, departureClearDistance + 2f * myFoot);
            // Цель ближе кольца — гейт не нужен (заход ведёт Berthing/план).
            if (toGoal.sqrMagnitude < (radius * 1.2f) * (radius * 1.2f)) return;
            float baseYaw = Mathf.Atan2(toGoal.x, toGoal.z) * Mathf.Rad2Deg;
            float step = 360f / Mathf.Max(4, departGateCount);

            NpcShipZoneRegistry.QueryNearby(_departStartPos, radius * 2f, _gateNeighborScratch);
            Vector3 best = Vector3.zero;
            int bestK = 0;
            float bestScore = float.MaxValue;
            int half = Mathf.Max(4, departGateCount) / 2;
            for (int i = 0; i <= 2 * half; i++) {
                int k = (i + 1) / 2 * ((i & 1) == 1 ? 1 : -1); // 0, +1, -1, +2, -2…
                if (Mathf.Abs(k) > half) continue;
                Vector3 dir = Quaternion.AngleAxis(baseYaw + k * step, Vector3.up) * Vector3.forward;
                Vector3 gate = _departStartPos + dir * radius;
                gate.y = pos.y;
                if (!IsGateValid(gate) || !LegClear(pos, gate)) continue;
                float score = Mathf.Abs(k);
                for (int n = 0; n < _gateNeighborScratch.Count; n++) {
                    var other = _gateNeighborScratch[n];
                    if (other == null || other == this || !other.HasDepartGate) continue;
                    Vector3 og = other.DepartGatePos;
                    float sep = departGateSeparation + myFoot + other.HullFootprint;
                    float dx = og.x - gate.x, dz = og.z - gate.z;
                    if (dx * dx + dz * dz < sep * sep) score += 100f;
                }
                if (score < bestScore) { bestScore = score; best = gate; bestK = k; }
                if (score < 1f) break; // гейт по курсу свободен
            }
            _gateNeighborScratch.Clear();
            if (bestScore == float.MaxValue) return;
            _navPlan.Insert(0, best);
            _navIdx = 0;
            _departGateActive = true;
            if (NpcShipNavLog.Enabled) // T-NS-LOG03
                NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Lifting", "Lifting", "depart-gate",
                    $"k={bestK} busy={(bestScore >= 100f ? "yes" : "no")} gate=({best.x:F0},{best.y:F0},{best.z:F0})");
        }

        void TickLift(Rigidbody rb) {
            // T-NS-DEPART3: Departure-Chimney — набираем departClimbMeters над падом
            // (LiftStartY = уровень пада на выходе из дока), только потом Yawing/Cruising.
            // T-NS-DEPART4: высота — адаптивная (_liftClimb, выше соседей), см. ComputeDepartClimb.
            float targetY = LiftStartY + (_liftClimb > 0f ? _liftClimb : departClimbMeters);
            HoldLiftAttitude(rb);
            float dy = targetY - rb.position.y;
            if (dy <= 0.1f) {
                var station = ResolveTargetStation();
                if (station.HasValue) {
                    SetCruiseTarget(station.Value);
                    // T-NS-DEPART5: выход из дока — через свободный курс-гейт (первая точка плана).
                    TryAssignDepartGate(rb);
                    SetMode(NavMode.Yawing, "lift-done");
                } else {
                    // Не нашли станцию — fallback hover
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                return;
            }
            // T-NS-LOG02g: chimney-watchdog — набора нет дольше окна (потолок/
            // козырёк над падом) → прерываем chimney и уходим divert: низом
            // разберутся probe/стена/вотчдоги круиза. Часы: вход в Lifting,
            // сброс при F8 (см. ApplyRebaseTranslation) — сдвиг не врёт замер.
            if (_liftProgAt <= 0f) {
                _liftProgY = rb.position.y;
                _liftProgAt = Time.time;
            } else if (rb.position.y - _liftProgY >= liftStuckMin) {
                _liftProgY = rb.position.y;
                _liftProgAt = Time.time;
            } else if (Time.time - _liftProgAt > liftStuckSec) {
                NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Lifting", "Lifting",
                    "lift-chimney-blocked", $"gain={(rb.position.y - _liftProgY):F0}m");
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Lift chimney blocked (no climb for {liftStuckSec:F0}s) — diverting");
                DivertToNextStation(rb);
                return;
            }
            // Прямая velocity вверх.
            // T-NS-DEPART4: + мягкий возврат по XZ в колодец над падом (толчок соседа/контакт
            // не уводит корпус в сторону). Только при живом слоте — у него валидная точка старта.
            float vx = 0f, vz = 0f;
            if (_departureActive && liftHoldXZSpeed > 0f) {
                Vector3 pos = rb.position;
                vx = Mathf.Clamp((_departStartPos.x - pos.x) * 0.5f, -liftHoldXZSpeed, liftHoldXZSpeed);
                vz = Mathf.Clamp((_departStartPos.z - pos.z) * 0.5f, -liftHoldXZSpeed, liftHoldXZSpeed);
            }
            rb.linearVelocity = new Vector3(vx, LiftSpeed, vz);
            rb.angularVelocity = Vector3.zero;
        }

        /// <summary>
        /// T-NS-DEPART4: держим тангаж/крен ≈ 0 на взлёте. Контактный решатель поворачивает
        /// тело внутри шага (обнуление angularVelocity угол не возвращает) — длинный корпус,
        /// зацепившись носом, задирал хвост до переворота. Yaw — из проекции forward на
        /// горизонт (eulerAngles.y при большом тангаже врёт).
        /// </summary>
        void HoldLiftAttitude(Rigidbody rb) {
            Quaternion rot = rb.rotation;
            Vector3 fwd = rot * Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = rot * Vector3.up; // нос строго вниз/вверх
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-6f) return;
            Quaternion level = Quaternion.LookRotation(fwd.normalized, Vector3.up);
            if (Quaternion.Angle(rot, level) < 0.05f) return;
            rb.MoveRotation(Quaternion.RotateTowards(rot, level, liftLevelRateDeg * Time.fixedDeltaTime));
        }

        /// <summary>T-NS-STAB01: «платформа» — корпус всегда горизонтален, yaw остаётся.
        /// В Berthing/AvoidYield/holding ориентацию никто не задавал: контактный решатель
        /// копил тангаж/крен (замер 18:24: Berthing pitch −27.5°, roll −41.8°).</summary>
        void LevelPlatformAttitude(Rigidbody rb) {
            Vector3 e = rb.rotation.eulerAngles;
            rb.MoveRotation(Quaternion.Euler(0f, e.y, 0f));
        }

        void TickYaw(Rigidbody rb) {
            if (CruiseTargetPos == Vector3.zero) {
                rb.linearVelocity = Vector3.zero;
                return;
            }
            // T-NS-DEPART5: разворот на активную точку плана (курс-гейт), а не на станцию.
            Vector3 toTarget = NavGoal() - rb.position;
            // T-NS-DEPART9: точка строго над нами — азимут не определён (шум); не крутимся,
            // вертикаль доберёт Cruising (hold над точкой).
            if (toTarget.x * toTarget.x + toTarget.z * toTarget.z < 1f) {
                SetMode(NavMode.Cruising, "yaw-vertical");
                return;
            }
            float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;
            float currentYaw = rb.rotation.eulerAngles.y;
            float deltaYaw = Mathf.DeltaAngle(currentYaw, targetYaw);

            // Прямое вращение через MoveRotation (МИНУЕТ AddTorque)
            float yawStep = Mathf.Sign(deltaYaw) * Mathf.Min(Mathf.Abs(deltaYaw), MaxYawRate * Time.fixedDeltaTime);
            rb.MoveRotation(Quaternion.AngleAxis(currentYaw + yawStep, Vector3.up));
            rb.linearVelocity = Vector3.zero;

            if (Mathf.Abs(deltaYaw) < 3f) {
                SetMode(NavMode.Cruising, "yaw-aligned");
            }
        }

        void TickCruise(Rigidbody rb) {
            // T-PERF19: один managed→native переход вместо повторных чтений свойств.
            // MoveRotation не меняет position синхронно, поэтому снапшот остаётся валидным.
            float now = Time.time;
            Vector3 position = rb.position;
            if (CruiseTargetPos == Vector3.zero) {
                rb.linearVelocity = Vector3.zero;
                return;
            }
            // T-NS-NAV12a: scatter-разлёт (jailbreak): летим прямо по курсу разлёта,
            // носом по курсу; зонд и watchdog молчат (база прогресса обновляется).
            if (now < _scatterUntil) {
                float sYaw = Mathf.Atan2(_scatterDir.x, _scatterDir.z) * Mathf.Rad2Deg;
                float sCur = rb.rotation.eulerAngles.y;
                float sDelta = Mathf.DeltaAngle(sCur, sYaw);
                float sStep = Mathf.Sign(sDelta) * Mathf.Min(Mathf.Abs(sDelta), MaxYawRate * Time.fixedDeltaTime);
                rb.MoveRotation(Quaternion.AngleAxis(sCur + sStep, Vector3.up));
                // T-NS-ALT01: разлёт — тоже с возвратом в границы.
                float vyScat = ClampVyToLimits(0f, position.y);
                rb.linearVelocity = new Vector3(_scatterDir.x * scatterSpeed, vyScat, _scatterDir.z * scatterSpeed);
                rb.angularVelocity = Vector3.zero;
                LevelPlatformAttitude(rb); // T-NS-STAB01
                _cruiseLastPos = position;
                _cruiseLastProgressAt = now;
                return;
            }
            // T-NS-NAV11: advance по точкам плана (комм-зона/пад/watchdog — по станции).
            // T-NS-DEPART7: fly-by — 3D-сфера точки на ProfileY недостижима при вертикальном
            // отставании (кап вертикали 2 м/с): пересечение по XZ с |dy| в допуске тоже advance.
            if (_navIdx < _navPlan.Count
                && FlyByWaypointReached(position, _navPlan[_navIdx])) {
                _navIdx++;
                _wpHoldLoggedIdx = -1; // T-NS-DEPART9
                _wpApproachProbeNextAt = 0f;
                _wpApproachBlocked = false;
                // T-NS-LOG02: точку взяли — свежий замер и сброс медленных replan.
                _goalProgAt = 0f;
                _goalSlowReplans = 0;
                if (NpcShipNavLog.Enabled) // T-NS-LOG03
                    NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Cruising", "Cruising",
                        "nav-wp", $"idx={_navIdx}/{_navPlan.Count}");
            }
            // T-NS-LOG02e3: мягкий подлёт к промежуточной точке (лог 140332, 0021):
            // полный ход в лицо склона до срабатывания зонда выглядит тараном.
            // Точка в окне + прямая к ней забита → идём осторожно (Approach),
            // зонд входит раньше и мельче. Только промежуточные точки, финал не трогаем.
            // T-PERF17: RayClear выполняется с той же частотой, что основной лидар,
            // а не на каждом FixedUpdate; между пробами используется последний результат.
            if (_navIdx < _navPlan.Count - 1 && now >= _wpApproachProbeNextAt) {
                _wpApproachProbeNextAt = now + wallProbeIntervalSec + ProbePhaseOffset();
                Vector3 wpSlow = _navPlan[_navIdx];
                float dwSlow = Vector3.Distance(position, wpSlow);
                _wpApproachBlocked = dwSlow > navWpTol && dwSlow < lidarSideTrigger * 2f
                    && RayClear(position, wpSlow) < dwSlow - wallProbeRadius;
            } else if (_navIdx >= _navPlan.Count - 1) {
                _wpApproachBlocked = false;
            }
            bool wpBlockedAhead = _wpApproachBlocked;
            Vector3 goal = NavGoal();
            Vector3 toTarget = goal - position;
            float dist = toTarget.magnitude;
            Vector3 stToTarget = CruiseTargetPos - position;
            // T-PERF23: station distance нужна только city-gates и редкой near-stuck ветке.
            float stDistSqr = stToTarget.sqrMagnitude;

            // T-NS-WF05: recovery-откат (без нового NavMode — остаёмся в Cruising,
            // в лог пишем событие вручную).
            if (now < _cruiseRecoverUntil) {
                // T-NS-ALT01: откат — тоже с возвратом в границы.
                float vyRec = ClampVyToLimits(0f, position.y);
                rb.linearVelocity = new Vector3(
                    _cruiseRecoverDir.x * cruiseRecoverSpeed, vyRec, _cruiseRecoverDir.z * cruiseRecoverSpeed);
                rb.angularVelocity = Vector3.zero;
                LevelPlatformAttitude(rb); // T-NS-STAB01
                _cruiseLastPos = position;
                _cruiseLastProgressAt = now;
                return;
            }

            // T-NS-WF11: recovery кончился без смещения (вклинён намертво, Вавилон
            // 46 с на точке) — засчитываем провал сразу, не ждём новый watchdog.
            if (_recoverArmed && now >= _cruiseRecoverUntil) {
                _recoverArmed = false;
                if ((_cruiseLastPos - _recoverStartPos).sqrMagnitude < cruiseStuckDist * cruiseStuckDist) {
                    _cruiseRecoveries++;
                    NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Cruising", "Cruising",
                        "recovery-failed", $"#{_cruiseRecoveries}");
                }
            }

            // T-PERF22: медленные watchdog не требуют physics-частоты. Recovery, comm-zone,
            // зонды, waypoint и управление Rigidbody по-прежнему выполняются каждый тик.
            if (now >= _nextCruiseWatchdogCheckAt) {
                _nextCruiseWatchdogCheckAt = now + 0.2f + ProbePhaseOffset() * 0.05f;

                // T-NS-WF05 + WF14: watchdog прогресса вдали от СТАНЦИИ (там медленно — законно).
                // Схватывает втирание в склон, когда зонд слеп (старт внутри коллайдера).
                // T-NS-WF14: БЕЗ врат _wallCooldownUntil (Странник 40 с на точке с одним
                // stuck: пост-обходный кулдаун душил watchdog вместе с зондом).
                // T-NS-LOG02: дыра stDist<=150 — корабль в 140 м от станции давил в скалу
                // 112 с без единого перехода (лог 205734, NPC ...001F): comm-зона не
                // резолвится, watchdog слеп. Вблизи — не recovery, а форсированный
                // Berthing (там holding/пад/watchdog доведут или уведут в divert).
                if (_cruiseLastProgressAt <= 0f || _wallWaitStartedAt > 0f) {
                    _cruiseLastPos = position;
                    _cruiseLastProgressAt = now;
                } else if ((position - _cruiseLastPos).sqrMagnitude >= cruiseStuckDist * cruiseStuckDist) {
                    _cruiseLastPos = position;
                    _cruiseLastProgressAt = now;
                } else if (now - _cruiseLastProgressAt > cruiseStuckSec) {
                    // Ждём слот теснины — не срываем (у ожидания свой таймаут 60 с).
                    if (stDistSqr <= 150f * 150f && _wallWaitStartedAt <= 0f) {
                        float stDist = Mathf.Sqrt(stDistSqr);
                        _cruiseLastPos = position;
                        _cruiseLastProgressAt = now;
                        NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Cruising", "Berthing",
                            "cruise-near-stuck", $"dist={stDist:F0}m");
                        if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Cruise near-station stuck (dist {stDist:F0}m) — forcing Berthing");
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                        SetMode(NavMode.Berthing, "near-stuck");
                        return;
                    }
                    _cruiseRecoveries++;
                    if (_cruiseRecoveries > cruiseMaxRecoveries) {
                        if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Cruise stuck ×{_cruiseRecoveries} — scatter/divert");
                        StuckDivert(rb, "cruise");
                        return;
                    }
                    // T-NS-WF06a: откат веером — первое чистое (сначала строго назад),
                    // иначе max клиренс. Слепой откат упирался в тот же склон (Сильфида).
                    _cruiseRecoverDir = ComputeRecoverDir(rb, stToTarget);
                    _cruiseRecoverUntil = now + cruiseRecoverSec;
                    _recoverStartPos = position;
                    _recoverArmed = true;
                    _cruiseLastPos = position;
                    _cruiseLastProgressAt = now;
                    // T-NS-LOG02: часы goal-watchdog НЕ сбрасываем (3 с отката назад
                    // тонут в 45-с окне; сброс голодал slow-триггер — лог 234308, 000A).
                    NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Cruising", "Cruising",
                        "cruise-stuck", $"recovery#{_cruiseRecoveries}");
                    if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Cruise stuck — backing off #{_cruiseRecoveries}");
                    return;
                }

                // T-NS-LOG02: contour-grind — движемся, но к цели не приближаемся
                // (лог 233351: 0010 +182 м за 130 с, 002B +51 м — огибают склон
                // по горизонтали к слепой точке, displacement-watchdog их не видит).
                // Не работает: в ожидании слота (свой таймаут), в окнах recovery/
                // scatter/retreat (часы сброшены их стартом), у самой цели (добирает advance).
                if (_wallWaitStartedAt <= 0f && now >= _cruiseRecoverUntil
                    && now >= _scatterUntil && (_retreatUntil <= 0f || now >= _retreatUntil)) {
                    if (_goalProgAt <= 0f || _navIdx != _goalProgIdx) {
                        _goalProgDist = dist;
                        _goalProgAt = now;
                        _goalProgIdx = _navIdx;
                    } else if (dist > navWpTol) {
                        float closing = (_goalProgDist - dist) / Mathf.Max(1f, now - _goalProgAt);
                        if (closing >= cruiseGoalCloseMin) {
                            _goalProgDist = dist;
                            _goalProgAt = now;
                        } else if (now - _goalProgAt > cruiseGoalStuckSec) {
                            _goalProgDist = dist;
                            _goalProgAt = now;
                            if (_goalSlowReplans >= cruiseGoalMaxReplans) {
                                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Cruise goal grind (close {closing:F1} m/s) — scatter/divert");
                                StuckDivert(rb, "cruise-goal");
                                return;
                            }
                            _goalSlowReplans++;
                            NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Cruising", "Cruising",
                                "nav-replan-slow", $"close={closing:F1}m/s#{_goalSlowReplans}");
                            if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Cruise goal grind (close {closing:F1} m/s) — replanning route");
                            // T-NS-LOG02d: петля на той же точке (лог 234308, 0031: дважды
                            // один W1) — зеркалим чёт/нечет развод графа + штрафуем
                            // провалившуюся цель в hotspot-память (legacy-скоринг тоже видит).
                            _graphParityFlip = !_graphParityFlip;
                            var tmSlow = NpcShipTrafficManager.Instance;
                            if (_navIdx < _navPlan.Count) tmSlow?.RecordHotspot(_navPlan[_navIdx]);
                            else if (tmSlow != null) tmSlow.RecordHotspot(position);
                            PlanRoute(CruiseTargetPos); // replan с ближней позиции
                            // T-NS-LOG02e: свежий замер к НОВОЙ цели (базовая линия от старой
                            // цели давала фантомный отрицательный closing — лог 235552, 0031).
                            // Счётчик медленных replan НЕ сбрасываем (петля всё равно закончится).
                            _goalProgDist = Vector3.Distance(position, NavGoal());
                            _goalProgAt = now;
                            _goalProgIdx = _navIdx;
                            return;
                        }
                    }
                }
            }

            // Проверить: вошли ли в OuterCommZone целевой станции?
            // T-PERF21: 5 Гц с фазовым разносом NPC; Rigidbody продолжает управляться каждый тик.
            if (now >= _nextCommZoneCheckAt) {
                _nextCommZoneCheckAt = now + 0.2f + ProbePhaseOffset() * 0.05f;
                var zone = ResolveCommZone();
                if (zone != null) {
                    float commRange = zone.CommRange;
                    if ((position - zone.transform.position).sqrMagnitude < commRange * commRange) {
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                        SetMode(NavMode.Berthing, "comm-zone");
                        return;
                    }
                }
            }

            // Если уже очень близко к станции — Berthing (fallback без зоны).
            // T-NS-NAV11: пока план не пройден — страховочная сетка advance.
            if (dist < 50f) {
                if (_navIdx < _navPlan.Count) { _navIdx++; return; }
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                SetMode(NavMode.Berthing, "near-station");
                return;
            }

            // T-NS-GATE04: ворота городов (триггер — дистанция до СТАНЦИИ, не точки).
            if (useCityGates && TryEnterGateApproach(rb, Mathf.Sqrt(stDistSqr))) return;

            // T-NS-WF08 + WF10: вход одним веером лидара (stagger — задел на 200+).
            // Вблизи цели не зондируем — там разбирается Berthing.
            // Слот занят → защёлка hover-wait (висим до слота/таймаута, не ползём).
            if (HandleWallApproach(rb, toTarget, dist, _navIdx < _navPlan.Count - 1 ? navWpTol : 100f)) return;

            // T-NS-DEPART9: горизонталь и вертикаль развязаны. Раньше направление бралось из
            // 3D-нормали (toTarget/dist): над точкой маршрута горизонтальная составляющая → 0,
            // её знак — физический шум, нос мечется, горизонталь ползёт. Теперь — XZ-вектор.
            Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);
            float flatDist = flat.magnitude;
            Vector3 dir = flatDist > 0.01f ? flat / flatDist : Vector3.zero;
            float speed = (flatDist > 200f && !wpBlockedAhead) ? CruiseSpeed : ApproachSpeed;
            // T-NS-DEPART5: на плече к курс-гейту держим высоту гейта (верх chimney) —
            // не снижаемся к профилю цели над доком/соседями.
            float holdY = HasDepartGate ? _navPlan[0].y : ProfileY() + 5f;
            float altHold = (holdY - position.y) * 0.5f;
            // T-NS-WF01 (D3): возврат к профилю — пологой глиссадой (returnVerticalCap вниз).
            // T-NS-DEPART9: набор — cruiseClimbCap; T-NS-ALT01 — поверх глобальные границы.
            float vyCruise = ClampVyToLimits(
                Mathf.Clamp(altHold, -returnVerticalCap, cruiseClimbCap), position.y);
            // T-NS-DEPART9: XZ точки уже под нами, а вертикаль ещё не добрана — не кружим
            // вокруг проекции (горизонталь = шум), а висим над точкой и набираем высоту.
            bool holdOverWaypoint = _navIdx < _navPlan.Count && flatDist < navWpTol
                && !FlyByWaypointReached(position, _navPlan[_navIdx]);
            Vector3 cruiseVel;
            if (holdOverWaypoint) {
                if (_wpHoldLoggedIdx != _navIdx) {
                    _wpHoldLoggedIdx = _navIdx;
                    if (NpcShipNavLog.Enabled) // T-NS-LOG03
                        NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Cruising", "Cruising",
                            "nav-wp-hold", $"idx={_navIdx} dy={(holdY - position.y):F0}m");
                }
                cruiseVel = new Vector3(0f, vyCruise, 0f);
            } else {
                // T-PERF53: только основной маршрут (Cruising) обходит городские боксы;
                // посадка/взлёт/гейты сюда не доходят и дома игнорируют по дизайну.
                cruiseVel = AvoidCityBlocks(position, new Vector3(dir.x * speed, vyCruise, dir.z * speed));
            }
            FlyTrafficCourse(rb, cruiseVel);
        }

        void TickBerth(Rigidbody rb) {
            // T-NS-STAB01: заход — «платформа»: корпус горизонтален каждый тик
            // (контакты козырька/кромки пада иначе копили тангаж/крен).
            LevelPlatformAttitude(rb);
            // T-NS-BERTH2: аварийный набор высоты после прерывания захода.
            // Запросы пада подавлены, пока не наберём высоту: повторный заход
            // начинается сверху (почти вертикальный спуск), а не в стену.
            if (_abortClimbRemaining > 0f) {
                float step = LiftSpeed * Time.fixedDeltaTime;
                rb.linearVelocity = new Vector3(0f, LiftSpeed, 0f);
                rb.angularVelocity = Vector3.zero;
                _abortClimbRemaining -= step;
                if (_abortClimbRemaining <= 0f) {
                    _abortClimbRemaining = 0f;
                    _lastBerthDist = float.MaxValue;
                    _berthNoProgressSince = Time.time;
                    rb.linearVelocity = Vector3.zero;
                    if (_berthAttempts >= berthMaxAttempts) {
                        DivertToNextStation(rb);
                    } else if (debugMode) {
                        Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Berthing go-around #{_berthAttempts} done — re-requesting pad");
                    }
                }
                return;
            }

            // Если пад не назначен — запросить у диспетчера (с троттлингом)
            if (string.IsNullOrEmpty(AssignedPadId)) {
                if (Time.time - _lastPadAssignAttemptTime < PAD_ASSIGN_RETRY_SEC) {
                    // T-NS-BERTH2: holding — ждём пад не на месте, а на высоте
                    // station.y + holdClearance (точка считается вживую каждый тик).
                    HoverAtHoldingAltitude(rb);
                    return;
                }
                _lastPadAssignAttemptTime = Time.time;
                var padId = TryAssignPadFromDispatcher();
                if (!string.IsNullOrEmpty(padId)) {
                    AssignedPadId = padId;
                    _berthPhase = BerthPhase.Overhead; // T-NS-CORRIDOR6: новый заход — всегда сверху
                    _holdingRetries = 0;
                    _lastBerthDist = float.MaxValue;
                    _berthNoProgressSince = Time.time;
                    Vector3 padPos = ResolvePadPos();
                    if (padPos != Vector3.zero) {
                        CruiseTargetPos = padPos;
                        // T-NS-NAV11: план исполнен (долетели) — чистим, дальше ведёт Berthing.
                        _navPlan.Clear();
                        _navIdx = 0;
                    }
                } else {
                    // T-NS-BERTH2: пад не дали — считаем holding-попытки, после лимита уходим
                    // на другую станцию вместо вечного зависания.
                    _holdingRetries++;
                    if (_holdingRetries >= holdingMaxRetries) {
                        _holdingRetries = 0;
                        if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Berthing holding gave up — diverting");
                        DivertToNextStation(rb);
                        return;
                    }
                    HoverAtHoldingAltitude(rb);
                    return;
                }
            }

            if (CruiseTargetPos == Vector3.zero) {
                // T-NS-BERTH2: пад назначен, но его позиции нет (конфиг сцены) —
                // считаем назначение битым и перезапрашиваем, а не висим вечно.
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Berthing pad '{AssignedPadId}' has no position — re-requesting");
                AssignedPadId = null;
                _lastBerthDist = float.MaxValue;
                rb.linearVelocity = Vector3.zero;
                return;
            }

            Vector3 toTarget = CruiseTargetPos - rb.position;
            float dist = toTarget.magnitude;

            // T-NS-PADS1: stale-pad guard — окно посадки могло истечь (Update в DockingWorld
            // сметает !used по landingWindowSec) или пад отжал игрок (T-NS08 displacement).
            // Без проверки корабль вслепую летит на чужой пад и докится поверх (dist < 1.5).
            var dwInstance = Docking.Core.DockingWorld.Instance;
            var shipForPad = Ship;
            if (dwInstance == null || shipForPad == null ||
                !dwInstance.GetAssignment(npcInstanceId, shipForPad.NetworkObjectId).HasValue) {
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Berthing pad stale (expired/displaced) — re-requesting");
                AssignedPadId = null;
                _lastBerthDist = float.MaxValue;
                rb.linearVelocity = Vector3.zero;
                return;
            }

            // T-NS-BERTH2: watchdog — сближение есть → прогресс (и продление окна посадки
            // из T-NS-PADS1); сближения нет дольше berthWatchdogSec → прерываем заход.
            if (dist < _lastBerthDist - berthMinProgressMeters) {
                _lastBerthDist = dist;
                _berthNoProgressSince = Time.time;
                dwInstance.RefreshNpcAssignment(npcInstanceId, shipForPad.NetworkObjectId);
            } else if (Time.time - _berthNoProgressSince > berthWatchdogSec) {
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Berthing watchdog: no progress for {berthWatchdogSec:F0}s at dist {dist:F1}m — aborting");
                AbortBerthApproach(rb);
                return;
            }

            // M3.2.12 + T-NS-NAV11: dist<50 — финиш только если план пройден
            // (иначе страховочная сетка advance — точки обычно берёт navWpTol выше).
            bool canDock = !string.IsNullOrEmpty(AssignedPadId) ? dist < 1.5f : dist < 3f;
            if (canDock) {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                var ship = Ship;
                // T-NS-PADS1: NPC-подтверждение касания — выставить used=true.
                // ConfirmTouchdown раньше вызывался только из игрокового RPC-пути
                // (DockingServer), поэтому окно NPC всегда истекало задним числом.
                // T-DOCKPAD02 (P1-9/10): stationId берём из НАЗНАЧЕНИЯ (раньше слали locationId —
                // SyncPadMarker не находил станцию, визуал не доходил до Occupied), а результат
                // touchdown проверяем: при Idle/WrongPad корабль НЕ кинематичим вслепую.
                var berthAssignment = dwInstance.GetAssignment(npcInstanceId, ship.NetworkObjectId);
                string berthStationId = berthAssignment.HasValue ? berthAssignment.Value.stationId : string.Empty;
                var touchdownStatus = dwInstance.ConfirmTouchdown(npcInstanceId, ship.NetworkObjectId, AssignedPadId, berthStationId);
                if (touchdownStatus.status != ProjectC.Docking.Dto.DockingStatus.Docked)
                {
                    if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Touchdown rejected status={touchdownStatus.status} pad={AssignedPadId} — aborting berth");
                    AbortBerthApproach(rb);
                    return;
                }
                ship.EnterDocked();
                SetMode(NavMode.Docked, "touchdown");
                return;
            }

            // T-NS-CORRIDOR6: заход через overhead-ворота (pad + clearance) + вертикальный
            // спуск в «трубе». Вместо слепой прямой через геометрию — горизонтальный подлёт
            // наверху (где свободно) и строго вертикальный финал. Watchdog/stale-guard выше
            // работают по 3D-дистанции до пада без изменений.
            Vector3 padPosCorridor = CruiseTargetPos; // = позиция пада (ставится при назначении)
            // T-NS-LOG02e: эскалация ворот — пад под козырьком/в кармане (лог 235552:
            // 0020/0012/0032 трижды clear=const + abort): каждая попытка заходит выше
            // на abortClimbMeters, вместо identical-retry в ту же стену. Вертикаль над
            // падом, не над пиком — лор цел. После berthMaxAttempts — divert как раньше.
            float gateExtra = abortClimbMeters * _berthAttempts;
            Vector3 gatePos = new Vector3(padPosCorridor.x, padPosCorridor.y + overheadClearanceMeters + gateExtra, padPosCorridor.z);
            Vector3 toPadFlat = new Vector3(padPosCorridor.x - rb.position.x, 0f, padPosCorridor.z - rb.position.z);
            float flatDist = toPadFlat.magnitude;

            if (_berthPhase == BerthPhase.Overhead) {
                // T-NS-DOCK01: зонд в Overhead — стена на пути к воротам видна сразу,
                // уходим на go-around, не ждём 20 с watchdog'а. Stagger по кораблям.
                if (berthOverheadProbe && Time.time >= _berthProbeNextAt) {
                    _berthProbeNextAt = Time.time + 0.5f + ProbePhaseOffset();
                    float gateDist0 = Vector3.Distance(rb.position, gatePos);
                    float gateClear = RayClear(rb.position, gatePos);
                    if (gateClear < Mathf.Min(berthOverheadProbeDist, Mathf.Max(0f, gateDist0 - 1f))) {
                        NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Berthing", "Berthing",
                            "berth-overhead-blocked", $"clear={gateClear:F0}m");
                        if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Berthing overhead blocked (clear {gateClear:F0}m) — aborting");
                        AbortBerthApproach(rb);
                        return;
                    }
                }
                if (flatDist < corridorRadiusMeters
                    && Mathf.Abs(rb.position.y - gatePos.y) < corridorGateToleranceMeters) {
                    _berthPhase = BerthPhase.Descend;
                    if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Berthing corridor: Overhead → Descend");
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    return;
                }
                // К воротам — та же скоростная формула, что была у прямой (без сюрпризов).
                Vector3 toGate = gatePos - rb.position;
                float gateDist = toGate.magnitude;
                if (gateDist < 0.01f) {
                    rb.linearVelocity = Vector3.zero;
                    return;
                }
                float gateSpeed = Mathf.Min(ApproachSpeed, gateDist * 2f);
                rb.linearVelocity = toGate.normalized * gateSpeed;
                rb.angularVelocity = Vector3.zero;
                return;
            }

            // Descend: строго вертикальный спуск + capped lateral-коррекция (держит «трубу»).
            // Выпали из трубы (сдвинули корпусом) — вернуться в Overhead, а не тянуть диагональ.
            if (flatDist > corridorRadiusMeters * 1.5f) {
                _berthPhase = BerthPhase.Overhead;
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Berthing corridor: out of pipe — back to Overhead");
                return;
            }
            float dyAbovePad = rb.position.y - padPosCorridor.y;
            float descendSpeed = dyAbovePad > 0f ? -Mathf.Min(ApproachSpeed, Mathf.Max(1f, dyAbovePad * 0.5f)) : 0f;
            Vector3 lateral = flatDist > 0.01f ? toPadFlat.normalized * Mathf.Min(descendLateralCap, flatDist * 0.5f) : Vector3.zero;
            rb.linearVelocity = new Vector3(lateral.x, descendSpeed, lateral.z);
            rb.angularVelocity = Vector3.zero;
        }

        // === T-NS-BERTH2: helpers — прерывание захода, divert, holding ===

        /// <summary>
        /// Прервать заход: освободить пад, начать относительный набор высоты.
        /// ReleaseAssignment напрямую (не ReleaseNpcAssignment): корабль в полёте,
        /// ExitDocked-паттерн с _lastUndockTime здесь не нужен.
        /// </summary>
        void AbortBerthApproach(Rigidbody rb) {
            // T-NS-LOG01: смены режима нет — пишем событие вручную (видно в SUMMARY).
            NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Berthing", "Berthing",
                "berth-abort", $"attempt={_berthAttempts + 1}");
            _berthAttempts++;
            var dw = Docking.Core.DockingWorld.Instance;
            var ship = Ship;
            if (dw != null && ship != null) dw.ReleaseAssignment(npcInstanceId, ship.NetworkObjectId);
            AssignedPadId = null;
            _lastBerthDist = float.MaxValue;
            _abortClimbRemaining = abortClimbMeters;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        /// <summary>
        /// T-NS-NAV12a: stuck-диагноз затора. Первый за leg — scatter (радиальный
        /// разлёт с чистого места, leg продолжается); второй — divert (разлёт не помог).
        /// </summary>
        void StuckDivert(Rigidbody rb, string cause) {
            _legStuckCount++;
            _cruiseRecoveries = 0;
            _goalProgAt = 0f; // T-NS-LOG02: после scatter/divert — свежий замер
            // T-NS-NAV12b: точка затора — в hotspot-память (навигатор обойдёт впредь).
            NpcShipTrafficManager.Instance?.RecordHotspot(rb.position);
            ResetWallState(); // слот отпустить в любом случае
            if (_legStuckCount >= 2) {
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Stuck ×{_legStuckCount} ({cause}) — diverting");
                _legStuckCount = 0;
                if (CurrentMode == NavMode.Cruising)
                    NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Cruising", "Cruising",
                        "stuck-divert", cause);
                else SetMode(NavMode.Cruising, "stuck-divert", cause);
                DivertToNextStation(rb);
                return;
            }
            // Jailbreak: разлёт от соседей + в просвет лидара, зонд и watchdog молчат.
            _scatterDir = ComputeScatterDir(rb);
            _scatterUntil = Time.time + scatterSec;
            _wallCooldownUntil = _scatterUntil + 5f;
            _cruiseLastPos = rb.position;
            _cruiseLastProgressAt = Time.time;
            if (CurrentMode == NavMode.Cruising)
                NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Cruising", "Cruising",
                    "scatter", cause);
            else SetMode(NavMode.Cruising, "scatter", cause);
            if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Stuck ({cause}) — scattering");
        }

        // T-PERF06/6: буфер broadphase для разлёта (QueryNearby больше не аллоцирует).
        private readonly List<NpcShipController> _nearbyScratch = new List<NpcShipController>(16);

        /// <summary>
        /// T-NS-NAV12a: направление разлёта — от ближайшего соседа, проверенное
        /// лидаром (чтобы не разлететься в соседнюю скалу). Никого рядом —
        /// чистый просвет лидара. Горизонталь (лор: без набора высоты).
        /// </summary>
        Vector3 ComputeScatterDir(Rigidbody rb) {
            Vector3 away = Vector3.zero;
            float bestD = float.MaxValue;
            NpcShipZoneRegistry.QueryNearby(rb.position, 500f, _nearbyScratch);
            var near = _nearbyScratch;
            for (int i = 0; i < near.Count; i++) {
                var o = near[i];
                if (o == null || o == this) continue;
                float d = Vector3.Distance(rb.position, o.transform.position);
                if (d < bestD) { bestD = d; away = rb.position - o.transform.position; }
            }
            away.y = 0f;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            else fwd.Normalize();
            if (away.sqrMagnitude < 0.001f) {
                LidarScan(rb.position, fwd, scatterSpeed * scatterSec + wallClearance,
                    fwd, out Vector3 open, out _, out _, out _, out _);
                return open;
            }
            away.Normalize();
            float look = scatterSpeed * scatterSec + wallClearance;
            LidarScan(rb.position, away, look, away, out Vector3 best, out _, out _, out _, out _);
            return best;
        }

        /// <summary>
        /// Уйти на другую станцию после исчерпания попыток: следующий leg расписания
        /// (пинг-понг routes[0]) + Cruising с набранной высоты. Станции нет — висеть
        /// на месте, режим не менять (не strandим корабль).
        /// </summary>
        void DivertToNextStation(Rigidbody rb) {
            _berthAttempts = 0;
            _holdingRetries = 0;
            _abortClimbRemaining = 0f;
            // T-NS-WF10: уходим на другую станцию — слот не держим (страховка,
            // ResetWallState уже отпустил, но divert зовётся и из Berthing).
            NpcShipTrafficManager.Instance?.ReleaseWallSlot(npcInstanceId);
            _lastBerthDist = float.MaxValue;
            _berthNoProgressSince = Time.time;
            AdvanceScheduleForCurrentNpc();
            var station = ResolveTargetStation();
            if (station.HasValue) {
                SetCruiseTarget(station.Value);
                SetMode(NavMode.Cruising, "divert");
                if (debugMode) {
                    var st = NpcShipWorld.Instance?.GetNpc(npcInstanceId);
                    Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Diverting to {(st != null ? st.CurrentRoute.toLocationId : "?")}");
                }
            } else {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Divert failed: no station — holding");
            }
        }

        /// <summary>
        /// Holding-зависание: вертикальная «труба» к station.y + holdClearance.
        /// Точка считается вживую каждый тик — мировых Vector3 не храним (F8-безопасно).
        /// </summary>
        void HoverAtHoldingAltitude(Rigidbody rb) {
            LevelPlatformAttitude(rb); // T-NS-STAB01: holding — тоже платформа
            var station = ResolveTargetStation();
            if (!station.HasValue) {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                return;
            }
            float targetY = station.Value.y + holdClearanceMeters;
            float dy = targetY - rb.position.y;
            // T-NS-ALT01: holding — тоже внутри границ.
            float vy = ClampVyToLimits(dy > 2f ? LiftSpeed : dy < -2f ? -2f : 0f, rb.position.y);
            rb.linearVelocity = new Vector3(0f, vy, 0f);
            rb.angularVelocity = Vector3.zero;
        }

        Vector3? ResolveTargetStation() {
            var state = NpcShipWorld.Instance?.GetNpc(npcInstanceId);
            if (state == null || string.IsNullOrEmpty(state.CurrentRoute.toLocationId)) return null;
            var station = Docking.Network.DockingZoneRegistry.GetByLocation(state.CurrentRoute.toLocationId);
            if (station == null) return null;
            return station.transform.position;
        }

        OuterCommZone ResolveCommZone() {
            var state = NpcShipWorld.Instance?.GetNpc(npcInstanceId);
            if (state == null || string.IsNullOrEmpty(state.CurrentRoute.toLocationId)) return null;
            string locationId = state.CurrentRoute.toLocationId;
            // T-PERF17: ссылка на компонент не зависит от Floating Origin; ищем заново
            // только при смене маршрута или уничтожении зоны, а не на каждом FixedUpdate.
            if (_commZone != null && _commZoneLocationId == locationId) return _commZone;
            var station = Docking.Network.DockingZoneRegistry.GetByLocation(locationId);
            if (station == null) return null;
            _commZoneLocationId = locationId;
            _commZone = station.GetComponentInChildren<OuterCommZone>(true);
            return _commZone;
        }

        string TryAssignPadFromDispatcher() {
            var state = NpcShipWorld.Instance?.GetNpc(npcInstanceId);
            if (state == null || string.IsNullOrEmpty(state.CurrentRoute.toLocationId)) return null;
            var station = Docking.Network.DockingZoneRegistry.GetByLocation(state.CurrentRoute.toLocationId);
            if (station == null || Docking.Core.DockingWorld.Instance == null) return null;
            var ship = Ship;
            if (ship == null) return null;
            return Docking.Core.DockingWorld.Instance.AssignPadForNpc(
                station, ship, ship.ShipFlightClass, npcInstanceId);
        }

        Vector3 ResolvePadPos() {
            var state = NpcShipWorld.Instance?.GetNpc(npcInstanceId);
            if (state == null || string.IsNullOrEmpty(state.CurrentRoute.toLocationId)) return Vector3.zero;
            var station = Docking.Network.DockingZoneRegistry.GetByLocation(state.CurrentRoute.toLocationId);
            if (station == null || string.IsNullOrEmpty(AssignedPadId)) return Vector3.zero;
            var pads = station.GetComponentsInChildren<DockingPadTriggerBox>(true);
            for (int i = 0; i < pads.Length; i++) {
                if (pads[i].PadId == AssignedPadId) return pads[i].transform.position;
            }
            return Vector3.zero;
        }

        void AdvanceScheduleForCurrentNpc() {
            var state = NpcShipWorld.Instance?.GetNpc(npcInstanceId);
            if (state == null) return;
            var schedule = NpcShipWorld.Instance?.GetSchedule(npcInstanceId);
            if (schedule == null || schedule.routes == null || schedule.routes.Length == 0) return;
            int len = schedule.routes.Length;

            // T-NS-ROUTES5: один leg (классика M3.2) — пинг-понг туда-обратно, бит-в-бит как раньше.
            if (len == 1) {
                var route = schedule.routes[0];
                state.ScheduleIndex++;
                ProjectC.PeacefulShip.Core.NpcShipRoute next;
                if (state.ScheduleIndex % 2 == 1) {
                    next = new ProjectC.PeacefulShip.Core.NpcShipRoute {
                        fromLocationId = route.toLocationId,
                        toLocationId = route.fromLocationId,
                        dwellTimeSec = route.dwellTimeSec,
                        dwellRandomAddMinSec = route.dwellRandomAddMinSec,
                        dwellRandomAddMaxSec = route.dwellRandomAddMaxSec,
                        flightDurationSec = route.flightDurationSec,
                        preferredShipClass = route.preferredShipClass,
                        demandCategory = route.demandCategory
                    };
                } else {
                    next = route;
                }
                // Guard: цели нет в реестре — остаёмся на текущем leg, не strandим в hover.
                if (!HasStation(next.toLocationId)) {
                    state.ScheduleIndex--;
                    if (debugMode) Debug.LogWarning($"[NpcShipController:NPC:{npcInstanceId:X}] Schedule advance blocked: no station '{next.toLocationId}' — staying");
                    _scheduleAdvancedAfterDock = true;  // M3.2.11: не дать Docked handlerу advance снова
                    return;
                }
                state.CurrentRoute = next;
                _scheduleAdvancedAfterDock = true;  // M3.2.11: не дать Docked handlerу advance снова
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Schedule advanced to {state.CurrentRoute.toLocationId}");
                return;
            }

            // T-NS-ROUTES5: мульти-leg — последовательный обход (Loop; RoundTrip с >1 leg —
            // замкнутая цепочка как у Courier) или случайный вход (RandomFromPool).
            // Legs в неизвестные станции пропускаем; если битые все — остаёмся, не strandим.
            bool random = schedule.scheduleType == NpcShipSchedule.ScheduleType.RandomFromPool;
            int start = random ? Random.Range(0, len) : (state.ScheduleIndex + 1) % len;
            for (int attempt = 0; attempt < len; attempt++) {
                int idx = (start + attempt) % len;
                var candidate = schedule.routes[idx];
                if (HasStation(candidate.toLocationId)) {
                    state.ScheduleIndex = idx;
                    state.CurrentRoute = candidate;
                    _scheduleAdvancedAfterDock = true;  // M3.2.11: не дать Docked handlerу advance снова
                    if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Schedule advanced to {state.CurrentRoute.toLocationId} (leg {idx})");
                    return;
                }
            }
            if (debugMode) Debug.LogWarning($"[NpcShipController:NPC:{npcInstanceId:X}] Schedule advance blocked: no known stations in {len} legs — staying");
            _scheduleAdvancedAfterDock = true;  // M3.2.11: не дать Docked handlerу advance снова
        }

        /// <summary>T-NS-ROUTES5: есть ли станция с таким locationId в реестре (защита от strand).</summary>
        bool HasStation(string locationId) {
            if (string.IsNullOrEmpty(locationId)) return false;
            return Docking.Network.DockingZoneRegistry.GetByLocation(locationId) != null;
        }

        // === M3.2.15: resolve DwellTime from schedule + random ===

        /// <summary>
        /// Вычисляет DwellTime при входе в Docked:
        /// base = route.dwellTimeSec + Random(dwellRandomAddMinSec, dwellRandomAddMaxSec),
        /// clamped to schedule.minDwellTimeSec..maxDwellTimeSec.
        /// Если schedule или route недоступны — fallback 60s.
        /// </summary>
        void ResolveDwellTime()
        {
            var state = NpcShipWorld.Instance?.GetNpc(npcInstanceId);
            var schedule = NpcShipWorld.Instance?.GetSchedule(npcInstanceId);
            if (state == null || schedule == null)
            {
                DwellTime = 60f;
                return;
            }

            var route = state.CurrentRoute;
            float baseDwell = route.dwellTimeSec;
            float randomAdd = 0f;
            if (route.dwellRandomAddMaxSec > 0f)
            {
                float minAdd = Mathf.Max(0f, route.dwellRandomAddMinSec);
                float maxAdd = Mathf.Max(minAdd, route.dwellRandomAddMaxSec);
                randomAdd = Random.Range(minAdd, maxAdd);
            }
            DwellTime = Mathf.Clamp(baseDwell + randomAdd,
                schedule.minDwellTimeSec, schedule.maxDwellTimeSec);

            if (debugMode)
                Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] DwellTime resolved: " +
                          $"base={baseDwell:F0} + random={randomAdd:F0} = {baseDwell + randomAdd:F0}s " +
                          $"(clamped [{schedule.minDwellTimeSec:F0}..{schedule.maxDwellTimeSec:F0}] → {DwellTime:F0}s)");
        }

        // === T-CARGO-NPC-01: dwell cargo trade (unload + load) ===
        // Вызывается из NavTick.Docked ровно ОДИН раз за docking (флаг _cargoTradeDone).
        // Делегирует всю работу NpcCargoService.RunDwellTrade (D31: unload → load).
        // Backward compat: если schedule.cargoTrade == null → no-op (старое M3.2 поведение).
        void RunDwellCargoTrade() {
            if (NpcCargoService.Instance == null) {
                Debug.LogWarning($"[NpcShipController:NPC:{npcInstanceId:X}] T-CARGO-NPC-01 SKIP: NpcCargoService.Instance==null");
                return;
            }
            var schedule = NpcShipWorld.Instance?.GetSchedule(npcInstanceId);
            if (schedule == null) {
                Debug.LogWarning($"[NpcShipController:NPC:{npcInstanceId:X}] T-CARGO-NPC-01 SKIP: schedule==null");
                return;
            }

            // T-CARGO-NPC-01 fix #2 (2026-07-03): lazy-init через GetOrInitCargoTrade().
            // Работает даже если SO был загружен до auto-fill логики (OnEnable пропустил).
            var trade = schedule.GetOrInitCargoTrade();
            if (trade == null) return; // M3.2 backward compat (недостижимо — GetOrInit всегда != null)

            var state = NpcShipWorld.Instance?.GetNpc(npcInstanceId);
            if (state == null) return;
            var ship = Ship;
            if (ship == null) return;

            // locationId = текущая станция (где NPC docked прямо сейчас).
            // ВАЖНО: AdvanceScheduleForCurrentNpc() сработал выше и переключил CurrentRoute
            // на СЛЕДУЮЩИЙ leg — значит CurrentRoute.fromLocationId теперь = текущая станция
            // (откуда летим дальше), а CurrentRoute.toLocationId = следующая.
            // Берём fromLocationId (post-advance), иначе будем торговать на чужой станции.
            string locationId = state.CurrentRoute.fromLocationId;
            if (string.IsNullOrEmpty(locationId)) {
                Debug.LogWarning($"[NpcShipController:NPC:{npcInstanceId:X}] T-CARGO-NPC-01 SKIP: locationId empty " +
                                 $"(route.from='{state.CurrentRoute.fromLocationId}' route.to='{state.CurrentRoute.toLocationId}', " +
                                 $"scheduleId='{schedule.scheduleId}')");
                return;
            }

            // ShipClass — из ResolvedCargoClass (для CargoData/CargoLimits).
            var shipClass = ship.ResolvedCargoClass;

            int buyItemCount = trade.buyItems != null ? trade.buyItems.Length : 0;
            if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] T-CARGO-NPC-01 DwellTrade START: loc='{locationId}' " +
                      $"shipClass={shipClass} buyItems={buyItemCount} sellAll={trade.sellAllOnArrival} " +
                      $"buyConfigured={trade.buyConfiguredItemsAfterSell} randomTrade={trade.randomTradeItems} " +
                      $"unlimited={trade.useUnlimitedCredits} " +
                      $"scheduleId='{schedule.scheduleId}' cargo='{trade.GetType().Name}'");

            NpcCargoService.Instance.RunDwellTrade(
                npcInstanceId, ship.NetworkObjectId, shipClass, locationId, trade);

            // T-CARGO-NPC-01 fix #5 (2026-07-03): пост-лог с резюме. Юзеру видна причина skip'а
            // даже если service вернул пустой отчёт.
            // MARKET-ID-REFACTOR: нормализуем locationId для проверки.
            var tw = TradeWorld.Instance;
            string normLocId = MarketConfigCollector.NormalizeLocationId(locationId);
            string twStatus = tw == null ? "NULL (MarketServer not spawned?)" :
                              tw.Markets != null && tw.Markets.ContainsKey(normLocId) ? $"OK ({tw.Markets.Count} markets)" :
                              $"MISSING (locationId='{locationId}' not in any MarketConfig)";
            if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] T-CARGO-NPC-01 DwellTrade END: loc='{locationId}' " +
                      $"TradeWorld={twStatus}");
        }

// === T-NS-AV02: ship-to-ship avoidance maneuver ===

        /// <summary>Raycast-веер для поиска самого открытого направления (выход из Π-доков).</summary>
        Vector3 ComputeEscapeDir(Vector3 pos)
        {
            Vector3 bestDir = Vector3.zero;
            float bestDist = 0f;
            Vector3 origin = pos + Vector3.up * 2f;

            for (int i = 0; i < avoidEscapeRays; i++)
            {
                float angle = i * (360f / avoidEscapeRays) * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                if (Physics.Raycast(origin, dir, out var hit, avoidEscapeMaxDist, EffectiveWallMask))
                {
                    if (hit.distance > bestDist) { bestDist = hit.distance; bestDir = dir; }
                }
                else if (avoidEscapeMaxDist > bestDist)
                {
                    bestDist = avoidEscapeMaxDist; bestDir = dir;
                }
            }
            return bestDir.sqrMagnitude > 0.001f ? bestDir : Vector3.zero;
        }

        void EnterAvoid(Rigidbody rb, NpcShipController other) {
            _resumeMode = (CurrentMode == NavMode.Avoiding || CurrentMode == NavMode.AvoidYield)
                ? NavMode.Cruising : CurrentMode;
            _avoidOther = other;
            _avoidBuild = null;
            _nextSeparationAt = 0f;
            // T-NS-WF04b: из обхода запоминаем касательную — манёвр не отбросит назад в кучу.
            _avoidHasWallDir = (CurrentMode == NavMode.WallFollow);
            if (_avoidHasWallDir) _avoidWallDir = _wallMoveDir;

            // T-NS-BZ05: приоритет — выше делает full avoidance, ниже yield'ит
            if (npcInstanceId < other.NpcInstanceId && other.CanSeparateFor(this))
            {
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] YIELD to {other.NpcInstanceId:X} " +
                    $"(myPrio={AvoidancePriority} otherPrio={other.AvoidancePriority})");
                _avoidPhaseEnteredAt = Time.time;
                _avoidStartedAt = Time.time;
                SetMode(NavMode.AvoidYield, "yield-ship", NpcShipNavLog.Enabled ? $"vs={other.gameObject.name}:{other.NpcInstanceId:X}" : ""); // T-NS-LOG03
                return;
            }

            if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] AVOID {other.NpcInstanceId:X} " +
                $"(myPrio={AvoidancePriority} otherPrio={other.AvoidancePriority})");
            _avoidPhase = AvoidPhase.Separate;
            _avoidPhaseEnteredAt = Time.time;
            _avoidStartedAt = Time.time;
            CountAvoidCycle();
            // T-NS-WF07: второй участник в detail — видно пары (кто кого держит).
            SetMode(NavMode.Avoiding, "avoid-ship", NpcShipNavLog.Enabled ? $"vs={other.gameObject.name}:{other.NpcInstanceId:X}" : ""); // T-NS-LOG03
        }

        void EnterAvoid(Rigidbody rb, NpcProximityZoneBuilds build) {
            _resumeMode = (CurrentMode == NavMode.Avoiding || CurrentMode == NavMode.AvoidYield)
                ? NavMode.Cruising : CurrentMode;
            _avoidOther = null;
            _avoidBuild = build;
            _avoidHasWallDir = false;
            _avoidFromPos = build.ClosestPoint(rb.position);
            _escapeDir = ComputeEscapeDir(rb.position);
            // Здания всегда имеют приоритет 0 → корабль всегда делает full avoidance
            _avoidPhase = AvoidPhase.Separate;
            _avoidPhaseEnteredAt = Time.time;
            _avoidStartedAt = Time.time;
            CountAvoidCycle();
            SetMode(NavMode.Avoiding, "avoid-build");
        }

        /// <summary>
        /// T-NS-AVOID4: входы в avoidance внутри окна — одна серия затора (счётчик для эскалации).
        /// </summary>
        void CountAvoidCycle() {
            if (Time.time - _lastAvoidResumeAt < avoidEscalationWindowSec) _avoidCycles++;
            else _avoidCycles = 1;
        }

        /// <summary>Yield: низкий приоритет — стоим и ждём пока high-priority корабль уедет.</summary>
        void TickAvoidYield(Rigidbody rb) {
            LevelPlatformAttitude(rb); // T-NS-STAB01: ожидание уступки — платформа
            if (Time.time - _avoidStartedAt > avoidTimeout) { ResumeFromAvoid(rb, false); return; }
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            if (IsClearOfConflict()) ResumeFromAvoid(rb, true);
            else if (_avoidOther != null && !_avoidOther.CanSeparateFor(this)) {
                _nextSeparationAt = 0f;
                _avoidStartedAt = Time.time;
                _avoidPhaseEnteredAt = Time.time;
                SetMode(NavMode.Avoiding, "yield-blocked");
            }
        }

        Vector3 ShipSeparationVelocity(Rigidbody rb) {
            Vector3 pos = rb.position;
            Vector3 away = pos - _avoidOther.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = npcInstanceId < _avoidOther.NpcInstanceId ? Vector3.left : Vector3.right;
            away.Normalize();
            Vector3 forward = Vector3.ProjectOnPlane(rb.rotation * Vector3.forward, Vector3.up).normalized;
            Vector3 preferred = _avoidHasWallDir ? Vector3.Lerp(away, _avoidWallDir, avoidWallBlend)
                : away + Vector3.Cross(Vector3.up, forward) * Mathf.Max(0f, -Vector3.Dot(away, forward));
            const float horizon = 3f;
            float length = avoidSeparateSpeed * horizon;
            float width = TerrainHalfWidth();
            var zone = ProximityZone;
            zone.FindClosestConflict(out _);
            float best = 0f;
            Vector3 motion = Vector3.zero;
            foreach (float angle in SeparationAngles) {
                Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * away;
                float terrain = WallDistance(pos, direction, length, width);
                Vector3 velocity = direction * avoidSeparateSpeed;
                float clear = Mathf.Min(1f, Mathf.Min(terrain / Mathf.Max(1f, length), zone.SafeSeconds(velocity, horizon, _avoidOther.NpcInstanceId) / horizon));
                float score = clear * (2f + Vector3.Dot(direction, preferred.normalized));
                if (score > best) { best = score; motion = velocity * clear; }
            }
            return motion;
        }

        void TickAvoid(Rigidbody rb) {
            // Предохранитель — не зависаем в манёвре
            if (Time.time - _avoidStartedAt > avoidTimeout) { ResumeFromAvoid(rb, false); return; }

            if (_avoidBuild == null) {
                if (_avoidOther == null) { ResumeFromAvoid(rb, true); return; }
                if (Time.time >= _nextSeparationAt) {
                    if (IsClearOfConflict()) { ResumeFromAvoid(rb, true); return; }
                    _nextSeparationAt = Time.time + wallProbeIntervalSec;
                    _separationVelocity = ShipSeparationVelocity(rb);
                }
                // T-NS-DEPART6+7: нос и скорость — по вектору расхождения после slew
                // (раньше нос был заморожен: корабль ехал бортом; цель носа — фактическая скорость).
                Vector3 sepVelocity = SlewHorizontalVelocity(rb, _separationVelocity);
                if (sepVelocity.x * sepVelocity.x + sepVelocity.z * sepVelocity.z > 0.01f) {
                    float sepYaw = Mathf.Atan2(sepVelocity.x, sepVelocity.z) * Mathf.Rad2Deg;
                    float sepNext = Mathf.MoveTowardsAngle(rb.rotation.eulerAngles.y, sepYaw, MaxYawRate * Time.fixedDeltaTime);
                    rb.MoveRotation(Quaternion.AngleAxis(sepNext, Vector3.up));
                }
                rb.linearVelocity = sepVelocity;
                rb.angularVelocity = Vector3.zero;
                return;
            }

            // Горизонтальный вектор "от препятствия"
            Vector3 away = rb.position - _avoidFromPos;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = -transform.forward;
            away.Normalize();

            // T-NS-BZ07: blend с escape-направлением (выход из Π-доков).
            // T-NS-WF04b: из WallFollow — blend с касательной стены (прогресс
            // вдоль склона вместо отскока назад в кучу).
            Vector3 moveDir = away;
            if (_avoidHasWallDir && _avoidWallDir.sqrMagnitude > 0.001f)
                moveDir = Vector3.Lerp(away, _avoidWallDir.normalized, avoidWallBlend).normalized;
            else if (_escapeDir.sqrMagnitude > 0.001f)
                moveDir = Vector3.Lerp(away, _escapeDir, avoidEscapeBlend).normalized;

            // T-NS-STAB01: манёвр у здания — тоже платформа.
            LevelPlatformAttitude(rb);
            float t = Time.time - _avoidPhaseEnteredAt;
            switch (_avoidPhase) {
                case AvoidPhase.Separate:
                    // T-NS-AVOID4: эскалация — горизонтально не разошлись за серию
                    // входов → уходим вверх, где свободно (замер R11: 300 м+ над падами).
                    if (_avoidCycles >= avoidEscalateAfter) {
                        rb.linearVelocity = new Vector3(0f, LiftSpeed, 0f);
                    } else {
                        rb.linearVelocity = new Vector3(moveDir.x * avoidSeparateSpeed, 0f, moveDir.z * avoidSeparateSpeed);
                    }
                    rb.angularVelocity = Vector3.zero;
                    if (t >= avoidSeparateTime) { _avoidPhase = AvoidPhase.Stop; _avoidPhaseEnteredAt = Time.time; }
                    break;
                case AvoidPhase.Stop:
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    if (t >= avoidStopTime) { _avoidPhase = AvoidPhase.BackOff; _avoidPhaseEnteredAt = Time.time; }
                    break;
                case AvoidPhase.BackOff:
                    rb.linearVelocity = new Vector3(moveDir.x * avoidBackOffSpeed, 0f, moveDir.z * avoidBackOffSpeed);
                    rb.angularVelocity = Vector3.zero;
                    if (t >= avoidBackOffTime) {
                        if (IsClearOfConflict()) ResumeFromAvoid(rb, true);
                        else { _avoidPhase = AvoidPhase.Separate; _avoidPhaseEnteredAt = Time.time; }
                    }
                    break;
            }
        }

        bool IsClearOfConflict() {
            if (_avoidOther != null) {
                var pz = ProximityZone;
                var oz = _avoidOther.ProximityZone;
                if (pz == null || oz == null) return true;
                return pz.IsClearOf(oz);
            }
            if (_avoidBuild != null) {
                var pz = ProximityZone;
                if (pz == null) return true;
                return pz.IsClearOf(_avoidBuild);
            }
            return true;
        }

        /// <summary>
        /// T-NS-AVOID4: выход из манёвра с разрывом петли: cooldown на новые конфликты,
        /// при чистом выходе — сброс счётчика серии затора.
        /// </summary>
        void ResumeFromAvoid(Rigidbody rb, bool cleared) {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            _avoidOther = null;
            _avoidBuild = null;
            _avoidHasWallDir = false;
            _lastAvoidResumeAt = Time.time;
            // T-NS-WF04: после таймаута — длинный кулдаун: корабль уходит прямо
            // из кучи, а не клюёт соседей через 2.5 с (пинг-понг из лога).
            _avoidCooldownUntil = Time.time + (cleared ? avoidCooldownSec : avoidTimeoutCooldownSec);
            if (cleared) _avoidCycles = 0;
            // Возврат на прошлый маршрут: прежний режим + прежняя CruiseTargetPos (не менялась)
            SetMode(_resumeMode == NavMode.Avoiding || _resumeMode == NavMode.AvoidYield ? NavMode.Cruising : _resumeMode,
                cleared ? "avoid-clear" : "avoid-timeout");
        }

        // === T-NS-WF01: wall-follow — латеральный обход гор/скал ===

        /// <summary>Сдвиг фазы проб по кораблям (stagger): не все зондируют в один тик.</summary>
        float ProbePhaseOffset() => (float)(npcInstanceId % 10UL) * 0.02f;

        /// <summary>Дальность зонда от скорости (с клампом).</summary>
        float WallLookAhead() => Mathf.Clamp(CruiseSpeed * wallLookAheadSec, wallLookAheadMin, wallLookAheadMax);

        /// <summary>
        /// Фильтр попаданий зонда: корабли (свой/чужой) — не стены, их ведёт proximity.
        /// Триггеры уже отсечены QueryTriggerInteraction.Ignore. Террейн и non-convex
        /// меши бьются лучом без ограничений (в отличие от Collider.ClosestPoint).
        /// </summary>
        private const int MaxWallHitBufferSize = 256;
        private static RaycastHit[] _wallHitBuffer = new RaycastHit[MaxWallHitBufferSize];
        private static readonly Collider[] _startOverlapBuffer = new Collider[16];

        float TerrainHalfWidth() {
            var zone = ProximityZone;
            float hull = zone == null ? wallProbeRadius : HorizontalFootprint(zone.GetShipBounds());
            return Mathf.Max(wallProbeRadius, hull) + wallClearance;
        }

        float WallDistance(Vector3 origin, Vector3 direction, float length, float halfWidth = 0f) {
            Vector3 rail = halfWidth > 0f ? Vector3.Cross(Vector3.up, direction).normalized * Mathf.Max(0f, halfWidth - wallProbeRadius) : Vector3.zero;
            Vector3 left = origin - rail, right = origin + rail;
            int mask = EffectiveWallMask;
            // T-PERF43: один NonAlloc-запрос вместо пары Cast + NonAlloc — раньше при первом
            // попадании по кораблю сцена проходилась дважды. Результат тот же: ближайшая стена.
            int count;
            while (true) {
                count = halfWidth > 0f
                    ? Physics.CapsuleCastNonAlloc(left, right, wallProbeRadius, direction, _wallHitBuffer, length, mask, QueryTriggerInteraction.Ignore)
                    : Physics.RaycastNonAlloc(origin, direction, _wallHitBuffer, length, mask, QueryTriggerInteraction.Ignore);
                if (count < _wallHitBuffer.Length || _wallHitBuffer.Length >= MaxWallHitBufferSize) break;
                using (WallHitBufferGrowMarker.Auto())
                    System.Array.Resize(ref _wallHitBuffer, _wallHitBuffer.Length * 2);
            }
            float nearest = float.PositiveInfinity;
            for (int index = 0; index < count; index++) {
                var candidate = _wallHitBuffer[index];
                if (candidate.distance < nearest && IsWallCollider(candidate.collider)) nearest = candidate.distance;
            }
            return nearest;
        }

        /// <summary>Тот же фильтр стен, но по коллайдеру (для Overlap-проверок).</summary>
        bool IsWallCollider(Collider c) {
            if (c == null) return false;
            // T-PERF41: у статических стен/домов/рельефа нет Rigidbody, а у каждого корабля он есть.
            // Быстрый выход без подъёма GetComponentInParent<ShipController>() по сотням домов STW.
            if (c.attachedRigidbody == null) return true;
            return c.GetComponentInParent<ShipController>() == null;
        }

        private struct LidarProbe {
            public Vector3 origin;
            public Vector3 keepDirection;
            public Vector3 starboard;
            public float width;
            public float flankBias;
            public float centerClear;
            public float downClear;
            public float flatMin;
        }

        /// <summary>
        /// T-NS-WF08: «лидар» — веер тонких лучей вокруг курса к цели (горизонталь).
        /// Возвращает лучшее направление (VFH-lite): клиренс − отклонение от цели
        /// + инерция прошлого курса (держит сторону обхода без rule-of-side).
        /// centerClear/minClear — эффективные (минус wallClearance на габарит корпуса).
        /// Корабли в веере — не стены (их ведёт proximity): считаются чистыми.
        /// </summary>
        void LidarScan(Vector3 pos, Vector3 goalDir, float look, Vector3 keepDir,
            out Vector3 bestDir, out float centerClear, out float courseClear, out float downClear,
            out float flatMin) {
            var probe = ProbeLidar(pos, goalDir, look, keepDir);
            SelectLidarCourse(in probe, goalDir, look, out bestDir, out courseClear);
            centerClear = probe.centerClear;
            downClear = probe.downClear;
            flatMin = probe.flatMin;
        }

        LidarProbe ProbeLidar(Vector3 pos, Vector3 goalDir, float look, Vector3 keepDir) {
            using var probeScope = LidarProbeMarker.Auto();
            Vector3 origin = pos + Vector3.up * 2f;
            Vector3 keepDirection = keepDir.sqrMagnitude > 0.001f ? keepDir.normalized : goalDir;
            float width = TerrainHalfWidth();
            Vector3 starboard = Vector3.Cross(Vector3.up, keepDirection).normalized;
            float flankRange = width * 1.25f;
            float toLeft = WallDistance(origin, -starboard, flankRange);
            float toRight = WallDistance(origin, starboard, flankRange);
            // T-PERF64 (C4): двухстадийный центр — тонкий луч; широкая капсула только в зоне реакции
            // (луч нашёл препятствие ближе 66% look). Бока покрывают фланговые лучи выше.
            float centerRay = WallDistance(origin, goalDir, look);
            float centerClear = centerRay > look * 0.66f
                ? Mathf.Clamp(centerRay, 0f, look)
                : Mathf.Clamp(WallDistance(origin, goalDir, look, width), 0f, look);
            // T-NS-WF12: нижний луч (детекция only, в steering не участвует):
            // склон/земля впереди-снизу. Идёт в minClear (триггер входа).
            // Знак плюс: вокруг оси (up × goal) положительный угол кладёт луч вниз.
            Vector3 crossAxis = Vector3.Cross(Vector3.up, goalDir);
            Vector3 downDir = crossAxis.sqrMagnitude > 0.000001f
                ? Quaternion.AngleAxis(lidarDownPitchDeg, crossAxis.normalized) * goalDir
                : Vector3.zero;
            // Вырожденный случай (goalDir вертикален) — луча нет.
            float downClear = look;
            if (downDir.sqrMagnitude > 0.001f) {
                downDir.Normalize();
                downClear = Mathf.Clamp(WallDistance(origin, downDir, look) - wallClearance, 0f, look);
            }
            return new LidarProbe {
                origin = origin,
                keepDirection = keepDirection,
                starboard = starboard,
                width = width,
                flankBias = Mathf.Clamp01(1f - toLeft / flankRange) - Mathf.Clamp01(1f - toRight / flankRange),
                centerClear = centerClear,
                downClear = downClear,
                flatMin = Mathf.Min(centerClear, lidarSideTrigger * (Mathf.Min(toLeft, toRight) / width))
            };
        }

        void SelectLidarCourse(in LidarProbe probe, Vector3 goalDir, float look, out Vector3 bestDir, out float courseClear) {
            using var courseScope = LidarCourseMarker.Auto();
            bestDir = goalDir;
            courseClear = 0f;
            float bestScore = float.MinValue;
            float devW = 1f - lidarClearWeight;
            float half = CurrentMode == NavMode.WallFollow ? 110f : Mathf.Max(1f, lidarHalfAngle);
            float reactionDistance = Mathf.Max(1f, Mathf.Min(look, wallProbeRadius + CruiseSpeed * 3f));
            int steps = Mathf.Max(1, Mathf.CeilToInt(half / Mathf.Max(1f, lidarStepDeg)));
            // T-PERF43: кап веера — максимум 13 секторов. В WallFollow полуширина 110° при шаге 15°
            // давала 17 лучей на скан (~0,8 мс в захвате 15:48); шаг в обходе грубеет до ~18°,
            // в круизе (полуширина 60°) поведение без изменений.
            steps = Mathf.Min(steps, 6);
            // T-NS-DEPART8: starboard относительно курса к цели — знак сектора (sector>0 → +).
            Vector3 goalStarboard = Vector3.Cross(Vector3.up, goalDir);
            if (goalStarboard.sqrMagnitude > 0.001f) goalStarboard.Normalize(); else goalStarboard = Vector3.zero;
            bool sideLocked = CurrentMode == NavMode.WallFollow && _wallSideSign != 0 && wallSideLockPenalty > 0f;
            for (int sample = 0; sample <= steps * 2; sample++) {
                int sector = ((sample + 1) / 2) * ((sample & 1) == 1 ? 1 : -1);
                float a = sector * half / steps;
                Vector3 d = Quaternion.AngleAxis(a, Vector3.up) * goalDir;
                float eff = sector == 0 ? probe.centerClear
                    : Mathf.Clamp(WallDistance(probe.origin, d, look) - wallClearance, 0f, look);
                float bias = -devW * (Mathf.Abs(a) / half)
                    + lidarKeepWeight * Vector3.Dot(d, probe.keepDirection)
                    + probe.flankBias * Vector3.Dot(d, probe.starboard) * 2f;
                // T-NS-DEPART8: противоположная сторона обхода штрафуется, пока её клиренс
                // не ниже дистанции реакции (тогда флип разрешён по безопасности, замок ниже переставится).
                if (sideLocked && sector != 0 && eff >= reactionDistance) {
                    float sideDot = Vector3.Dot(d, goalStarboard);
                    if ((sideDot > 0f ? 1 : sideDot < 0f ? -1 : 0) == -_wallSideSign) bias -= wallSideLockPenalty;
                }
                float score = bias + lidarClearWeight * (eff / look) - 2f * Mathf.Clamp01(1f - eff / reactionDistance);
                if (score <= bestScore) continue;
                if (sector != 0) {
                    eff = Mathf.Min(eff, WallDistance(probe.origin, d, look, probe.width));
                    score = bias + lidarClearWeight * (eff / look) - 2f * Mathf.Clamp01(1f - eff / reactionDistance);
                }
                if (score > bestScore) { bestScore = score; bestDir = d; courseClear = eff; }
            }
            // T-NS-DEPART8: выбранная сторона противоположна замку (безопасность перебила штраф) —
            // замок переставляем, иначе каждый скан будет биться об штраф туда-сюда.
            if (CurrentMode == NavMode.WallFollow && _wallSideSign != 0 && goalStarboard.sqrMagnitude > 0.001f) {
                float bs = Vector3.Dot(bestDir, goalStarboard);
                int ns = bs > 0.01f ? 1 : bs < -0.01f ? -1 : 0;
                if (ns != 0 && ns != _wallSideSign) _wallSideSign = ns;
            }
        }

        /// <summary>
        /// T-NS-WF08 + WF10: проверка входа в обход, веер только при входе.
        /// Центр забит → серия; бок вплотную → сразу (зацеп кромки).
        /// Возврат: 0 = чисто, 1 = вошли, 2 = ждать слот (теснина занята).
        /// </summary>
        int CheckWallEntry(Rigidbody rb, Vector3 toTarget, float dist) {
            Vector3 dirN = toTarget / dist;
            Vector3 fwdN = new Vector3(dirN.x, 0f, dirN.z);
            if (fwdN.sqrMagnitude < 0.001f) { _wallBlockStrikes = 0; return 0; }
            fwdN.Normalize();
            float lookN = Mathf.Min(WallLookAhead(), dist);
            var probe = ProbeLidar(rb.position, fwdN, lookN, fwdN);
            float centerN = probe.centerClear, downN = probe.downClear, flatN = probe.flatMin;
            // T-NS-WF14: бок — горизонталь; низ — отдельным ближним порогом
            // (далёкая земля не повод для обхода).
            // T-NS-DEPART9: на наборе к профилю (Cruising ниже профиля) земля под нами —
            // штатный набор над городом, а не стена: down-триггер входа не применяем.
            // Боковые/центральные лучи и аварийный набор в WallFollow работают как раньше.
            bool climbingToProfile = CurrentMode == NavMode.Cruising && rb.position.y < ProfileY() - 30f;
            // T-NS-DEPART10: на наборе к профилю бок/низ не входят в обход — только реальная
            // стена впереди (центр). Иначе почти весь флот на climb-out сидел в WallFollow.
            bool enter = !climbingToProfile && (flatN < lidarSideTrigger || downN < lidarDownTrigger);
            if (Time.time < _wallCooldownUntil && centerN > wallProbeRadius + CruiseSpeed * 2f
                && flatN > lidarSideTrigger * 0.65f && downN > lidarDownTrigger) return 0;
            if (!enter) {
                // T-NS-WF09: центр — только внутренняя доля lookahead (дальние
                // скалы на краю не дёргают в обход каждые 8 с).
                if (centerN < lookN * lidarCenterFraction) enter = (++_wallBlockStrikes >= wallEnterStrikes);
                else _wallBlockStrikes = 0;
            }
            if (!enter) return 0;
            _wallBlockStrikes = 0;
            // T-NS-WF10: слот теснины — в воронке только один (иначе танец кучи).
            var tm = NpcShipTrafficManager.Instance;
            if (tm != null && !tm.TryAcquireWallSlot(npcInstanceId, rb.position, wallSlotRadius))
                return 2;
            SelectLidarCourse(in probe, fwdN, lookN, out Vector3 best, out float courseClear);
            _wallWaitStartedAt = 0f;
            if (!TryEnterWallFollow(rb, toTarget, dist)) {
                tm?.ReleaseWallSlot(npcInstanceId);
                rb.linearVelocity = Vector3.zero;
                return 1;
            }
            _wallMoveDir = best;
            // T-NS-DEPART8: фиксируем сторону обхода на входе (знак относительно starboard к цели).
            {
                Vector3 sb = Vector3.Cross(Vector3.up, fwdN);
                float sd = sb.sqrMagnitude > 0.001f ? Vector3.Dot(best, sb.normalized) : 0f;
                _wallSideSign = sd > 0.05f ? 1 : sd < -0.05f ? -1 : 0;
            }
            _wallCourseClear = courseClear;
            _downClear = downN;
            rb.linearVelocity = Vector3.zero;
            return 1;
        }

        bool HandleWallApproach(Rigidbody rb, Vector3 toGoal, float distance, float arrivalTolerance) {
            if (distance <= arrivalTolerance) {
                _wallWaitStartedAt = 0f;
                _wallWaitClearStrikes = 0;
                return false;
            }
            float now = Time.time;
            bool waiting = _wallWaitStartedAt > 0f;
            if (waiting && now - _wallWaitStartedAt > wallWaitTimeoutSec) {
                _wallWaitStartedAt = 0f;
                _wallWaitClearStrikes = 0;
                NpcShipTrafficManager.Instance?.RecordHotspot(rb.position);
                NpcShipNavLog.Transition(gameObject.name, npcInstanceId, CurrentMode.ToString(), CurrentMode.ToString(), "wall-slot-divert", "");
                DivertToNextStation(rb);
                return true;
            }
            if (now >= _wallProbeNextAt) {
                _wallProbeNextAt = now + wallProbeIntervalSec + (waiting ? 0f : ProbePhaseOffset());
                int entry = CheckWallEntry(rb, toGoal, distance);
                if (entry == 1) { _wallWaitClearStrikes = 0; return true; }
                if (entry == 2) {
                    _wallWaitClearStrikes = 0;
                    if (!waiting) {
                        _wallWaitStartedAt = now;
                        NpcShipNavLog.Transition(gameObject.name, npcInstanceId, CurrentMode.ToString(), CurrentMode.ToString(), "wall-slot-wait", "");
                    }
                } else if (waiting && ++_wallWaitClearStrikes >= 3) {
                    _wallWaitStartedAt = 0f;
                    _wallWaitClearStrikes = 0;
                }
            }
            if (_wallWaitStartedAt <= 0f) return false;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            LevelPlatformAttitude(rb); // T-NS-STAB01: ожидание слота — платформа
            return true;
        }

        /// <summary>
        /// Вход в обход из Cruising/CorridorLeg. Возврат — в тот же режим (_wallReturnMode).
        /// Вертикаль замораживается на высоте входа (лор: облетаем, не перелетаем).
        /// Сторону держит keep-член скоринга лидара (rule-of-side больше не нужен).
        /// </summary>
        bool TryEnterWallFollow(Rigidbody rb, Vector3 toTarget, float dist) {
            Vector3 dir = toTarget / dist;
            Vector3 fwd = new Vector3(dir.x, 0f, dir.z);
            if (fwd.sqrMagnitude < 0.001f) return false;
            fwd.Normalize();
            // T-NS-NAV15: та же вмятина в N-й раз — не эпизод, а переплан с места.
            if (_lastWallEntryPos.sqrMagnitude > 0.001f
                && Vector3.Distance(rb.position, _lastWallEntryPos) < wallSameSpotRadius)
                _wallSameSpotCount++;
            else _wallSameSpotCount = 1;
            _lastWallEntryPos = rb.position;
            if (CurrentMode == NavMode.Cruising && _wallSameSpotCount >= wallSameSpotEntries) {
                _wallSameSpotCount = 0;
                NpcShipNavLog.Transition(gameObject.name, npcInstanceId,
                    CurrentMode.ToString(), CurrentMode.ToString(), "nav-replan", "");
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Same dent ×{wallSameSpotEntries} — replanning route");
                // T-NS-AIR03d: бесплодные replan считаем затором (лог 144319: 0017/002C
                // по 5+ replan без прогресса): следующий stuck-диагноз уйдёт в divert,
                // а не в третий круг той же вмятины.
                _legStuckCount++;
                PlanRoute(CruiseTargetPos);
                return false;
            }
            _wallEntryY = rb.position.y;
            _wallEntryDist = dist;
            _wallStartedAt = Time.time;
            _goalProgAt = 0f; // T-NS-LOG02f: свежий замер сближения на эпизод обхода
            _wallTurnAccum = 0f;
            _wallLastBearing = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;
            _wallLastPos = rb.position;
            _wallLastProgressAt = Time.time;
            _wallProbeNextAt = Time.time + wallProbeIntervalSec;
            _wallLosStrikes = 0;
            _downClear = float.MaxValue;
            _wallEntryDir = fwd; // T-NS-WF17: помним вход — из ловушки выходим назад по нему
            _retreatUntil = 0f; // сброс просрочки (иначе новый эпизод сразу «закончит» retreat)
            _retreatDir = Vector3.zero;
            _wallMoveDir = fwd;
            _wallReturnMode = CurrentMode;
            if (_wallReturnMode != NavMode.Cruising) _wallCityGoal = rb.position + toTarget;
            if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Cruising → WallFollow (lidar)");
            SetMode(NavMode.WallFollow, "probe");
            return true;
        }

        private Vector3 _wallMoveDir = Vector3.forward;
        private NavMode _wallReturnMode = NavMode.Cruising; // enum — F8-безопасно
        private Vector3 _wallCityGoal;
        private Vector3 _cityGateOffset;

        /// <summary>T-NS-DEPART7: доворот направления курса не больше `maxDeg` от предыдущего
        /// (0 = без лимита, мгновенный курс лидара). Направления — горизонтальные, FO-безопасно.</summary>
        static Vector3 LimitCourseTurn(Vector3 from, Vector3 to, float maxDeg) {
            if (maxDeg <= 0f) return to;
            Vector3 f = new Vector3(from.x, 0f, from.z);
            Vector3 t = new Vector3(to.x, 0f, to.z);
            if (f.sqrMagnitude < 0.001f || t.sqrMagnitude < 0.001f) return to;
            f.Normalize(); t.Normalize();
            float ang = Vector3.SignedAngle(f, t, Vector3.up);
            if (Mathf.Abs(ang) <= maxDeg) return t;
            return Quaternion.AngleAxis(Mathf.Sign(ang) * maxDeg, Vector3.up) * f;
        }

        void TickWallFollow(Rigidbody rb) {
            if (CruiseTargetPos == Vector3.zero) { ResumeWallFollow(rb); return; }
            // T-NS-NAV11: в обходе цель — точка плана (станция, если план пройден).
            Vector3 wgoal = _wallReturnMode == NavMode.Cruising ? NavGoal() : _wallCityGoal;
            Vector3 toTarget = wgoal - rb.position;
            float dist = toTarget.magnitude;
            // Вблизи цели выходим — дальше Berthing (fallback как в TickCruise).
            // T-NS-DEPART7: для точки плана — тот же fly-by, что в Cruising (иначе круг под точкой на ProfileY).
            if (dist < 50f || (_wallReturnMode == NavMode.Cruising && FlyByWaypointReached(rb.position, wgoal))) { ResumeWallFollow(rb); return; }

            // Предохранитель времени → divert на другую станцию.
            if (Time.time - _wallStartedAt > wallTimeoutSec) {
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] WallFollow timeout — diverting");
                // T-NS-WF07: причина divert в логе (timeout/loop/stuck).
                NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "WallFollow", "WallFollow",
                    "wall-divert-timeout", $"t={Time.time - _wallStartedAt:F0}s");
                ResetWallState();
                DivertToNextStation(rb);
                return;
            }
            // T-NS-WF17: retreat идёт — азимут не копим (разворот назад законный).
            bool retreating = Time.time < _retreatUntil;
            if (retreating) {
                _wallMoveDir = _retreatDir;
            } else {
                // Накопленный разворот азимута: полный круг без LOS = кольцевая гора → divert.
                float bearing = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;
                _wallTurnAccum += Mathf.Abs(Mathf.DeltaAngle(_wallLastBearing, bearing));
                _wallLastBearing = bearing;
            }
            if (_wallTurnAccum >= 360f) {
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] WallFollow loop (360°) — diverting");
                NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "WallFollow", "WallFollow",
                    "wall-divert-loop", "");
                ResetWallState();
                DivertToNextStation(rb);
                return;
            }
            // T-NS-WF09: нет приближения к цели за wallProgressSec (ёрзание на месте,
            // Жук 42 с / Летучий 59 с) → divert. Displacement-watchdog ниже остаётся.
            if (Time.time - _wallStartedAt > wallProgressSec
                && _wallEntryDist - dist < wallProgressMin) {
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] WallFollow no target progress — scatter/divert");
                StuckDivert(rb, "wall-noprogress");
                return;
            }
            // T-NS-LOG02f: rolling-замер сближения в обходе (лог 150147, 0032:
            // one-shot выше промахнулся на метр — и 90 с контурного гринда мимо всех
            // вотчдогов). Ползём к точке медленнее минимума дольше окна (не в retreat) →
            // сразу StuckDivert (цепочка scatter/divert; replan в стене бессмыслен).
            // Часы: вход в обход (см. TryEnterWallFollow), выходы — через SetMode.
            if (!retreating) {
                if (_goalProgAt <= 0f) {
                    _goalProgDist = dist;
                    _goalProgAt = Time.time;
                } else if (dist > navWpTol) {
                    float wclosing = (_goalProgDist - dist) / Mathf.Max(1f, Time.time - _goalProgAt);
                    if (wclosing >= cruiseGoalCloseMin) {
                        _goalProgDist = dist;
                        _goalProgAt = Time.time;
                    } else if (Time.time - _goalProgAt > cruiseGoalStuckSec) {
                        if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] WallFollow goal grind (close {wclosing:F1} m/s) — scatter/divert");
                        StuckDivert(rb, "wall-goal");
                        return;
                    }
                }
            }
            // T-NS-WF17: вогнутая ловушка — крутимся без приближения к цели:
            // назад по входу (оттуда прилетели — там чисто), потом replan.
            // Подъём по стене больше не маскирует стояние (см. horizontal ниже).
            if (!retreating && _wallTurnAccum >= wallRetreatTurnDeg
                && Time.time - _wallStartedAt > 15f && _wallEntryDist - dist < 50f) {
                Vector3 back = -_wallEntryDir;
                back.y = 0f;
                // T-NS-WF17b: fallback — текущий курс (fwd тут вне скоупа).
                if (back.sqrMagnitude < 0.001f) back = transform.forward;
                back.y = 0f;
                if (back.sqrMagnitude < 0.001f) back = Vector3.back;
                back.Normalize();
                _retreatDir = back;
                _retreatUntil = Time.time + wallRetreatSec;
                retreating = true;
                _wallMoveDir = _retreatDir;
                NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "WallFollow", "WallFollow",
                    "wall-retreat", "");
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Concave trap — retreating along entry");
            }
            // Притирание к склону: нет ГОРИЗОНТАЛЬНОГО смещения дольше wallNoProgressSec → divert.
            Vector3 flatPos = new Vector3(rb.position.x, 0f, rb.position.z);
            Vector3 flatLast = new Vector3(_wallLastPos.x, 0f, _wallLastPos.z);
            float flatMoved = (flatPos - flatLast).magnitude;
            if (flatMoved >= wallMinProgressMeters) {
                _wallLastPos = rb.position;
                _wallLastProgressAt = Time.time;
            } else if (Time.time - _wallLastProgressAt > 5f && flatMoved < 1f) {
                // T-NS-WF18: мёртвое стояние (Шмель 0.1 м/с 15 с) — fast path,
                // не ждём полный wallNoProgressSec. Работает и в retreat.
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] WallFollow dead stop — scatter/divert");
                NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "WallFollow", "WallFollow",
                    "wall-divert-dead", "");
                StuckDivert(rb, "wall-dead");
                return;
            } else if (!retreating && Time.time - _wallLastProgressAt > wallNoProgressSec) {
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] WallFollow stuck — scatter/divert");
                StuckDivert(rb, "wall-stuck");
                return;
            }

            // T-NS-WF17: конец retreat — переплан с чистого места и выход в круиз.
            if (_retreatUntil > 0f && Time.time >= _retreatUntil) {
                _retreatUntil = 0f;
                PlanRoute(CruiseTargetPos);
                ResumeWallFollow(rb);
                return;
            }
            // Staggered такт лидара: один веер → steering + согласие на выход.
            // T-NS-WF08: курс выбирает скоринг (просвет > лоб), а не фиксированный
            // перпендикуляр; сторону держит keep-член (rule-of-side удалён).
            // T-NS-WF17: в retreat скан и выходы пропускаем — летим назад по входу.
            if (!retreating && Time.time >= _wallProbeNextAt) {
                // T-PERF43: фазовый разнос как в HandleWallApproach — флот не сканирует в один тик.
                _wallProbeNextAt = Time.time + wallProbeIntervalSec + ProbePhaseOffset();
                Vector3 fwd = new Vector3(toTarget.x / dist, 0f, toTarget.z / dist);
                if (fwd.sqrMagnitude < 0.001f) fwd = transform.forward;
                fwd.Normalize();
                float look = Mathf.Min(WallLookAhead(), dist);
                int sideBefore = _wallSideSign;
                LidarScan(rb.position, fwd, look, _wallMoveDir,
                    out Vector3 best, out float centerW, out float courseClear, out float downW, out float flatW);
                // T-NS-DEPART10: гистерезис курса — если текущий курс ещё безопасен и лучший
                // вариант не лучше его на margin, курс не меняем (иначе лидар «гуляет» ±12°/скан).
                float keepClear = 0f;
                {
                    Vector3 keepDir = new Vector3(_wallMoveDir.x, 0f, _wallMoveDir.z);
                    if (keepDir.sqrMagnitude > 0.001f) {
                        keepDir.Normalize();
                        keepClear = Mathf.Clamp(
                            WallDistance(rb.position + Vector3.up * 2f, keepDir, look, TerrainHalfWidth()) - wallClearance,
                            0f, look);
                    }
                }
                float reaction = Mathf.Max(1f, Mathf.Min(look, wallProbeRadius + CruiseSpeed * 3f));
                bool keepCurrentCourse = keepClear >= reaction
                    && courseClear <= keepClear * (1f + wallCourseKeepMargin);
                if (!keepCurrentCourse) {
                    // T-NS-DEPART7: команду лидара не прыгаем через весь веер за один скан —
                    // доворот ограничен, иначе нос каждый скан (0.2 с) целится в новую сторону.
                    _wallMoveDir = LimitCourseTurn(_wallMoveDir, best, wallCourseMaxTurnPerScanDeg);
                }
                // T-NS-DEPART8: перестановка замка стороны видна в логе (частота флипов = диагноз).
                // T-NS-LOG03: при выключенном логе интерполяция не строится.
                if (_wallSideSign != sideBefore && NpcShipNavLog.Enabled)
                    NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "WallFollow", "WallFollow",
                        "wall-side", $"sign={_wallSideSign}");
                _downClear = downW;
                _wallCourseClear = keepCurrentCourse ? keepClear : courseClear;
                // Выход: dwell + LOS + нос свободен по лидару (согласие).
                bool exitOk = (Time.time - _wallStartedAt >= wallMinDwellSec)
                    && centerW >= look * lidarCenterFraction && flatW >= Mathf.Min(look, lidarSideTrigger)
                    && downW >= Mathf.Min(look, lidarDownTrigger) && HasLineOfSight(rb.position, toTarget, dist);
                if (exitOk) {
                    if (++_wallLosStrikes >= wallExitStrikes) { ResumeWallFollow(rb); return; }
                } else {
                    _wallLosStrikes = 0;
                }
            }

            // Разворот к команде (тот же MoveRotation-стиль, что в круизе).
            float targetYaw = Mathf.Atan2(_wallMoveDir.x, _wallMoveDir.z) * Mathf.Rad2Deg;
            float currentYaw = rb.rotation.eulerAngles.y;
            float deltaYaw = Mathf.DeltaAngle(currentYaw, targetYaw);
            float yawStep = Mathf.Sign(deltaYaw) * Mathf.Min(Mathf.Abs(deltaYaw), MaxYawRate * Time.fixedDeltaTime);
            rb.MoveRotation(Quaternion.AngleAxis(currentYaw + yawStep, Vector3.up));

            float speed = dist > 200f ? CruiseSpeed : ApproachSpeed;
            float vy = Mathf.Clamp((_wallEntryY - rb.position.y) * 0.5f, -2f, 2f);
            // T-NS-WF12: земля критически близко снизу-впереди — аварийный набор
            // (в скалу нельзя; заморозка высоты отменяется только вверх).
            if (_downClear < downCriticalDist) vy = LiftSpeed * 0.5f;
            // T-NS-ALT01: поверх — глобальные границы (потолок важнее down-набора).
            vy = ClampVyToLimits(vy, rb.position.y);
            // T-NS-WF11: анти-strafe — боковая составляющая гасится рассинхроном носа.
            // Strafe (velocity по команде мгновенно) втирал борт в склон, пока нос
            // доворачивал 1–3 с: змейка вдоль скалы. В синхроне — полная команда,
            // в противоходе — чистый носовой полёт с доворотом.
            Vector3 nose = rb.rotation * Vector3.forward;
            nose.y = 0f;
            if (nose.sqrMagnitude < 0.001f) nose = _wallMoveDir;
            nose.Normalize();
            float align = Vector3.Dot(nose, _wallMoveDir);
            // T-NS-WF13 + WF14 + WF18: скорость — max(выравнивание, просвет).
            // Рассинхрон в чистом небе = быстрый доворот (незачем ползти);
            // у скалы = осторожно. WF13 один давал creep-lock: медленно → дольше
            // у скалы → ещё медленнее (гринд Жука/Ската 2–5 м/с минутами).
            float alignScale = Mathf.Clamp01((align + 0.5f) / 1.5f);
            float openScale = Mathf.Clamp01(_wallCourseClear / 150f);
            alignScale = Mathf.Max(alignScale, openScale);
            if (!retreating) speed = Mathf.Min(speed, _wallCourseClear / Mathf.Max(0.5f, wallProbeIntervalSec * 2f));
            rb.linearVelocity = TrafficCourse(rb.position,
                new Vector3(_wallMoveDir.x * speed * alignScale, vy, _wallMoveDir.z * speed * alignScale), false);
            rb.angularVelocity = Vector3.zero;
        }

        // === T-NS-ALT01: жёсткие границы высоты NPC (server-only) ===
        // Ниже/выше — не летаем вообще; выпавших тянем назад. Lifting/Berthing/
        // Avoiding не трогаем (взлёт/посадка/манёвр должны быть свободны).
        // Позже заменить глобальной системой коридоров высот (см. AltitudeCorridorSystem).
        [Header("Altitude limits (server-only)")]
        [Tooltip("Ниже — не летаем (м). Выпавших тянем вверх.")]
        [SerializeField] private float altFloorY = 1100f;
        [Tooltip("Выше — не летаем (м). Выпавших тянем вниз.")]
        [SerializeField] private float altCeilY = 4500f;
        // Рантайм-копии (сериализованные не портим): сдвигаются в ApplyRebaseTranslation,
        // иначе после F8 границы протухнут вместе с миром.
        private float _altFloor = 1100f;
        private float _altCeil = 4500f;

        /// <summary>Профильная высота круиза с эшелоном, зажатая в глобальные границы.</summary>
        void CruiseAltitudeLimits(out float floor, out float ceiling) {
            var system = ProjectC.Ship.AltitudeCorridorSystem.Instance;
            var corridor = system != null ? system.GlobalCorridor : null;
            floor = corridor != null ? corridor.RuntimeMinY : _altFloor;
            ceiling = corridor != null ? corridor.RuntimeMaxY : _altCeil;
        }

        float ProfileY() {
            CruiseAltitudeLimits(out float floor, out float ceiling);
            return Mathf.Clamp(CruiseTargetPos.y + _echelonOffset, floor, ceiling);
        }

        /// <summary>
        /// T-NS-ALT01: возврат в коридор — перекрывает любую вертикальную команду
        /// в круизных режимах. Вне границ всегда тянем внутрь.
        /// </summary>
        float ClampVyToLimits(float vy, float y) {
            CruiseAltitudeLimits(out float floor, out float ceiling);
            if (y < floor) return Mathf.Max(vy, LiftSpeed * 0.5f);
            if (y > ceiling) return Mathf.Min(vy, -LiftSpeed * 0.5f);
            return vy;
        }

        // === T-NS-NAV15: replan-on-evidence — повторные входы в одной точке ===
        // Странник: 3-с входы-выходы в одной вмятине + медленный подъём по стене
        // (Y −19 → +35 за 100 с, dist стоит). LOS чист через верх рима, корпус ниже
        // кромки — фликер вместо облёта. 3-й вход в радиусе = переплан с места
        // (ближний скан видит скалу лучше стартового), а не очередной эпизод.
        [Header("Replan on evidence (server-only)")]
        [Tooltip("Радиус «той же точки» для входов в обход (м).")]
        [Min(20f)] [SerializeField] private float wallSameSpotRadius = 150f;
        [Tooltip("Сколько входов в одной точке терпим, потом replan.")]
        [Min(2)] [SerializeField] private int wallSameSpotEntries = 3;
        private int _wallSameSpotCount;
        private Vector3 _lastWallEntryPos; // только сравнение (сброс, не навигация) — F8-безопасно

        // === T-NS-NAV11: навигатор — план обходов на старте leg'а (server-only) ===
        // Прямая A→B сквозь скалы = корень всех заторов. План: 1–2 точки обхода
        // сразу (тот же лидар, масштаб leg'а) + чёт/нечет id разводят встречных.
        // Эвойд/стена/слоты остаются страховкой. Kill-switch: useNavigator=false.
        [Header("Navigator (server-only)")]
        [Tooltip("ВКЛ: план обходов на старте leg'а вместо прямой сквозь скалы.")]
        [SerializeField] private bool useNavigator = true;
        [Tooltip("Боковое смещение точки обхода от точки попадания (м).")]
        [Min(50f)] [SerializeField] private float navBypassDist = 250f;
        [Tooltip("Макс. точек обхода (цель — всегда последняя).")]
        [Range(1, 3)] [SerializeField] private int navMaxBypass = 2;
        [Tooltip("Допуск прибытия в точку обхода (м).")]
        [Min(10f)] [SerializeField] private float navWpTol = 80f;
        // T-NS-DEPART7: точки плана лежат на ProfileY, вертикаль в круизе капится 2 м/с —
        // 3D-сфера navWpTol недостижима при большом вертикальном отставании: корабль пересекает
        // точку по XZ и уходит в разворот-круг. Fly-by захват: XZ внутри navWpTol и |dy| не больше этого.
        [Tooltip("T-NS-DEPART7: fly-by захват промежуточной точки плана по XZ при вертикальном отставании до этого (м).")]
        [Min(0f)] [SerializeField] private float navWpVerticalTol = 320f;
        // T-NS-DOCK01: финишный guard вынесен в поле (было navBypassDist*2 захардкожено).
        // Близко к цели — там разберутся Berthing/коридор, обход не вставляем.
        [Tooltip("Финишный guard (м): хит ближе к цели — обход не вставляем, ведёт Berthing.")]
        [Min(100f)] [SerializeField] private float navFinishGuardDist = 500f;
        // T-NS-GRAPH01: граф трасс — кольца гейтов вокруг дисков + Дейкстра.
        // Kill-switch: useRouteGraph=false = legacy-цепочка peak/bypass бит-в-бит.
        [Tooltip("ВКЛ: маршрут по графу гейтов (хребты из N пиков), fallback — legacy.")]
        [SerializeField] private bool useRouteGraph = true;
        [Tooltip("Макс. точек графа (больше — идём legacy).")]
        [Range(1, 8)] [SerializeField] private int routeGraphMaxWp = 6;
        // T-NS-AIR01: глобальные магистрали (дизайн 17). Kill-switch: useAirways=false
        // (боксов нет = no-op). Стратегический слой — до графа.
        // T-NS-AIR02: дефолт true — без боксов поведение идентично (проверено:
        // same-box/near-box/no-entry пасы молча), с боксами флот едет сразу.
        [Header("Airways (server-only)")]
        [Tooltip("ВКЛ: дальние плечи по дизайнерским магистралям-боксам.")]
        [SerializeField] private bool useAirways = true;
        [Tooltip("Короче — прямой полёт, магистраль не смотрим (м).")]
        [Min(500f)] [SerializeField] private float airwayMinUseDist = 2000f;
        [Tooltip("Радиус поиска входа/выхода магистрали от концов плеча (м).")]
        [Min(100f)] [SerializeField] private float airwayEntryRadius = 1500f;
        [Tooltip("Макс. детур относительно прямой (×): больше — legacy.")]
        [Range(1.1f, 3f)] [SerializeField] private float airwayMaxDetour = 1.6f;
        [Tooltip("Макс. точек магистрали (больше — legacy).")]
        [Range(1, 8)] [SerializeField] private int airwayMaxWp = 6;
        private readonly List<Vector3> _graphWps = new List<Vector3>(8); // буфер графа — F8-безопасно (пересчёт)
        private readonly List<Vector3> _navPlan = new List<Vector3>(8);
        private int _navIdx; // мировые точки — сдвиг в ApplyRebaseTranslation
        private bool _restoreRoutePending;
        private int _restoreRouteRevision;

        /// <summary>
        /// Задать цель круиза + пересчитать эшелон (стабилен весь leg).
        /// Коридор — рамка: эшелон зажимается внутрь min/max активного коридора.
        /// </summary>
        void SetCruiseTarget(Vector3 stationPos, bool planRoute = true) {
            CancelRestoredRoute();
            CruiseTargetPos = stationPos;
            _echelonOffset = 0f;
            // T-NS-LOG02: новая цель — свежий замер сближения и сброс медленных replan.
            _goalProgAt = 0f;
            _goalSlowReplans = 0;
            _graphParityFlip = false;
            if (useEchelons) {
                float raw = (npcInstanceId % (ulong)Mathf.Max(1, echelonCount)) * echelonStep;
                var sys = ProjectC.Ship.AltitudeCorridorSystem.Instance;
                var corridor = sys != null ? sys.GetActiveCorridor(transform.position, null, Ship) : null;
                if (sys == null || corridor == null) {
                    _echelonOffset = raw;
                } else {
                    float lo = corridor.RuntimeMinY + echelonCorridorMargin;
                    float hi = corridor.RuntimeMaxY - echelonCorridorMargin;
                    // Коридор уже margins — без эшелона (offset 0).
                    if (hi > lo) _echelonOffset = Mathf.Clamp(stationPos.y + raw, lo, hi) - stationPos.y;
                }
            }
            // T-NS-NAV11: цель задана — планируем обходы (точки на ProfileY).
            // Всегда (не только с эшелонами): план не зависит от флага useEchelons.
            if (planRoute)
                PlanRoute(stationPos);
            else
            {
                _navPlan.Clear();
                _navIdx = 0;
                _departGateActive = false;
            }
        }

        /// <summary>Активная цель: точка плана или станция (план пуст/пройден).</summary>
        Vector3 NavGoal() => (_navIdx < _navPlan.Count) ? _navPlan[_navIdx] : CruiseTargetPos;

        /// <summary>T-NS-DEPART7: достигли ли промежуточную точку плана. XZ внутри `navWpTol`
        /// и вертикальное отставание в `navWpVerticalTol` (точки на ProfileY при капе вертикали
        /// 2 м/с 3D-сферу часто не берут — корабль уходил в круг-разворот над точкой).</summary>
        bool FlyByWaypointReached(Vector3 pos, Vector3 wp) {
            float dx = wp.x - pos.x, dz = wp.z - pos.z;
            if (dx * dx + dz * dz >= navWpTol * navWpTol) return false;
            return Mathf.Abs(wp.y - pos.y) <= navWpVerticalTol;
        }

        /// <summary>
        /// T-NS-NAV11: план leg'а — пока прямая забита, вставляем точки обхода
        /// (макс navMaxBypass). Чистая прямая = одна точка-цель (как раньше).
        /// </summary>
        void PlanRoute(Vector3 target) {
            using var planScope = PlanRouteMarker.Auto();
            CancelRestoredRoute();
            using var steps = PlanRouteSteps(target, null);
            while (steps.MoveNext()) { }
        }

        private IEnumerator<object> PlanRouteSteps(Vector3 target, System.Func<bool> sliceExpired) {
            _navPlan.Clear();
            _navIdx = 0;
            // T-NS-DEPART5: перепланирование (обход/divert/replan) — гейт снимается.
            _departGateActive = false;
            if (!useNavigator) yield break;
            float y = ProfileY();
            Vector3 from = transform.position;
            Vector3 a = new Vector3(from.x, y, from.z);
            Vector3 b = new Vector3(target.x, y, target.z);
            if ((b - a).sqrMagnitude < 1f) { _navPlan.Add(b); yield break; }
            // Стартовый завал (порт отправления): шагаем вперёд, только если сам
            // старт ещё в габарите постройки/скалы. Свободный старт не сдвигаем —
            // прежние 3×navBypassDist молча теряли до 750 м проверки маршрута.
            for (int s = 0; s < 3; s++) {
                if (sliceExpired?.Invoke() == true) yield return null;
                if (StartClear(a)) break;
                Vector3 step = b - a;
                step.y = 0f;
                if (step.sqrMagnitude < 1f) break;
                a += step.normalized * navBypassDist;
                a.y = y;
            }
            string how = "direct";
            // T-NS-DOCK01: цель внутри диска (станция в горе) — пики там не обходим,
            // заход ведёт Berthing напрямую; зонд потом доберёт меши-скалы.
            // T-NS-LOG02: только вблизи (иначе дальний leg 3+ км летел бы прямо
            // сквозь хребет — лог 205734, NPC ...0026). Вдали — граф/legacy.
            float homeDist = Vector3.Distance(a, b);
            bool mountainHome = homeDist < navFinishGuardDist
                && PeakRegistry.IsInsideDisc(b, navBypassDist, out _, out _);
            if (mountainHome) how = "mountain-home";
            // T-NS-AIR01: стратегический слой — магистрали (до графа). Короткие плечи,
            // дом и отсутствие боксов — мимо молча; несходство цены/длины — в лог.
            // T-NS-AIR03: цель-locationId для выходов-подсказок (stationIds крайних
            // боксов) и перебора линий: не та линия у старта — пробуем следующую.
            if (!mountainHome && useAirways)
            {
                _graphWps.Clear(); // транзитный буфер (общий с графом, пересчёт)
                string goalLoc = NpcShipWorld.Instance?.GetNpc(npcInstanceId)?.CurrentRoute.toLocationId;
                if (sliceExpired?.Invoke() == true) yield return null;
                bool airOk = AirwayDirectory.TryBuildRoute(a, b, goalLoc, airwayMinUseDist, airwayEntryRadius,
                        airwayMaxDetour, airwayMaxWp, _graphWps, out string airFail) && _graphWps.Count > 0;
                if (airOk)
                {
                    if (sliceExpired?.Invoke() == true) yield return null;
                    airOk = LegClear(a, _graphWps[0]);
                }
                if (airOk)
                {
                    if (sliceExpired?.Invoke() == true) yield return null;
                    airOk = LegClearGoal(_graphWps[_graphWps.Count - 1], b);
                }
                if (airOk)
                {
                    for (int i = 0; i < _graphWps.Count; i++) _navPlan.Add(_graphWps[i]);
                    how = "air" + _graphWps.Count;
                    _navPlan.Add(b);
                    LogRoutePlan(how, b, 3);
                    yield break;
                }
                if (_graphWps.Count > 0) airFail = "blocked-connector";
                if (NpcShipNavLog.Enabled && airFail != "no-airways" && airFail != "short-hop" &&
                    airFail != "same-box" && airFail != "near-box")
                    NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Cruising", "Cruising",
                        "air-fail", airFail);
            }
            if (mountainHome) how = "mountain-home";
            // T-NS-GRAPH01: сначала граф (структурно, N пиков), fallback — legacy ниже.
            // T-NS-LOG02: молчаливый fallback — в лог (иначе 22/22 падений графа
            // не видно, лог 205734).
            float? directObstacle = null;
            if (!mountainHome && useRouteGraph)
            {
                _graphWps.Clear();
                if (sliceExpired?.Invoke() == true) yield return null;
                Vector3 directLeg = b - a;
                float directLength = directLeg.magnitude;
                float obstacle = float.PositiveInfinity;
                if (directLeg.sqrMagnitude >= 1f && directLength >= 1f)
                {
                    using (PlanDirectProbeMarker.Auto())
                        obstacle = WallDistance(a, directLeg / directLength, directLength, TerrainHalfWidth());
                }
                if (obstacle >= directLength)
                {
                    _navPlan.Add(b);
                    LogRoutePlan("direct", b, 3);
                    yield break;
                }
                if (sliceExpired == null) directObstacle = obstacle;

                var tmGraph = NpcShipTrafficManager.Instance;
                float parityBase = (npcInstanceId % 2UL == 0UL) ? 1f : -1f;
                // T-NS-LOG02d: после slow-replan идём зеркально (петля на той же точке).
                float parity = _graphParityFlip ? -parityBase : parityBase;
                var graph = new RouteGraph.BuildResult();
                using var graphSteps = RouteGraph.BuildDetourSteps(a, b, y, navBypassDist, routeGraphMaxWp,
                        LegClear, LegClearGoal, IsGateValid,
                        c => tmGraph != null ? tmGraph.HotspotPenalty(c, 500f) : 0f,
                        parity, _graphWps, graph, sliceExpired);
                while (true)
                {
                    bool hasStep;
                    using (PlanGraphMarker.Auto()) hasStep = graphSteps.MoveNext();
                    if (!hasStep) break;
                    yield return null;
                }
                if (graph.Success)
                {
                    for (int i = 0; i < _graphWps.Count; i++) _navPlan.Add(_graphWps[i]);
                    how = _graphWps.Count == 0 ? "direct" : "graph" + _graphWps.Count;
                    _navPlan.Add(b);
                    LogRoutePlan(how, b, 3);
                    yield break;
                }
                if (NpcShipNavLog.Enabled)
                    NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Cruising", "Cruising",
                        "graph-fail", $"{graph.Reason} discs={graph.DiscCount}");
            }
            // T-NS-NAV16: сначала известные пики — точно, по касательным.
            // Зонд потом доберёт меши-скалы, которых в дисках нет.
            for (int it = 0; it < 2 && !mountainHome; it++) {
                if (sliceExpired?.Invoke() == true) yield return null;
                if (!PeakRegistry.FindBlockingDisc(a, b, y, navBypassDist, out Vector3 pc, out float pr)) break;
                Vector3 twp = TangentBypass(a, b, pc, pr);
                if (twp.sqrMagnitude < 0.001f) break; // не нашли — летим прямо, страховка разберётся
                // T-NS-LOG02d: слепую точку в склон не коммитим (лог 234308:
                // tangent-точки внутри рельефа → вечный контурный гринд).
                // Дальше — probe-петля (со штрафами hotspot) или прямая со страховкой.
                if (!IsGateValid(twp) || !LegClear(a, twp)) break;
                _navPlan.Add(twp);
                a = twp;
                directObstacle = null;
                how = "peak" + _navPlan.Count;
            }
            // T-NS-NAV11b: строго не больше navMaxBypass обходов (было off-by-one: 3 вместо 2).
            for (int it = 0; it < navMaxBypass + 1 && _navPlan.Count < navMaxBypass; it++) {
                if (sliceExpired?.Invoke() == true) yield return null;
                Vector3 leg = b - a;
                float length = leg.magnitude;
                if (length < 1f) break;
                Vector3 heading = leg / length;
                float obstacle = directObstacle ?? WallDistance(a, heading, length, TerrainHalfWidth());
                directObstacle = null;
                if (obstacle >= length) break;
                Vector3 hit = a + heading * obstacle;
                // Близко к цели — там разберутся Berthing/коридор, обход не вставляем.
                if (Vector3.Distance(hit, b) < navFinishGuardDist) break;
                if (sliceExpired?.Invoke() == true) yield return null;
                Vector3 wp = PickBypass(a, b, hit);
                if (wp.sqrMagnitude < 0.001f) break; // не нашли — летим прямо, страховка разберётся
                _navPlan.Add(wp);
                a = wp;
                how = "bypass" + _navPlan.Count;
            }
            _navPlan.Add(b);
            // T-NS-NAV11b: координаты точек в логе — видно, куда повели обходы.
            LogRoutePlan(how, b, 2);
        }

        private void LogRoutePlan(string how, Vector3 target, int maxPreview) {
            if (!NpcShipNavLog.Enabled) return;
            string wpPos = "";
            for (int i = 0; i < _navPlan.Count - 1 && i < maxPreview; i++)
                wpPos += $"W{i + 1}=({_navPlan[i].x:F0},{_navPlan[i].y:F0},{_navPlan[i].z:F0})";
            NpcShipNavLog.Transition(gameObject.name, npcInstanceId, "Cruising", "Cruising",
                "nav-plan", $"wp={_navPlan.Count}:{how}{wpPos} tgt=({target.x:F0},{target.y:F0},{target.z:F0})");
        }

        /// <summary>
        /// T-NS-NAV16: касательный обход диска (вид сверху, XZ).
        /// Внутри диска (втёрты у пика) — радиальный выход с margin.
        /// Снаружи — две касательные: короче путь, ничья — чёт/нечет id.
        /// Y всегда ProfileY (латерально, по лору).
        /// </summary>
        Vector3 TangentBypass(Vector3 a, Vector3 b, Vector3 center, float radius) {
            Vector2 A = new Vector2(a.x, a.z);
            Vector2 B = new Vector2(b.x, b.z);
            Vector2 C = new Vector2(center.x, center.z);
            float y = ProfileY();
            Vector2 d = C - A;
            float L = d.magnitude;
            if (L < 0.001f) return new Vector3(C.x + radius + navBypassDist, y, C.y);
            Vector2 dn = d / L;
            if (L <= radius) {
                Vector2 o = A - C;
                if (o.sqrMagnitude < 0.001f) o = new Vector2(dn.y, -dn.x);
                o.Normalize();
                float rr = radius + navBypassDist;
                return new Vector3(C.x + o.x * rr, y, C.y + o.y * rr);
            }
            float alpha = Mathf.Asin(Mathf.Clamp(radius / L, 0f, 1f));
            float baseA = Mathf.Atan2(dn.y, dn.x);
            float T = Mathf.Sqrt(Mathf.Max(0f, L * L - radius * radius));
            float[] lens = new float[2];
            Vector2[] pts = new Vector2[2];
            for (int s = 0; s < 2; s++) {
                float ang = baseA + (s == 0 ? alpha : -alpha);
                Vector2 tdir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                Vector2 Tpt = A + tdir * T;
                Vector2 nout = Tpt - C;
                if (nout.sqrMagnitude < 0.001f) nout = tdir;
                else nout.Normalize();
                Tpt += nout * navBypassDist * 0.5f;
                pts[s] = Tpt;
                lens[s] = T + Vector2.Distance(Tpt, B);
            }
            int pick;
            if (lens[0] < lens[1] * 0.95f) pick = 0;
            else if (lens[1] < lens[0] * 0.95f) pick = 1;
            else pick = (npcInstanceId % 2UL == 0UL) ? 0 : 1;
            // T-NS-LOG02f (B1): память заторов в выборе стороны. Leg туда уже
            // гриндовал здесь (hotspot) — пробуем другую сторону кольца, а не ту же.
            // Без hotspot'ов — бит-в-бит как раньше (штрафы нулевые).
            var tmTan = NpcShipTrafficManager.Instance;
            if (tmTan != null) {
                float pen0 = tmTan.HotspotPenalty(new Vector3(pts[0].x, y, pts[0].y), 500f);
                float pen1 = tmTan.HotspotPenalty(new Vector3(pts[1].x, y, pts[1].y), 500f);
                // Штраф в единицах длины: 500 ед. штрафа ≈ +25 м (память сильнее ничьи,
                // слабее явного кратчайшего — веса как в PickBypass по духу).
                float eff0 = lens[0] + pen0 * 0.05f;
                float eff1 = lens[1] + pen1 * 0.05f;
                if (eff0 < eff1 * 0.95f) pick = 0;
                else if (eff1 < eff0 * 0.95f) pick = 1;
            }
            return new Vector3(pts[pick].x, y, pts[pick].y);
        }

        /// <summary>Чиста ли прямая (фильтр стен как у лидара).</summary>
        bool LegClear(Vector3 a, Vector3 b) {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1f) return true;
            return WallDistance(a, d / len, len, TerrainHalfWidth()) >= len;
        }

        /// <summary>
        /// T-NS-NAV11 + 12b: точка обхода — hit ± перпендикуляр × navBypassDist.
        /// Скоринг: просвет вперёд − крюк − штраф hotspot'ов; ничья — чёт/нечет id
        /// (встречные расходятся по разным сторонам ещё на старте).
        /// </summary>
        Vector3 PickBypass(Vector3 a, Vector3 b, Vector3 hit) {
            Vector3 dir = b - a;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1f) return Vector3.zero;
            dir.Normalize();
            Vector3 perp = new Vector3(-dir.z, 0f, dir.x);
            float y = ProfileY();
            var tm = NpcShipTrafficManager.Instance;
            System.Span<float> scores = stackalloc float[2];
            System.Span<Vector3> cands = stackalloc Vector3[2];
            for (int s = 0; s < 2; s++) {
                float side = s == 0 ? 1f : -1f;
                Vector3 c = new Vector3(hit.x, y, hit.z) + perp * (side * navBypassDist);
                cands[s] = c;
                float clear = RayClear(c, b);
                float score = Mathf.Min(clear, 2000f) - Vector3.Distance(a, c) * 0.2f;
                if (tm != null) score -= tm.HotspotPenalty(c, 500f);
                scores[s] = score;
            }
            // T-NS-LOG02d: зарытые кандидаты отбрасываем (как гейты графа):
            // commit в склон = вечный гринд. Оба зарыты — летим прямо со страховкой.
            bool ok0 = IsGateValid(cands[0]) && LegClear(a, cands[0]);
            bool ok1 = IsGateValid(cands[1]) && LegClear(a, cands[1]);
            if (!ok0 && !ok1) return Vector3.zero;
            if (!ok0) return cands[1];
            if (!ok1) return cands[0];
            // Ничья (±5%) — чётные налево, нечётные направо.
            int pick = 0;
            if (scores[1] > scores[0] * 1.05f) pick = 1;
            else if (scores[0] > scores[1] * 1.05f) pick = 0;
            else pick = (npcInstanceId % 2UL == 0UL) ? 0 : 1;
            return cands[pick];
        }

        /// <summary>Просвет от точки к цели (во всю длину leg'а, фильтр стен).</summary>
        float RayClear(Vector3 from, Vector3 to) {
            Vector3 d = to - from;
            float len = d.magnitude;
            if (len < 1f) return 0f;
            return Mathf.Min(len, WallDistance(from, d / len, len));
        }

        /// <summary>
        /// T-NS-LOG02: lenient-проверка финального прыжка графа — хит у самой цели
        /// (геометрия станции, как в HasLineOfSight) — не стена: граф дотягивается
        /// до порога горы-дома вместо молчаливого fallback в legacy.
        /// </summary>
        bool LegClearGoal(Vector3 from, Vector3 to) {
            float len = Vector3.Distance(from, to);
            if (len < 1f) return true;
            float checkLength = Mathf.Max(0f, len - wallArriveMargin);
            return checkLength <= 0f || WallDistance(from, (to - from) / len, checkLength, TerrainHalfWidth()) >= checkLength;
        }

        /// <summary>
        /// T-NS-LOG02: гейт валиден, если сам стоит в открытом месте (не зарыт
        /// в склон/меш): иначе Дейкстра честно не находит пути через гору,
        /// а legacy коммитит слепые точки. Корабли — не стены (как в лидаре).
        /// </summary>
        bool IsGateValid(Vector3 gate) {
            return StartClear(gate);
        }

        bool StartClear(Vector3 point) {
            float radius = TerrainHalfWidth();
            int count = Physics.OverlapSphereNonAlloc(point, radius, _startOverlapBuffer,
                EffectiveWallMask, QueryTriggerInteraction.Ignore);
            bool blocked = false;
            for (int index = 0; index < count; index++) {
                if (!blocked && IsWallCollider(_startOverlapBuffer[index])) blocked = true;
                _startOverlapBuffer[index] = null;
            }
            if (blocked) return false;
            if (count < _startOverlapBuffer.Length) return true;

            foreach (var collider in Physics.OverlapSphere(point, radius, EffectiveWallMask, QueryTriggerInteraction.Ignore))
                if (IsWallCollider(collider)) return false;
            return true;
        }

        /// <summary>
        /// T-NS-WF06a: веер направлений отката из клина. Порядок — строго назад,
        /// затем ±40°/±80°: первое полностью чистое берём сразу, иначе max клиренс.
        /// </summary>
        Vector3 ComputeRecoverDir(Rigidbody rb, Vector3 toTarget) {
            Vector3 back = rb.rotation * Vector3.back;
            back.y = 0f;
            if (back.sqrMagnitude < 0.001f) {
                back = toTarget.sqrMagnitude > 0.001f ? -toTarget.normalized : -transform.forward;
                back.y = 0f;
                if (back.sqrMagnitude < 0.001f) back = Vector3.back;
                back.Normalize();
            } else {
                back.Normalize();
            }
            float need = cruiseRecoverSpeed * cruiseRecoverSec + wallProbeRadius + 10f;
            Vector3 origin = rb.position + Vector3.up * 2f;
            float[] fan = { 0f, 40f, -40f, 80f, -80f };
            Vector3 best = back;
            float bestClear = -1f;
            for (int i = 0; i < fan.Length; i++) {
                Vector3 d = Quaternion.AngleAxis(fan[i], Vector3.up) * back;
                float clear = Mathf.Min(need, WallDistance(origin, d, need));
                if (clear > bestClear) { bestClear = clear; best = d; }
                if (clear >= need) break; // полностью чисто — берём не глядя дальше
            }
            return best;
        }

        /// <summary>
        /// LOS до цели тем же фильтром, что зонд. Хит у самой цели (margin) —
        /// это геометрия станции, не стена: считаем чисто (дальше Berthing).
        /// </summary>
        bool HasLineOfSight(Vector3 pos, Vector3 toTarget, float dist) {
            bool terminal = _wallReturnMode == NavMode.CorridorLeg || (_wallReturnMode == NavMode.Cruising && _navIdx >= _navPlan.Count - 1);
            float checkLength = terminal ? Mathf.Max(0f, dist - wallArriveMargin) : dist;
            return checkLength <= 0f || WallDistance(pos + Vector3.up * 2f, toTarget / dist, checkLength, TerrainHalfWidth()) >= checkLength;
        }

        void ResumeWallFollow(Rigidbody rb) {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            // T-NS-WF10: вышли из обхода — слот свободен для ждущих.
            NpcShipTrafficManager.Instance?.ReleaseWallSlot(npcInstanceId);
            NavMode back = _wallReturnMode;
            // T-NS-WF01b: длинная пауза зонда — корабль уходит прямо, не клюёт кромку.
            _wallCooldownUntil = Time.time + wallResumeCooldownSec;
            _wallLosStrikes = 0;
            _wallBlockStrikes = 0;
            if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] WallFollow → {back} (LOS clear)");
            SetMode(back, "LOS");
        }

        void ResetWallState() {
            _wallTurnAccum = 0f;
            _wallSideSign = 0; // T-NS-DEPART8: замок стороны снят с выходом из обхода
            _wallReturnMode = NavMode.Cruising;
            _wallLosStrikes = 0;
            _wallBlockStrikes = 0;
            _wallWaitStartedAt = 0f;
            _wallWaitClearStrikes = 0;
            // T-NS-WF10: divert/timeout — слот свободен для ждущих.
            NpcShipTrafficManager.Instance?.ReleaseWallSlot(npcInstanceId);
            _wallCooldownUntil = Time.time + wallResumeCooldownSec;
        }

        // === T-NS-GATE04: процедурные ворота городов (kill-switch useCityGates) ===
        // Удаление тикета = удалить эту область + один if в TickCruise + 2 значения enum.

        /// <summary>Городской коридор станции назначения (по дистанции, ворота — его граница).</summary>
        ProjectC.Ship.AltitudeCorridorData ResolveCityCorridor() {
            var sys = ProjectC.Ship.AltitudeCorridorSystem.Instance;
            if (sys == null) return null;
            var station = ResolveTargetStation();
            if (!station.HasValue) return null;
            return sys.FindCityCorridor(station.Value, gateMargin, Ship);
        }

        /// <summary>
        /// Точка ворот: окружность cityRadius со стороны корабля + азимутальный разнос
        /// трафика по NpcInstanceId. Считается вживую каждый тик — мировых точек не храним.
        /// Высота — профиль, зажатый в коридор (коридор главнее профиля).
        /// </summary>
        Vector3 ComputeGatePoint(Vector3 shipPos, ProjectC.Ship.AltitudeCorridorData corridor) {
            Vector3 cityCenter = corridor.RuntimeCityCenter;
            Vector3 flat = new Vector3(cityCenter.x - shipPos.x, 0f, cityCenter.z - shipPos.z);
            if (flat.sqrMagnitude < 1f) flat = Vector3.forward;
            flat.Normalize();
            int variant = (int)(npcInstanceId % (ulong)Mathf.Max(1, gateVariants));
            float ang = (variant - (gateVariants - 1) * 0.5f) * gateVariantStepDeg;
            Vector3 dir = Quaternion.AngleAxis(ang, Vector3.up) * flat;
            Vector3 gate = new Vector3(cityCenter.x, 0f, cityCenter.z)
                - dir * (corridor.cityRadius + gateMargin);
            gate.y = Mathf.Clamp(ProfileY(), corridor.RuntimeMinY, corridor.RuntimeMaxY);
            return gate;
        }

        /// <summary>Одна точка входа из TickCruise. Нет коридора / далеко — false (старый путь).</summary>
        bool TryEnterGateApproach(Rigidbody rb, float distToTarget) {
            if (distToTarget > gateTriggerDist) return false;
            var corridor = ResolveCityCorridor();
            if (corridor == null) return false; // нет городского коридора — обычный заход
            Vector3 cityCenter = corridor.RuntimeCityCenter;
            if (corridor.IsInCityZone(rb.position)) {
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Cruising → CorridorLeg ({corridor.corridorId})");
                SetMode(NavMode.CorridorLeg, "gate-inside");
            } else {
                if (debugMode) Debug.Log($"[NpcShipController:NPC:{npcInstanceId:X}] Cruising → GateApproach ({corridor.corridorId})");
                _cityGateOffset = ComputeGatePoint(rb.position, corridor) - cityCenter;
                SetMode(NavMode.GateApproach, "gate");
            }
            return true;
        }

        /// <summary>Полёт к воротам; прибыли — CorridorLeg. Коридор пропал — назад в Cruising.</summary>
        void TickGateApproach(Rigidbody rb) {
            var corridor = ResolveCityCorridor();
            if (corridor == null) { SetMode(NavMode.Cruising, "gate-lost"); return; }
            Vector3 cityCenter = corridor.RuntimeCityCenter;
            Vector3 gate = cityCenter + _cityGateOffset;
            Vector3 toGate = gate - rb.position;
            // Ворота позади (корабль уже внутри) — сразу CorridorLeg.
            if (corridor.IsInCityZone(rb.position)) {
                SetMode(NavMode.CorridorLeg, "gate-reached");
                return;
            }
            Vector3 flat = new Vector3(toGate.x, 0f, toGate.z);
            if (flat.sqrMagnitude < gateArrivalTol * gateArrivalTol) {
                SetMode(NavMode.CorridorLeg, "gate-reached");
                return;
            }
            if (!HandleWallApproach(rb, toGate, toGate.magnitude, gateArrivalTol)) FlyToward(rb, toGate, CruiseSpeed);
        }

        /// <summary>
        /// Плечо ворота→станция на профильной высоте. Вход в CommZone — Berthing (штатно).
        /// Стены на плече — через тот же WallFollow (возврат — сюда, _wallReturnMode).
        /// </summary>
        void TickCorridorLeg(Rigidbody rb) {
            var corridor = ResolveCityCorridor();
            if (corridor == null) { SetMode(NavMode.Cruising, "gate-lost"); return; }
            var station = ResolveTargetStation();
            if (!station.HasValue) { rb.linearVelocity = Vector3.zero; return; }
            Vector3 target = new Vector3(station.Value.x,
                Mathf.Clamp(ProfileY(), corridor.RuntimeMinY, corridor.RuntimeMaxY),
                station.Value.z);
            Vector3 toTarget = target - rb.position;
            float dist = toTarget.magnitude;

            var zone = ResolveCommZone();
            if (zone != null && Vector3.Distance(rb.position, zone.transform.position) < zone.CommRange) {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                SetMode(NavMode.Berthing, "comm-zone");
                return;
            }
            if (dist < 50f) {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                SetMode(NavMode.Berthing, "near-station");
                return;
            }
            if (HandleWallApproach(rb, toTarget, dist, 100f)) return;
            FlyToward(rb, toTarget, dist > 200f ? CruiseSpeed : ApproachSpeed);
        }

        /// <summary>Общий крейсерский стиль: доворот + скорость к точке (без смены высоты рывком).</summary>
        void FlyToward(Rigidbody rb, Vector3 toTarget, float speed) {
            if (toTarget.sqrMagnitude < 0.01f) { rb.linearVelocity = Vector3.zero; return; }
            // T-NS-DEPART9: горизонталь — из XZ, вертикаль отдельно (тот же разрыв, что в TickCruise:
            // 3D-нормаль схлопывала горизонталь при цели над кораблём).
            Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);
            float flatDist = flat.magnitude;
            Vector3 dir = flatDist > 0.01f ? flat / flatDist : Vector3.zero;
            float vy = Mathf.Clamp(toTarget.y * 0.5f, -returnVerticalCap, cruiseClimbCap);
            // T-NS-ALT01: ворота/плечо — тоже внутри глобальных границ.
            vy = ClampVyToLimits(vy, rb.position.y);
            FlyTrafficCourse(rb, new Vector3(dir.x * speed, vy, dir.z * speed));
        }

        internal bool IsTrafficLaneClear(Vector3 origin, Vector3 velocity, float horizon) {
            return LegClear(origin, origin + velocity * horizon);
        }

        Vector3 TrafficCourse(Vector3 origin, Vector3 preferred, bool mayTurn) {
            _trafficIntent = preferred;
            if (_trafficSampleDue) {
                _trafficSampleDue = false;
                var zone = ProximityZone;
                bool committed = _trafficTurn != 0f || _trafficScale < 1f;
                // T-NS-DEPART6: прямой курс снова чист на всём горизонте — коммит снимаем досрочно,
                // иначе корабль 2 с уезжал бы в уже ненужную сторону.
                if (committed && zone != null && trafficLookAheadSec > 0f
                    && zone.SafeSeconds(preferred, trafficLookAheadSec) >= trafficLookAheadSec) {
                    _trafficTurn = 0f;
                    _trafficScale = 1f;
                    _trafficCommitUntil = 0f;
                    committed = false;
                    if (NpcShipNavLog.Enabled) // T-NS-LOG03
                        NpcShipNavLog.Transition(gameObject.name, npcInstanceId, CurrentMode.ToString(), CurrentMode.ToString(),
                            "traffic-course", "turn=0 scale=1 (clear)");
                }
                // T-NS-DEPART6: фиксация манёвра — без неё оптимум дискретной сетки прыгает каждый
                // сэмпл (0.1 с) и нос корабля мечется за сменой команды. 0 = пересчёт каждый сэмпл.
                if (!committed || trafficCommitSec <= 0f || Time.time >= _trafficCommitUntil) {
                    float prevTurn = _trafficTurn, prevScale = _trafficScale;
                    if (zone != null)
                        zone.ChooseTrafficCourse(origin, preferred, trafficLookAheadSec, mayTurn,
                            _trafficTurn, out _trafficTurn, out _trafficScale);
                    _trafficCommitUntil = (_trafficTurn != 0f || _trafficScale < 1f)
                        ? Time.time + trafficCommitSec : 0f;
                    if ((_trafficTurn != prevTurn || _trafficScale != prevScale) && NpcShipNavLog.Enabled) // T-NS-LOG03
                        NpcShipNavLog.Transition(gameObject.name, npcInstanceId, CurrentMode.ToString(), CurrentMode.ToString(),
                            "traffic-course", $"turn={_trafficTurn:F0} scale={_trafficScale:F1}");
                }
            }
            if (_trafficTurn == 0f && _trafficScale == 1f) return preferred;
            Vector3 adjusted = Quaternion.AngleAxis(_trafficTurn, Vector3.up) * preferred * _trafficScale;
            adjusted.y = _trafficScale < 0.15f ? 0f : preferred.y;
            return adjusted;
        }

        // T-PERF53: объезд городских HLOD-боксов на основном маршруте (Cruising).
        // Дома как физика кораблям не нужны: лидар их не видит (EffectiveWallMask без PRIMUM),
        // контакты сняты слоем/матрицей; боксы кварталов — дешёвая аппроксимация застройки,
        // уже запечённая HLOD-манифестом VisibilityDirector. FO: центры считаются живьём
        // от корня мира в каждом вызове, мировых позиций в кэше нет.
        // T-NS-DEPART7: коммит объезда HLOD-бокса. Раньше дефлект считался каждый тик без памяти:
        // сегмент пересёк бокс → 70° вбок, бокс пройден → прямой курс, курс снова через бокс →
        // дефлект (сторона могла смениться) — «змейка» у невидимых расширенных границ боксов.
        [Tooltip("T-NS-DEPART7: окно (с) чистого сегмента к цели, после которого коммит объезда бокса отпускается.")]
        [Min(0f)] [SerializeField] private float cityBlockClearWindowSec = 1.2f;
        // T-NS-DEPART8: Y-margin бокса отдельно от XZ (был XZ-margin×2 — невидимая стена на сотни
        // метров над крышами, корабль змеился весь набор сквозь неё) + память стороны между боксами.
        [Tooltip("T-NS-DEPART8: запас над кровлей бокса (м) при проверке сегмента, вместо XZ-margin по вертикали.")]
        [Min(0f)] [SerializeField] private float cityBlockTopMargin = 50f;
        [Tooltip("T-NS-DEPART8: окно (с) памяти стороны объезда между соседними боксами (0 = без памяти).")]
        [Min(0f)] [SerializeField] private float cityBlockSideMemorySec = 6f;
        private int _cityBlockIdx = -1;
        private Vector3 _cityBlockSide;
        private float _cityBlockClearSince;
        private int _citySideSign; // T-NS-DEPART8: сторона коммита относительно perp базы на момент коммита
        private float _citySideMemoryUntil;

        private Vector3 CityBlockDeflect(Vector3 dir, Vector3 side, Vector3 desired)
        {
            Vector3 horiz = dir * 0.35f + side * 0.95f;
            float hl = horiz.magnitude;
            if (hl < 0.001f) return desired;
            float hSpeed = Mathf.Sqrt(desired.x * desired.x + desired.z * desired.z);
            return new Vector3(horiz.x / hl * hSpeed, desired.y, horiz.z / hl * hSpeed);
        }

        private Vector3 AvoidCityBlocks(Vector3 pos, Vector3 desired)
        {
            var vd = ProjectC.World.VisibilityDirector.Instance;
            if (vd == null) { _cityBlockIdx = -1; _cityBlockClearSince = 0f; return desired; }
            int blocks = vd.HlodBlockCount;
            if (blocks == 0) { _cityBlockIdx = -1; _cityBlockClearSince = 0f; return desired; }

            float hSpeed = Mathf.Sqrt(desired.x * desired.x + desired.z * desired.z);
            if (hSpeed < 1f) return desired;
            Vector3 dir = new Vector3(desired.x / hSpeed, 0f, desired.z / hSpeed);
            float look = Mathf.Clamp(hSpeed * 1.5f, 120f, 450f);
            float margin = TerrainHalfWidth() + 40f;
            Vector3 end = pos + dir * look;
            // T-NS-DEPART8: по вертикали — отдельный малый запас, не XZ-margin×2.
            Vector3 marginVec = new Vector3(margin * 2f, cityBlockTopMargin * 2f, margin * 2f);

            // T-NS-DEPART7: коммит — тот же бокс и та же сторона, пока сегмент к цели не чист
            // непрерывно окно. Фликер на углу бокса окно не сбрасывает сторону.
            if (_cityBlockIdx >= 0)
            {
                if (_cityBlockIdx < blocks && vd.TryGetHlodBlockBounds(_cityBlockIdx, out Bounds committed))
                {
                    committed = new Bounds(committed.center, committed.size + marginVec);
                    if (SegmentIntersectsBounds(pos, end, committed))
                    {
                        _cityBlockClearSince = 0f;
                        return CityBlockDeflect(dir, _cityBlockSide, desired);
                    }
                }
                if (_cityBlockClearSince <= 0f) _cityBlockClearSince = Time.time;
                if (Time.time - _cityBlockClearSince < cityBlockClearWindowSec)
                    return CityBlockDeflect(dir, _cityBlockSide, desired);
                _cityBlockIdx = -1;
                _cityBlockClearSince = 0f;
                _citySideMemoryUntil = Time.time + cityBlockSideMemorySec; // T-NS-DEPART8: память стороны дальше
                if (NpcShipNavLog.Enabled) // T-NS-LOG03
                    NpcShipNavLog.Transition(gameObject.name, npcInstanceId, CurrentMode.ToString(), CurrentMode.ToString(),
                        "city-block-clear", "");
            }

            // T-NS-DEPART8: коммитим БЛИЖАЙШИЙ пересекаемый бокс (раньше — первый по списку чанков,
            // сторона от центра которого могла быть произвольной при нескольких боксах на сегменте).
            int hitIdx = -1;
            Bounds hitBounds = default;
            float hitDist = float.MaxValue;
            for (int i = 0; i < blocks; i++)
            {
                if (!vd.TryGetHlodBlockBounds(i, out Bounds b)) continue;
                b = new Bounds(b.center, b.size + marginVec);
                if (!SegmentIntersectsBounds(pos, end, b)) continue;
                float d = Vector3.Distance(pos, b.ClosestPoint(pos));
                if (d < hitDist) { hitDist = d; hitIdx = i; hitBounds = b; }
            }
            if (hitIdx < 0) return desired;

            // Отклонение в сторону от центра блока (противоположную курсу) — и коммит стороны.
            Vector3 toCenter = hitBounds.center - pos; toCenter.y = 0f;
            Vector3 perpBase = new Vector3(-dir.z, 0f, dir.x);
            bool awayFlipped = Vector3.Dot(perpBase, toCenter) > 0f;
            Vector3 perp = awayFlipped ? -perpBase : perpBase;
            int chosenSign = awayFlipped ? -1 : 1;
            // T-NS-DEPART8: память стороны между соседними боксами — иначе кварталы по разные
            // стороны от линии пути давали слалом. Safety-override: запомненная сторона ведёт
            // в центр блока по курсу — тогда сторона «от центра», как раньше.
            if (cityBlockSideMemorySec > 0f && Time.time < _citySideMemoryUntil
                && _citySideSign != 0 && _citySideSign != chosenSign)
            {
                Vector3 memorySide = -perp;
                bool towardCenterAhead = toCenter.sqrMagnitude > 0.01f
                    && Vector3.Dot(memorySide, toCenter) > 0.25f * toCenter.magnitude
                    && Vector3.Dot(dir, toCenter) > 0f;
                if (!towardCenterAhead) { perp = memorySide; chosenSign = _citySideSign; }
            }
            _cityBlockIdx = hitIdx;
            _cityBlockSide = perp;
            _citySideSign = chosenSign;
            _cityBlockClearSince = 0f;
            if (NpcShipNavLog.Enabled) // T-NS-LOG03
                NpcShipNavLog.Transition(gameObject.name, npcInstanceId, CurrentMode.ToString(), CurrentMode.ToString(),
                    "city-block", $"idx={hitIdx}");
            return CityBlockDeflect(dir, perp, desired);
        }

        private static bool SegmentIntersectsBounds(Vector3 a, Vector3 b, Bounds bounds)
        {
            Vector3 dir = b - a;
            float tMin = 0f, tMax = 1f;
            if (!SlabAxis(a.x, dir.x, bounds.min.x, bounds.max.x, ref tMin, ref tMax)) return false;
            if (!SlabAxis(a.y, dir.y, bounds.min.y, bounds.max.y, ref tMin, ref tMax)) return false;
            if (!SlabAxis(a.z, dir.z, bounds.min.z, bounds.max.z, ref tMin, ref tMax)) return false;
            return true;
        }

        private static bool SlabAxis(float start, float dir, float min, float max, ref float tMin, ref float tMax)
        {
            if (Mathf.Abs(dir) < 1e-8f) return start >= min && start <= max;
            float inv = 1f / dir;
            float t1 = (min - start) * inv;
            float t2 = (max - start) * inv;
            if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
            if (t1 > tMin) tMin = t1;
            if (t2 < tMax) tMax = t2;
            return tMax >= tMin;
        }

        /// <summary>T-NS-DEPART6: slew-rate горизонтальной команды скорости. Раньше вектор скорости
        /// прыгал мгновенно, а нос доворачивался с MaxYawRate — корабль летел бортом за сменой команды.
        /// 0 = мгновенная команда, как раньше.</summary>
        Vector3 SlewHorizontalVelocity(Rigidbody rb, Vector3 desired) {
            if (trafficVelocitySlew <= 0f) return desired;
            Vector3 cur = rb.linearVelocity;
            cur.y = 0f;
            Vector3 next = Vector3.MoveTowards(cur, new Vector3(desired.x, 0f, desired.z),
                trafficVelocitySlew * Time.fixedDeltaTime);
            return new Vector3(next.x, desired.y, next.z);
        }

        void FlyTrafficCourse(Rigidbody rb, Vector3 preferred) {
            Vector3 motion = TrafficCourse(rb.position, preferred, true);
            // T-NS-DEPART7: нос — по фактической скорости после slew, а не по команде до него:
            // иначе при флипающей команде нос мечет сильнее тела.
            Vector3 velocity = SlewHorizontalVelocity(rb, motion);
            // T-NS-STAB01: «платформа» — yaw по скорости (если она есть), тангаж/крен всегда 0.
            float yaw = rb.rotation.eulerAngles.y;
            if (velocity.x * velocity.x + velocity.z * velocity.z > 0.09f) {
                float targetYaw = Mathf.Atan2(velocity.x, velocity.z) * Mathf.Rad2Deg;
                yaw = Mathf.MoveTowardsAngle(yaw, targetYaw, MaxYawRate * Time.fixedDeltaTime);
            }
            rb.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
            rb.linearVelocity = velocity;
            rb.angularVelocity = Vector3.zero;
        }

        // === T-NS-WF03: Floating Origin hook ===

        /// <summary>
        /// T-NS-WF03: сдвиг мировых Nav-кэшей вместе с миром (F8/F9).
        /// Состояние WallFollow (сторона/таймеры/азимут) — не мировые данные, хука не требуют.
        /// Вызывается из GlobalMotionControlledRebaseSlice (success + rollback), server-only.
        /// </summary>
        public int ApplyRebaseTranslation(Vector3 translation) {
            if (!IsServer) return 0;
            if (_restoreRoutePending) _restoreRouteRevision++;
            if (CruiseTargetPos != Vector3.zero) CruiseTargetPos += translation;
            _avoidFromPos += translation;
            _wallEntryY += translation.y;
            _wallLastPos += translation;
            _wallCityGoal += translation;
            _cruiseLastPos += translation;
            if (_recoverArmed) _recoverStartPos += translation;
            if (_wallSameSpotCount > 0) _lastWallEntryPos += translation;
            LiftStartY += translation.y;
            // T-NS-DEPART4: точка старта слота вылета — мировая.
            _departStartPos += translation;
            // T-NS-ALT01: границы едут вместе с миром.
            _altFloor += translation.y;
            _altCeil += translation.y;
            // T-NS-LOG02g: якорь chimney-замера не мировой — сбрасываем,
            // иначе сдвиг соврёт прогресс набора.
            _liftProgAt = 0f;
            // T-NS-NAV11: точки плана — тоже мировые.
            for (int i = 0; i < _navPlan.Count; i++) _navPlan[i] += translation;
            return 1; // один корабль сдвинут (для маркера NpcShipNavShifted)
        }

        // === T-PERSIST: RestoreFromSave ===

        internal bool HasRestoredFlightRoutePending => _restoreRoutePending;

        private void CancelRestoredRoute()
        {
            if (!_restoreRoutePending) return;
            _restoreRoutePending = false;
            _restoreRouteRevision++;
            _navPlan.Clear();
            _navIdx = 0;
        }

        internal IEnumerator BuildRestoredFlightRoute()
        {
            yield return null;
            try
            {
                long deadline = 0;
                long sliceTicks = System.Diagnostics.Stopwatch.Frequency * 3L / 1000L;
                while (_restoreRoutePending && IsSpawned && IsServer && Ship != null && Ship.PilotCount == 0)
                {
                    int revision = _restoreRouteRevision;
                    using var plan = PlanRouteSteps(CruiseTargetPos, () => System.Diagnostics.Stopwatch.GetTimestamp() >= deadline);
                    while (_restoreRoutePending && IsSpawned && IsServer && Ship != null && Ship.PilotCount == 0
                        && revision == _restoreRouteRevision)
                    {
                        deadline = System.Diagnostics.Stopwatch.GetTimestamp() + sliceTicks;
                        bool running;
                        using (RestoreRouteMarker.Auto()) running = plan.MoveNext();
                        if (!running)
                        {
                            _restoreRoutePending = false;
                            yield break;
                        }
                        yield return null;
                    }
                }
            }
            finally
            {
                CancelRestoredRoute();
            }
        }

        /// <summary>Восстановление NavTick-состояния после перезапуска сервера. Server-only.</summary>
        public void RestoreFromSave(ShipPositionSaveData data)
        {
            if (!IsServer) return;

            // ── NavMode (критично: EnterDocked ставит kinematic) ──
            NavMode savedMode = (NavMode)data.navMode;

            // avoiding/avoidYield/wallFollow/gates → transient → fallback to cruising.
            // T-NS-WF01/T-NS-GATE04: обход и ворота не переживают рестарт — resume чистым круизом.
            if (savedMode == NavMode.Avoiding || savedMode == NavMode.AvoidYield
                || savedMode == NavMode.WallFollow || savedMode == NavMode.GateApproach
                || savedMode == NavMode.CorridorLeg)
                savedMode = NavMode.Cruising;

            DwellTime = data.dwellTime > 0 ? data.dwellTime : 60f;
            _scheduleAdvancedAfterDock = data.scheduleAdvancedAfterDock;
            _cargoTradeDone = data.cargoTradeDone;
            AssignedPadId = string.IsNullOrEmpty(data.assignedPadId) ? null : data.assignedPadId;
            CruiseTargetPos = new Vector3(data.pxCruise, data.pyCruise, data.pzCruise);
            if (useEchelons)
            {
                SetCruiseTarget(CruiseTargetPos, planRoute: false);
                _restoreRoutePending = useNavigator && CruiseTargetPos != Vector3.zero
                    && savedMode != NavMode.Docked && savedMode != NavMode.Lifting;
            }
            LiftStartY = data.liftStartY;

            var ship = Ship;
            var rb = Body;

            // Восстанавливаем режим
            switch (savedMode)
            {
                case NavMode.Docked:
                    CurrentMode = NavMode.Docked;
                    DockedSinceTime = Time.time - Mathf.Min(data.dockedSinceTimeOffset, DwellTime * 0.9f);
                    if (rb != null && !rb.isKinematic) rb.isKinematic = true;
                    if (ship != null && !ship.IsDocked) ship.EnterDocked();
                    break;

                case NavMode.Lifting:
                    CurrentMode = NavMode.Lifting;
                    if (rb != null && rb.isKinematic) rb.isKinematic = false;
                    if (ship != null && ship.IsDocked) ship.ExitDocked();
                    break;

                case NavMode.Yawing:
                case NavMode.Cruising:
                    CurrentMode = savedMode;
                    if (rb != null && rb.isKinematic) rb.isKinematic = false;
                    if (ship != null && ship.IsDocked) ship.ExitDocked();
                    break;

                case NavMode.Berthing:
                    CurrentMode = NavMode.Berthing;
                    if (rb != null && rb.isKinematic) rb.isKinematic = false;
                    if (ship != null && ship.IsDocked) ship.ExitDocked();
                    // Если пад назначен и мы на дистанции касания — док сработает на первом NavTick
                    break;
            }

            // Восстановить NpcShipState
            if (NpcShipWorld.Instance != null)
                NpcShipWorld.Instance.RestoreNpcState(npcInstanceId, data);

            if (debugMode)
                Debug.Log($"[NpcShipController:{gameObject.name}] RestoreFromSave mode={savedMode} " +
                          $"idx={data.scheduleIndex} docked={ship != null && ship.IsDocked}");
        }

    }
}
