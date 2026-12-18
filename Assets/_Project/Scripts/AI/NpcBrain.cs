// Project C: Real-Time Combat Engine — T-NPC-01 / T-NPC-14
// NpcBrain: server-side Finite State Machine для пешего NPC (враг/пассивный).
// Design: docs/Character/Skills/real-time-combat/70_NPC_ENEMIES.md §2.3.
//
// States (server-side only):
//   [Idle]    --player in AggroRange (10м) AND aggrod--> [Chase]
//   [Chase]   --dist <= AttackRange (2м)-->   [Attack]
//   [Chase]   --dist > LeashRange (40м)-->    [Idle] (return to spawnPoint)
//   [Attack]  --cooldownElapsed + dist<=AttackRange--> [Attack]
//   [Any]     --HP<=0-->                      [Dead]
//
// T-NPC-14 Passive behavior:
//   - behaviorType = Passive: NPC мирный, не агрится по proximity, атакует только
//     после удара игрока при выполнении одного из условий:
//       1. cumulativeDamage / maxHp * 100 >= aggroHpThreshold (default 25%)
//       2. hits in last 60s >= maxHitsPerMinute (default 3, fallback)
//   - behaviorType = Aggressive: классическое поведение (агро по proximity)
//   - behaviorType = Neutral: никогда не атакует (для декораций)
//
// Movement: NavMeshAgent (server-authoritative, replicates via NetworkTransform).
// Attacks: вызывает CombatServer.Instance.ResolveAttack напрямую (server-side call, не RPC).
//
// MVP scope: базовый 1v1 chase + melee attack + passive/aggro split. Без группирования,
// без flee, без patrol. Расширение — через NpcBrainState pattern или наследники (post-MVP).
//
// v0.1 (T-NPC-01): singleton per-NPC, hard-coded config.
// v0.2 (T-NPC-02): designer-override через NpcSpawnerConfig (post-spawn apply).
// v0.3 (T-NPC-14): passive/aggressive/neutral behavior + aggro-by-damage thresholds.
// v0.5 (T-NPC-SKILL-03): per-skill selection из NpcSkillSet + per-skill animation.
//
// Анти-рестриктивное: NpcBrain НЕ знает о Player/NPC конкретно — работает с
// IDamageTarget (любой объект, реализующий интерфейс).

using UnityEngine;
using UnityEngine.AI;
using Unity.Profiling;
using Unity.Netcode;
using Unity.Netcode.Components;
using ProjectC.Combat;
using ProjectC.Combat.Core;
using ProjectC.Skills;
using System.Linq;
using Unity.Profiling;
using ProjectC.Core;
using ProjectC.Ship;
using ProjectC.Quests;
using ProjectC.Factions;
using ProjectC.World.FloatingOrigin.Network;

namespace ProjectC.AI
{
    /// <summary>
    /// T-NPC-01: NPC brain (FSM AI). Server-side only (client не делает AI decisions).
    /// Агрессия и cooldown централизованно — через CombatServer / NpcAttacker.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class NpcBrain : NetworkBehaviour, IGlobalMotionActorParticipant
    {
        public enum BrainState
        {
            Idle,
            Chase,
            Attack,
            Dead,
            /// <summary>T-NPC-S16: NPC сдался. Не атакует, ждёт решения игрока.</summary>
            Surrendered,
        }

        public enum BehaviorType
        {
            /// <summary>Классика: агрится по proximity (aggroRange).</summary>
            Aggressive,
            /// <summary>T-NPC-14: мирный NPC (квестодатель). Атакует только после удара игрока,
            /// при выполнении одного из условий: cumulativeDamage% >= aggroHpThreshold
            /// или hits in 60s >= maxHitsPerMinute.</summary>
            Passive,
            /// <summary>Декорация: никогда не атакует даже после удара (для тренировочных манекенов).</summary>
            Neutral,
        }

        [Header("Debug")]
        [Tooltip("Включить подробные логи в консоль.")]
        [SerializeField] private bool _debugLog = false;

        [Header("Behavior (T-NPC-14)")]
        [Tooltip("Aggressive = атакует по proximity (стандарт).\n" +
                 "Passive = мирный NPC (квестодатель), атакует только после удара игрока " +
                 "при выполнении aggroHpThreshold или maxHitsPerMinute.\n" +
                 "Neutral = никогда не атакует (декорация).")]
        [SerializeField] private BehaviorType _behaviorType = BehaviorType.Aggressive;

        [Tooltip("Passive-only: % от maxHp, после которого NPC становится агрессивным. " +
                 "Например, 25 = при потере 25% HP NPC переходит в Chase. " +
                 "Применяется только если behaviorType == Passive. " +
                 "Fallback: если за 60с получено hits >= maxHitsPerMinute — тоже агрится.")]
        [Range(1f, 100f)] [SerializeField] private float _aggroHpThreshold = 25f;

        [Tooltip("Passive-only: за сколько ударов в минуту NPC точно станет агрессивным " +
                 "(даже если cumulativeDamage% < aggroHpThreshold). Fallback для защиты от " +
                 "фарма квестовых NPC мелкими ударами. 0 = отключить fallback.")]
        [Range(0, 20)] [SerializeField] private int _maxHitsPerMinute = 3;
        [Tooltip("Passive-only: окно в секундах для подсчёта ударов (maxHitsPerMinute fallback).")]
        [Range(10f, 120f)] [SerializeField] private float _passiveHitWindowSeconds = 60f;
        [Tooltip("Passive-only: множитель радиуса поиска цели при агро после удара.")]
        [Range(1f, 5f)] [SerializeField] private float _aggroSearchMultiplier = 2f;

        [Header("Quest/Reputation (T-CNPC-01)")]
        [Tooltip("NPC id для системы репутации. Автоматически из NpcController, если пусто.")]
        [SerializeField] private string _npcId = "";
        [Tooltip("Порог NpcAttitude, при котором NPC становится Aggressive. -50 = враждебность.")]
        [Range(-100, 200)] [SerializeField] private int _hostilityThreshold = -50;

        [Header("Respawn (scene-placed NPC)")]
        [SerializeField] private bool _respawnEnabled = true;
        [SerializeField] private float _respawnDelaySeconds = 30f;
        [SerializeField] private int _maxRespawns = 0;

        [Header("Refs (auto-resolve)")]
        [SerializeField] private NpcAttacker _attacker;
        [SerializeField] private NpcTarget _target;

        [Header("Ranges (MVP — designer-override через NpcSpawnerConfig post-T-NPC-02)")]
        [Tooltip("Радиус агрессии: при входе player в этот радиус → Chase.")]
        [Range(2f, 30f)] public float aggroRange = 10f;
        [Tooltip("Радиус атаки: при dist<=attackRange в Chase → Attack.")]
        [Range(0.5f, 5f)] public float attackRange = 2.5f;
        [Tooltip("Радиус leash: при dist>leashRange от spawnPoint → возврат в Idle.")]
        [Range(10f, 200f)] public float leashRange = 40f;
        [Tooltip("Скорость NavMeshAgent при патруле/chase.")]
        [Range(0.5f, 10f)] public float moveSpeed = 3.5f;
        [Tooltip("Угловая скорость для разворота (degrees/sec).")]
        [Range(60f, 720f)] public float angularSpeed = 360f;
        [Tooltip("Доля attackRange для stoppingDistance NavMeshAgent (0.5-1.0).")]
        [Range(0.5f, 1f)] [SerializeField] private float _stoppingDistanceRatio = 0.9f;
        [Tooltip("Множитель leashRange для сброса цели в Tick (если цель дальше чем leashRange * X).")]
        [Range(1f, 3f)] [SerializeField] private float _leashClearMultiplier = 1.5f;
        [Tooltip("Cooldown по умолчанию при отсутствии NpcAttacker.Data в HandleAttack.")]
        [Range(0.5f, 5f)] [SerializeField] private float _fallbackAttackCooldown = 1.5f;
        [Tooltip("Множитель effectiveRange для выхода из Attack обратно в Chase (dist > range * X).")]
        [Range(1f, 3f)] [SerializeField] private float _attackExitRangeMultiplier = 1.3f;
        [Tooltip("Скорость полёта снаряда для ThrowArcVisual fallback (м/с).")]
        [Range(5f, 40f)] [SerializeField] private float _throwArcSpeed = 15f;

        [Header("Tick (server-side)")]
        [Tooltip("AI tick rate (server-side Update). 30 = ~2× в сек @ 60fps.")]
        [Range(1, 60)] public int tickRate = 10;

        // T-JITTER-NPC: шум velocity у стоящего агента (0.0–0.1 м/с) переключал
        // Idle↔Walk через порог Speed < 0.05 в NpcAnimatorController — NPC «трясся»
        // на месте при неподвижном корне. Мёртвая зона + сглаживание.
        private const float AnimSpeedDeadZone = 0.12f;
        private const float AnimSpeedSmoothing = 12f;   // 1/с: 63% за ~80 мс
        private float _animSpeed;
        private float _lastSentAnimSpeed = -1f;
        private bool _lastSentIsAttacking;

        // T-CB20/T-CB20-14: кеш override-контроллеров NPC по InstanceID клипа (раньше новый на каждый каст).
        private readonly System.Collections.Generic.Dictionary<int, AnimatorOverrideController> _npcOverrideCache
            = new System.Collections.Generic.Dictionary<int, AnimatorOverrideController>();
        private bool _groundedSent;
        private Vector3 _lastProxySentDest = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);

        private static readonly int s_SpeedHash = Animator.StringToHash("Speed");
        private static readonly int s_IsAttackingHash = Animator.StringToHash("IsAttacking");
        private static readonly int s_IsGroundedHash = Animator.StringToHash("IsGrounded");
        private static readonly int s_AttackHash = Animator.StringToHash("Attack");
        private static readonly int s_DeathHash = Animator.StringToHash("Death");
        private static readonly int s_SurrenderHash = Animator.StringToHash("Surrender");
        private static readonly int s_SkillHash = Animator.StringToHash("Skill");
        private static readonly int s_SkillSpeedHash = Animator.StringToHash("SkillSpeed");

        [Header("Social Brain (T-NPC-S01)")]
        [Tooltip("Включает NpcSocialBrain — patrol, flee, grudge, social triggers. " +
                 "Если false — NPC использует только старый FSM (backward compat).")]
        [SerializeField] private bool _socialEnabled = true;
        [Tooltip("Таймаут socialOverrideLock — через сколько секунд Tick снова возьмёт контроль над _aggroTarget, если NpcSocialBrain не обновит лок.")]
        [Range(0.5f, 5f)] [SerializeField] private float _socialOverrideTimeout = 1.5f;
        [Tooltip("Базовая дистанция бегства в ForceFlee при отсутствии лучшего направления.")]
        [Range(5f, 50f)] [SerializeField] private float _forceFleeDistance = 20f;

        [Header("Deck Nav Tuning")]
        [Tooltip("Массив радиусов SamplePosition для WarpProxyToNpc (пробует по порядку).")]
        [SerializeField] private float[] _deckNavWarpRadii = { 2f, 10f, 50f };
        [Tooltip("Максимальная дистанция SamplePosition для предупреждения о warp miss.")]
        [Range(50f, 500f)] [SerializeField] private float _deckNavWarnProbeRadius = 200f;
        [Tooltip("Интервал между повторными предупреждениями о warp miss (сек).")]
        [Range(1f, 10f)] [SerializeField] private float _deckNavWarnCooldown = 2f;

        [Header("Платформа (moving-platform carry, server-side)")]
        [Tooltip("Возить NPC вместе с движущейся палубой корабля (не сдувать). См. docs/Character/Skills/real-time-combat/npc-enemy/01_CREW_ON_MOVING_SHIP.md")]
        [SerializeField] private bool _platformCarryEnabled = true;
        [Tooltip("Слои палуб/движущихся платформ. Пусто (0) = carry выключен.")]
        [SerializeField] private LayerMask _platformMask;
        [Tooltip("Высота точки старта probe над пивотом NPC (м).")]
        [SerializeField] private float _platformProbeUp = 0.5f;
        [Tooltip("Добавочная дальность probe вниз ниже пивота (м).")]
        [SerializeField] private float _platformProbeDistance = 0.6f;
        [Tooltip("Радиус SphereCast для поиска палубы (м).")]
        [SerializeField] private float _platformProbeRadius = 0.3f;
        [Tooltip("Переносить курсовой поворот (yaw) палубы. Pitch/roll НЕ переносятся.")]
        [SerializeField] private bool _carryYaw = true;
        [Min(1)] [SerializeField] private int _platformMissFramesToClear = 3;
        [Tooltip("На кораблях с NetworkObject приклеивать NPC через TrySetParent (надёжнее carry). Fallback — carry без NetworkObject.")]
        [SerializeField] private bool _useParentingOnShips = true;


        // T-FO04D: native nav preparation/goal conversion belongs to the future world/deck bridge.
        private GlobalMotionActorLink _coordinateLink;
        private GlobalMotionActorLink Coordinates => _coordinateLink ??= new GlobalMotionActorLink(this);
        public bool CanSimulateInCurrentCoordinates => Coordinates.CanSimulate;
        public bool CanApplyGlobalBaseline(MotionPoseRole role)
        {
            if (_agent == null) _agent = GetComponent<NavMeshAgent>();
            return (_agent == null || !_agent.enabled) && (_proxyAgent == null || !_proxyAgent.enabled);
        }
        public bool IsGlobalMotionReady(MotionPoseRole role)
        {
            if (role != MotionPoseRole.Authority)
                return (_agent == null || !_agent.enabled || (!_agent.updatePosition && !_agent.updateRotation)) &&
                    (_proxyAgent == null || !_proxyAgent.enabled);
            return Coordinates.State.NativePreparedFor(Coordinates.State.AppliedBinding) && HasPreparedNavigation();
        }
        private bool HasPreparedNavigation()
        {
            if (_state == BrainState.Dead || (_target != null && !_target.IsAlive())) return false;
            if (_deckNavActive)
                return _deckNav != null && _deckNav.IsReady && _proxyAgent != null && _proxyAgent.enabled && _proxyAgent.isOnNavMesh;
            return _agent != null && _agent.enabled && _agent.isOnNavMesh;
        }
        public bool ConfirmGlobalNavigationPrepared(MotionStreamBinding binding)
        {
            // Caller must first restore the correct nav frame, paths/goals and social/respawn caches.
            return IsServer && HasPreparedNavigation() && Coordinates.ConfirmNativePrepared(binding);
        }
        public void OnGlobalBaselineApplied(MotionStreamBinding binding)
        {
            if (Coordinates.State.RecordBaseline(binding)) _spawnPoint = transform.position;
            if (_ridePlatform != null) { _rideLastPos = _ridePlatform.position; _rideLastRot = _ridePlatform.rotation; }
            if (_proxyAgent != null) _proxyLastPos = _proxyAgent.transform.position; // Native sandbox point, not world-offset data.
            // T-PERF41: фазовый разброс тиков, чтобы 132 NPC не тикали залпом в один кадр (f117: 6.56 мс).
            float period = 1f / Mathf.Max(1, tickRate);
            _rideMissFrames = 0; _nextTickTime = Time.unscaledTime + (((int)EntityId.ToULong(GetEntityId()) & 31) * (period / 32f));
            // No SetDestination/Warp, state/aggro reset, surrender, parent change or native re-enable here.
        }

        // --- runtime ---
        private NavMeshAgent _agent;
        private Animator _animator;
        private BrainState _state = BrainState.Idle;
        private Vector3 _spawnPoint;
        private IDamageTarget _aggroTarget;
        private float _nextTickTime;
        // T-PERF65 (B2): hostile-скан не чаще 2 Гц на тело (был O(N) каждые 100 мс у всех Aggressive).
        private float _nextHostileScanAt;
        // T-PERF64 (B3): дальнее тело спит (без SocialBrain/анимации, тик ×4) до приближения камеры.
        private bool _sleeping;
        private float _lastAttackTime = -10f;
        // T-PERF54: троттлинг SetDestination в погоне (главный вес TickBody по захвату 17:24).
        private Vector3 _lastChaseDest;
        private bool _hasChaseDest;

        // T-PERF06/1: парковка мир-агента, оказавшегося вне навмеша (плейсмент до бейка).
        // Парк — это `enabled = false`, как у варианта B (префабы капитанов) и у deck-прокси T-PERF02:
        // висящий off-mesh NavMeshAgent реасессится каждым чужим AddNavMeshData и пишет нативное
        // "Failed to create agent because it is not close enough to the NavMesh" (замер G: 304 из 391).
        private const float OffMeshParkRetrySeconds = 1f;
        private const float OffMeshReturnHorizontalTolerance = 0.5f;
        private bool _agentParkedOffMesh;
        private float _nextOffMeshParkCheckTime;
        // T-PERF52: инструментация Update — разделить вес между паркингом агента и телом Tick
        // (в захвате 17:09 AI.NpcBrain.Update self 1,09 мс без дочерних маркеров).
        private static readonly ProfilerMarker s_PerfParkCheck = new("AI.NpcBrain.ParkCheck");
        private static readonly ProfilerMarker s_PerfTickBody = new("AI.NpcBrain.TickBody");
        // T-NPC-SKILL-03: per-skill selection
        private int _activeSkillIndex = -1; // RoundRobin cursor
        // Moving-platform carry (server-side)
        private Transform _ridePlatform;
        private Vector3 _rideLastPos;
        private Quaternion _rideLastRot;
        private int _rideMissFrames;
        // T-PERF17: свободным NPC не нужен SphereCast палубы на каждом physics-тике.
        private float _nextPlatformDiscoveryTime;
        private const float PlatformDiscoveryInterval = 0.1f;
        private bool _agentAutoDrivePaused;
        // Deck navigation (T-CREW-03): прокси-агент в нав-фрейме ShipDeckNav
        private ShipDeckNav _deckNav;
        private NavMeshAgent _proxyAgent;
        private GameObject _proxyGo;
        private bool _deckNavActive;
        private Vector3 _proxyLastPos;
        private NetworkObject _netObject;
        private bool _parentedToShip;
        // T-CREW-11: explicit fixed-crew attachment. This path does not depend on platform probes or _platformMask.
        private NetworkObject _explicitShipNetworkObject;
        private ShipDeckNav _explicitShipDeckNav;
        private bool _explicitShipAttachmentRequested;
        private bool _explicitShipAttachmentActive;

        // T-CAPTAIN01: палубная активность (патруль по CrewAnchors) — отдельный источник
        // destination для DriveDeckNav, чтобы капитан не стоял на месте между боями.
        private Vector3 _deckActivityWorldTarget;
        private bool _hasDeckActivityTarget;
        private float _deckActivitySpeedOverride = -1f;

        // T-CNPC-01: respawn tracking
        private int _respawnCount;

        // T-NPC-S02: social brain companion
        private NpcSocialBrain _socialBrain;
        private bool _socialOverrideLock;
        private float _socialOverrideLockExpireTime;

        // T-NPC-14: passive aggro tracking.
        private bool _isAggrod;
        private float _aggroDamageAccumulator;
        private readonly System.Collections.Generic.Queue<float> _recentHitTimes = new System.Collections.Generic.Queue<float>();

        public bool IsExplicitShipAttachmentRequested => _explicitShipAttachmentRequested;
        public bool IsExplicitShipAttachmentActive => _explicitShipAttachmentActive;

        /// <summary>Read-only runtime evidence for the explicit deck-navigation path.</summary>
        public bool IsDeckNavigationActive => _deckNavActive;

        /// <summary>True after the deck proxy NavMeshAgent has been created.</summary>
        public bool IsDeckProxyCreated => _proxyAgent != null;

        /// <summary>True only when the deck proxy is enabled and attached to a NavMesh.</summary>
        public bool IsDeckProxyOnNavMesh => _proxyAgent != null && _proxyAgent.enabled && _proxyAgent.isOnNavMesh;

        /// <summary>Identity of the ship currently requested by explicit attachment.</summary>
        public string AttachedShipName => _explicitShipNetworkObject != null ? _explicitShipNetworkObject.name : string.Empty;

        /// <summary>Network identity of the ship currently requested by explicit attachment.</summary>
        public ulong AttachedShipNetworkObjectId => _explicitShipNetworkObject != null ? _explicitShipNetworkObject.NetworkObjectId : 0UL;

        /// <summary>Identity of the currently resolved ShipDeckNav.</summary>
        public string DeckNavName => _deckNav != null ? _deckNav.name : string.Empty;

        /// <summary>T-CAPTAIN01: идёт бой на палубе — палубная активность уступает погоне.</summary>
        public bool IsDeckCombatActive => _aggroTarget != null && _aggroTarget.IsAlive();

        /// <summary>T-CAPTAIN01: задана ли точка палубной активности.</summary>
        public bool HasDeckActivityTarget => _hasDeckActivityTarget;

        /// <summary>
        /// T-CAPTAIN01: точка палубной активности в мировых координатах. Двигает прокси-агента
        /// в nav-frame палубы, поэтому работает и на движущемся корабле.
        /// </summary>
        public void SetDeckActivityDestination(Vector3 worldPosition, float speedOverride = -1f)
        {
            if (!IsServer) return;

            _deckActivityWorldTarget = worldPosition;
            _hasDeckActivityTarget = true;
            _deckActivitySpeedOverride = speedOverride;

            if (!_deckNavActive || _deckNav == null || _proxyAgent == null ||
                !_proxyAgent.enabled || !_proxyAgent.isOnNavMesh)
                return;
            if (IsDeckCombatActive) return;

            Vector3 deckLocal = _parentedToShip
                ? _deckNav.transform.InverseTransformPoint(worldPosition)
                : _deckNav.WorldToDeckLocal(worldPosition);
            float worldSpeed = speedOverride > 0f
                ? speedOverride
                : (_agent != null ? _agent.speed : 3.5f);
            float unitsPerMeter = DeckNavUnitsPerMeter();
            _proxyAgent.speed = worldSpeed * unitsPerMeter;
            // Патруль должен доходить до самого якоря, а не вставать за 2.25 м (агентский stoppingDistance).
            _proxyAgent.stoppingDistance = 0.05f * unitsPerMeter;
            _proxyAgent.isStopped = false;
            _proxyAgent.SetDestination(_deckNav.DeckLocalToNav(deckLocal));
        }

        /// <summary>T-CAPTAIN01: снять палубную активность (стоп на месте).</summary>
        public void ClearDeckActivityDestination()
        {
            _hasDeckActivityTarget = false;
            _deckActivitySpeedOverride = -1f;
            if (_proxyAgent != null)
            {
                _proxyAgent.isStopped = true;
                if (_agent != null)
                {
                    float unitsPerMeter = DeckNavUnitsPerMeter();
                    _proxyAgent.speed = _agent.speed * unitsPerMeter;
                    _proxyAgent.stoppingDistance = _agent.stoppingDistance * unitsPerMeter;
                }
            }
        }

        /// <summary>T-CAPTAIN01: прокси-агент дошёл до текущей палубной цели.</summary>
        public bool IsDeckActivityArrived(float threshold)
        {
            if (_proxyAgent == null || !_proxyAgent.enabled || !_proxyAgent.isOnNavMesh) return false;
            if (_proxyAgent.pathPending || !_proxyAgent.hasPath) return false;
            return _proxyAgent.remainingDistance <= Mathf.Max(0.01f, threshold * DeckNavUnitsPerMeter());
        }

        /// <summary>
        /// T-CAPTAIN01: навмеш палубы живёт в локальных единицах корня, а у части кораблей
        /// корень отмасштабирован (6, 0.9, 12). Скорость/дистанции прокси задаются в этих
        /// локальных единицах — переводим метры мира в единицы навмеша.
        /// </summary>
        private float DeckNavUnitsPerMeter()
        {
            if (_deckNav == null) return 1f;
            Vector3 s = _deckNav.transform.lossyScale;
            float mean = Mathf.Sqrt(Mathf.Max(0.0001f, Mathf.Abs(s.x * s.z)));
            return 1f / mean;
        }

        public void AttachToShipDeck(NetworkObject shipNetworkObject, ShipDeckNav deckNav = null)
        {
            if (!IsServer || shipNetworkObject == null)
                return;

            _explicitShipNetworkObject = shipNetworkObject;
            _explicitShipDeckNav = deckNav != null
                ? deckNav
                : shipNetworkObject.GetComponent<ShipDeckNav>()
                  ?? shipNetworkObject.GetComponentInChildren<ShipDeckNav>(true);
            _explicitShipAttachmentRequested = true;
            _explicitShipAttachmentActive = false;

            TickExplicitShipAttachment();
        }

        public void DetachFromShipDeck()
        {
            if (!IsServer)
                return;

            ClearDeckActivityDestination();
            _explicitShipAttachmentRequested = false;
            _explicitShipAttachmentActive = false;
            _explicitShipNetworkObject = null;
            _explicitShipDeckNav = null;
            EndRide();
        }

        private void TickExplicitShipAttachment()
        {
            if (!_explicitShipAttachmentRequested)
                return;

            if (_explicitShipNetworkObject == null || !_explicitShipNetworkObject.IsSpawned)
                return;

            if (_netObject == null)
                _netObject = GetComponent<NetworkObject>();

            if (_netObject == null)
                return;

            if (!_explicitShipAttachmentActive)
            {
                if (_netObject.transform.parent != _explicitShipNetworkObject.transform)
                    _netObject.TrySetParent(_explicitShipNetworkObject, true);

                _parentedToShip = _netObject.transform.parent == _explicitShipNetworkObject.transform;
                if (!_parentedToShip)
                    return;

                _ridePlatform = _explicitShipNetworkObject.transform;
                _rideLastPos = _ridePlatform.position;
                _rideLastRot = _ridePlatform.rotation;
                _explicitShipAttachmentActive = true;

                if (_agent != null && !_agentAutoDrivePaused)
                {
                    _agent.updatePosition = false;
                    _agent.updateRotation = false;
                    _agentAutoDrivePaused = true;
                }
            }

            if (_explicitShipDeckNav == null)
                _explicitShipDeckNav = _explicitShipNetworkObject.GetComponent<ShipDeckNav>()
                    ?? _explicitShipNetworkObject.GetComponentInChildren<ShipDeckNav>(true);

            _deckNav = _explicitShipDeckNav;
            if (_deckNav == null || !_deckNav.IsReady)
            {
                _deckNavActive = false;
                // T-PERF02: парковать прокси при снятом меше — висящий off-mesh агент
                // реасессится каждым чужим AddNavMeshData с варнингом (~24 шт./Add).
                if (_proxyAgent != null && _proxyAgent.enabled) _proxyAgent.enabled = false;
                return;
            }

            if (_deckNavActive)
                return;

            EnsureProxy();
            if (_proxyAgent == null)
                return;

            WarpProxyToNpc();
            _deckNavActive = true;
        }

        public bool TryCaptureFloatingOriginShipDeckSnapshot(
            string transactionId,
            out GlobalMotionNpcShipDeckSnapshot snapshot,
            out string error)
        {
            snapshot = default;
            if (string.IsNullOrWhiteSpace(transactionId) || transactionId.Trim() != transactionId)
                return RejectFloatingOriginSnapshot("transaction_id_required", out error);
            if (!IsServer)
                return RejectFloatingOriginSnapshot("npc_ship_deck_server_authority_required", out error);
            if (_explicitShipNetworkObject == null || !_explicitShipNetworkObject.IsSpawned ||
                _explicitShipDeckNav == null || !_explicitShipAttachmentRequested || !_explicitShipAttachmentActive)
                return RejectFloatingOriginSnapshot("npc_ship_attachment_not_ready", out error);
            if (!_deckNavActive || _proxyAgent == null || !_proxyAgent.enabled || !_proxyAgent.isOnNavMesh)
                return RejectFloatingOriginSnapshot("npc_ship_deck_proxy_not_ready", out error);

            snapshot = new GlobalMotionNpcShipDeckSnapshot(
                transactionId,
                name,
                _explicitShipDeckNav.name,
                _explicitShipNetworkObject,
                _explicitShipDeckNav,
                _explicitShipAttachmentRequested,
                _explicitShipAttachmentActive,
                _parentedToShip,
                _deckNavActive,
                _agent == null || _agent.updatePosition,
                _agent == null || _agent.updateRotation,
                _proxyAgent != null,
                _proxyAgent != null && _proxyAgent.enabled && _proxyAgent.isOnNavMesh,
                _proxyAgent != null && _proxyAgent.hasPath,
                _proxyAgent != null && _proxyAgent.isStopped,
                transform.position,
                transform.rotation,
                transform.localPosition,
                transform.localRotation,
                _proxyAgent.transform.position,
                _proxyAgent.hasPath ? _proxyAgent.destination : _proxyAgent.transform.position);
            error = null;
            return true;
        }

        public bool TryRestoreFloatingOriginShipDeckSnapshot(
            GlobalMotionNpcShipDeckSnapshot snapshot,
            out string error)
        {
            if (!GlobalMotionNpcShipDeckSnapshotContract.TryValidate(snapshot, out error))
                return false;
            if (!IsServer)
                return RejectFloatingOriginSnapshot("npc_ship_deck_server_authority_required", out error);
            if (!snapshot.ShipNetworkObject.IsSpawned)
                return RejectFloatingOriginSnapshot("npc_ship_network_object_not_spawned", out error);

            _explicitShipNetworkObject = snapshot.ShipNetworkObject;
            _explicitShipDeckNav = snapshot.DeckNav;
            _explicitShipAttachmentRequested = snapshot.AttachmentRequested;
            _explicitShipAttachmentActive = snapshot.AttachmentActive;
            _deckNav = snapshot.DeckNav;
            _netObject = _netObject != null ? _netObject : GetComponent<NetworkObject>();

            if (_netObject == null)
                return RejectFloatingOriginSnapshot("npc_network_object_missing", out error);

            if (snapshot.ParentToShip)
            {
                if (_netObject.transform.parent != snapshot.ShipNetworkObject.transform)
                    _netObject.TrySetParent(snapshot.ShipNetworkObject, true);
                if (_netObject.transform.parent != snapshot.ShipNetworkObject.transform)
                    return RejectFloatingOriginSnapshot("npc_ship_parent_restore_failed", out error);
                _parentedToShip = true;
                transform.localPosition = snapshot.LocalPosition;
                transform.localRotation = snapshot.LocalRotation;
            }
            else
            {
                if (_netObject.transform.parent != null)
                    _netObject.TrySetParent((Transform)null, true);
                _parentedToShip = false;
                transform.SetPositionAndRotation(snapshot.WorldPosition, snapshot.WorldRotation);
            }

            _ridePlatform = snapshot.ShipNetworkObject.transform;
            _rideLastPos = _ridePlatform.position;
            _rideLastRot = _ridePlatform.rotation;

            EnsureProxy(ignoreRetryCooldown: true);
            if (_proxyAgent == null)
                return RejectFloatingOriginSnapshot("npc_ship_proxy_restore_failed", out error);
            if (snapshot.ProxyOnNavMesh && !_proxyAgent.Warp(snapshot.ProxyPosition))
                return RejectFloatingOriginSnapshot("npc_ship_proxy_warp_restore_failed", out error);

            _proxyLastPos = snapshot.ProxyPosition;
            _deckNavActive = snapshot.DeckNavigationActive;
            _proxyAgent.isStopped = snapshot.ProxyIsStopped;
            if (snapshot.ProxyHasPath && _proxyAgent.isOnNavMesh)
                _proxyAgent.SetDestination(snapshot.ProxyDestination);

            if (_agent != null)
            {
                _agent.updatePosition = snapshot.AgentUpdatePosition;
                _agent.updateRotation = snapshot.AgentUpdateRotation;
                _agentAutoDrivePaused = !_agent.updatePosition || !_agent.updateRotation;
            }

            error = null;
            return true;
        }

        private static bool RejectFloatingOriginSnapshot(string reason, out string error)
        {
            error = reason;
            return false;
        }

        public BrainState CurrentState => _state;
        public Vector3 SpawnPoint => _spawnPoint;
        public BehaviorType CurrentBehavior => _behaviorType;
        public bool IsAggrod => _isAggrod;
        public float AggroDamagePercent => _target != null && _target.GetMaxHp() > 0f
            ? (_aggroDamageAccumulator / _target.GetMaxHp()) * 100f
            : 0f;

        // T-NPC-S02: public accessor для NpcSocialBrain (читает приватное _aggroTarget).
        // T-NPC-S19 fix: авто-очистка destroyed reference чтобы NpcSocialBrain не крашился.
        public IDamageTarget CurrentAggroTarget
        {
            get
            {
                if (_aggroTarget != null && !IsTargetValid(_aggroTarget))
                    _aggroTarget = null;
                return _aggroTarget;
            }
        }
        public bool IsSocialEnabled => _socialEnabled;

        /// <summary>
        /// T-MERCH-DIAG: в бою агент должен вставать на дистанции атаки (attackRange * ratio).
        /// </summary>
        public void ApplyCombatStoppingDistance()
        {
            if (_agent != null) _agent.stoppingDistance = attackRange * _stoppingDistanceRatio;
        }

        /// <summary>
        /// T-MERCH-DIAG: для блуждания дистанция остановки почти нулевая, иначе в тесном
        /// помещении агент «прибывает» сразу и не двигается (stoppingDistance 2.25 vs радиус 3).
        /// </summary>
        public void ApplyWanderStoppingDistance(float value)
        {
            if (_agent != null) _agent.stoppingDistance = Mathf.Max(0.05f, value);
        }

        public void ApplySpawnerBehavior(BehaviorType behavior, float aggroHpThreshold, int maxHitsPerMinute)
        {
            if (!IsServer) return;
            _behaviorType = behavior;
            if (aggroHpThreshold > 0f) _aggroHpThreshold = aggroHpThreshold;
            if (maxHitsPerMinute >= 0) _maxHitsPerMinute = maxHitsPerMinute;
            ResetAggroState();
        }

        private void ResetAggroState()
        {
            _isAggrod = false;
            _aggroDamageAccumulator = 0f;
            _recentHitTimes.Clear();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Coordinates.State.ResetLifetime();

            // T-JITTER01: на хосте (IsServer && IsClient) NavMeshAgent.updatePosition
            // двигает transform напрямую, а NetworkTransform.Interpolate «дерётся»
            // с ним — создаёт микротряску. См. INVESTIGATION_CHARACTER_MICRO_JITTER.md.
            if (IsServer && IsClient)
            {
                var nt = GetComponent<NetworkTransform>();
                if (nt != null) nt.Interpolate = false;
            }

            // T-JITTER-NPC (29.11): контейнер торговцев живёт в 40 км от корня сцены, поэтому дети
            // остаются с localPosition ~40000 и humanoid-скиннинг дрожит (замер: 5.7 мм рывков вершин
            // за кадр против 1.45 мм у маленьких локальных координат). Перепивочиваем контейнер один раз.
            NpcRenderLocalizer.EnsureLocalFrameFor(transform);

            // T-JITTER-NPC (29.11): CullCompletely замораживал позу за кадром и отпускал её рывком.
            // T-PERF68: CullUpdateTransforms (состояние/параметры живут, кости вне кадра не пишутся) —
            // на хосте дальних дополнительно гасит сон (B3), на чистом клиенте это единственный гейт.
            var spawnAnimator = GetComponentInChildren<Animator>();
            if (spawnAnimator != null) spawnAnimator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            if (!IsServer) { enabled = false; return; }
            ProjectCPerfCounters.ActiveNpcs++;
            if (_attacker == null) _attacker = GetComponent<NpcAttacker>();
            if (_target == null) _target = GetComponent<NpcTarget>();
            // T-NPC-S19 fix: NpcAttacker.Target = null → IsAlive()=false, _defaultSource=null → InvalidSource.
            if (_attacker != null && _attacker.Target == null && _target != null)
                _attacker.Target = _target;
            _agent = GetComponent<NavMeshAgent>();
            _animator = spawnAnimator;
            _spawnPoint = transform.position;

            // T-NPC-S02: ищем NpcSocialBrain компаньона (если social enabled).
            if (_socialEnabled)
                _socialBrain = GetComponent<NpcSocialBrain>();

            if (_target != null)
                _target.OnHpChanged += OnNpcHpChanged;

            // T-CNPC-01: кэшируем npcId из NpcController
            if (string.IsNullOrEmpty(_npcId))
            {
                var ctrl = GetComponent<NpcController>();
                if (ctrl != null && ctrl.Definition != null)
                    _npcId = ctrl.Definition.npcId;
            }

            // T-CNPC-01: подписка на NpcAttitudeChangedEvent
            WorldEventBus.Subscribe<NpcAttitudeChangedEvent>(OnNpcAttitudeChanged);

            if (_agent != null)
            {
                _agent.speed = moveSpeed;
                _agent.angularSpeed = angularSpeed;
                _agent.stoppingDistance = attackRange * _stoppingDistanceRatio;
                _agent.autoBraking = true;
            }
            float initPeriod = 1f / Mathf.Max(1, tickRate);
            _sleeping = false; // T-PERF65: респавн/снапшот — сон не переносим между жизнями
            _nextTickTime = Time.unscaledTime + (((int)EntityId.ToULong(GetEntityId()) & 31) * (initPeriod / 32f));
            EnterIdle();
        }

        public override void OnNetworkDespawn()
        {
            Coordinates.State.ResetLifetime();
            base.OnNetworkDespawn();
            ProjectCPerfCounters.ActiveNpcs--;
            if (_target != null)
                _target.OnHpChanged -= OnNpcHpChanged;
            // T-CNPC-01: отписка от WorldEventBus
            WorldEventBus.Unsubscribe<NpcAttitudeChangedEvent>(OnNpcAttitudeChanged);
            if (_proxyGo != null) { Destroy(_proxyGo); _proxyGo = null; _proxyAgent = null; }
        }

        private void OnNpcHpChanged(int newHp, int deltaHp, ulong attackerClientId)
        {
            if (!IsServer) return;
            if (_state == BrainState.Dead) return;
            // T-PERF65: урон будит спящее тело (атакующий рядом — сон снимем до агро-логики ниже).
            if (_sleeping)
            {
                _sleeping = false;
                if (_animator != null) _animator.enabled = true;
                _lastSentAnimSpeed = -1f;
            }
            if (deltaHp <= 0) return;

            // T-CNPC-01: портим отношение при ударе (всегда, без guard на _socialBrain).
            if (!string.IsNullOrEmpty(_npcId) && QuestWorld.Instance != null)
                QuestWorld.Instance.ModifyNpcAttitude(attackerClientId, _npcId, -2);

            // T-NPC-S00 fix: записать обидчика в GrudgeTable.
            if (_socialBrain != null && _socialBrain.enableGrudgeMemory)
                _socialBrain.RecordPlayerHit(attackerClientId);

            if (_behaviorType != BehaviorType.Passive) return;
            if (_isAggrod) return;

            float now = Time.unscaledTime;
            _recentHitTimes.Enqueue(now);
            while (_recentHitTimes.Count > 0 && now - _recentHitTimes.Peek() > _passiveHitWindowSeconds)
                _recentHitTimes.Dequeue();
            _aggroDamageAccumulator += deltaHp;

            bool thresholdReached = AggroDamagePercent >= _aggroHpThreshold;
            bool hitsReached = _maxHitsPerMinute > 0 && _recentHitTimes.Count >= _maxHitsPerMinute;

            if (thresholdReached || hitsReached)
            {
                _isAggrod = true;
                if (_aggroTarget == null)
                    _aggroTarget = FindNearestPlayerTarget(aggroRange * _aggroSearchMultiplier);
                if (_aggroTarget != null && _state == BrainState.Idle)
                    EnterChase();
            }
        }

        // ============================================================
        // T-CNPC-01: NpcAttitude → Behavior change
        // ============================================================

        private void OnNpcAttitudeChanged(NpcAttitudeChangedEvent ev)
        {
            if (!IsServer) return;
            if (ev.NpcId != _npcId) return;
            // T-PERF65: событие отношения будит спящее тело (сдача/агро должны играть позы).
            if (_sleeping)
            {
                _sleeping = false;
                if (_animator != null) _animator.enabled = true;
                _lastSentAnimSpeed = -1f;
            }
            if (ev.NewValue < _hostilityThreshold)
            {
                if (_behaviorType != BehaviorType.Aggressive)
                {
                    ApplySpawnerBehavior(BehaviorType.Aggressive, _aggroHpThreshold, _maxHitsPerMinute);
                    if (_debugLog) Debug.Log($"[NpcBrain:{_npcId}] Hostile: attitude={ev.NewValue} < threshold={_hostilityThreshold}");
                }
            }
            else if (_behaviorType == BehaviorType.Aggressive)
            {
                ApplySpawnerBehavior(BehaviorType.Passive, _aggroHpThreshold, _maxHitsPerMinute);
                if (_debugLog) Debug.Log($"[NpcBrain:{_npcId}] Forgave: attitude={ev.NewValue} >= threshold={_hostilityThreshold}");
            }
        }

        // ============================================================
        // T-CNPC-01: Death + Respawn (scene-placed NPC)
        // ============================================================

        /// <summary>
        /// Вызывается NpcTarget при смерти NPC. Штраф к отношению + респавн.
        /// </summary>
        public void OnNpcDeath(ulong attackerClientId)
        {
            if (!IsServer) return;

            // T-CNPC-01: большой штраф к отношению при убийстве
            if (!string.IsNullOrEmpty(_npcId) && QuestWorld.Instance != null)
                QuestWorld.Instance.ModifyNpcAttitude(attackerClientId, _npcId, -20);

            if (!_respawnEnabled) return;
            if (_maxRespawns > 0 && _respawnCount >= _maxRespawns) return;

            StartCoroutine(RespawnCoroutine());
        }

        private System.Collections.IEnumerator RespawnCoroutine()
        {
            _respawnCount++;
            _state = BrainState.Dead;

            // Disable: agent, collider, visual
            if (_agent != null) _agent.enabled = false;
            var col = GetComponent<Collider>();
            if (col != null) col.enabled = false;
            foreach (var r in GetComponentsInChildren<Renderer>())
                r.enabled = false;

            yield return new WaitForSeconds(_respawnDelaySeconds);

            // Reset HP + state
            if (_target != null) _target.ResetHealth();
            ResetAggroState();
            _aggroTarget = null;
            _state = BrainState.Idle;
            if (_agent != null) _agent.enabled = true;
            if (col != null) col.enabled = true;
            foreach (var r in GetComponentsInChildren<Renderer>())
                r.enabled = true;

            EnterIdle();
            if (_debugLog) Debug.Log($"[NpcBrain:{_npcId}] Respawned (count={_respawnCount}).");
        }


        /// <summary>
        /// T-PERF06/1: не держать мир-агента включённым вне навмеша и вернуть его в строй,
        /// когда меш появился прямо под ним. Позицию и пути не трогаем — только `enabled`.
        /// Мир-агента нет на палубе (там живёт `_proxyAgent`), мёртвого не трогаем.
        /// </summary>
        private void MaintainOffMeshAgentPark()
        {
            if (_agent == null || _deckNavActive || _state == BrainState.Dead) return;
            if (Time.unscaledTime < _nextOffMeshParkCheckTime) return;
            using var _ = s_PerfParkCheck.Auto();
            // T-PERF49: фазовый разнос ретраев по EntityId (как тики в OnGlobalBaselineApplied) —
            // после массового паркинга (ребейз) все агенты не делают SamplePosition в один кадр.
            _nextOffMeshParkCheckTime = Time.unscaledTime + OffMeshParkRetrySeconds
                + ((int)(EntityId.ToULong(GetEntityId()) & 31) * (OffMeshParkRetrySeconds / 32f));

            if (_agent.enabled)
            {
                if (_agent.isOnNavMesh) { _agentParkedOffMesh = false; return; }
                _agent.enabled = false;
                _agentParkedOffMesh = true;
                return;
            }

            // Выключил кто-то другой (смерть, контракт, сцена) — это не наше состояние.
            if (!_agentParkedOffMesh) return;

            // Меш должен быть прямо под NPC по горизонтали: по вертикали агент цепляется
            // с допуском на свою высоту, иначе включение снова даст то же предупреждение.
            float sampleRadius = Mathf.Max(1f, _agent.height * 2f);
            if (!NavMesh.SamplePosition(transform.position, out var hit, sampleRadius, NavMesh.AllAreas)) return;

            Vector3 delta = hit.position - transform.position;
            if (delta.x * delta.x + delta.z * delta.z >
                OffMeshReturnHorizontalTolerance * OffMeshReturnHorizontalTolerance) return;

            _agent.enabled = true;
            if (!_agent.isOnNavMesh) { _agent.enabled = false; return; }
            _agentParkedOffMesh = false;
        }

        private void Update()
        {
            // T-PERF06/1: до серверных гейтов — висящий off-mesh агент шумит на любом пире.
            MaintainOffMeshAgentPark();
            if (!IsServer || _state == BrainState.Dead || _state == BrainState.Surrendered) return;
            // T-PERF70: дешёвый таймер тика до FO-гейта и ProfilerMarker — ~60% вызовов
            // Update отсекаются без входа в CanSimulateInCurrentCoordinates.
            if (Time.unscaledTime < _nextTickTime) return;
            using var _ = ProjectCPerfCounters.NpcBrainUpdate.Auto();
            if (!CanSimulateInCurrentCoordinates) return;
            // T-PERF64 (B3): спящее тело тикает в 4 раза реже (пробуждение проверяет сам Tick).
            _nextTickTime = Time.unscaledTime + (1f / Mathf.Max(1, tickRate)) * (_sleeping ? 4f : 1f);
            using (s_PerfTickBody.Auto()) Tick();
        }

        private void FixedUpdate()
        {
            if (!IsServer) return;
            // T-PERF70: спящие наземные NPC без палубных/carry-веток не платят FO-гейт и
            // ProfilerMarker на каждом physics-тике; пробуждение снимет _sleeping в Tick.
            if (_sleeping && !_parentedToShip && _ridePlatform == null && !_deckNavActive
                && !_explicitShipAttachmentRequested)
                return;
            if (!_explicitShipAttachmentRequested)
            {
                if (!_platformCarryEnabled) return;
                if (_platformMask == 0) return;
                if (_ridePlatform == null && Time.unscaledTime < _nextPlatformDiscoveryTime) return;
            }
            using var _ = ProjectCPerfCounters.NpcBrainFixedUpdate.Auto();
            if (!CanSimulateInCurrentCoordinates) return;

            // T-CREW-11: fixed crew uses explicit attachment and must not depend on
            // platform probe configuration (_platformMask may intentionally be zero).
            if (_explicitShipAttachmentRequested)
            {
                TickExplicitShipAttachment();
                if (!_explicitShipAttachmentActive)
                    return;

                if (_deckNavActive && _proxyAgent != null && _state != BrainState.Dead)
                    DriveDeckNav();
                return;
            }

            // T-PERF17: обнаружение новой палубы — 10 Гц. Уже найденная платформа
            // по-прежнему обновляет carry/потерю контакта на каждом physics-тике.
            // T-PERF43: припаренный к кораблю NPC платформу потерять не может (трансформ
            // палубы читается из кэша каждый тик ниже) — каст для него сторожевой, 10 Гц.
            bool parentedThrottle = _parentedToShip && _ridePlatform != null
                && Time.unscaledTime < _nextPlatformDiscoveryTime;
            Transform platform;
            if (parentedThrottle)
            {
                platform = _ridePlatform;
            }
            else
            {
                if (_ridePlatform == null && Time.unscaledTime < _nextPlatformDiscoveryTime) return;

                Vector3 origin = transform.position + Vector3.up * _platformProbeUp;
                float castDist = _platformProbeUp + _platformProbeDistance;
                platform = PlatformRideHelper.DetectPlatform(origin, _platformProbeRadius, castDist, _platformMask);
                _nextPlatformDiscoveryTime = Time.unscaledTime + PlatformDiscoveryInterval;
            }

            if (platform == null)
            {
                _rideMissFrames++;
                if (_rideMissFrames >= _platformMissFramesToClear && _ridePlatform != null) EndRide();
                return;
            }

            _rideMissFrames = 0;
            if (platform != _ridePlatform) { BeginRide(platform); return; }

            if (_parentedToShip)
            {
                if (_deckNavActive && _proxyAgent != null && _state != BrainState.Dead) DriveDeckNav();
                _rideLastPos = platform.position;
                _rideLastRot = platform.rotation;
                return;
            }

            Vector3 deltaPos = PlatformRideHelper.ComputeCarryDelta(
                platform, transform.position, _rideLastPos, _rideLastRot, _carryYaw, out float deltaYaw);

            if (deltaPos.sqrMagnitude > 0f) transform.position += deltaPos;
            if (Mathf.Abs(deltaYaw) > 0.0001f)
                transform.rotation = Quaternion.AngleAxis(deltaYaw, Vector3.up) * transform.rotation;

            _rideLastPos = platform.position;
            _rideLastRot = platform.rotation;
        }

        /// <summary>
        /// T-FO07E: сдвиг кэша платформы вместе с миром при controlled rebase
        /// (только fallback-carry путь; parented/proxy пути кэш лишь перечитывают).
        /// T-FO08A: плюс сдвиг домашней точки _spawnPoint — иначе leash/flee/
        /// SetDestination тянут NPC в досдвиговые координаты (внекорабельные
        /// NPC «теряются» после F8). Ротация translation-only планом не меняется.
        /// Вызывается slice на сервере один раз за транзакцию.
        /// </summary>
        public void ApplyRebaseTranslation(Vector3 translation)
        {
            _rideLastPos += translation;
            _spawnPoint += translation;
            // T-FO08B: рантайм-NPC едет отдельным участником (тело уже сдвинуто
            // participant-применением до этого вызова); внутренняя позиция агента
            // stale — пересадить, иначе агент утащит NPC назад.
            // T-JITTER-NPC (28.11): Warp сразу здесь попадал в ЕЩЁ НЕ СДВИНУТЫЙ меш —
            // NavMeshSurface пере-добавляет данные на NavMesh.onPreUpdate, то есть кадром позже.
            // Замер 28.11: 90 нативных "Failed to create agent ... not close enough to the NavMesh"
            // за сессию, и агент оставался с досдвиговой внутренней позицией. Поэтому гасим
            // агента, а возврат отдаём MaintainOffMeshAgentPark (включает, когда меш под телом —
            // Unity создаёт агента уже в новой позе). Палуба/мёртвый — не наш случай.
            if (_agent != null && _agent.enabled && !_deckNavActive && _ridePlatform == null && _state != BrainState.Dead)
            {
                if (_agent.isOnNavMesh) _agent.ResetPath();
                _agent.enabled = false;
                _agentParkedOffMesh = true;
                _nextOffMeshParkCheckTime = 0f;
            }
            // T-FO08B: печёные вейпоинты спавнера иначе ведут в досдвиговые корды
            // (live-маркеры сцены двигаются сами и не затрагиваются).
            // T-PERF06/5: TryGetComponent вместо GetComponent — промах строит null-сообщение
            // (~0.63 КБ). Замер 12-52-39: 8 вызовов на кадр на агентах без NpcSocialBrain.
            if (_socialBrain == null)
                TryGetComponent(out _socialBrain);
            if (_socialBrain != null)
            {
                try { _socialBrain.ApplyRebaseTranslation(translation); }
                catch (System.Exception) { }
            }
        }

        private void BeginRide(Transform platform)
        {
            _ridePlatform = platform;
            _rideLastPos = platform.position;
            _rideLastRot = platform.rotation;
            if (_agent != null && !_agentAutoDrivePaused)
            {
                _agent.updatePosition = false;
                _agent.updateRotation = false;
                _agentAutoDrivePaused = true;
            }

            if (_netObject == null) _netObject = GetComponent<NetworkObject>();
            NetworkObject shipNo = platform.GetComponentInParent<NetworkObject>();
            _parentedToShip = false;
            if (_useParentingOnShips && _netObject != null && shipNo != null && shipNo.IsSpawned)
            {
                if (_netObject.transform.parent != shipNo.transform)
                    _netObject.TrySetParent(shipNo, true);
                _parentedToShip = _netObject.transform.parent == shipNo.transform;
            }

            _deckNav = platform.GetComponentInParent<ShipDeckNav>();
            if (_deckNav != null && _deckNav.IsReady)
            {
                EnsureProxy();
                if (_proxyAgent != null)
                {
                    WarpProxyToNpc();
                    _deckNavActive = true;
                }
            }
        }

        private void EndRide()
        {
            _ridePlatform = null;
            if (_parentedToShip && _netObject != null)
                _netObject.TrySetParent((Transform)null, true);
            _parentedToShip = false;
            _deckNavActive = false;
            _deckNav = null;
            if (_proxyGo != null) _proxyGo.SetActive(false);

            if (_agent != null && _agentAutoDrivePaused)
            {
                _agent.updatePosition = true;
                _agent.updateRotation = true;
                _agentAutoDrivePaused = false;
                if (_agent.isOnNavMesh) _agent.Warp(transform.position);
            }
        }

        // T-PERF26: захват 2026-11-26_14-13-12 — TickExplicitShipAttachment зовёт EnsureProxy каждый
        // physics-тик, пока _deckNavActive == false; при промахе SamplePosition прокси создавался и
        // уничтожался на каждом шаге (17 new GameObject + Destroy за кадр). Теперь меш проверяется до
        // создания объекта, а повтор после промаха — не чаще ProxyRetryInterval.
        private const float ProxyRetryInterval = 1f;
        private float _nextProxyAttemptTime;

        private void EnsureProxy(bool ignoreRetryCooldown = false)
        {
            // PERF: не создаём NavMeshAgent если нет зарегистрированного навмеша палубы.
            // NavMeshAgent.AddComponent при отсутствии навмеша спамит "no valid NavMesh".
            if (_deckNav == null || !_deckNav.IsReady) return;

            if (_proxyGo != null)
            {
                _proxyGo.SetActive(true);
                if (_proxyAgent != null && !_proxyAgent.enabled)
                {
                    // T-CONSOLE01: прокси — корневой GO, ребейз мира его НЕ двигает:
                    // палубный меш уехал с _deckNav, а позиция прокси осталась старой.
                    // Безусловный enable спамил нативное "Failed to create agent"
                    // пачками на каждый ребейз (51 шт. в захвате 2026-12-12).
                    // Как и в пути создания ниже: сажаем прокси на найденный меш
                    // до включения; не найден — остаёмся запаркованными с кулдауном.
                    Vector3 reDeckLocal = _parentedToShip ? transform.localPosition : _deckNav.WorldToDeckLocal(transform.position);
                    Vector3 reNavPos = _deckNav.DeckLocalToNav(reDeckLocal);
                    bool landed = false;
                    for (int i = 0; i < _deckNavWarpRadii.Length; i++)
                    {
                        if (NavMesh.SamplePosition(reNavPos, out NavMeshHit land, _deckNavWarpRadii[i], NavMesh.AllAreas))
                        {
                            _proxyGo.transform.position = land.position;
                            landed = true;
                            break;
                        }
                    }
                    if (!landed)
                    {
                        _nextProxyAttemptTime = Time.unscaledTime + ProxyRetryInterval;
                        return;
                    }
                    _proxyAgent.enabled = true;
                }
                return;
            }
            if (!ignoreRetryCooldown && Time.unscaledTime < _nextProxyAttemptTime) return;
            // T-PERF02: ставим прокси в нав-кадр ДО AddComponent — иначе агент создаётся
            // в origin (км от палубного меша) и Unity спамит "Failed to create agent"
            // (692 шт. в захвате 19-19). Та же математика, что в WarpProxyToNpc.
            Vector3 deckLocal = _parentedToShip ? transform.localPosition : _deckNav.WorldToDeckLocal(transform.position);
            Vector3 navPos = _deckNav.DeckLocalToNav(deckLocal);

            // T-PERF25: AddComponent по точке вне меша всё равно даёт нативное "Failed to create agent"
            // (18 таких в захвате 19-38-45). Проверяем меш ДО создания агента и ставим прокси ровно
            // на него: точную посадку всё равно делает WarpProxyToNpc своими радиусами.
            if (!NavMesh.SamplePosition(navPos, out NavMeshHit proxyLand, 2f, NavMesh.AllAreas))
            {
                _nextProxyAttemptTime = Time.unscaledTime + ProxyRetryInterval;
                return;
            }

            _proxyGo = new GameObject($"NpcDeckNavProxy_{name}");
            _proxyGo.hideFlags = HideFlags.HideAndDontSave;
            _proxyGo.transform.position = proxyLand.position;
            _proxyAgent = _proxyGo.AddComponent<NavMeshAgent>();
            if (_agent != null)
            {
                _proxyAgent.agentTypeID = _agent.agentTypeID;
                _proxyAgent.radius = _agent.radius;
                _proxyAgent.height = _agent.height;
                float unitsPerMeter = DeckNavUnitsPerMeter();
                _proxyAgent.speed = _agent.speed * unitsPerMeter;
                _proxyAgent.angularSpeed = _agent.angularSpeed;
                _proxyAgent.acceleration = _agent.acceleration * unitsPerMeter;
                _proxyAgent.stoppingDistance = _agent.stoppingDistance * unitsPerMeter;
                _proxyAgent.autoBraking = _agent.autoBraking;
            }
            _proxyAgent.updateRotation = false;
            _proxyAgent.updateUpAxis = false;
        }

        private float _warpWarnCooldown;
        private void WarpProxyToNpc()
        {
            if (_proxyAgent == null || _deckNav == null) return;
            Vector3 deckLocal = _parentedToShip ? transform.localPosition : _deckNav.WorldToDeckLocal(transform.position);
            Vector3 navPos = _deckNav.DeckLocalToNav(deckLocal);

            float[] radii = _deckNavWarpRadii;
            NavMeshHit hit = default;
            bool found = false;
            for (int i = 0; i < radii.Length; i++)
            {
                if (NavMesh.SamplePosition(navPos, out hit, radii[i], NavMesh.AllAreas))
                {
                    found = true;
                    break;
                }
            }

            if (found)
            {
                _proxyAgent.Warp(hit.position);
            }
            else if (Time.unscaledTime >= _warpWarnCooldown)
            {
                _warpWarnCooldown = Time.unscaledTime + _deckNavWarnCooldown;
                float nearestMiss = -1f;
                NavMeshHit probe = default;
                if (NavMesh.SamplePosition(navPos, out probe, _deckNavWarnProbeRadius, NavMesh.AllAreas))
                    nearestMiss = Vector3.Distance(navPos, probe.position);
                Debug.LogWarning(
                    $"[NpcBrain] {gameObject.name}: deckNav Warp miss — navPos={navPos:F2}, deckLocal={deckLocal:F2}, " +
                    $"agentTypeID={_proxyAgent.agentTypeID}, navmesh-nearest={nearestMiss:F2}m.");
            }

            _proxyLastPos = _proxyAgent.transform.position;
        }

        private void DriveDeckNav()
        {
            if (_proxyAgent == null || _deckNav == null) return;
            // T-PERF02: припаркован (меш снят) — не дёргать Warp каждый кадр.
            if (!_proxyAgent.enabled) return;
            if (!_proxyAgent.isOnNavMesh) { WarpProxyToNpc(); return; }

            if (IsDeckCombatActive)
            {
                Vector3 tgtLocal = _parentedToShip
                    ? _deckNav.transform.InverseTransformPoint(_aggroTarget.GetPosition())
                    : _deckNav.WorldToDeckLocal(_aggroTarget.GetPosition());
                _proxyAgent.isStopped = false;
                _proxyAgent.speed = (_agent != null ? _agent.speed : 3.5f) * DeckNavUnitsPerMeter();
                Vector3 navDest = _deckNav.DeckLocalToNav(tgtLocal);
                if (!_proxyAgent.hasPath || (navDest - _lastProxySentDest).sqrMagnitude > 0.0025f)
                {
                    _lastProxySentDest = navDest;
                    _proxyAgent.SetDestination(navDest);
                }
            }
            else if (_hasDeckActivityTarget)
            {
                Vector3 tgtLocal = _parentedToShip
                    ? _deckNav.transform.InverseTransformPoint(_deckActivityWorldTarget)
                    : _deckNav.WorldToDeckLocal(_deckActivityWorldTarget);
                _proxyAgent.isStopped = false;
                float worldSpeed = _deckActivitySpeedOverride > 0f
                    ? _deckActivitySpeedOverride
                    : (_agent != null ? _agent.speed : 3.5f);
                float unitsPerMeter = DeckNavUnitsPerMeter();
                _proxyAgent.speed = worldSpeed * unitsPerMeter;
                _proxyAgent.stoppingDistance = 0.05f * unitsPerMeter;
                Vector3 navDest = _deckNav.DeckLocalToNav(tgtLocal);
                if (!_proxyAgent.hasPath || (navDest - _lastProxySentDest).sqrMagnitude > 0.0025f)
                {
                    _lastProxySentDest = navDest;
                    _proxyAgent.SetDestination(navDest);
                }
            }
            else
            {
                _proxyAgent.isStopped = true;
            }

            Vector3 proxyDelta = _proxyAgent.transform.position - _proxyLastPos;
            _proxyLastPos = _proxyAgent.transform.position;

            if (_parentedToShip)
            {
                if (proxyDelta.sqrMagnitude > 0f) transform.localPosition += proxyDelta;
                Vector3 flat = proxyDelta; flat.y = 0f;
                if (flat.sqrMagnitude > 1e-6f)
                {
                    Quaternion look = Quaternion.LookRotation(flat);
                    transform.localRotation = Quaternion.RotateTowards(transform.localRotation, look, angularSpeed * Time.fixedDeltaTime);
                }
            }
            else
            {
                Vector3 worldDelta = _deckNav.transform.TransformVector(proxyDelta);
                if (worldDelta.sqrMagnitude > 0f) transform.position += worldDelta;
                Vector3 flat = worldDelta; flat.y = 0f;
                if (flat.sqrMagnitude > 1e-6f)
                {
                    Quaternion look = Quaternion.LookRotation(flat);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, look, angularSpeed * Time.fixedDeltaTime);
                }
            }
        }

        // ============================================================
        // T-NPC-S02: Social Brain API (add-only, Phase 1)
        // ============================================================

        public void ForceChaseTarget(IDamageTarget target)
        {
            if (!CanSimulateInCurrentCoordinates) return;
            if (target == null) return;
            _aggroTarget = target;
            _socialOverrideLock = true;
            _socialOverrideLockExpireTime = Time.unscaledTime + _socialOverrideTimeout;
            if (_deckNavActive)
            {
                EnsureProxy();
                if (_proxyAgent != null)
                {
                    Vector3 tgtLocal = _deckNav.WorldToDeckLocal(target.GetPosition());
                    _proxyAgent.SetDestination(_deckNav.DeckLocalToNav(tgtLocal));
                    _proxyAgent.isStopped = false;
                }
            }
            EnterChase();
        }

        public void ForceFlee(Vector3 fromPosition)
        {
            if (!CanSimulateInCurrentCoordinates) return;
            _socialOverrideLock = true;
            _socialOverrideLockExpireTime = Time.unscaledTime + _socialOverrideTimeout;
            Vector3 fleeDir = (transform.position - fromPosition).normalized;
            Vector3 fleeTarget = transform.position + fleeDir * _forceFleeDistance;
            float spawnDistToThreat = Vector3.Distance(_spawnPoint, fromPosition);
            float fleeDistToThreat = Vector3.Distance(fleeTarget, fromPosition);
            if (spawnDistToThreat > fleeDistToThreat)
                fleeTarget = _spawnPoint;

            if (_deckNavActive)
            {
                EnsureProxy();
                if (_proxyAgent != null)
                {
                    Vector3 fleeLocal = _deckNav.WorldToDeckLocal(fleeTarget);
                    _proxyAgent.SetDestination(_deckNav.DeckLocalToNav(fleeLocal));
                    _proxyAgent.isStopped = false;
                }
            }
            else if (_agent != null && _agent.isOnNavMesh)
            {
                _agent.isStopped = false;
                _agent.SetDestination(fleeTarget);
            }
            _aggroTarget = null;
        }

        // --- Main Tick (FSM core) ---

        // T-PERF64: квадрат дистанции до ближайшей геймплейной камеры; MaxValue, если камер нет.
        private float NearestGameplayCameraSqr()
        {
            var cams = ProjectC.World.GameplayCameraProvider.GameCameras;
            float best = float.MaxValue;
            Vector3 p = transform.position;
            for (int i = 0; i < cams.Count; i++)
            {
                if (cams[i] == null) continue;
                float d = (cams[i].transform.position - p).sqrMagnitude;
                if (d < best) best = d;
            }
            return best;
        }

        private void Tick()
        {
            if (_attacker == null || _target == null) return;
            if (!_target.IsAlive()) { EnterDead(); return; }

            // T-PERF64 (B3): дальние тела (>300 м) спят — без SocialBrain/анимации, агент остановлен;
            // пробуждение <250 м (гистерезис). Боевые и палубные не спят; без камер (dedicated) сна нет.
            float nearestCamSqr = NearestGameplayCameraSqr();
            if (!_sleeping)
            {
                if (_aggroTarget == null && _state != BrainState.Attack && !_deckNavActive
                    && nearestCamSqr != float.MaxValue && nearestCamSqr > 300f * 300f)
                {
                    _sleeping = true;
                    if (_animator != null) _animator.enabled = false;
                    if (_agent != null && _agent.isOnNavMesh) _agent.isStopped = true;
                    return;
                }
            }
            else if (nearestCamSqr <= 250f * 250f)
            {
                _sleeping = false;
                if (_animator != null) _animator.enabled = true;
                // T-PERF65: тело, уснувшее на ходу (anchor-Moving), обязано снова тронуться —
                // ветка AnchorState.Moving цель не перевыдаёт и isStopped не снимает.
                if (_agent != null && _agent.isOnNavMesh && _state != BrainState.Idle)
                    _agent.isStopped = false;
                _lastSentAnimSpeed = -1f; // пробуждение обязано перепослать скорость позы
            }
            else
            {
                return;
            }

            // T-PERF70: дистанция до дома нужна только активному тику — не считаем её спящим.
            float distFromSpawn = Vector3.Distance(transform.position, _spawnPoint);

            if (_socialOverrideLock)
            {
                if (Time.unscaledTime > _socialOverrideLockExpireTime)
                    _socialOverrideLock = false;
            }
            else
            {
                if (_aggroTarget != null)
                {
                    if (!_aggroTarget.IsAlive() || distFromSpawn > leashRange * _leashClearMultiplier)
                        _aggroTarget = null;
                }

                // T-PERF41: мирные (Passive без _isAggrod) и нейтральные NPC не ищут врагов по proximity
                // (раньше каждый из ~100 мирных NPC 10 раз в секунду крутил FindNearestHostileTarget
                // с O(N) обходом AllBrains и GetComponent<NpcTarget>(), а затем игнорировал результат в HandleIdle).
                bool canSearchProximityAggro = _behaviorType == BehaviorType.Aggressive ||
                                               (_behaviorType == BehaviorType.Passive && _isAggrod);
                if (_aggroTarget == null && canSearchProximityAggro && Time.unscaledTime >= _nextHostileScanAt)
                {
                    _nextHostileScanAt = Time.unscaledTime + 0.5f; // T-PERF65 (B2): 2 Гц вместо 10 Гц
                    _aggroTarget = FindNearestHostileTarget(aggroRange);
                }
            }

            switch (_state)
            {
                case BrainState.Idle: HandleIdle(); break;
                case BrainState.Chase: HandleChase(); break;
                case BrainState.Attack: HandleAttack(); break;
                case BrainState.Surrendered: HandleSurrendered(); break;
            }

            // T-NPC-S19 fix: сбрасываем _aggroTarget если цель уничтожена (MissingReference).
            // IDamageTarget может быть destroyed UnityObject — IsAlive() кинет MissingReferenceException.
            if (_aggroTarget != null && !IsTargetValid(_aggroTarget))
                _aggroTarget = null;

            UpdateAnimator();

            // T-NPC-S02: SocialTick — throttled внутри NpcSocialBrain (~0.5с).
            if (_socialEnabled)
            {
                // Lazy init: если компонент добавлен после OnNetworkSpawn (edge case).
                // T-PERF06/5: TryGetComponent — иначе промах каждый кадр строил null-сообщение
                // (~0.63 КБ × 8 агентов/кадр в замере 12-52-39).
                if (_socialBrain == null)
                    TryGetComponent(out _socialBrain);
                if (_socialBrain != null)
                    _socialBrain.Tick(this);
            }
        }

        // === Idle ===

        private void EnterIdle()
        {
            _state = BrainState.Idle;
            _hasChaseDest = false; // T-PERF54: путь остановлен — следующая погоня запрашивает свежий
            if (_agent != null && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }
        }

        private void HandleIdle()
        {
            if (_behaviorType == BehaviorType.Passive && !_isAggrod) return;
            if (_behaviorType == BehaviorType.Neutral) return;
            if (_aggroTarget == null || !IsTargetValid(_aggroTarget)) { _aggroTarget = null; return; }
            if (Vector3.Distance(transform.position, _aggroTarget.GetPosition()) > aggroRange) { _aggroTarget = null; return; }
            EnterChase();
        }

        // === Chase ===

        private void EnterChase()
        {
            _state = BrainState.Chase;
            _hasChaseDest = false; // T-PERF54: свежий путь на старте погони
            ApplyCombatStoppingDistance();
            if (_agent != null && _agent.isOnNavMesh) _agent.isStopped = false;
        }

        private void HandleChase()
        {
            if (_aggroTarget == null || !IsTargetValid(_aggroTarget)) { _aggroTarget = null; EnterIdle(); return; }
            Vector3 targetPos = _aggroTarget.GetPosition();
            float dist = Vector3.Distance(transform.position, targetPos);

            if (!_deckNavActive && Vector3.Distance(_spawnPoint, targetPos) > leashRange)
            {
                _aggroTarget = null;
                EnterIdle();
                if (_agent != null && _agent.isOnNavMesh)
                {
                    _agent.isStopped = false;
                    _agent.SetDestination(_spawnPoint);
                }
                return;
            }

            float effectiveRange = GetEffectiveAttackRange();
            if (dist <= effectiveRange) { EnterAttack(); return; }

            if (_agent != null && _agent.isOnNavMesh)
            {
                // T-PERF54: SetDestination на каждый тик = запрос перестройки пути (18 мкс/тик
                // в TickBody). Цель живая и движется — обновляем только при смещении ≥1,5 м
                // или когда пути нет (агент распаркован/остановлен).
                if (!_hasChaseDest || !_agent.hasPath || (_lastChaseDest - targetPos).sqrMagnitude > 2.25f)
                {
                    _agent.SetDestination(targetPos);
                    _lastChaseDest = targetPos;
                    _hasChaseDest = true;
                }
            }
        }

        // === Attack ===

        private void EnterAttack()
        {
            _state = BrainState.Attack;
            ApplyCombatStoppingDistance();
            if (_agent != null && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }
            TryAttack();
        }

        private void HandleAttack()
        {
            if (_aggroTarget == null || !IsTargetValid(_aggroTarget)) { _aggroTarget = null; EnterIdle(); return; }
            if (!_aggroTarget.IsAlive()) { _aggroTarget = null; EnterIdle(); return; }

            float dist = Vector3.Distance(transform.position, _aggroTarget.GetPosition());
            float effectiveRange = GetEffectiveAttackRange();
            if (dist > effectiveRange * _attackExitRangeMultiplier) { EnterChase(); return; }

            float now = Time.unscaledTime;
            if (now >= _lastAttackTime + (_attacker != null && _attacker.Data != null ? _attacker.Data.cooldownSeconds : _fallbackAttackCooldown))
                TryAttack();
            else
                FaceTarget(_aggroTarget.GetPosition());
        }

        private void TryAttack()
        {
            if (_behaviorType == BehaviorType.Neutral) return;
            if (_aggroTarget == null) return;
            if (CombatServer.Instance == null) return;

            ulong attackerId = _attacker.GetAttackerId();
            ulong targetId = _aggroTarget.GetTargetId();

            // T-NPC-SKILL-03: try skill-based attack first
            if (_attacker.SkillSourceCount > 0)
            {
                var skillSource = PickSkillSource();
                if (skillSource != null)
                {
                    ExecuteSkillAttack(skillSource, attackerId, targetId);
                    return;
                }
            }

            // Fallback: default attack (backward compat)
            ulong defaultSourceId = 0; // NpcDefaultDamageSource
            CombatServer.Instance.ResolveAttack(attackerId, targetId, defaultSourceId);
            _lastAttackTime = Time.unscaledTime;
            if (_animator != null) _animator.SetTrigger(s_AttackHash);
        }

        /// <summary>
        /// T-NPC-AOE: маршрутизация атаки в ResolveSkillCast или ResolveAttack
        /// в зависимости от типа скилла (AOE / Throwable / Ranged / Melee).
        /// </summary>
        private void ExecuteSkillAttack(NpcAttacker.NpcSkillDamageSource skillSource, ulong attackerId, ulong targetId)
        {
            var skillConfig = skillSource.GetSkillConfig();
            string skillId = skillConfig.skillId;
            ulong sourceId = skillSource.GetSourceId();

            bool isAoe = skillConfig.aoeFormula != AoeFormula.SingleTarget;
            bool isThrowable = skillConfig.subtype == CombatSubtype.Throwables;
            bool isRanged = skillConfig.subtype == CombatSubtype.Bows
                         || skillConfig.subtype == CombatSubtype.Crossbows;

            // T-CB20/T-CB20-14: презентация СТАРТУЕТ до резолва (серверный планировщик применит
            // урон в hitMoment, а не в этом кадре). Раньше урон шёл мгновенно, анимация догоняла.
            PlaySkillAnimation(skillSource);

            if (isThrowable)
            {
                Vector3 targetPoint = CalculateThrowTarget(skillConfig.throwRange);
                CombatServer.Instance.ResolveSkillCast(attackerId, skillId, 0UL, sourceId, targetPoint);

                // T-VFX01: Projectile VFX для NPC-гранат
                var vfxService = ProjectC.Skills.Vfx.SkillVfxService.Instance;
                if (vfxService != null)
                {
                    var impactCfg = skillConfig;
                    Vector3 impactPos = targetPoint;
                    vfxService.PlayProjectileVfx(impactCfg, transform.position, targetPoint,
                        onArrived: () =>
                        {
                            vfxService.PlayImpactVfx(impactCfg, impactPos,
                                ProjectC.Combat.Core.DamageType.Explosive, false);
                        });
                }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                else
                {
                    // Fallback: старый ThrowArcVisual (editor only)
                    float flightTime = Vector3.Distance(transform.position, targetPoint) / _throwArcSpeed;
                    ProjectC.Combat.Client.ThrowArcVisual.Fire(
                        transform.position, targetPoint, flightTime,
                        skillConfig.aoeSize, new Color(1f, 0.4f, 0.2f, 0.8f));
                }
#endif
            }
            else if (isAoe || isRanged)
            {
                CombatServer.Instance.ResolveSkillCast(attackerId, skillId, targetId, sourceId);
            }
            else
            {
                CombatServer.Instance.ResolveAttack(attackerId, targetId, sourceId);
            }

            _lastAttackTime = Time.unscaledTime;

            // T-VFX01: Cast VFX для NPC (muzzle flash / заряд)
            var npcVfxService = ProjectC.Skills.Vfx.SkillVfxService.Instance;
            if (npcVfxService != null && skillConfig != null)
            {
                npcVfxService.PlayCastVfx(skillConfig, transform);
            }

            // E1: AOE debug visualization (Editor/Dev only)
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (skillConfig.debugVisualizeAoe)
            {
                var viz = ProjectC.Skills.DebugVisualization.SkillAoeDebugVisualizer.EnsureExists();
                Vector3 vizOrigin = isThrowable
                    ? CalculateThrowTarget(skillConfig.throwRange)
                    : (transform.position + Vector3.up * 1.2f);
                viz.ShowAoe(vizOrigin, transform.forward, skillConfig);
            }
#endif
        }

        /// <summary>
        /// Вычислить точку броска для throwable-скилла NPC.
        /// Если цель в радиусе throwRange — кидаем в неё.
        /// Иначе — в направлении цели на throwRange.
        /// </summary>
        private Vector3 CalculateThrowTarget(float throwRange)
        {
            Vector3 npcPos = transform.position;
            if (_aggroTarget != null)
            {
                Vector3 toTarget = _aggroTarget.GetPosition() - npcPos;
                float dist = toTarget.magnitude;
                if (dist <= throwRange && dist > 0.01f)
                    return _aggroTarget.GetPosition() + Vector3.up * 0.5f;
                if (dist > 0.01f)
                    return npcPos + toTarget.normalized * throwRange;
            }
            return npcPos + transform.forward * throwRange;
        }

        /// <summary>
        /// Вычислить эффективную дальность атаки NPC с учётом всех доступных скилов.
        /// Используется в HandleChase (когда входить в Attack) и HandleAttack (когда выходить).
        /// Берёт максимум из attackRange + всех скилов из NpcSkillSet.
        /// </summary>
        private float GetEffectiveAttackRange()
        {
            float bestRange = attackRange;
            if (_attacker != null && _attacker.Data != null)
                bestRange = Mathf.Max(bestRange, _attacker.Data.range);

            if (_attacker != null && _attacker.SkillSourceCount > 0)
            {
                for (int i = 0; i < _attacker.SkillSourceCount; i++)
                {
                    var src = _attacker.GetSkillSource(i);
                    if (src == null) continue;
                    var cfg = src.GetSkillConfig();
                    if (cfg == null) continue;

                    float skillRange = src.GetRange(); // overrideRange или из SkillNodeConfig
                    if (cfg.subtype == CombatSubtype.Throwables && cfg.throwRange > 0f)
                        skillRange = Mathf.Max(skillRange, cfg.throwRange);
                    if ((cfg.subtype == CombatSubtype.Bows || cfg.subtype == CombatSubtype.Crossbows) && cfg.rangedMaxRange > 0f)
                        skillRange = Mathf.Max(skillRange, cfg.rangedMaxRange);

                    bestRange = Mathf.Max(bestRange, skillRange);
                }
            }
            return bestRange;
        }

        // ============================================================
        // T-NPC-SKILL-03: Skill selection + animation
        // ============================================================

        /// <summary>
        /// Выбрать NpcSkillDamageSource согласно selectionMode из NpcSkillSet.
        /// Учитывает HP% фильтр (minHpPercent/maxHpPercent).
        /// </summary>
        private NpcAttacker.NpcSkillDamageSource PickSkillSource()
        {
            var skillSet = _attacker.SkillSet;
            if (skillSet == null || _attacker.SkillSourceCount == 0) return null;

            // HP% для фильтрации
            float hpPercent = _target != null && _target.GetMaxHp() > 0f
                ? (float)_target.GetCurrentHp() / _target.GetMaxHp()
                : 1f;

            // Собрать доступные скилы (с учётом HP%)
            var available = new System.Collections.Generic.List<NpcAttacker.NpcSkillDamageSource>();
            for (int i = 0; i < _attacker.SkillSourceCount; i++)
            {
                var src = _attacker.GetSkillSource(i);
                if (src == null) continue;
                var cfg = src.GetSkillConfig();
                if (cfg == null) continue;
                if (!src.IsHpAvailable(hpPercent)) continue;
                available.Add(src);
            }

            if (available.Count == 0) return null;

            switch (skillSet.selectionMode)
            {
                case NpcSkillSet.SelectionMode.RandomWeighted:
                    return PickRandomWeighted(available);

                case NpcSkillSet.SelectionMode.RoundRobin:
                    return PickRoundRobin(available);

                case NpcSkillSet.SelectionMode.PriorityFirst:
                    return PickPriorityFirst(available);

                default:
                    return available[0];
            }
        }

        private NpcAttacker.NpcSkillDamageSource PickRandomWeighted(
            System.Collections.Generic.List<NpcAttacker.NpcSkillDamageSource> sources)
        {
            int totalWeight = 0;
            for (int i = 0; i < sources.Count; i++)
            {
                var cfg = sources[i].GetSkillConfig();
                if (cfg != null) totalWeight += Mathf.Max(1, (int)cfg.cooldownSeconds > 0 ? 1 : 10);
            }
            if (totalWeight <= 0) return sources[Random.Range(0, sources.Count)];

            int roll = Random.Range(0, totalWeight);
            int cumulative = 0;
            for (int i = 0; i < sources.Count; i++)
            {
                var cfg = sources[i].GetSkillConfig();
                int w = cfg != null ? Mathf.Max(1, (int)cfg.cooldownSeconds > 0 ? 1 : 10) : 1;
                cumulative += w;
                if (roll < cumulative) return sources[i];
            }
            return sources[sources.Count - 1];
        }

        private NpcAttacker.NpcSkillDamageSource PickRoundRobin(
            System.Collections.Generic.List<NpcAttacker.NpcSkillDamageSource> sources)
        {
            _activeSkillIndex = (_activeSkillIndex + 1) % sources.Count;
            return sources[_activeSkillIndex];
        }

        private NpcAttacker.NpcSkillDamageSource PickPriorityFirst(
            System.Collections.Generic.List<NpcAttacker.NpcSkillDamageSource> sources)
        {
            // Best = skill with the shortest cooldown (most frequent)
            NpcAttacker.NpcSkillDamageSource best = sources[0];
            float bestCd = best.GetCooldownSeconds();
            for (int i = 1; i < sources.Count; i++)
            {
                float cd = sources[i].GetCooldownSeconds();
                if (cd < bestCd) { bestCd = cd; best = sources[i]; }
            }
            return best;
        }

        /// <summary>
        /// Проиграть анимацию скилла: кастомный overrideAnimation или skill.attackClip.
        /// Если клипа нет — fallback на SetTrigger("Attack").
        /// </summary>
        private void PlaySkillAnimation(NpcAttacker.NpcSkillDamageSource source)
        {
            if (_animator == null) return;

            AnimationClip clip = source.GetAnimationClip();
            float speed = source.GetAnimationSpeed();

            if (clip != null)
            {
                // T-CB20/T-CB20-14: override по имени placeholder-КЛИПА стейта Skill.
                // Раньше стояло overrideController["Skill"] — в Unity 6 индексатор ищет имя клипа,
                // поэтому это был тихий no-op (играл placeholder). Кеш по клипу + разворачивание
                // цепочки override до базового контроллера (без рекурсии вложенных override).
                int cacheKey = (int)EntityId.ToULong(clip.GetEntityId());
                if (!_npcOverrideCache.TryGetValue(cacheKey, out var overrideController))
                {
                    RuntimeAnimatorController baseController = _animator.runtimeAnimatorController;
                    while (baseController is AnimatorOverrideController aoc) baseController = aoc.runtimeAnimatorController;
                    if (baseController != null)
                    {
                        var created = new AnimatorOverrideController(baseController);
                        string placeholder = ResolveNpcSkillPlaceholder(created);
                        if (!string.IsNullOrEmpty(placeholder))
                        {
                            created[placeholder] = clip;
                            _npcOverrideCache[cacheKey] = created;
                            overrideController = created;
                        }
                        else
                        {
                            Debug.LogWarning($"[NpcBrain/T-CB20] NPC '{name}': placeholder-клип стейта Skill не найден в '{baseController.name}' — fallback Attack.");
                        }
                    }
                }
                if (overrideController != null)
                {
                    _animator.runtimeAnimatorController = overrideController;
                    _animator.SetFloat(s_SkillSpeedHash, speed);
                    _animator.SetTrigger(s_SkillHash);
                    _animator.SetBool(s_IsAttackingHash, true);
                    _lastSentIsAttacking = true;
                    return;
                }
            }

            // Fallback
            _animator.SetTrigger(s_AttackHash);
            _animator.SetBool(s_IsAttackingHash, true);
            _lastSentIsAttacking = true;
        }

        // Имя оригинального placeholder-клипа стейта Skill: "Attack" либо первый клип со словом Attack.
        private static string ResolveNpcSkillPlaceholder(AnimatorOverrideController overrideController)
        {
            var pairs = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<AnimationClip, AnimationClip>>();
            overrideController.GetOverrides(pairs);
            string attackFallback = null;
            for (int i = 0; i < pairs.Count; i++)
            {
                if (pairs[i].Key == null) continue;
                if (pairs[i].Key.name == "Attack") return "Attack";
                if (attackFallback == null && pairs[i].Key.name.IndexOf("Attack", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    attackFallback = pairs[i].Key.name;
            }
            return attackFallback;
        }

        // === Dead ===

        private void EnterDead()
        {
            _sleeping = false; // T-PERF65: поза смерти обязана играть — сон снимаем
            if (_animator != null) _animator.enabled = true;
            _state = BrainState.Dead;
            if (_agent != null && _agent.isOnNavMesh) _agent.isStopped = true;
            if (_animator != null) _animator.SetTrigger(s_DeathHash);

            // T-NPC-S00 fix: уведомить группу о смерти (OnMemberKilled → DeathScream + leader re-election).
            _socialBrain?.DispatchVocalCue(NpcVocalCue.DeathScream);
            _socialBrain?.Group?.OnMemberKilled(_socialBrain);
        }


        // === Surrendered (T-NPC-S16) ===

        private void EnterSurrendered()
        {
            _sleeping = false; // T-PERF65: поза сдачи обязана играть — сон снимаем
            if (_animator != null) _animator.enabled = true;
            _state = BrainState.Surrendered;
            _aggroTarget = null;
            _socialOverrideLock = false;
            if (_agent != null && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }
            if (_animator != null) _animator.SetTrigger(s_SurrenderHash);
        }

        private void HandleSurrendered()
        {
            // Surrendered — пассивное состояние. Ничего не делаем.
            // Выход из Surrender — только через внешний API (ForceChaseTarget) или смерть.
            if (!_target.IsAlive()) { EnterDead(); return; }
        }

        /// <summary>
        /// T-NPC-S16: Принудительно перевести NPC в состояние Surrendered.
        /// Вызывается NpcSocialBrain при выполнении условий сдачи.
        /// </summary>
        public void ForceSurrender()
        {
            if (_state == BrainState.Dead || _state == BrainState.Surrendered) return;
            EnterSurrendered();
        }

        // === Helpers ===

        private IDamageTarget FindNearestPlayerTarget(float range)
        {
            IDamageTarget best = null;
            float bestDistSq = range * range;
            if (NetworkManager.Singleton == null) return null;
            // T-PERF28: ConnectedClientsList — IReadOnlyList; foreach по интерфейсу боксует
            // энумератор (~40 Б на вызов). Индексный цикл не аллоцирует.
            var clients = NetworkManager.Singleton.ConnectedClientsList;
            for (int i = 0; i < clients.Count; i++)
            {
                var client = clients[i];
                if (client?.PlayerObject == null) continue;
                var tgt = client.PlayerObject.GetComponent<ProjectC.Combat.PlayerTarget>();
                if (tgt == null || !tgt.IsAlive()) continue;
                float d = (client.PlayerObject.transform.position - transform.position).sqrMagnitude;
                if (d <= bestDistSq) { bestDistSq = d; best = tgt; }
            }
            return best;
        }

        /// <summary>
        /// T-NPC-S19: поиск ближайшей вражеской цели — игроки ИЛИ NPC враждебных фракций.
        /// Заменяет FindNearestPlayerTarget для faction-aware поведения.
        /// </summary>
        private IDamageTarget FindNearestHostileTarget(float range)
        {
            IDamageTarget best = null;
            float bestDistSq = range * range;
            Vector3 myPos = transform.position;

            // 1. Ищем игроков (всегда hostile).
            if (NetworkManager.Singleton != null)
            {
                // T-PERF28: индексный цикл вместо foreach по IReadOnlyList (бокс энумератора).
                var clients = NetworkManager.Singleton.ConnectedClientsList;
                for (int i = 0; i < clients.Count; i++)
                {
                    var client = clients[i];
                    if (client?.PlayerObject == null) continue;
                    var pt = client.PlayerObject.GetComponent<ProjectC.Combat.PlayerTarget>();
                    if (pt == null || !pt.IsAlive()) continue;
                    float d = (client.PlayerObject.transform.position - myPos).sqrMagnitude;
                    if (d <= bestDistSq) { bestDistSq = d; best = pt; }
                }
            }

            // 2. Ищем NPC враждебных фракций (T-NPC-S19).
            if (_socialBrain != null && _socialBrain.faction != null)
            {
                var allBrains = NpcSocialBrain.AllBrains;
                for (int i = 0; i < allBrains.Count; i++)
                {
                    var npc = allBrains[i];
                    if (npc == null || npc == _socialBrain || npc.IsDead || npc._brain == null || npc.faction == null) continue;
                    if (!_socialBrain.faction.IsHostileTowards(npc.faction)) continue;
                    // T-PERF41: сначала дешёвая проверка квадрата дистанции, затем закэшированный _target мозга.
                    float d = (npc.transform.position - myPos).sqrMagnitude;
                    if (d > bestDistSq) continue;
                    var nt = npc._brain._target != null ? npc._brain._target : npc.GetComponent<NpcTarget>();
                    if (nt == null || !nt.IsAlive()) continue;
                    bestDistSq = d;
                    best = nt;
                }
            }

            return best;
        }

        /// <summary>
        /// T-NPC-S19: проверка что IDamageTarget всё ещё валиден (не destroyed UnityObject).
        /// Интерфейс IDamageTarget не наследует UnityEngine.Object → == null не ловит destroyed.
        /// </summary>
        private static bool IsTargetValid(IDamageTarget tgt)
        {
            if (tgt is UnityEngine.Object uobj && uobj == null) return false;
            try { return tgt.IsAlive(); }
            catch (MissingReferenceException) { return false; }
        }

        private void FaceTarget(Vector3 targetPos)
        {
            Vector3 dir = targetPos - transform.position;
            dir.y = 0;
            if (dir.sqrMagnitude < 0.01f) return;
            Quaternion targetRot = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, angularSpeed * Time.deltaTime);
        }

        private void UpdateAnimator()
        {
            if (_animator == null || _sleeping) return;
            float speed = 0f;
            if (_deckNavActive && _proxyAgent != null) speed = _proxyAgent.velocity.magnitude;
            else if (_agent != null && _agent.isOnNavMesh && !_agent.isStopped) speed = _agent.velocity.magnitude;

            // T-JITTER-NPC: стоящий агент отдаёт шум velocity 0.0–0.1 м/с, а переход
            // Idle↔Walk в NpcAnimatorController стоит на пороге Speed < 0.05. Без мёртвой
            // зоны состояние дёргалось на каждом тике: корень NPC неподвижен (замер
            // 28.11: rootMax=0 мм, rotMax=0), но поза «тряслась» (кость 3.9–5.6 мм/кадр).
            if (speed < AnimSpeedDeadZone) speed = 0f;
            _animSpeed = Mathf.Lerp(_animSpeed, speed, 1f - Mathf.Exp(-AnimSpeedSmoothing * Time.deltaTime));
            if (_animSpeed < 0.001f) _animSpeed = 0f;
            if (Mathf.Abs(_animSpeed - _lastSentAnimSpeed) > 0.001f)
            {
                _lastSentAnimSpeed = _animSpeed;
                _animator.SetFloat(s_SpeedHash, _animSpeed);
            }
            bool isAttacking = _state == BrainState.Attack;
            if (isAttacking != _lastSentIsAttacking)
            {
                _lastSentIsAttacking = isAttacking;
                _animator.SetBool(s_IsAttackingHash, isAttacking);
            }
            if (!_groundedSent)
            {
                _groundedSent = true;
                _animator.SetBool(s_IsGroundedHash, true);
            }
        }
    }
}
