using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;
using ProjectC.Audio;  // T-SOUND14: PlayerVocalAudio
using ProjectC.Combat;  // T-RTC06: PlayerAttacker, PlayerTarget, CombatServer
using ProjectC.Animation.MotionBricks;  // T-MB04c: baked root motion → единственный Move
using ProjectC.Core;
using ProjectC.Equipment;  // T-NPC-12: InCombat
using ProjectC.Items;
using ProjectC.MetaRequirement;  // T-KEY-06: direct access to MetaRequirementClientState/Registry
using ProjectC.Network;
using ProjectC.Ship.Key;
using ProjectC.Trade;
using ProjectC.Trade.Dto;
using ProjectC.Trade.Network;
using ProjectC.UI;
using ProjectC.Skills;  // T-INP-01: SkillInputService
using ProjectC.Input;   // T-INP-14: InputBindingsConfig
using ProjectC.World.Streaming;
using ProjectC.World.FloatingOrigin.Network;
using ProjectC.World.Chest;
using ProjectC.World.Mining;
using ProjectC.World.VoxelMine;
using ProjectC.Companions;
using System.Collections.Generic;
using Unity.Profiling;

namespace ProjectC.Player
{
    /// <summary>
    /// Сетевой компонент игрока.
    /// • Движение: WASD + Space + Shift (пеший), W/S/A/D/Q/E/Shift (корабль)
    /// • Переключение: F — сесть/выйти из корабля
    /// • Камера: персональная для каждого игрока
    /// • Инвентарь: E подобрать, Tab открыть колесо
    /// • Сундуки: E открыть
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class NetworkPlayer : NetworkBehaviour, IGlobalMotionActorParticipant
    {
        [Header("Движение (пеший)")]
        [SerializeField] private float walkSpeed = 5f;
        [SerializeField] private float runSpeed = 10f;
        [SerializeField] private float rotationSpeed = 12f;

        [Header("Прыжок")]
        [SerializeField] private float jumpForce = 8f;
        [SerializeField] private float gravity = -20f;

        [Header("Движущиеся платформы (moving-platform carry)")]
        [Tooltip("Переносить персонажа вместе с движущейся платформой под ногами (палуба корабля, лифт и т.п.). См. docs/NPC_others_peacfull/npc_ship/09_MOVING_PLATFORM_CHARACTER_PHYSICS.md")]
        [SerializeField] private bool _platformCarryEnabled = true;
        [Tooltip("Слои, считающиеся движущимися платформами. Пусто (0) = carry не работает.")]
        [SerializeField] private LayerMask _platformMask = ~0;
        [Tooltip("Добавочная дальность probe вниз ниже подошвы контроллера (м).")]
        [SerializeField] private float _platformProbeDistance = 0.5f;
        [Tooltip("Радиус SphereCast для поиска платформы (м). Обычно ~радиус капсулы.")]
        [SerializeField] private float _platformProbeRadius = 0.35f;
        [Tooltip("Переносить курсовой поворот (yaw) платформы на персонажа. Pitch/roll НЕ переносятся никогда.")]
        [SerializeField] private bool _carryYaw = true;
        [Tooltip("Сколько кадров без опоры терпим, прежде чем считать что сошли с платформы (гистерезис).")]
        [Min(1)] [SerializeField] private int _platformMissFramesToClear = 3;

        [Tooltip("Минимальная дельта позиции платформы за кадр (м), которая считается движением. Дельты меньше — floating-point шум, игнорируются.")]
        [SerializeField] private float _platformMinDelta = 0.0005f;

        [Header("Защита от рывков (T-PAROM-14/16)")]
        [Tooltip("Макс. carry-дельта ВВЕРХ за кадр (м). Рывок вверх швыряет в воздух (контакт рвётся, Fall) — режем жёстко, остаток догоняет плавно. 0 = выкл.")]
        [Min(0f)] [SerializeField] private float _platformMaxStepUp = 0.08f;
        [Tooltip("Макс. carry-дельта ВНИЗ за кадр (м). Рывок вниз только прижимает (контакт держится) — режем мягко, иначе лаг остатка даёт зазор и флики isGrounded на спусках (хуже, чем поп). Покрывает спуски до ~7 м/с. 0 = выкл.")]
        [Min(0f)] [SerializeField] private float _platformMaxStepDown = 0.25f;


        [Header("Ветер (WindManager)")]
        [Tooltip("Разрешить глобальному ветру сносить персонажа в пешем режиме.")]
        [SerializeField] private bool _globalWindEnabled = true;
        [Tooltip("Базовый снос ветром: м/с сноса на 1 м/с скорости ветра (до умножения на WindManager.CharacterWindMultiplier). 0 = без сноса.")]
        [SerializeField] private float _windDriftScale = 0.15f;
        [Tooltip("Время сглаживания порывов ветра (инерция сноса). Больше = мягче нарастание/затухание.")]
        [SerializeField] private float _windSmoothTime = 0.5f;



        [Header("Камера")]
        [SerializeField] private SpringArmCamera cameraPrefab;

        [Header("Корабль")]
        [Tooltip("Максимальная дистанция для посадки (м)")]
        [SerializeField] private float boardDistance = 5f;

        [Header("Инвентарь")]
        [SerializeField] private float pickupRange = 3f;

        [Header("Двери")]
        [Tooltip("Максимальная дистанция до двери для F и подсказки (м). Не делит радиус с посадкой на корабль.")]
        [Min(0.5f)] [SerializeField] private float doorInteractRange = 2.5f;

        // T-FO04D: dormant unless the root adapter explicitly requires global coordinates.
        private GlobalMotionActorLink _coordinateLink;
        private readonly GlobalMotionSpawnLatch _globalSpawnLatch = new GlobalMotionSpawnLatch();
        private GlobalMotionActorLink Coordinates => _coordinateLink ??= new GlobalMotionActorLink(this);
        public bool CanSimulateInCurrentCoordinates =>
            (!_globalSpawnLatch.Armed || _globalSpawnLatch.Released) && Coordinates.CanSimulate;
        public bool UsesGlobalCoordinates => Coordinates.Required;

        public bool CanApplyGlobalBaseline(MotionPoseRole role) => true;
        public bool IsGlobalMotionReady(MotionPoseRole role) => IsSpawned &&
            (!_globalSpawnLatch.Armed || _globalSpawnLatch.Released) &&
            (!UsesGlobalCoordinates || _globalSpawnLatch.Released);

        // T-FO04G: factory calls this while the clone is inactive and already in its prepared local frame.
        internal void PrepareGlobalInitialSpawn()
        {
            if (!UsesGlobalCoordinates || IsSpawned) throw new System.InvalidOperationException("Expected unspawned global player.");
            _globalSpawnLatch.Reset();
            _globalSpawnLatch.Arm();
            _controller = GetComponent<CharacterController>();
            if (_controller == null) throw new System.InvalidOperationException("Global player controller missing.");
            _controller.enabled = false;
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("spawn", "InitialGateArmed", $"object={name} controllerEnabled={_controller.enabled} position={transform.position}");
        }
        internal bool ReleaseGlobalInitialSpawn(MotionStreamBinding binding)
        {
            var adapter = GetComponent<GlobalMotionPoseAdapter>();
            if (!UsesGlobalCoordinates || !IsSpawned || adapter == null || !adapter.IsBaselinePlaced ||
                adapter.Transport.Control.Baseline.Binding != binding || _controller == null) return false;
            if (_globalSpawnLatch.Released) return _globalSpawnLatch.Applied == binding;
            if (!_globalSpawnLatch.TryRelease(binding)) return false;
            // Preserve game state. This is initial placement, not SetInputEnabled/death/pilot state manipulation.
            _controller.enabled = IsOwner && _inputEnabled && !_inShip;
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("spawn", "InitialGateReleased", $"object={name} controllerEnabled={_controller.enabled} position={transform.position} binding={binding.SessionId}/{binding.NetworkObjectId}/{binding.SpawnGeneration}/{binding.AuthorityGeneration}/{binding.DiscontinuityGeneration}");
            return true;
        }
        public void OnGlobalBaselineApplied(MotionStreamBinding binding)
        {
            Coordinates.State.RecordBaseline(binding);
            _globalSpawnLatch.Record(binding);
            ClearCoordinateInput();
            _currentPlatform = null;
            _platformLastPos = Vector3.zero; _platformLastRot = Quaternion.identity;
            _platformMissFrames = 0; _onPlatform = false;
            _hasServerPosition = false;
            _nearestPickup = null; _nearestChest = null; _nearestNetworkChest = null;
            _nearestShip = null; _nearestNpcLoot = null;
            _pendingCanBoardShipId = ulong.MaxValue; _pendingCanUseInteractableId = ulong.MaxValue;
            var animationPlayer = GetComponent<SkillAnimationPlayer>();
            if (animationPlayer != null) animationPlayer.OnGlobalMotionBaseline();
            // Do not change _inputEnabled, controller.enabled, velocity, HP or piloting state.
        }
        private void ClearCoordinateInput()
        {
            _moveInput = Vector2.zero; _jumpPressed = false; _runPressed = false; _platformDelta = Vector3.zero;
            _platformRemainderY = 0f; // T-PAROM-14
        }

        // Компоненты
        private CharacterController _controller;
        private Animator _animator;
        private CharacterCustomisationApplier _customisationApplier;
        private Vector3 _velocity;
        private bool _isGrounded;
        // Moving-platform carry state (owner-only, пеший режим)
        private Transform _currentPlatform;
        private Vector3 _platformLastPos;
        private Quaternion _platformLastRot;
        private int _platformMissFrames;
        private Vector3 _platformDelta;
        private bool _onPlatform;
        private bool _platformMaskWarned;
        // T-PAROM-14: непогашенный остаток вертикали carry (м). См. кэп ниже.
        // Чистится везде, где сбрасывается опора (смена/detach/rebase/корабль/
        // координаты) — иначе stale-остаток даст флинг. Откат: поле
        // _platformMaxStepY = 0 в инспекторе (без перекомпиляции) или revert
        // коммита T-PAROM-14 целиком (один файл + нота).
        private float _platformRemainderY;
        // T-DIAG-FERRY (ВРЕМЕННО, удалить после замеров): счётчики диагностики езды
        // на платформе. Поведение не меняют: только считают + лог раз в секунду.
        private bool _diagPrevGrounded = true;
        private int _diagGroundedFlips;
        private int _diagFallEntries;
        private int _diagPrevAnimHash;
        private int _diagFallHash;
        private float _diagMaxCarryY;
        // T-DIAG-FERRY: макс. горизонталь carry-дельты (корабли: там вертикали
        // нет, рывки горизонтальные — были слепы). Имя платформы в лог.
        private float _diagMaxCarryXZ;
        private float _diagFrames;
        private float _diagFpsAccum;
        private float _diagNextLogTime;
        // T-DIAG-FERRY Фаза 1b: ловим фризы — скачок s за кадр даёт вертикальный
        // рывок carry (160 мм = ~0.1 с при вертикали 1.4 м/с). Считаем макс. dt
        // и кадры с dt > 50 мс за секунду езды.
        private float _diagMaxDt;
        private int _diagHitchFrames;
        // T-DIAG-FERRY Фаза 1d: длина серий промахов зонда + рантайм-значение
        // порога. Пики 190 мм требуют stale-кэш ~4+ кадров: либо порог в рантайме
        // больше дефолтных 3, либо detach обязан был случиться (проверяем).
        private int _diagCurMissStreak;
        private int _diagMaxMissStreak;
        // T-DIAG-FERRY Фаза 1e: ловим многократные вызовы carry за кадр
        // (maxMissStreak=366 при ~30 fps иначе необъясним). Первый повторный
        // вход за кадр — стектрейс с ID объекта: кто вызывает.
        private int _diagLastFrame = -1;
        private int _diagCallsThisFrame;
        private int _diagMaxCallsPerFrame;
        private bool _diagMultiLogged;
        // Ветер: сглаженная горизонтальная скорость сноса (инерция порывов)
        private Vector3 _windVelocity = Vector3.zero;
        private Vector3 _windVelocitySmooth = Vector3.zero;

        private SpringArmCamera _myCamera;

        // Состояние (корабль/пеший)
        private bool _inShip = false;
        private ShipController _currentShip;
        private ShipController _dropBoundsShip;
        private Bounds _dropBounds;
        private bool _dropBoundsValid;
        private ShipController _lastShip; // T-PLAYER-PERSIST: не обнуляется при выходе
        private List<Renderer> _playerRenderers = new List<Renderer>();
        private List<Collider> _playerColliders = new List<Collider>();

        // Ввод
        private Vector2 _moveInput;
        private bool _jumpPressed;
        private bool _runPressed;
        private bool _inputEnabled = true;  // T-HP01-fix: блокирует весь ввод после смерти

        // Поиск ближайшего объекта
        private PickupItem _nearestPickup;
        private ChestContainer _nearestChest;
        private NetworkChestContainer _nearestNetworkChest;
        private ShipController _nearestShip;
        // T-NPC-03: NPC loot (credits pickup)
        private ProjectC.AI.NpcLootPickup _nearestNpcLoot;

        // NetworkObject
        private NetworkObject networkObject;

        // Chunk tracking
        private PlayerChunkTracker _playerChunkTracker;

        // Ship Key Subsystem: защита от двойного F пока ждём ответ сервера
        private float _lastCanBoardRequestTime = -10f;
        private ulong _pendingCanBoardShipId = ulong.MaxValue;
        private const float CAN_BOARD_REQUEST_TIMEOUT = 1.5f;

        // T-KEY-11: гейт грузовой консоли по ключу (как кресло пилота).
        // Окно открывается только после allowed от сервера.
        private float _lastCargoConsoleRequestTime = -10f;
        private ulong _pendingCargoConsoleShipId = ulong.MaxValue;
        private string _pendingCargoConsoleShipName = "";

        // MetaRequirement Subsystem: защита от двойного E (или F) пока ждём ответ
        // сервера. Используется для не-корабельных interactable'ов (LockBox, дверь и т.п.).
        private float _lastCanUseRequestTime = -10f;
        private ulong _pendingCanUseInteractableId = ulong.MaxValue;
        private const float CAN_USE_REQUEST_TIMEOUT = 1.5f;

        // T-VOX10: защита от двойного F у портала шахты пока идёт переход (загрузка+publish).
        private float _lastMinePortalRequestTime = -100f;
        private string _pendingMinePortalPairId = "";
        private const float MINE_PORTAL_REQUEST_TIMEOUT = 20f;

        // T-UI10: contextual interaction hint publication state.
        private InteractionHintKind _lastPublishedInteractionHint = InteractionHintKind.None;
        private ControlHintsUI _lastInteractionHintUI;

        // T-G07: Player gather animation
        // T-G09: hardcoded scale-pulse (T-G07) заменён на Animator.SetTrigger по типу узла.
        //        _gatherScaleAmplitude/_gatherPulsePeriod оставлены как FALLBACK на случай,
        //        если Animator/Controller не настроен (ранний dev, CI без моделей).
        [Header("Gather Animation (FALLBACK only — Animator-driven в норме)")]
        [Tooltip("FALLBACK: амплитуда пульсации scale при сборе, если Animator/AnimatorController не сконфигурирован. " +
                 "Нормальный путь — Animator SetTrigger(MinePlay/LumberPlay/GatherPlay) на PlayerAnimation controller. " +
                 "0 = fallback отключён.")]
        [SerializeField] private float _gatherScaleAmplitude = 0f;  // T-G09: по умолчанию выключен, приоритет у Animator
        [SerializeField] private bool _diagnosticDisableAnimator = false;  // T-JITTER10: diagnostic
        [Tooltip("FALLBACK: период пульсации scale (см. tooltip выше).")]
        [SerializeField] [Range(0.1f, 1.5f)] private float _gatherPulsePeriod = 0.6f;
        private Coroutine _gatherPulseCoroutine;
        private Vector3 _originalScale;
        private bool _subscribedToGather = false;
        private bool _gatherActive = false;
        // T-G09: последний триггер, чтобы не повторять SetTrigger каждый tick (Animator держит state до exit-transition)
        private string _activeGatherTrigger;



        // ==================== CLIENT-SIDE PREDICTION ====================

        [Header("Коррекция позиции (prediction)")]
        [Tooltip("Порог рассинхронизации для коррекции (м). Больше = меньше jitter")]
        [SerializeField] private float positionCorrectionThreshold = 99999f;

        [Tooltip("Скорость плавной коррекции позиции")]
        [SerializeField] private float positionCorrectionSpeed = 5f;

        // Серверная позиция для коррекции
        private Vector3 _serverPosition;
        private bool _hasServerPosition = false;
        
        /// <summary>
        /// Cooldown после сдвига мира — игнорируем серверную коррекцию пока мира не устаканится.
        /// </summary>
        // NOTE: FloatingOriginMP cooldown removed - scene-based architecture doesn't use world shifting

        // ==================== КАМЕРА ====================

        // ==================== КАМЕРА ====================

        public bool IsInShip => _inShip;
        // T-VOX10: чтение флага ввода для серверной валидации портала шахты (MinePortalService).
        public bool InputEnabled => _inputEnabled;
        public ShipController CurrentShip => _currentShip;
        public Vector3 AltitudeReferencePosition =>
            _inShip && _currentShip != null ? _currentShip.transform.position : transform.position;

        // T-FO06Y: read-only runtime evidence surface for the dormant pilot probe.
        public CharacterController DiagnosticController => _controller;
        public Animator DiagnosticAnimator => _animator;
        public Vector3 DiagnosticVelocity => _velocity;
        public bool DiagnosticIsGrounded => _isGrounded;
        public bool DiagnosticOnPlatform => _onPlatform;
        public Vector3 DiagnosticPlatformDelta => _platformDelta;
        public string DiagnosticPlatformName => _currentPlatform != null ? _currentPlatform.name : "<none>";
        public Transform CurrentPlatform => _onPlatform ? _currentPlatform : null;
        public bool HasLocomotionInput => _moveInput.sqrMagnitude > 0.0001f;
        public float BaseRunSpeed => runSpeed;

        /// <summary>
        /// T-FO06DG: сдвиг кэша платформы вместе с миром при controlled rebase.
        /// Без этого первый кадр после F8 на палубе даёт deltaPos ≈ translation
        /// (десятки км — верхнего клампа нет) и игрока швыряет одним Move.
        /// Ротация translation-only планом не меняется. Вызывается slice на сервере
        /// один раз за транзакцию (успех: +translation, rollback: -translation).
        /// </summary>
        public void ApplyRebaseTranslation(Vector3 translation)
        {
            _platformLastPos += translation;
            _platformDelta = Vector3.zero;
            _platformRemainderY = 0f; // T-PAROM-14
            ProjectC.Stats.StatsServer.Instance?.NotifyOriginShifted(OwnerClientId, translation);
        }
        public bool DiagnosticControllerEnabled => _controller != null && _controller.enabled;
        public SpringArmCamera DiagnosticCamera => _myCamera;

        /// <summary>
        /// T-PLAYER-PERSIST: последний корабль игрока (не обнуляется при выходе).
        /// Используется для ship-proximity respawn когда IsInShip=false после падения с корабля.
        /// </summary>
        public ShipController LastShip => _lastShip;

        /// <summary>
        /// Реальная мировая позиция игрока. Если пилот сидит в корабле — это
        /// позиция корабля (CharacterController отключён в ApplyShipState и
        /// transform.position игрока заморожен на точке посадки, пока корабль
        /// летит). Использовать вместо transform.position в любых дистанционных
        /// проверках (рынок, триггеры зон, диалоги), иначе игрок «вне зоны» в
        /// клиентской логике, хотя визуально он прилетел.
        /// </summary>
        public Vector3 GetEffectivePosition()
        {
            if (_inShip && _currentShip != null) return _currentShip.transform.position;
            return transform.position;
        }

        /// <summary>
        /// T-ITEM-VIS01: точка для выброшенного предмета — ближайшая поверхность
        /// (пол/палуба) под игроком, а не «вперёд в пустоту». В полёте, если
        /// поверхности рядом нет, предмет появляется перед игроком в воздухе.
        /// </summary>
        public Vector3 GetDropPoint(float forwardFallback = 1.2f)
        {
            // За штурвалом камера снаружи и смотрит на корень корабля. Всё, что
            // падает у кресла, скрыто корпусом — кладём предмет на верх корпуса.
            if (_inShip && _currentShip != null && TryGetShipTopPoint(out var shipTop))
            {
                return shipTop;
            }

            Vector3 origin = transform.position + Vector3.up * 0.25f;
            var hits = Physics.RaycastAll(origin, Vector3.down, 2.5f, ~0, QueryTriggerInteraction.Ignore);

            float bestDistance = float.MaxValue;
            Vector3 bestPoint = Vector3.zero;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                var hit = hits[i];
                if (hit.collider == null) continue;
                var hitTransform = hit.collider.transform;
                if (hitTransform == transform || hitTransform.IsChildOf(transform)) continue;
                if (hit.distance >= bestDistance) continue;
                bestDistance = hit.distance;
                bestPoint = hit.point;
                found = true;
            }

            if (found) return bestPoint + Vector3.up * 0.05f;
            return transform.position + transform.forward * forwardFallback + Vector3.up * 0.3f;
        }

        private bool TryGetShipTopPoint(out Vector3 point)
        {
            point = transform.position;
            if (!_dropBoundsValid || _dropBoundsShip != _currentShip)
            {
                var renderers = _currentShip.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) return false;

                _dropBounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                {
                    _dropBounds.Encapsulate(renderers[i].bounds);
                }
                _dropBoundsShip = _currentShip;
                _dropBoundsValid = true;
            }

            Vector3 origin = new Vector3(transform.position.x, _dropBounds.max.y + 2f, transform.position.z);
            float distance = _dropBounds.size.y + 4f;
            var hits = Physics.RaycastAll(origin, Vector3.down, distance, ~0, QueryTriggerInteraction.Ignore);
            float bestDistance = float.MaxValue;
            bool found = false;
            Vector3 bestPoint = origin;
            for (int i = 0; i < hits.Length; i++)
            {
                var hit = hits[i];
                if (hit.collider == null) continue;
                var hitTransform = hit.collider.transform;
                if (hitTransform == transform || hitTransform.IsChildOf(transform)) continue;
                if (hit.distance >= bestDistance) continue;
                bestDistance = hit.distance;
                bestPoint = hit.point;
                found = true;
            }

            if (!found) return false;
            point = bestPoint + Vector3.up * 0.1f;
            return true;
        }

        /// <summary>
        /// Сброс скорости (velocity) до нуля.
        /// Используется PlayerRespawnTracker при телепорте чтобы не продолжить падение.
        /// </summary>
        public void ResetVelocity()
        {
            _velocity = Vector3.zero;
        }

        /// <summary>
        /// T-HP01: Включить/выключить управление персонажем.
        /// При смерти отключает CharacterController + блокирует весь ввод в Update().
        /// При респавне включает обратно.
        /// </summary>
        public void SetInputEnabled(bool enabled)
        {
            _inputEnabled = enabled;
            if (_controller != null)
                _controller.enabled = enabled && (!UsesGlobalCoordinates || _globalSpawnLatch.Released);

            // T-HP01-fix: отключаем SkillInputService целиком, иначе его собственный
            // Update() продолжает обрабатывать клавиши независимо от _inputEnabled.
            var skillInput = GetComponent<ProjectC.Skills.SkillInputService>();
            if (skillInput != null)
                skillInput.enabled = enabled;
        }

        private void Awake()
        {
            _coordinateLink = new GlobalMotionActorLink(this);
            // Whole-model swap: подписываемся в Awake, чтобы гарантированно получить
            // BodySwapped до того, как CharacterCustomisationApplier.OnEnable применит
            // снапшот и заменит тело (respawn race).
            _customisationApplier = GetComponent<CharacterCustomisationApplier>();
            if (_customisationApplier != null)
                _customisationApplier.BodySwapped += OnBodySwapped;
        }

        private void OnBodySwapped(Animator newAnimator)
        {
            // Берём НОВЫЙ Animator напрямую из события (не GetComponentInChildren —
            // старый body ещё жив до конца кадра из-за deferred Destroy).
            _animator = newAnimator;
        }

        private void OnEnable()
        {
            HideGhostVisualIfNeeded();
        }

        /// <summary>
        /// Scene-placed `PlayerSpawner` (ghost) несёт полный Visual_Model с дефолтным
        /// мужским HumanM_BodyMesh. Скрываем его по маркеру `NetworkPlayerSpawner`,
        /// чтобы ghost никогда не рендерился (см. OnNetworkSpawn guard).
        /// Вызывается и из OnEnable, и из OnNetworkSpawn — покрывает случай, когда
        /// объект активируется обходным путём либо остаётся неактивным при NGO-spawn.
        /// </summary>
        private void HideGhostVisualIfNeeded()
        {
            if (GetComponent<NetworkPlayerSpawner>() == null) return;

            var visualRoot = transform.Find("Visual_Model");
            if (visualRoot != null && visualRoot.gameObject.activeSelf)
            {
                visualRoot.gameObject.SetActive(false);
                Debug.LogWarning($"[NetworkPlayer] Ghost 'PlayerSpawner' visual hidden (Visual_Model disabled) on '{name}'.");
            }
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Coordinates.State.ResetLifetime();
            bool preservePreparedGlobalSpawn = _globalSpawnLatch.Armed;
            _globalSpawnLatch.Reset();
            if (preservePreparedGlobalSpawn) _globalSpawnLatch.Arm();
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("spawn", "NetworkSpawn", $"object={name} armed={_globalSpawnLatch.Armed} position={transform.position}");

            networkObject = GetComponent<NetworkObject>();
            _controller = GetComponent<CharacterController>();
            // T-INP-08 fix: на префабе первый Animator (на root) часто без controller.
            // Skip empty Animators — ищем первый с непустым runtimeAnimatorController (Visual_Model).
            // Не перезатираем, если Awake уже получил новый Animator через BodySwapped (respawn race).
            if (_animator == null) _animator = FindFirstValidAnimator();

            // T-JITTER10: diagnostic — disable Animator to isolate jitter source (H4/H8).
            if (_diagnosticDisableAnimator && _animator != null)
                _animator.enabled = false;

            // T-JITTER11: skinnedMotionVectors усиливает микро-движения костей через
            // motion vectors для TAA/motion blur → визуальная тряска на idle.
            var smr = GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (smr != null) smr.skinnedMotionVectors = false;

            // T-JITTER01: NetworkTransform на owner'е должен работать в режиме Owner authority.
            // Interpolate=true «дерётся» с CharacterController.Move() — интерполирует обратно.
            // AuthorityMode=Server — даже с Interpolate=false сервер снапает позицию,
            // создавая микротряску при каждом расхождении server↔client.
            // Решение: Owner authority — CharacterController.Move() authoritative,
            // сервер только ретранслирует позицию другим клиентам.
            // T-JITTER07: H3 diagnostic — Interpolate=false для всех клиентов.
            var nt = GetComponent<NetworkTransform>();
            if (nt != null)
            {
                nt.Interpolate = false;
                if (IsOwner)
                    nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
            }

            // FIX (2026-06-04, INVESTIGATION_GHOST_PLAYER_CLONE.md, "second layer"):
            //   На хосте NGO 2.x авто-спавнит scene-placed NetworkObject'ы из BootstrapScene
            //   (включая scene-placed `PlayerSpawner`) как ОБЫЧНЫЕ NetworkObject'ы, не PlayerObject'ы.
            //   При этом OwnerClientId = ServerClientId = 0, а LocalClientId на хосте = 0,
            //   поэтому `IsOwner == true` даже для НЕ-PlayerObject'ов — это известный footgun NGO.
            //   Без guard'а scene-placed `PlayerSpawner` запускал SpawnCamera() + SpawnInventory()
            //   → второй призрак-клон + дубль InventoryUI.
            //
            //   ДИСКРИМИНАТОР (надёжный): наличие компонента `NetworkPlayerSpawner` на GameObject.
            //   • Scene-placed `PlayerSpawner` в BootstrapScene — ЕСТЬ (по дизайну: компонент был
            //     частью спавнера ещё до появления PlayerPrefab).
            //   • Auto-spawned `NetworkPlayer(Clone)` из PlayerPrefab — НЕТ (подтверждено живой
            //     иерархией 2026-06-04, см. INVESTIGATION_GHOST_PLAYER_CLONE.md).
            //
            //   ПРЕДЫДУЩАЯ ВЕРСИЯ использовала `!networkObject.IsPlayerObject` — НЕ надёжно,
            //   потому что NGO 2.x может НЕ установить IsPlayerObject до момента OnNetworkSpawn
            //   для auto-spawned префаба (timing race), и тогда guard ошибочно отключал
            //   настоящего игрока. Это давало симптом "после play host ничего не грузит".
            if (GetComponent<NetworkPlayerSpawner>() != null)
            {
                // Это scene-placed PlayerSpawner-пустышка, не настоящий игрок.
                if (_controller != null) _controller.enabled = false;
                enabled = false; // Update/FixedUpdate тоже не должны крутиться

                // FIX (micro-jitter / второй дефолтный меш при Female):
                //   Ghost несёт полный Visual_Model (дефолтный мужской HumanM_BodyMesh + Animator).
                //   Раньше guard выключал только NetworkPlayer + CharacterController, а рендер
                //   оставался активным → при выборе Female реальный NetworkPlayer(Clone) получал
                //   женский меш, а поверх рендерился мужской dummy ghost-а («2 персонажа»).
                //   Прячем Visual_Model целиком (SMR + Animator), чтобы ghost никогда не рисовался.
                HideGhostVisualIfNeeded();

                Debug.Log($"[NetworkPlayer] Skipping player init for scene-placed 'PlayerSpawner' GameObject (has NetworkPlayerSpawner marker, IsOwner={IsOwner}, IsPlayerObject={networkObject.IsPlayerObject}). См. INVESTIGATION_GHOST_PLAYER_CLONE.md.");
                return;
            }

            // Находим ВСЕ Renderer и Collider на объекте (включая дочерние)
            GetComponentsInChildren(true, _playerRenderers);
            GetComponentsInChildren(true, _playerColliders);

            // Убираем CharacterController и сам NetworkObject из списков
            _playerRenderers.RemoveAll(r => r == null);
            _playerColliders.RemoveAll(c => c == null || c is CharacterController);

            // Отключаем старый PlayerController (если остался от legacy)
            var legacyController = GetComponent<PlayerController>();
            if (legacyController != null) legacyController.enabled = false;

            // NOTE: FloatingOriginMP subscriptions removed - scene-based architecture doesn't use world shifting
            // Each scene has its own local origin, no need for FloatingOriginMP

            if (IsOwner)
            {
                SpawnCamera();
                SpawnInventory();

                // NOTE (cleanup Phase 9, 2026-06-05): legacy _inventory.LoadFromPrefs() убран —
                // v2 серверный инвентарь авторитативен, persistence = ответственность сервера.
                // Если reconnect-recovery нужен — реализовать через InventoryServer.RequestSnapshotOnReconnect.

                ApplyWalkingState();

                // Find PlayerChunkTracker for chunk streaming
                var chunkTrackers = FindObjectsByType<PlayerChunkTracker>();
                if (chunkTrackers.Length > 0)
                {
                    _playerChunkTracker = chunkTrackers[0];
                }

                // T-INP-01: SkillInputService (owner-only). Единая точка "нажата кнопка → выполнить навык".
                InitializeSkillInputService();

                // T-CB20 S3: SkillAnimationPlayer инициализируется ВНЕ IsOwner-блока ниже (презентация
                // кастов нужна и на не-owner клиентах по бродкасту SkillCastStarted).

                // T-G07 / T-MINE-REV01: подписка на события сбора ТОЛЬКО для локального владельца (IsOwner),
                // чтобы чужие NetworkPlayer в сцене не проигрывали локальную анимацию добычи.
                TrySubscribeToGatherClientState();

                // T-COMP01: компаньоны живут на клиенте-владельце и включаются/выключаются
                // по серверному snapshot'у инвентаря (предмет-компаньон в слоте).
                InitializeCompanionBinder();
            }
            else
            {
                _controller.enabled = false;
            }

            // T-CB20 S3: анимационный презентер — на ВСЕХ спавнах (owner — предикция, не-owner —
            // презентация по SkillCastStarted). Раньше создавался только owner'у: каст видели лишь кастеры.
            InitializeSkillAnimationPlayer();

            // T-RTC06: Регистрация IAttacker/IDamageTarget в CombatServer (server-side only).
            // Add-only: PlayerAttacker + PlayerTarget как компоненты, register/unregister в lifecycle.
            // Skip для scene-placed PlayerSpawner-пустышек (выше guard на NetworkPlayerSpawner).
            RegisterWithCombatServer();
            EnsurePlayerVocalAudio();

            // T-PLAYER-PERSIST: восстановить позицию из save при connect
            // Задержка 5s — после ShipPositionServer.RestoreCoroutine (3.5s)
            // и PlayerPositionServer инициализации.
            // D10: 5s вместо 4s для защиты от timing race на медленных серверах.
            if (IsServer)
            {
                StartCoroutine(RestorePlayerPositionCoroutine());
            }
            if (UsesGlobalCoordinates) _controller.enabled = false;
        }

        /// <summary>
        /// T-PLAYER-PERSIST: корутина восстановления позиции игрока из save.
        /// Ждёт флага DataLoaded от PlayerPositionServer (выставляется после
        /// ShipPositionServer.RestoreCoroutine), вместо фиксированной задержки.
        /// </summary>
        private System.Collections.IEnumerator RestorePlayerPositionCoroutine()
        {
            // T-FO-PERSIST03: global placement (pilot source) уже поставил игрока —
            // legacy restore пропущен by design, но восстановленная точка может лежать
            // ниже свежего _deathY = 0 (пост-F8 сейвы). Только опустить порог, иначе
            // Update через 0.5с сочтёт placement падением и вернёт игрока на спавн.
            if (UsesGlobalCoordinates)
            {
                var globalTracker = GetComponent<PlayerRespawnTracker>();
                if (globalTracker != null) globalTracker.EnsureDeathBelow(transform.position.y);
                // T-FO09H: выход был на корабле — pilot поставил по сырым координатам
                // (корабль ресторится позже). Дождаться RestoreCompleted и поставить
                // в сохранённую локальную точку палубы; иначе игрок падает в пустоту
                // места сейва.
                // Без inShip-записи поведение прежнее (остаться + порог).
                if (ProjectC.Core.ShipPosition.ShipPositionServer.TryLoadPlayerShip(
                        OwnerClientId, out string savedShipId,
                        out bool hasLocalPose, out Vector3 localPosition, out Quaternion localRotation))
                    yield return WaitForShipAndBoard(savedShipId, globalTracker,
                        hasLocalPose, localPosition, localRotation);
                // T-PAROM-21b: выход был на кабинке парома — pilot поставил по сырым
                // координатам (кабинка уже уехала). Дождаться RestoreCompleted
                // (ветка T-PAROM-20 уже на месте) и посадить на ЖИВУЮ кабинку.
                else if (ProjectC.Core.ShipPosition.ShipPositionServer.TryLoadPlayerPlatform(OwnerClientId, out string savedRouteId))
                    yield return WaitForRouteAndPlace(savedRouteId, globalTracker);
                // T-VOX22: выход был в шахте — дождаться RestoreCompleted, поднять/проверить
                // MineScene и восстановить игрока на сохранённой локальной позе у mine-якоря
                // (при отказе — остаётся на поверхностном anchor, поставленном пилотом).
                else if (ProjectC.Core.ShipPosition.ShipPositionServer.TryLoadPlayerMineContext(
                        OwnerClientId, out string savedMinePairId, out bool mineHasLocalPose,
                        out Vector3 mineLocalPos, out Quaternion mineLocalRot))
                    yield return WaitForMineAndPlace(savedMinePairId, globalTracker, mineHasLocalPose, mineLocalPos, mineLocalRot);
                yield break; // G/D own the explicit initial global plan; never await legacy float persistence.
            }
            // Ждём завершения полного server restore: сначала должны быть сброшены
            // stale-флаги предыдущего host-сеанса, затем загружены players и ships.
            var ppServer = ProjectC.Core.ShipPosition.PlayerPositionServer.Instance;
            var shipPositionServer = ProjectC.Core.ShipPosition.ShipPositionServer.Instance;
            float waited = 0f;
            while (ppServer == null || !ppServer.DataLoaded ||
                   shipPositionServer == null || !shipPositionServer.RestoreCompleted)
            {
                if (waited > 30f)
                {
                    Debug.LogWarning("[NetworkPlayer] Timed out waiting for complete position restore — skip restore");
                    yield break;
                }
                yield return new WaitForSeconds(0.5f);
                waited += 0.5f;
                ppServer = ProjectC.Core.ShipPosition.PlayerPositionServer.Instance;
                shipPositionServer = ProjectC.Core.ShipPosition.ShipPositionServer.Instance;
            }

            if (UsesGlobalCoordinates)
            {
                Debug.LogWarning("[T-FO05E] Actor switched to global coordinates while awaiting legacy restore; legacy restore remains blocked.", this);
                yield break;
            }
            bool restored = ppServer.RestorePlayer(this);
            if (restored)
            {
                // Сбросить fall detection чтобы не тригернуть респавн после телепорта
                var tracker = GetComponent<PlayerRespawnTracker>();
                if (tracker != null)
                {
                    tracker.ResetFallTimer();
                    // T-FO-PERSIST02: восстановленная точка (пост-F8 сейв) может лежать
                    // ниже свежего _deathY = 0 — опустить порог под неё, иначе Update
                    // через 0.5с сочтёт restore падением и вернёт игрока на спавн.
                    tracker.EnsureDeathBelow(transform.position.y);
                }
            }
        }

        /// <summary>
        /// T-FO09H: посадка global-игрока на корабль выхода после рестарта.
        /// Ждёт RestoreCompleted (корабли ~3.5с), ищет живой корабль по
        /// ShipPersistentId из сейва, ставит в сохранённую локальную позу палубы
        /// (T-SHIPDECK-03; старый сейв — exit). Корабля нет
        /// (деспавн/ID не сошёлся) — остаться на pilot-точке (старое поведение).
        /// Только сервер: позиция authoritative, реплицируется NT.
        /// </summary>
        private System.Collections.IEnumerator WaitForShipAndBoard(string shipPersistentId, PlayerRespawnTracker tracker,
            bool hasLocalPose, Vector3 localPosition, Quaternion localRotation)
        {
            var shipPositionServer = ProjectC.Core.ShipPosition.ShipPositionServer.Instance;
            float waited = 0f;
            while (shipPositionServer == null || !shipPositionServer.RestoreCompleted)
            {
                if (waited > 30f) yield break;
                yield return new WaitForSeconds(0.5f);
                waited += 0.5f;
                shipPositionServer = ProjectC.Core.ShipPosition.ShipPositionServer.Instance;
            }
            if (!IsServer) yield break;
            ShipController[] allShips = FindObjectsByType<ShipController>(FindObjectsInactive.Exclude);
            for (int i = 0; i < allShips.Length; i++)
            {
                ShipController ship = allShips[i];
                if (ship == null || !ship.IsSpawned || ship.ShipPersistentId != shipPersistentId) continue;
                // T-SHIPDECK-03: возвращаем в ту же точку палубы, где игрок стоял
                // (локальная поза относительно корня корабля, FO-safe). Старые сейвы
                // без локальной позы получают прежний GetExitPosition.
                Transform shipRoot = ship.ShipRoot;
                Vector3 exit = ship.GetExitPosition();
                Quaternion exitRotation = transform.rotation;
                if (hasLocalPose && IsFinite(localPosition) && IsFinite(localRotation))
                {
                    Vector3 candidate = shipRoot.TransformPoint(localPosition);
                    if (IsFinite(candidate) && (candidate - shipRoot.position).sqrMagnitude < 1000000f)
                    {
                        exit = candidate;
                        exitRotation = (shipRoot.rotation * localRotation).normalized;
                    }
                }
                var controller = GetComponent<CharacterController>();
                if (controller != null) controller.enabled = false;
                transform.SetPositionAndRotation(exit, exitRotation);
                if (controller != null) controller.enabled = true;
                Physics.SyncTransforms();
                BindRiddenPlatform(shipRoot);
                _lastShip = ship; // T-SHIPDECK-03: спасение при падении с восстановленной палубы
                if (tracker != null)
                {
                    tracker.ResetFallTimer();
                    tracker.EnsureDeathBelow(transform.position.y);
                }
                Debug.Log($"[NetworkPlayer] T-FO09H: boarded restored ship '{shipPersistentId}' at {exit}", this);
                // T-FO09H-fix: телепорт мог вынести игрока за фрейм адаптера
                // (CanSimulate=false → мёртвое управление и F). Сразу просим
                // сдвиг к игроку (reason=reconnect_board); вне фрейма сработает
                // recover-план, внутри — честный отказ. Best-effort.
                try
                {
                    var nm = Unity.Netcode.NetworkManager.Singleton;
                    var slice = nm != null ? nm.GetComponent<ProjectC.World.FloatingOrigin.Network.GlobalMotionControlledRebaseSlice>() : null;
                    if (slice != null)
                    {
                        Debug.Log("[NetworkPlayer] T-FO09H: requesting reconnect rebase after board", this);
                        slice.RequestControlledRebase(false, "reconnect_board");
                    }
                    else Debug.LogWarning("[NetworkPlayer] T-FO09H: rebase slice not found on NetworkManager", this);
                }
                catch (System.Exception e) { Debug.LogWarning("[NetworkPlayer] T-FO09H: reconnect rebase request failed: " + e.GetType().Name, this); }
                yield break;
            }
            Debug.Log($"[NetworkPlayer] T-FO09H: saved ship '{shipPersistentId}' not found — staying at pilot point", this);
        }

        private static bool IsFinite(Vector3 value) =>
            float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);

        private static bool IsFinite(Quaternion value) =>
            float.IsFinite(value.x) && float.IsFinite(value.y) &&
            float.IsFinite(value.z) && float.IsFinite(value.w) &&
            value.x * value.x + value.y * value.y + value.z * value.z + value.w * value.w > 0.25f;

        /// <summary>
        /// T-PAROM-21b: посадка global-игрока на живую кабинку после рестарта.
        /// Зеркало WaitForShipAndBoard (без rebase-запроса — точка живьём в том же
        /// фрейме, сдвига не надо). Ветки scene-placed: обычно уже на месте,
        /// ожидание — страховка порядка. Нет ветки — остаться на pilot-точке.
        /// Только сервер. После телепорта — bind carry (без догоняющего рывка).
        /// </summary>
        private System.Collections.IEnumerator WaitForRouteAndPlace(string routeId, PlayerRespawnTracker tracker)
        {
            var shipPositionServer = ProjectC.Core.ShipPosition.ShipPositionServer.Instance;
            float waited = 0f;
            while (shipPositionServer == null || !shipPositionServer.RestoreCompleted)
            {
                if (waited > 30f) yield break;
                yield return new WaitForSeconds(0.5f);
                waited += 0.5f;
                shipPositionServer = ProjectC.Core.ShipPosition.ShipPositionServer.Instance;
            }
            if (!IsServer) yield break;
            ProjectC.World.Parom.ParomRoute[] routes = FindObjectsByType<ProjectC.World.Parom.ParomRoute>(FindObjectsInactive.Exclude);
            for (int i = 0; i < routes.Length; i++)
            {
                var route = routes[i];
                if (route == null || !route.IsSpawned || route.RouteId != routeId) continue;
                if (route.TrolleyTransform == null) continue;
                Vector3 boardPos = route.GetBoardingPoint();
                var controller = GetComponent<CharacterController>();
                if (controller != null) controller.enabled = false;
                transform.position = boardPos;
                if (controller != null) controller.enabled = true;
                Physics.SyncTransforms();
                BindRiddenPlatform(route.TrolleyTransform);
                if (tracker != null)
                {
                    tracker.ResetFallTimer();
                    tracker.EnsureDeathBelow(transform.position.y);
                }
                Debug.Log($"[NetworkPlayer] T-PAROM-21b: placed on live parom '{routeId}' at {boardPos}", this);
                yield break;
            }
            Debug.Log($"[NetworkPlayer] T-PAROM-21b: saved parom '{routeId}' not found — staying at pilot point", this);
        }

        /// <summary>
        /// T-VOX22: посадка global-игрока в шахту после рестарта.
        /// Ждёт RestoreCompleted, затем MinePortalService.RestorePlayerIntoMine
        /// (загрузка/сборка мира шахты, проверка позы, baseline через StartWorldStream).
        /// При любом отказе сервис оставляет игрока на поверхностном pilot-якоре.
        /// Только сервер: позиция authoritative, реплицируется NT.
        /// </summary>
        private System.Collections.IEnumerator WaitForMineAndPlace(string pairId, PlayerRespawnTracker tracker,
            bool hasLocalPose, Vector3 localPosition, Quaternion localRotation)
        {
            var shipPositionServer = ProjectC.Core.ShipPosition.ShipPositionServer.Instance;
            float waited = 0f;
            while (shipPositionServer == null || !shipPositionServer.RestoreCompleted)
            {
                if (waited > 30f) yield break;
                yield return new WaitForSeconds(0.5f);
                waited += 0.5f;
                shipPositionServer = ProjectC.Core.ShipPosition.ShipPositionServer.Instance;
            }
            if (!IsServer) yield break;
            var portalService = MinePortalService.Ensure(null, null);
            if (portalService == null) yield break;
            yield return portalService.RestorePlayerIntoMine(this, pairId, hasLocalPose, localPosition, localRotation);
            if (tracker != null)
            {
                tracker.ResetFallTimer();
                tracker.EnsureDeathBelow(transform.position.y);
            }
        }

        /// <summary>
        /// T-RTC06: Зарегистрировать PlayerAttacker + PlayerTarget в CombatServer (server-side only).
        /// Add-only: компоненты создаются AddComponent, инициализируются clientId, регистрируются.
        /// Идемпотентно — повторный вызов безопасен (OnNetworkSpawn может вызываться при reconnect).
        /// </summary>
        /// <remarks>
        /// v0.1 fix (race condition): AddComponent вызывается ВСЕГДА, даже если CombatServer.Instance==null.
        /// Ранний return был багом — без компонентов pull-up (PlayerAttacker/Target.OnNetworkSpawn) не сработает.
        /// Push-down (CombatServer.OnNetworkSpawn → RecoverExistingEntities) подхватит, если Instance ещё null.
        /// </remarks>
        private void RegisterWithCombatServer()
        {
            if (!IsServer) return;
            if (UsesGlobalCoordinates && (GetComponent<PlayerAttacker>() == null || GetComponent<PlayerTarget>() == null))
            {
                Debug.LogError("[T-FO04E] Global player requires PlayerAttacker and PlayerTarget baked into both peer prefabs; runtime NetworkBehaviour addition is blocked.", this);
                return;
            }

            // 1. ALWAYS add components first (pull-up будет ждать OnNetworkSpawn компонентов).
            //    GetComponent → AddComponent — идемпотентно.
            var attacker = GetComponent<PlayerAttacker>();
            if (attacker == null) attacker = gameObject.AddComponent<PlayerAttacker>();
            attacker.Initialize(OwnerClientId);

            var target = GetComponent<PlayerTarget>();
            if (target == null) target = gameObject.AddComponent<PlayerTarget>();
            target.Initialize(OwnerClientId);

            // 2. Try immediate registration. Если CombatServer ещё не spawn'нулся —
            //    push-down в CombatServer.OnNetworkSpawn → RecoverExistingEntities подхватит.
            if (CombatServer.Instance != null)
            {
                CombatServer.Instance.RegisterAttacker(OwnerClientId, attacker);
                CombatServer.Instance.RegisterTarget(OwnerClientId, target);
            }
            else if (Debug.isDebugBuild)
            {
                Debug.Log($"[NetworkPlayer] RegisterWithCombatServer: components added (PlayerAttacker/Target), but CombatServer.Instance==null — push-down will catch up. clientId={OwnerClientId}");
            }
        }

        /// <summary>
        /// T-SOUND14: звуки персонажа. Компонент запечён в оба префаба; AddComponent —
        /// страховка для legacy-префаба и старых сцен.
        /// </summary>
        private void EnsurePlayerVocalAudio()
        {
            if (GetComponent<PlayerVocalAudio>() == null)
                gameObject.AddComponent<PlayerVocalAudio>();
        }

        /// <summary>
        /// T-RTC06: Unregister IAttacker/IDamageTarget из CombatServer при despawn/disconnect.
        /// </summary>
        private void UnregisterFromCombatServer()
        {
            if (!IsServer) return;
            if (CombatServer.Instance == null) return;

            CombatServer.Instance.UnregisterAttacker(OwnerClientId);
            CombatServer.Instance.UnregisterTarget(OwnerClientId);
            if (Debug.isDebugBuild) Debug.Log($"[NetworkPlayer] UnregisterFromCombatServer: clientId={OwnerClientId}");
        }

        /// <summary>
        /// <summary>
        /// T-INP-01: Инициализация SkillInputService (owner-only).
        /// AddComponent идемпотентен — повторный вызов безопасен (reconnect).
        /// T-RTC10: Target finder теперь raycast от Camera.main.forward (было: nearest NpcTarget).
        /// </summary>
        private void InitializeSkillInputService()
        {
            var svc = GetComponent<SkillInputService>();
            if (svc == null) svc = gameObject.AddComponent<SkillInputService>();

            // T-RTC10 hybrid: сначала raycast от персонажа (character-forward), если мимо — nearest в 15м.
            // R5: character-forward вместо camera-forward — для TPS камеры сверху-сзади,
            // camera-forward смотрит в пол, а character-forward — туда куда персонаж целится.
            System.Func<ulong> targetFinder = () =>
            {
                // 1) Raycast от персонажа вперёд (character-forward прицеливание)
                Vector3 origin = transform.position + Vector3.up * 1.5f;
                ProjectC.Combat.Core.IDamageTarget rayTarget = null;
                float rayDist = float.MaxValue;
                if (ProjectC.Combat.Core.TargetingService.TryGetTarget(
                        origin, transform.forward,
                        30f, (UnityEngine.LayerMask)(~0),
                        out rayTarget, out Vector3 rayHitPoint))
                {
                    rayDist = (rayHitPoint - origin).magnitude;
                }

                // 2) Ближайшая видимая цель (NPC + толпа вместе) — T-CROWD-HIT09.
                // Раньше: любой NpcTarget в 15м перекрывал толпу, а цели за стенами сервер резал
                // по LOS («каких-то могу, каких-то нет»). Теперь: общий ближайший с LOS-фильтром,
                // а толпа ПЕРЕД целью рейкаста побеждает её (рейкаст сквозь триггер толпы видит фон).
                const float FALLBACK_RANGE = 15f;
                var nearTarget = FindNearestVisibleDamageTarget(transform.position, FALLBACK_RANGE, out float nearDist);

                if (nearTarget is ProjectC.World.NpcPrimum.CrowdHitProxy && nearDist < rayDist - 0.5f)
                    return nearTarget.GetTargetId();
                if (rayTarget != null)
                    return rayTarget.GetTargetId();
                if (nearTarget != null)
                    return nearTarget.GetTargetId();

                return 0UL;  // ничего нет
            };
            svc.Initialize(this, targetFinder);
            if (Debug.isDebugBuild)
            {
                Debug.Log("[NetworkPlayer] InitializeSkillInputService: SkillInputService ready (owner-only, T-RTC10 raycast)");
            }
        }

        /// <summary>
        /// T-CROWD-HIT09: ближайшая ЖИВАЯ цель (штатные NPC + толпа) с прямой видимостью от ног игрока.
        /// LOS повторяет серверный (CombatServer: от attacker+1.2 к цели, триггеры игнорируются):
        /// цели за стенами исключаются итеративно — иначе сервер режет удар, а игрок видит «не бьётся».
        /// </summary>
        private ProjectC.Combat.Core.IDamageTarget FindNearestVisibleDamageTarget(Vector3 feet, float maxRange, out float nearestDist)
        {
            nearestDist = float.MaxValue;
            var excluded = new System.Collections.Generic.HashSet<ulong>();
            float rangeSq0 = maxRange * maxRange;

            for (int iter = 0; iter < 8; iter++)
            {
                ProjectC.Combat.Core.IDamageTarget best = null;
                float bestSq = rangeSq0;

                foreach (var npc in UnityEngine.Object.FindObjectsByType<ProjectC.Combat.NpcTarget>())
                {
                    if (npc == null || !npc.IsAlive()) continue;
                    ulong id = npc.GetTargetId();
                    if (excluded.Contains(id)) continue;
                    float dSq = (npc.transform.position - feet).sqrMagnitude;
                    if (dSq < bestSq) { bestSq = dSq; best = npc; }
                }
                foreach (var proxy in ProjectC.World.NpcPrimum.CrowdHitProxy.AliveProxies)
                {
                    if (proxy == null || !proxy.IsAlive()) continue;
                    ulong id = proxy.GetTargetId();
                    if (excluded.Contains(id)) continue;
                    float dSq = (proxy.transform.position - feet).sqrMagnitude;
                    if (dSq < bestSq) { bestSq = dSq; best = proxy; }
                }

                if (best == null) return null;
                if (HasLineOfSightToTarget(feet, best))
                {
                    nearestDist = Mathf.Sqrt(bestSq);
                    return best;
                }
                excluded.Add(best.GetTargetId());
            }
            return null;
        }

        private static bool HasLineOfSightToTarget(Vector3 feet, ProjectC.Combat.Core.IDamageTarget candidate)
        {
            Vector3 from = feet + Vector3.up * 1.2f;
            Vector3 to = candidate.GetPosition() - from;
            float dist = to.magnitude;
            if (dist < 0.01f) return true;
            if (!Physics.Raycast(from, to.normalized, out RaycastHit hit, dist, ~0, QueryTriggerInteraction.Ignore))
                return true;
            var blocker = hit.collider.GetComponentInParent<ProjectC.Combat.Core.IDamageTarget>();
            return blocker != null && blocker.GetTargetId() == candidate.GetTargetId();
        }

        /// <summary>
        /// T-INP-08: Инициализация SkillAnimationPlayer (owner-only).
        /// AddComponent идемпотентен. Animation Event OnAttackImpact должен быть вызван на компоненте,
        /// который сидит рядом с Animator (т.к. Unity вызывает метод на GameObject с Animator).
        /// </summary>
        private void InitializeSkillAnimationPlayer()
        {
            var animPlayer = GetComponent<SkillAnimationPlayer>();
            if (animPlayer == null) animPlayer = gameObject.AddComponent<SkillAnimationPlayer>();

            // T-INP-08: Animation Event из клипа вызывается Unity на GameObject с Animator.
            // Если Animator на child mesh — добавляем passthrough-компонент на child с непустым controller.
            // Это идемпотентно (AddComponent не дублирует).
            UnityEngine.Animator animatorOnChild = null;
            var animators = GetComponentsInChildren<UnityEngine.Animator>(true);
            foreach (var a in animators)
            {
                if (a != null && a.runtimeAnimatorController != null)
                {
                    animatorOnChild = a;
                    break;
                }
            }
            if (animatorOnChild != null && animatorOnChild.gameObject != gameObject)
            {
                var passthrough = animatorOnChild.gameObject.GetComponent<SkillAnimationEventPassthrough>();
                if (passthrough == null) passthrough = animatorOnChild.gameObject.AddComponent<SkillAnimationEventPassthrough>();
                passthrough.SetTarget(this);
                if (Debug.isDebugBuild)
                {
                    Debug.Log($"[NetworkPlayer] InitializeSkillAnimationPlayer: SkillAnimationEventPassthrough added on '{animatorOnChild.gameObject.name}' (target=NetworkPlayer).");
                }
            }
            if (Debug.isDebugBuild)
            {
                Debug.Log("[NetworkPlayer] InitializeSkillAnimationPlayer: SkillAnimationPlayer ready (owner-only, T-INP-08).");
            }
        }

        /// <summary>
        /// T-INP-02: Единая точка primary attack input (ЛКМ + K-fallback).
        /// Делегирует в SkillInputService.TryActivate(Primary).
        /// </summary>
        private void HandlePrimaryAttackInput()
        {
            if (SkillInputService.Instance == null) return;
            SkillInputService.Instance.TryActivate(SkillInputSlot.Primary);
        }

        public override void OnDestroy()
        {
            base.OnDestroy();

            if (_customisationApplier != null)
                _customisationApplier.BodySwapped -= OnBodySwapped;
        }

        public override void OnNetworkDespawn()
        {
            _globalSpawnLatch.Reset();
            if (UsesGlobalCoordinates && _controller != null) _controller.enabled = false;
            Coordinates.State.ResetLifetime();
            base.OnNetworkDespawn();

            // FIX (2026-06-04, см. OnNetworkSpawn): для scene-placed non-player
            // NetworkObject'ов у нас нет ни camera, ни inventory, ни ship state —
            // вся cleanup-логика ниже player-specific и должна быть пропущена.
            // Тот же надёжный дискриминатор, что и в OnNetworkSpawn: наличие
            // компонента NetworkPlayerSpawner на GameObject.
            if (GetComponent<NetworkPlayerSpawner>() != null)
            {
                return;
            }

            // T-UI10: clear the owner-only hint when this player despawns.
            if (IsOwner)
                PublishInteractionHint(InteractionHintKind.None);

            // NOTE (cleanup Phase 9, 2026-06-05): legacy _inventory.SaveToPrefs() убран —
            // v2 серверный инвентарь авторитативен, persistence = ответственность сервера.

            if (_myCamera != null) Destroy(_myCamera.gameObject);
            if (_inShip && _currentShip != null) _currentShip.RemovePilot(OwnerClientId);

            // T-G07: отписка от сбора
            UnsubscribeFromGatherClientState();

            // T-RTC06: Unregister от CombatServer
            UnregisterFromCombatServer();
        }
        
        // NOTE: FloatingOriginMP event handling removed - scene-based doesn't use world shifting

        // ==================== КАМЕРА ====================

        private void SpawnCamera()
        {
            if (cameraPrefab != null)
            {
                // ИСПРАВЛЕНО: камера спавнится как НЕЗАВИСИМЫЙ объект (НЕ дочерний).
                // Parenting камеры к игроку вызывало конфликт с FloatingOriginMP:
                // - camera.scene.GetRootGameObjects() захватывало игрока (root-объект)
                // - FloatingOriginMP пытался рапаренчить игрока под WorldRoot → краш иерархии
                // - Двойное смещение позиции: из parent и из LateUpdate
                var camObj = Instantiate(cameraPrefab.gameObject);
                camObj.name = $"ThirdPersonCamera_{OwnerClientId}";
                _myCamera = camObj.GetComponent<SpringArmCamera>();
                if (_myCamera != null)
                {
                    _myCamera.SetTarget(transform);
                    _myCamera.InitializeCamera();
                    camObj.GetComponent<ShipAltitudeCameraFeedback>()?.Bind(this);
                    camObj.GetComponent<ShipAltitudeAudio>()?.Bind(this);
                }
            }
            else
            {
                _myCamera = FindAnyObjectByType<SpringArmCamera>();
                if (_myCamera != null)
                {
                    _myCamera.SetTarget(transform);
                    _myCamera.InitializeCamera();
                    _myCamera.GetComponent<ShipAltitudeCameraFeedback>()?.Bind(this);
                    _myCamera.GetComponent<ShipAltitudeAudio>()?.Bind(this);
                }
            }
        }

        // ==================== ИНВЕНТАРЬ ====================

        private void SpawnInventory()
        {
            // Phase 4 (INVENTORY_V2_REFACTOR.md) + Phase 9 cleanup (2026-06-05):
            // TAB-колесо — сцен-placed [InventoryWheel] GameObject, инвентарь — v2 server-authoritative.
            // Метод оставлен как hook для будущей per-player inventory-instance логики.
        }

        // ==================== ВВОД ====================

        private void Update()
        {
            using var _ = ProjectCPerfCounters.PlayerUpdate.Auto();
            if (!IsOwner) return;
            // T-PHOTO01: фоторежим — локальный клиентский режим поверх штатной SpringArmCamera.
            // Игровой ввод (движение/скиллы/взаимодействия/корабль) на паузе до выхода из F10;
            // сам фоторежим читает клавиши в PhotoModeController.Update (order 900).
            // Пешую физику не выключаем: нулевой ввод + ProcessMovement, чтобы персонаж
            // не завис в воздухе при входе в прыжке (гравитация/приземление работают),
            // а анимация перешла в покой. В корабле ввод глушится нулевым HelmInput.
            if (ProjectC.PhotoMode.PhotoModeController.IsActive)
            {
                ClearCoordinateInput();
                if (_inputEnabled && !_inShip)
                    ProcessMovement(Vector2.zero, false, false);
                return;
            }
            // T-PERF03: payload-строка строится только при включённом пробнике — сам
            // GlobalMotionRuntimeEvidenceProbe предупреждает об этом в своём файле (:49-53).
            if (GlobalMotionRuntimeEvidenceProbe.IsActive)
            {
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("player", "Update.begin", $"position={transform.position} controllerEnabled={_controller != null && _controller.enabled} inShip={_inShip} inputEnabled={_inputEnabled}");
            }
            // T-FO07H: посаженный игрок едет координатами корабля (parent к ShipRoot),
            // его собственный адаптер при этом WaitingForParent и гейт ниже всегда закрыт.
            // Без исключения весь ввод в кресле мёртв, включая F-выход (софтлок).
            // Координатную симуляцию в кресле ведёт корабль, не игрок.
            if (!CanSimulateInCurrentCoordinates && !_inShip)
            {
                ClearCoordinateInput();
                PublishInteractionHint(InteractionHintKind.None);
                return;
            }

            // T-HP01-fix: после смерти блокируем ВЕСЬ ввод (движение, скиллы, F/E, всё).
            // Было: SetInputEnabled(false) отключал только CharacterController — скиллы работали.
            if (!_inputEnabled)
            {
                PublishInteractionHint(InteractionHintKind.None);
                return;
            }

            // T-UI10: observation-only hint resolver. It does not participate in input handling.
            // T-PERF03: 5 Гц вместо каждого кадра — резолвер тянет FindObjectsByType<DoorController>
            // (2 800 дверей в BootstrapScene = 21.94 КБ массива) и FindObjectsByType<NpcController>;
            // в захвате 2026-11-22 это 11.87 ms и 44 КБ мусора на кадр.
            // PublishInteractionHint дедуплицирует состояние, поэтому частота не видна.
            if (Time.unscaledTime >= _nextInteractionHintTime)
            {
                _nextInteractionHintTime = Time.unscaledTime + INTERACTION_HINT_INTERVAL;
                UpdateInteractionHint();
            }

            // Update PlayerChunkTracker for server-side chunk streaming
            using (s_PerfChunkTracker.Auto())
            {
                if (_playerChunkTracker != null)
                {
                    _playerChunkTracker.ForceUpdatePlayerChunk(OwnerClientId, transform.position);
                }
            }
            

            // T-ADM-12: набор текста в F12-панели не должен прокликивать игровые хоткеи.
            // UI Toolkit забирает символы в поле, но Input System читается напрямую,
            // поэтому без гейта P/M/T/F/K открывали окна и запускали действия.
            // Ставим гейт после не-вводных обновлений (hint/chunk tracker), но до действий.
            if (ProjectC.Admin.AdminRuntimeWindow.IsTypingText)
            {
                ClearCoordinateInput();
                return;
            }

            // F — подбор предметов (высший приоритет на F, перед ModeSwitch)
            bool pickedUpThisFrame = false;
            if (!_inShip
                && IsActionJustPressed(InputBindingsConfig.GameAction.PickupItem)
                && NetworkManager.Singleton != null
                && IsSpawned)
            {
                FindNearestInteractable(true);
                pickedUpThisFrame = _nearestNetworkChest != null || _nearestPickup != null || _nearestNpcLoot != null;
                TryPickup();
                // Если PickupItem/ModeSwitch на разных биндах, но рядом нет предмета, а есть жила — пробуем сбор
                if (!pickedUpThisFrame && !IsActionJustPressed(InputBindingsConfig.GameAction.ModeSwitch))
                {
                    TryGatherNearestNode();
                }
            }

            // F — переключение режимов (посадка/выход/сбор/крафт/двери)
            // Guard: пропускаем RPC если NGO не готов или игрок не спавнен
            // (защита от NRE в __endSendRpc при scene transition / domain reload / shutdown)
            if (!pickedUpThisFrame
                && IsActionJustPressed(InputBindingsConfig.GameAction.ModeSwitch)
                && NetworkManager.Singleton != null
                && IsSpawned)
            {
                // Q9 (принято 2026-06-19): F внутри CommPanel = стандартное поведение,
                // но CommPanel закрывается.
                if (ProjectC.Docking.UI.CommPanelWindow.Instance != null
                    && ProjectC.Docking.UI.CommPanelWindow.Instance.IsOpen)
                {
                    ProjectC.Docking.UI.CommPanelWindow.Instance.SetOpen(false);
                }

                // T-G05: Resource gathering — высший приоритет (выше boarding).
                // Если рядом ResourceNode и есть инструмент (MetaRequirement OK) →
                // F запустит сбор, НЕ посадку.
                if (!_inShip && TryGatherNearestNode())
                {
                    // Сбор поставлен в очередь (через MetaReq → OnAccessAllowed → gather).
                    // Не выполняем boarding.
                }
                // T-C04: Crafting station — приоритет между gathering и boarding.
                // F открывает CraftingWindow (через CraftingClientState.RequestSubscribe → RPC).
                else if (!_inShip && TryInteractNearestCraftingStation())
                {
                    // Запрос отправлен; окно откроется в OnSnapshotReceived (T-C05/T-C06 wire-in).
                }
                // T-CARGO-UI-02: ShipCargoConsole — приоритет между crafting и door.
                // F на грузовой консоли открывает ShipCargoConsoleWindow.
                else if (!_inShip && TryInteractNearestShipCargoConsole())
                {
                    // Окно открыто; запрос отправлен
                }
                // COMPOSITE SHIP (Phase 3): Door interaction — приоритет выше ship boarding,
                // ниже crafting. F на двери открывает/закрывает (Toggle).
                // T-MINE-GEN01: шахтный лифт — кабина/панель вызова, ниже дверей.
                else if (!_inShip && TryInteractNearestMiningElevator())
                {
                    // Кабина отправлена/вызвана, ворота этажа открыты
                }
                else if (!_inShip && TryInteractNearestDoor())
                {
                    // DoorController.Toggle() вызван
                }
                // T-VOX10: портал воксельной шахты — ниже дверей, выше посадки на корабль.
                else if (!_inShip && TryInteractNearestMinePortal())
                {
                    // Запрос перехода отправлен серверу (MinePortalService).
                }
                // Выход (_inShip == true) — без проверки ключа (он уже сидит).
                // Посадка (_inShip == false) — требуется ключ → MetaRequirementClientState.
                else if (_inShip)
                {
                    SubmitSwitchModeRpc();
                }
                else
                {
                    var nearestShip = FindNearestShip();
                    if (nearestShip == null) return; // не у корабля — ничего
                    // Защита от двойного F (race condition между request и response).
                    if (Time.unscaledTime - _lastCanBoardRequestTime < CAN_BOARD_REQUEST_TIMEOUT
                        && _pendingCanBoardShipId == nearestShip.NetworkObjectId)
                    {
                        return; // ещё ждём ответ
                    }
                    _lastCanBoardRequestTime = Time.unscaledTime;
                    _pendingCanBoardShipId = nearestShip.NetworkObjectId;
                    // P1-refactor: прямой вызов MetaRequirementClientState (ownership-priority).
                    if (MetaRequirementClientState.Instance != null)
                    {
                        MetaRequirementClientState.Instance.RequestCanUse(nearestShip.NetworkObjectId);
                    }
                    else
                    {
                        Debug.LogWarning("[NetworkPlayer] MetaRequirementClientState.Instance==null. F-key board skipped.");
                    }
                }
            }

            // P — открыть/закрыть CharacterWindow ("P"ress / "P"rofile / "P"erson)
            // (CharacterMenu v1, 2026-06-05: docs/Character-menu/00_OVERVIEW.md §7)
            // T-QKN01: во время печати в текстовом поле P/M не тогглят окна (буква в тексте
            // раньше закрывала карту/открывала окно поверх); P и M взаимоисключены.
            if (IsActionJustPressed(InputBindingsConfig.GameAction.OpenCharacter)
                && NetworkManager.Singleton != null
                && IsSpawned
                && LegacyCharacterWindowEnabled
                && !IsTextInputFocusedForWindowToggle())
            {
                var cw = ProjectC.UI.Client.CharacterWindow.Instance;
                if (cw != null)
                {
                    if (!cw.IsVisible())
                    {
                        var chartToClose = ProjectC.UI.Chart.ChartWindow.Instance;
                        if (chartToClose != null && chartToClose.IsOpen) chartToClose.SetOpen(false);
                    }
                    cw.Toggle();
                }
            }

            // WORLD-MAP: M — морская карта (и пешком, и в корабле, без условий).
            if (IsActionJustPressed(InputBindingsConfig.GameAction.OpenChart)
                && NetworkManager.Singleton != null
                && IsSpawned
                && !IsTextInputFocusedForWindowToggle())
            {
                var chart = ProjectC.UI.Chart.ChartWindow.Instance;
                if (chart != null)
                {
                    if (!chart.IsOpen)
                    {
                        var cwToClose = ProjectC.UI.Client.CharacterWindow.Instance;
                        if (cwToClose != null && cwToClose.IsVisible()) cwToClose.Hide();
                    }
                    chart.ToggleOpen();
                }
            }

            // T-DOCK-08 / T-COMM-01: T — Бортовая рация (Диспетчер + Сканер пилотов).
            // Открывается всегда, когда игрок пилотирует корабль (и в зоне порта, и в открытом небе).
            // T-UI22 S1: тот же фокус-гард, что у P/M (раньше T в тексте открывал рацию
            // поверх поля ввода — и наоборот, буква t в рации печаталась в мир).
            if (IsActionJustPressed(InputBindingsConfig.GameAction.CommPanel)
                && NetworkManager.Singleton != null
                && IsSpawned
                && !IsTextInputFocusedForWindowToggle())
            {
                // Q10: T игнорируется если игрок не пилотирует корабль
                if (!ProjectC.Docking.Client.DockingClientState.IsLocalPlayerPilotingShip())
                    return;
                var cp = ProjectC.Docking.UI.CommPanelWindow.Instance;
                if (cp != null) cp.ToggleOpen();
            }

            if (_inShip)
            {
                // Управление кораблём
                float thrust = 0;
                if (IsActionHeld(InputBindingsConfig.GameAction.ShipThrustForward)) thrust += 1;
                if (IsActionHeld(InputBindingsConfig.GameAction.ShipThrustBackward)) thrust -= 1;

                float yaw = 0;
                if (IsActionHeld(InputBindingsConfig.GameAction.ShipYawRight)) yaw += 1;
                if (IsActionHeld(InputBindingsConfig.GameAction.ShipYawLeft)) yaw -= 1;

                float vertical = 0;
                if (IsActionHeld(InputBindingsConfig.GameAction.ShipVerticalUp)) vertical += 1;
                if (IsActionHeld(InputBindingsConfig.GameAction.ShipVerticalDown)) vertical -= 1;

                bool boost = IsActionHeld(InputBindingsConfig.GameAction.ShipBoost);

                // T-SHIP-FIX01: roll/meziy/refuel — интенты пилота на сервер.
                // Маппинг 1:1 как был в серверном опросе (те же клавиши, те же знаки).
                // Отдельных GameAction для них нет — перенос на actions/ребиндинг отдельным тикетом.
                float meziyPitch = 0f, meziyRoll = 0f, meziyYaw = 0f, meziyThrust = 0f;
                bool refuel = false;
                if (Keyboard.current != null)
                {
                    var kb = Keyboard.current;
                    bool shiftHeld = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;

                    if (kb.cKey.isPressed) meziyPitch -= 1f;
                    if (kb.vKey.isPressed) meziyPitch += 1f;

                    if (kb.zKey.isPressed) meziyRoll -= 1f;
                    if (kb.xKey.isPressed) meziyRoll += 1f;

                    if (shiftHeld && kb.aKey.isPressed) meziyYaw -= 1f;
                    else if (shiftHeld && kb.dKey.isPressed) meziyYaw += 1f;

                    if (shiftHeld && kb.wKey.isPressed) meziyThrust += 1f;
                    else if (shiftHeld && kb.sKey.isPressed) meziyThrust -= 1f;

                    refuel = kb.lKey.isPressed;
                }

                // Guard: пропускаем ship input если NGO/корабль не готовы
                // (защита от NRE в __endSendRpc при scene transition / shutdown)
                if (_currentShip != null
                    && _currentShip.IsSpawned
                    && NetworkManager.Singleton != null
                    && NetworkManager.Singleton.IsListening)
                {
                    _currentShip.SendShipInput(thrust, yaw, -meziyPitch, vertical, boost,
                        meziyRoll, meziyPitch, meziyRoll, meziyYaw, meziyThrust, refuel);
                }

                // ENGINE-STATE: Enter — запуск/остановка двигателя (только в кресле пилота)
                if (IsActionJustPressed(InputBindingsConfig.GameAction.ShipToggleEngine))
                {
                    if (_currentShip != null && _currentShip.IsSpawned
                        && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                    {
                        _currentShip.ToggleEngineServerRpc();
                    }
                }

                // E в корабле — пока ничего
                if (IsActionJustPressed(InputBindingsConfig.GameAction.Interact) && Keyboard.current.qKey.isPressed == false)
                {
                    // Reserved for future: docking/refueling
                }
            }
            else
            {
                // Пеший режим
                _moveInput = Vector2.zero;
                if (IsActionHeld(InputBindingsConfig.GameAction.MoveForward))  _moveInput.y += 1;
                if (IsActionHeld(InputBindingsConfig.GameAction.MoveBackward)) _moveInput.y -= 1;
                if (IsActionHeld(InputBindingsConfig.GameAction.MoveLeft))     _moveInput.x -= 1;
                if (IsActionHeld(InputBindingsConfig.GameAction.MoveRight))    _moveInput.x += 1;
                _jumpPressed = IsActionJustPressed(InputBindingsConfig.GameAction.Jump);
                _runPressed = IsActionHeld(InputBindingsConfig.GameAction.Run);

                if (GlobalMotionRuntimeEvidenceProbe.IsActive)
                    GlobalMotionRuntimeEvidenceProbe.RecordEvent("player", "Update.beforeProcessMovement", $"position={transform.position} moveInput={_moveInput} jump={_jumpPressed} run={_runPressed}");
                ProcessMovement(_moveInput, _jumpPressed, _runPressed);

                // Снос ветром интегрирован в ProcessMovement (единый Move, без подпрыгивания)


                // E — взаимодействие: MetaRequirement / Repair / NPC / сундук / рынок
                // (подбор предметов перенесён на F — PickupItem)
                if (IsActionJustPressed(InputBindingsConfig.GameAction.Interact))
                {
                    // MetaRequirement Subsystem (R2-META-REQ-001): если рядом есть
                    // не-корабельный interactable с MetaRequirement (например, LockBox),
                    // — RequestCanUse. Иначе fallback на chest/pickup/market.
                    if (TryInteractNearestMetaRequirement()) return;

                    // RepairManager: открыть окно ремонтного менеджера в доке.
                    if (TryInteractNearestRepairManager()) return;

                    // T-Q11b: NPC interact (higher priority than market) — открыть диалог.
                    if (TryInteractNearestNpc()) return;

                    FindNearestInteractable(true);
                    if (_nearestChest != null || _nearestNetworkChest != null)
                    {
                        if (_nearestNetworkChest != null)
                            _nearestNetworkChest.TryOpen();
                    }
                    else
                    {
                        // Пробуем открыть рынок
                        ProjectC.Trade.Client.MarketInteractor.TryOpenMarket();
                    }
                }

                FindNearestInteractable();
                
                // DEBUG: Teleport to 1M for testing float precision
                // REMOVED: Shift+T teleport to 1M - not needed in scene-based architecture
                
                // DEBUG: Manual ResetOrigin (Shift+R) — removed, scene-based doesn't need FloatingOriginMP
            }
        }

// ==================== ДВИЖЕНИЕ ====================

        private void FixedUpdate()
        {
            if (!IsOwner) return;
            if (GlobalMotionRuntimeEvidenceProbe.IsActive)
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("player", "FixedUpdate.begin", $"pos={transform.position} grounded={_controller != null && _controller.isGrounded} velocity={_velocity}");
            if (!CanSimulateInCurrentCoordinates)
            {
                ClearCoordinateInput();
                if (_globalSpawnLatch.Armed && !_globalSpawnLatch.Released)
                    GlobalMotionRuntimeEvidenceProbe.RecordEvent("player", "FixedUpdate.blocked", "reason=global_initial_spawn_gate");
                return;
            }
            if (UsesGlobalCoordinates) { _hasServerPosition = false; return; } // Legacy correction is a competing float-position writer.

            if (_hasServerPosition)
            {
                float dist = Vector3.Distance(transform.position, _serverPosition);
                if (dist > positionCorrectionThreshold)
                {
                    if (Time.frameCount % 60 == 0)
                    {
                        Debug.LogWarning($"[NetworkPlayer] CORRECTING position! dist={dist:F2}, transform.pos={transform.position}, _serverPos={_serverPosition}");
                    }
                    transform.position = Vector3.Lerp(transform.position, _serverPosition, positionCorrectionSpeed * Time.fixedDeltaTime);
                }
            }

            transform.rotation = Quaternion.Slerp(transform.rotation, transform.rotation, rotationSpeed * Time.fixedDeltaTime);
            if (GlobalMotionRuntimeEvidenceProbe.IsActive)
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("player", "FixedUpdate.end", $"pos={transform.position} grounded={_controller != null && _controller.isGrounded} velocity={_velocity}");
        }

        /// <summary>
        /// Защита от расталкивания кораблей CharacterController'ом.
        /// Основная защита — большая масса корабля (massMultiplier).
        /// Дополнительно: при контакте с кораблём гасим горизонтальную скорость
        /// персонажа в сторону корабля, чтобы импульс от CharacterController.Move()
        /// не передавался Rigidbody корабля.
        /// </summary>
        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (_inShip) return;

            var ship = hit.collider.GetComponentInParent<ShipController>();
            if (ship == null) return;

            // Гасим горизонтальную скорость персонажа в сторону корабля.
            // Без этого CharacterController.Move() передаёт impulse Rigidbody
            // корабля как от тела с бесконечной массой → корабль «бумажный».
            Vector3 horizontalVel = _velocity;
            horizontalVel.y = 0f;
            float approachSpeed = Vector3.Dot(horizontalVel, -hit.normal);
            if (approachSpeed > 0.1f)
            {
                _velocity -= hit.normal * approachSpeed;
            }
        }

        private void ProcessMovement(Vector2 moveInput, bool jump, bool run)
        {
            using var _ = s_PerfMovement.Auto();
            if (!CanSimulateInCurrentCoordinates) return;
            // T-HP01: CharacterController может быть выключен (смерть) — не двигаем
            if (_controller == null || !_controller.enabled) return;

            // Moving-platform carry: тащим персонажа за движущейся палубой ДО локомоции,
            // чтобы его не сдувало с летящего/поворачивающего корабля.
            ApplyPlatformCarry();

            _isGrounded = _controller.isGrounded;
            // На движущейся платформе считаем персонажа «на земле»: палуба NPC может
            // колебаться по вертикали (altHold) → isGrounded мигает и персонаж «подпрыгивает».
            bool groundedForMovement = _isGrounded || _onPlatform;
            // T-JITTER02: keep-grounded -2f для slope/platform-stick.
            // Гравитация применяется ТОЛЬКО в воздухе (!groundedForMovement) —
            // иначе gravity копился поверх -2f и создавал избыточную пенетрацию
            // → CharacterController выталкивал вверх → micro-bounce.
            if (groundedForMovement && _velocity.y < 0) _velocity.y = -2f;

            // R2-NONE: animator parameters
            using (s_PerfAnimator.Auto())
            {
                if (_animator != null)
                {
                    // T-MINE-GEN02: на поднимающемся лифте _controller.isGrounded мигает в false,
                    // хотя персонаж стоит на кабине (_onPlatform). В аниматор отдаём ту же
                    // опору, что и в движение, иначе Fall проигрывается каждые ~2 с.
                    _animator.SetBool("IsGrounded", groundedForMovement);
                    float speed = moveInput.magnitude > 0.01f ? (run ? runSpeed : walkSpeed) : 0f;
                    _animator.SetFloat("Speed", speed);

                    // T-NPC-12: InCombat flag — true если экипировано WeaponMain.
                    bool inCombat = false;
                    if (EquipmentWorld.Instance != null)
                    {
                        var equip = EquipmentWorld.Instance.GetEquipment(OwnerClientId);
                        if (equip != null && equip.TryGetItemId(EquipSlot.WeaponMain, out int weaponId) && weaponId > 0)
                            inCombat = true;
                    }
                    _animator.SetBool("InCombat", inCombat);
                }
            }

            Vector3 forward = _myCamera != null ? _myCamera.CameraForward : Vector3.forward;
            Vector3 right = _myCamera != null ? _myCamera.CameraRight : Vector3.right;

            Vector3 moveDirection = forward * moveInput.y + right * moveInput.x;
            bool hasInput = moveDirection.magnitude > 0.01f;

            // T-NPC-13: BlendTree MoveX/MoveY (directional locomotion).
            if (_animator != null)
            {
                _animator.SetFloat("MoveX", 0f);
                _animator.SetFloat("MoveY", hasInput ? 1f : 0f);
            }

            // --- Ветер: сглаженная скорость сноса (инерция порывов) ---
            Vector3 targetWind = GetGlobalWindTargetVelocity();
            _windVelocity = Vector3.SmoothDamp(_windVelocity, targetWind, ref _windVelocitySmooth, Mathf.Max(0.01f, _windSmoothTime));

            // Горизонтальная скорость локомоции
            Vector3 horizontalVel = Vector3.zero;
            if (hasInput)
            {
                moveDirection.Normalize();
                Quaternion targetRotation = Quaternion.LookRotation(moveDirection);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);

                float dexSpeedMult = GetDexterityMoveSpeedMultiplier();
                float currentSpeed = (run ? runSpeed : walkSpeed) * dexSpeedMult;
                horizontalVel = moveDirection * currentSpeed;
            }

            // Куда добавляем ветер:
            //  • в воздухе (прыжок/падение) — полный снос;
            //  • на земле при движении — ветер мешает/помогает бежать (добавляется к локомоции);
            //  • стоя на земле без ввода — НЕ сносим (иначе воспринимается как баг-дрейф).
            Vector3 windVel = Vector3.zero;
            if (!groundedForMovement || hasInput) windVel = _windVelocity;

            if (groundedForMovement && jump)
            {
                float dexJumpMult = GetDexterityJumpMultiplier();
                _velocity.y = Mathf.Sqrt((jumpForce * dexJumpMult) * -2f * gravity);
                if (_animator != null) _animator.SetTrigger("Jump");
                if (IsOwner) GetComponent<PlayerVocalAudio>()?.NotifyJump();
                // T-P05: отправляем событие прыжка ТОЛЬКО при реальном отрыве от земли/платформы
                if (IsOwner) SubmitJumpRpc();
            }

            // T-JITTER02: гравитация только в воздухе.
            // На земле keep-grounded (-2f) сам держит персонажа прижатым —
            // добавка gravity создавала избыточную пенетрацию в землю.
            if (!groundedForMovement)
                _velocity.y += gravity * Time.deltaTime;

            // Единый Move: локомоция + ветер (гориз.) + гравитация/прыжок (верт.).
            // Y держит keep-grounded (-2) — нет подпрыгивания от отдельных Move.
            Vector3 motion = horizontalVel + windVel;
            motion.y += _velocity.y;
            Vector3 controllerMotion = motion * Time.deltaTime + _platformDelta;

            // T-MB04c: baked root motion. Пока клип реально играет и персонаж — owner, мост
            // отдаёт смещение кадра: горизонталь заменяется смещением клипа (ветер на этот
            // кадр не применяется, иначе стопы поедут быстрее клипа). Вертикаль (гравитация/
            // прыжок) и перенос движущейся платформы сохраняются. Move остаётся один — ниже.
            if (MotionBricksLocomotionBridge.TryConsumeDisplacement(this, out Vector3 bakedDisplacement))
            {
                controllerMotion.x = bakedDisplacement.x + _platformDelta.x;
                controllerMotion.z = bakedDisplacement.z + _platformDelta.z;
            }

            if (GlobalMotionRuntimeEvidenceProbe.IsActive)
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("movement", "CharacterController.Move.before", $"motion={controllerMotion} grounded={_controller.isGrounded} onPlatform={_onPlatform} platformDelta={_platformDelta}");
            using (s_PerfControllerMove.Auto())
                _controller.Move(controllerMotion);
            if (GlobalMotionRuntimeEvidenceProbe.IsActive)
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("movement", "CharacterController.Move.after", $"pos={transform.position} grounded={_controller.isGrounded} velocity={_velocity}");

            // T-DIAG-FERRY (ВРЕМЕННО, удалить после замеров): диагностика езды.
            // Считаем, пока стоим на платформе; лог раз в секунду, только если
            // хоть кадр были на платформе. Поведение не меняет.
            if (_onPlatform)
            {
                bool g = _controller.isGrounded;
                if (g != _diagPrevGrounded) _diagGroundedFlips++;
                _diagPrevGrounded = g;
                if (_animator != null)
                {
                    if (_diagFallHash == 0) _diagFallHash = Animator.StringToHash("Fall");
                    int h = _animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
                    if (h != _diagPrevAnimHash && h == _diagFallHash) _diagFallEntries++;
                    _diagPrevAnimHash = h;
                }
                float dy = Mathf.Abs(_platformDelta.y);
                if (dy > _diagMaxCarryY) _diagMaxCarryY = dy;
                float dxz = Mathf.Sqrt(_platformDelta.x * _platformDelta.x + _platformDelta.z * _platformDelta.z);
                if (dxz > _diagMaxCarryXZ) _diagMaxCarryXZ = dxz;
                float dtms = Time.unscaledDeltaTime * 1000f;
                if (dtms > _diagMaxDt) _diagMaxDt = dtms;
                if (dtms > 50f) _diagHitchFrames++;
                _diagFrames++;
                _diagFpsAccum += 1f / Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
            }
            if (_diagNextLogTime <= 0f) _diagNextLogTime = Time.unscaledTime + 1f;
            if (Time.unscaledTime >= _diagNextLogTime)
            {
                if (_diagFrames > 0f)
                {
                    // T-DIAG-FERRY Фаза 1c: смещение относительно центра платформы.
                    // Различает реальный сполз (rel растёт) и стояние с краю
                    // (rel константа у края + фликер зонда на границе).
                    string rel = "noplat";
                    if (_currentPlatform != null)
                    {
                        Vector3 r = transform.position - _currentPlatform.position;
                        rel = $"rel=({r.x:F2},{r.y:F2},{r.z:F2})";
                    }
                    string pn = _currentPlatform != null ? _currentPlatform.name : "noplat";
                    Debug.Log($"[DIAG-FERRY] onPlatform flips={_diagGroundedFlips}/s fallEntries={_diagFallEntries}/s maxCarryY={_diagMaxCarryY * 1000f:F1}mm maxCarryXZ={_diagMaxCarryXZ * 1000f:F0}mm plat={pn} fps={_diagFpsAccum / _diagFrames:F0} maxDt={_diagMaxDt:F0}ms hitchFrames={_diagHitchFrames} {rel} maxMissStreak={_diagMaxMissStreak} missClear={_platformMissFramesToClear} maxCallsPerFrame={_diagMaxCallsPerFrame} objh={GetHashCode()}");
                }
                _diagGroundedFlips = 0; _diagFallEntries = 0; _diagMaxCarryY = 0f; _diagMaxCarryXZ = 0f;
                _diagFrames = 0f; _diagFpsAccum = 0f; _diagMaxDt = 0f; _diagHitchFrames = 0;
                _diagMaxMissStreak = 0; _diagMaxCallsPerFrame = 0;
                _diagNextLogTime = Time.unscaledTime + 1f;
            }
        }

        // ==================== MOVING-PLATFORM CARRY ====================
        // См. docs/NPC_others_peacfull/npc_ship/09_MOVING_PLATFORM_CHARACTER_PHYSICS.md
        // CharacterController не наследует движение платформы под ногами. NPC-корабли
        // двигаются прямой записью rb.linearVelocity/MoveRotation в NavTick, поэтому
        // палуба уезжает из-под ног. Считаем на owner-клиенте по ДЕЛЬТЕ transform платформы
        // (её velocity на клиенте недоступен из-за server-auth NetworkTransform).
        //
        // FIX (2026-07): микротряска персонажа при standing.
        //   DetectGroundPlatform() теперь фильтрует спящие/стационарные Rigidbody —
        //   статичная геометрия больше не считается «платформой».
        //   ApplyPlatformCarry() игнорирует sub-0.5mm дельты как floating-point шум.
        //   См. INVESTIGATION_CHARACTER_MICRO_JITTER.md (этот же коммит).

        /// <summary>
        /// Probe вниз по _platformMask. Возвращает Transform платформы, если под
        /// ногами коллайдер с Rigidbody. Спящие НЕ отфильтровываем (T-PAROM-17):
        /// телепортируемая кинематика (паром) спит прямо в движении, и сон не
        /// лечится ни sleepThreshold=0, ни WakeUp каждый кадр (доказано логами
        /// паром_3/10/11) — гейт по сну рвал carry фликером. Худший случай без
        /// гейта: статичный объект с RB станет «платформой» с нулевой дельтой
        /// (carry прибавит ноль — безвредно). Статичная геометрия БЕЗ Rigidbody
        /// по-прежнему не платформа (T-JITTER01 в силе).
        /// </summary>
        private Transform DetectGroundPlatform()
        {
            if (_controller == null) return null;

            Vector3 origin = transform.position + _controller.center;
            float radius = _platformProbeRadius > 0f ? _platformProbeRadius : _controller.radius;
            float castDist = (_controller.height * 0.5f) + _platformProbeDistance;

            if (Physics.SphereCast(origin, radius, Vector3.down, out RaycastHit hit,
                    castDist, _platformMask, QueryTriggerInteraction.Ignore))
            {
                var rb = hit.collider.attachedRigidbody;
                if (rb == null)
                    return null; // Статичная геометрия без Rigidbody — не платформа.

                // T-PAROM-17: IsSleeping-гейт УБРАН (см. summary). Шум гасится
                // ниже через _platformMinDelta + кэп T-PAROM-14/16.
                return rb.transform;
            }
            return null;
        }

        /// <summary>
        /// T-PAROM-21: привязать carry к платформе после внешнего телепорта
        /// (restore на кабинку). Кэш на текущую позицию — иначе первый кадр
        /// даст догоняющую дельту (рывок). Зеркалит re-init ветку carry.
        /// </summary>
        public void BindRiddenPlatform(Transform platform)
        {
            _currentPlatform = platform;
            if (platform != null)
            {
                _platformLastPos = platform.position;
                _platformLastRot = platform.rotation;
            }
            _platformMissFrames = 0;
            _platformDelta = Vector3.zero;
            _platformRemainderY = 0f;
            _onPlatform = platform != null;
        }

        /// <summary>
        /// Переносит персонажа вместе с движущейся платформой под ногами: позиция + yaw
        /// (курсовой поворот вокруг мировой оси Y). Pitch/roll платформы игнорируются.
        /// Owner-only, пеший режим. Вызывается в начале ProcessMovement.
        /// </summary>
        private void ApplyPlatformCarry()
        {
            using var _ = s_PerfPlatformCarry.Auto();
            // T-DIAG-FERRY Фаза 1e: счётчик вызовов за кадр (временно).
            if (_diagLastFrame == Time.frameCount)
            {
                _diagCallsThisFrame++;
                if (_diagCallsThisFrame > _diagMaxCallsPerFrame) _diagMaxCallsPerFrame = _diagCallsThisFrame;
                if (_diagCallsThisFrame == 2 && !_diagMultiLogged)
                {
                    _diagMultiLogged = true;
                    Debug.LogWarning($"[DIAG-FERRY] MULTI-CALL frame={Time.frameCount} obj={name} h={GetHashCode()} owner={OwnerClientId} spawned={IsSpawned}\n{System.Environment.StackTrace}");
                }
            }
            else
            {
                _diagLastFrame = Time.frameCount;
                _diagCallsThisFrame = 1;
            }

            _platformDelta = Vector3.zero;
            _onPlatform = false;

            if (!_platformCarryEnabled) return;
            if (_controller == null || !_controller.enabled) return;

            if (_platformMask == 0)
            {
                if (!_platformMaskWarned)
                {
                    Debug.LogWarning($"[NetworkPlayer:{OwnerClientId}] _platformMask пуст — moving-platform carry не работает. Назначь слои палуб/платформ в инспекторе.");
                    _platformMaskWarned = true;
                }
                return;
            }

            Transform platform = DetectGroundPlatform();

            if (platform == null)
            {
                _platformMissFrames++;
                // T-DIAG-FERRY Фаза 1d: длина серий промахов (поведение не меняем).
                _diagCurMissStreak++;
                if (_diagCurMissStreak > _diagMaxMissStreak) _diagMaxMissStreak = _diagCurMissStreak;
                if (_platformMissFrames >= _platformMissFramesToClear && _currentPlatform != null)
                {
                    Debug.Log($"[NetworkPlayer:{OwnerClientId}] left moving platform '{_currentPlatform.name}'");
                    _currentPlatform = null;
                    _platformRemainderY = 0f; // T-PAROM-14: сошли — долг сгорает.
                }
                return;
            }

            _platformMissFrames = 0;
            _diagCurMissStreak = 0;
            _onPlatform = true;

            // Смена/первичная привязка платформы — инициализируем кэш без рывка.
            if (platform != _currentPlatform)
            {
                _currentPlatform = platform;
                _platformLastPos = platform.position;
                _platformLastRot = platform.rotation;
                _platformRemainderY = 0f; // T-PAROM-14: новая опора — старый долг невезём.
                Debug.Log($"[NetworkPlayer:{OwnerClientId}] entered moving platform '{platform.name}'");
                return;
            }

            // Δ позиции палубы (включая вертикаль — держит на палубе при взлёте/снижении).
            // T-PAROM-14: подмешиваем непогашенный остаток ДО фильтра шума.
            Vector3 deltaPos = platform.position - _platformLastPos;
            deltaPos.y += _platformRemainderY;
            _platformRemainderY = 0f;

            // Фильтр шума: дельты меньше порога — floating-point jitter,
            // не должны толкать персонажа. Кеш позиции всё равно обновляем,
            // чтобы шум не накапливался.
            if (deltaPos.sqrMagnitude < _platformMinDelta * _platformMinDelta)
            {
                _platformLastPos = platform.position;
                _platformLastRot = platform.rotation;
                return;
            }

            // Δ yaw вокруг мировой оси Y (pitch/roll платформы НЕ переносим).
            if (_carryYaw)
            {
                float deltaYaw = Mathf.DeltaAngle(_platformLastRot.eulerAngles.y, platform.rotation.eulerAngles.y);
                if (Mathf.Abs(deltaYaw) > 0.0001f)
                {
                    // Орбитальное смещение вокруг оси платформы, чтобы при повороте не сносило вбок.
                    Vector3 offset = transform.position - platform.position;
                    offset.y = 0f;
                    Vector3 rotatedOffset = Quaternion.AngleAxis(deltaYaw, Vector3.up) * offset;
                    deltaPos += rotatedOffset - offset;
                    // Доворот самого персонажа за палубой.
                    transform.rotation = Quaternion.AngleAxis(deltaYaw, Vector3.up) * transform.rotation;
                }
            }

            // НЕ двигаем контроллер здесь — дельта уходит в ЕДИНЫЙ Move в ProcessMovement
            // (два отдельных Move за кадр заставляли isGrounded мигать → «подпрыгивание").
            //
            // T-PAROM-14/16: кэп вертикали + остаток. Замеры паром_2…10: одиночные
            // кадровые дельты до 190–330 мм при гладком потолке ~45–80 мм
            // (тики, хитчи, догонялки stale-кэша) — источник рывков, причина
            // статикой не изолирована. Кэп режет поп, остаток догоняет плавно
            // за следующие кадры.
            // АСИММЕТРИЯ (16): вверх режем жёстко (рывок вверх = в воздух,
            // контакт рвётся), вниз мягко (рывок вниз только прижимает, а лаг
            // остатка на спуске даёт зазор и флики — хуже попа). Только Y:
            // горизонталь не трогаем (быстрые корабли!). 0 = выкл.
            if (deltaPos.y > 0f && _platformMaxStepUp > 0f && deltaPos.y > _platformMaxStepUp)
            {
                _platformRemainderY += deltaPos.y - _platformMaxStepUp;
                deltaPos.y = _platformMaxStepUp;
            }
            else if (deltaPos.y < 0f && _platformMaxStepDown > 0f && -deltaPos.y > _platformMaxStepDown)
            {
                _platformRemainderY += deltaPos.y + _platformMaxStepDown;
                deltaPos.y = -_platformMaxStepDown;
            }
            _platformDelta = deltaPos;
            if (GlobalMotionRuntimeEvidenceProbe.IsActive)
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("movement", "PlatformCarry", $"platform={platform.name} delta={deltaPos} yaw={_carryYaw}");

            _platformLastPos = platform.position;
            _platformLastRot = platform.rotation;
        }

        /// <summary>
        /// Снос персонажа глобальным ветром (WindManager). Owner-only, только пеший режим.
        /// Горизонтальный дрейф через CharacterController.Move. Множители в инспекторе:
        /// _windDriftScale (на игроке) × WindManager.CharacterWindMultiplier (глобально).
        /// </summary>
        /// <summary>
        /// Горизонтальная скорость сноса персонажа глобальным ветром (WindManager), м/с.
        /// Возвращается как вектор скорости и складывается с гравитацией в ЕДИНЫЙ
        /// CharacterController.Move в ProcessMovement — это убирает «подпрыгивание» от
        /// отдельного горизонтального Move (контроллер остаётся прижат к земле
        /// keep-grounded -2 по Y). Owner-only (ProcessMovement вызывается только у owner в пешем режиме).
        /// Множители: _windDriftScale (игрок) × WindManager.CharacterWindMultiplier (глобально).
        /// </summary>
        /// <summary>
        /// Целевая горизонтальная скорость сноса ветром (WindManager), м/с — ДО сглаживания.
        /// Сглаживается в ProcessMovement через SmoothDamp (инерция порывов), затем применяется
        /// только в воздухе или при движении (стоящего на земле не сносит).
        /// Множители: _windDriftScale (игрок) × WindManager.CharacterWindMultiplier (глобально).
        /// </summary>
        private Vector3 GetGlobalWindTargetVelocity()
        {
            using var _ = s_PerfWind.Auto();
            if (!_globalWindEnabled) return Vector3.zero;
            var wind = ProjectC.Core.WindManager.Instance;
            if (wind == null) return Vector3.zero;

            Vector3 dir = wind.CurrentWindDirection;
            dir.y = 0f;  // только горизонтальный снос
            if (dir.sqrMagnitude < 0.0001f) return Vector3.zero;
            dir.Normalize();

            float driftSpeed = wind.CurrentWindSpeed * _windDriftScale * wind.CharacterWindMultiplier;
            if (driftSpeed <= 0.001f) return Vector3.zero;

            return dir * driftSpeed;
        }

        /// <summary>
        /// Множитель скорости пешего передвижения от эффективной Ловкости (DEX).
        /// Базовая DEX = 10 (tier 0) → 1.0x. Каждые +5 ед. DEX (+1 тир) дают +2% к скорости (макс. +30%).
        /// </summary>
        public float GetDexterityMoveSpeedMultiplier()
        {
            float effDex = 10f;
            var st = ProjectC.Stats.StatsClientState.Instance;
            if (st != null && st.CurrentStats.HasValue)
                effDex = Mathf.Max(10f, st.CurrentStats.Value.effectiveDexterity);
            else if (IsServer && ProjectC.Stats.StatsServer.Instance != null)
                effDex = Mathf.Max(10f, ProjectC.Stats.StatsServer.Instance.GetEffectiveStat(OwnerClientId, ProjectC.Stats.StatType.Dexterity));

            float bonus = Mathf.Clamp((effDex - 10f) * 0.004f, 0f, 0.30f);
            // T-COMP03: «Скорость бега» активных компаньонов. На сервере — из реестра,
            // на клиенте — из snapshot DTO (одинаковые правила агрегата).
            float companionMult = IsServer
                ? ProjectC.Companions.CompanionBonusService.GetPlayerBonuses(OwnerClientId).MoveSpeedMult
                : ProjectC.Companions.CompanionClientBonuses.Current.MoveSpeedMult;
            return (1f + bonus) * companionMult;
        }

        /// <summary>
        /// Множитель высоты прыжка от эффективной Ловкости (DEX): до +15% на высоких тирах.
        /// </summary>
        private float GetDexterityJumpMultiplier()
        {
            float effDex = 10f;
            var st = ProjectC.Stats.StatsClientState.Instance;
            if (st != null && st.CurrentStats.HasValue)
                effDex = Mathf.Max(10f, st.CurrentStats.Value.effectiveDexterity);

            float bonus = Mathf.Clamp((effDex - 10f) * 0.002f, 0f, 0.15f);
            return 1f + bonus;
        }


        // ==================== КОРАБЛЬ ====================

        /// <summary>
        /// Синхронизация переключения режима всем клиентам
        /// </summary>
        [Rpc(SendTo.Everyone)]
        public void SubmitSwitchModeRpc(RpcParams rpcParams = default)
        {
            // Defense-in-depth (T-KEY-06): если это посадка И сервер знает, что у клиента
            // нет ключа — молча отказываем (визуально ничего не происходит). Клиент уже должен был
            // отказать через MetaRequirementClientState.RequestCanUse, но если он пропустил
            // проверку (чит/баг) — сервер не пустит.
            if (!_inShip) // посадка
            {
                ulong serverClientId = rpcParams.Receive.SenderClientId;
                var nearestShip = FindNearestShip();
                if (nearestShip != null)
                {
                    // T-KEY-06: direct call to MetaRequirementRegistry (ownership-priority for ships).
                    // ShipKeyServer.CanPlayerBoard DEPRECATED.
                    bool allowed = MetaRequirementRegistry.Instance != null
                        && MetaRequirementRegistry.Instance.CanPlayerUse(serverClientId, nearestShip.NetworkObjectId);
                    if (!allowed)
                    {
                        Debug.LogWarning($"[NetworkPlayer] SubmitSwitchModeRpc BLOCKED on server: " +
                                         $"client={serverClientId} ship={nearestShip.NetworkObjectId} (MetaRequirement denied)");
                        return;
                    }
                }

            }
            if (_inShip)
            {
                // Выход из корабля
                if (_currentShip == null) return;

                // ENGINE-STATE: выход разрешён всегда, независимо от скорости.
                // Двигатель остаётся в текущем состоянии (вкл/выкл).

                // T-SHIPDECK-03: выход НЕ телепортирует. Игрок всю поездку стоял
                // в точке у штурвала и уже едет координатами корабля (parent к
                // ShipRoot). Снимаем родителя с сохранением мировой позы — это и
                // есть «та же точка на палубе». GetExitPosition (корень +1.5 м)
                // для крупных судов не палуба вообще, поэтому не используем.
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("player", "ShipExit.keepPose",
                    $"position={transform.position} ship={_currentShip.name}");
                transform.SetParent(null, true);
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("player", "ShipExit.detached",
                    $"position={transform.position}");

                // Сброс накопленного в кресле состояния движения: иначе кадр
                // выхода может унаследовать старую скорость/ввод из до-посадки.
                ResetVelocity();
                ClearCoordinateInput();

                // Включаем управление — игрок снова может ходить
                _controller.enabled = true;

                // Включаем скиллы обратно
                var skillInput = GetComponent<ProjectC.Skills.SkillInputService>();
                if (skillInput != null) skillInput.enabled = true;

                // Отключаем ShipInputReader чтобы клавиатура не влияла на визуалы корабля
                ShipInputReader inputReader = _currentShip.GetComponent<ShipInputReader>();
                if (inputReader != null)
                    inputReader.enabled = false;

                // Палуба под ногами — та же, что несла игрока под родителем.
                // Привязка carry сразу (без кадра на probe) не даёт кораблю
                // уйти из-под ног, если двигатель выключен и судно не frozen.
                BindRiddenPlatform(_currentShip.ShipRoot);

                // Снимаем пилота (себя)
                _currentShip.RemovePilot(OwnerClientId);
                _lastShip = _currentShip; // T-PLAYER-PERSIST: запомнить перед обнулением
                _currentShip = null;

                _inShip = false;

                // T-SHIPDECK-02: посадка парентит игрока к ShipRoot, и NGO зовёт
                // GlobalMotionReplicator.OnNetworkObjectParentChanged → StopServer():
                // global-поток игрока гаснет. В кресле это терпимо (гейт координат
                // обойдён через _inShip), но после выхода поток никто не включал:
                // CanSimulate=false → Update выходит ДО движения и F, ProcessMovement
                // тоже не считает даже гравитацию — игрок висит в точке выхода без
                // ввода до следующего ребейса. Явно поднимаем поток с текущей позы.
                if (IsServer && UsesGlobalCoordinates)
                    ReactivateGlobalMotionAfterExit();

                ApplyWalkingState();
            }
            else
            {
                // Посадка в ближайший корабль
                _nearestShip = FindNearestShip();
                if (_nearestShip == null) return;

                _currentShip = _nearestShip;
                _inShip = true;

                // COMPOSITE SHIP (Phase 1): игрок НЕ пропадает.
                // _controller отключается чтобы не мог ходить во время пилотирования.
                // SkillInputService отключается чтобы не мог использовать скиллы/атаки.
                // F (выход), T (диспетчер) и управление кораблём продолжают работать.
                // Renderer'ы остаются включены — игрок стоит в кресле/у штурвала.
                // В будущем — анимация сидения.
                _controller.enabled = false;
                var skillInput = GetComponent<ProjectC.Skills.SkillInputService>();
                if (skillInput != null) skillInput.enabled = false;

                // Moving-platform carry: сбрасываем опору, чтобы после выхода из корабля
                // не было скачка от устаревшей дельты платформы.
                _currentPlatform = null;
                _platformMissFrames = 0;
                _platformRemainderY = 0f; // T-PAROM-14

                // COMPOSITE SHIP (Phase 1): парентим игрока к корню корабля.
                // worldPositionStays=true — игрок сохраняет мировую позицию (своё место в кресле).
                // Без парентирования коллайдер игрока остаётся на месте, а корабль улетает →
                // физика «дергается» из-за оверлапа коллайдеров.
                transform.SetParent(_currentShip.ShipRoot, true);

                // Включаем ShipInputReader для управления кораблём
                ShipInputReader inputReader = _currentShip.GetComponent<ShipInputReader>();
                if (inputReader != null)
                    inputReader.enabled = true;

                // Добавляем себя как пилота (кооп)
                _currentShip.AddPilot(this);

                ApplyShipState();
            }
        }

        private ShipController FindNearestShip()
        {
            // REFACTORED: Use InteractableManager instead of FindObjectsByType
            // Zero allocations in hot path
            return InteractableManager.FindNearestShip(transform.position, boardDistance);
        }

        // ==================== T-UI10: CONTEXTUAL INTERACTION HINT ====================

        // T-PERF03: троттлинг observation-резолвера (см. вызов в Update).
        private const float INTERACTION_HINT_INTERVAL = 0.2f;
        private float _nextInteractionHintTime;

        // T-PERF09: постоянная атрибуция горячих секций без Deep Profile и строковых аллокаций.
        private static readonly ProfilerMarker s_PerfInputHeld = new("NetworkPlayer.Input.Held");
        private static readonly ProfilerMarker s_PerfInputJustPressed = new("NetworkPlayer.Input.JustPressed");
        private static readonly ProfilerMarker s_PerfInteractionHint = new("NetworkPlayer.InteractionHint");
        private static readonly ProfilerMarker s_PerfMetaInteraction = new("NetworkPlayer.Interact.MetaRequirement");
        private static readonly ProfilerMarker s_PerfRepairInteraction = new("NetworkPlayer.Interact.Repair");
        private static readonly ProfilerMarker s_PerfDoorInteraction = new("NetworkPlayer.Interact.Door");
        private static readonly ProfilerMarker s_PerfElevatorInteraction = new("NetworkPlayer.Interact.Elevator");
        private static readonly ProfilerMarker s_PerfNpcInteraction = new("NetworkPlayer.Interact.Npc");
        private static readonly ProfilerMarker s_PerfNpcTalkRequest = new("NetworkPlayer.Interact.Npc.TalkRequest");
        private static readonly ProfilerMarker s_PerfChunkTracker = new("NetworkPlayer.ChunkTracker");
        private static readonly ProfilerMarker s_PerfMovement = new("NetworkPlayer.Movement");
        private static readonly ProfilerMarker s_PerfPlatformCarry = new("NetworkPlayer.Movement.PlatformCarry");
        private static readonly ProfilerMarker s_PerfAnimator = new("NetworkPlayer.Movement.Animator");
        private static readonly ProfilerMarker s_PerfWind = new("NetworkPlayer.Movement.Wind");
        private static readonly ProfilerMarker s_PerfControllerMove = new("NetworkPlayer.Movement.ControllerMove");

        /// <summary>
        /// Вычисляет подсказку по тому же порядку F/E-flow, который уже используется в Update().
        /// Метод только наблюдает состояние сцены и не выбирает target для фактического действия.
        /// </summary>
        private void UpdateInteractionHint()
        {
            using var _ = s_PerfInteractionHint.Auto();
            PublishInteractionHint(ResolveInteractionHint());
        }

        private void PublishInteractionHint(InteractionHintKind kind)
        {
            var ui = ControlHintsUI.Instance;
            if (ui == null)
            {
                _lastPublishedInteractionHint = kind;
                _lastInteractionHintUI = null;
                return;
            }

            if (_lastInteractionHintUI == ui && _lastPublishedInteractionHint == kind)
                return;

            ui.SetInteractionHint(kind);
            _lastPublishedInteractionHint = kind;
            _lastInteractionHintUI = ui;
        }

        private InteractionHintKind ResolveInteractionHint()
        {
            if (_inShip) return InteractionHintKind.None;

            Vector3 position = GetEffectivePosition();

            // F flow: PickupItem / NpcLootPickup.
            var pickup = InteractableManager.FindNearestPickup(position, pickupRange);
            if (pickup != null && pickup.isActiveAndEnabled)
                return InteractionHintKind.Use;

            var npcLoot = InteractableManager.FindNearestNpcLoot(position, pickupRange);
            if (npcLoot != null && npcLoot.isActiveAndEnabled && npcLoot.IsSpawned)
                return InteractionHintKind.Use;

            // F flow: gathering → crafting → cargo console.
            var resourceNode = InteractableManager.FindNearestResourceNode(position, pickupRange);
            if (resourceNode != null && resourceNode.isActiveAndEnabled && resourceNode.IsSpawned)
                return InteractionHintKind.Use;

            var craftingStation = InteractableManager.FindNearestCraftingStation(position, pickupRange);
            if (craftingStation != null && craftingStation.isActiveAndEnabled && craftingStation.IsSpawned)
                return InteractionHintKind.Use;

            var cargoConsole = InteractableManager.FindNearestShipCargoConsole(position, pickupRange);
            if (cargoConsole != null && cargoConsole.isActiveAndEnabled && cargoConsole.Ship != null
                && cargoConsole.Ship.isActiveAndEnabled)
                return InteractionHintKind.Use;

            // T-MINE-GEN01: F flow — кабина шахтного лифта и панель вызова.
            if (MiningElevatorInteractor.HasNearby(position, Mathf.Max(pickupRange, boardDistance)))
                return InteractionHintKind.Use;

            // F flow: door → ship boarding. Door flow has no InteractableManager registration,
            // so it intentionally mirrors TryInteractNearestDoor() here.
            if (HasNearbyDoorForInteraction(position))
                return InteractionHintKind.Use;

            // T-VOX10: F flow портала шахты (зеркало TryInteractNearestMinePortal ниже по приоритету).
            if (MinePortalService.IsNearMinePortal(transform.position, MinePortalService.PortalInteractRange))
                return InteractionHintKind.Use;

            var nearestShip = FindNearestShip();
            if (nearestShip != null && nearestShip.isActiveAndEnabled)
                return InteractionHintKind.Use;

            // E flow: RepairManager is checked before NPC, matching Update() priority.
            var repairManager = InteractableManager.FindNearestRepairManager(position, pickupRange);
            if (repairManager != null && repairManager.gameObject.activeSelf)
                return InteractionHintKind.UseE;

            // E flow: NPC is checked before MarketZone, matching Update() priority.
            if (HasNearbyNpcForInteraction(position))
                return InteractionHintKind.Talk;

            // E flow: MarketZone uses the same trade-radius rule as MarketInteractor.
            if (HasNearbyMarketForInteraction(position))
                return InteractionHintKind.UseE;

            return InteractionHintKind.None;
        }

        private bool HasNearbyDoorForInteraction(Vector3 position)
        {
            // T-PERF06: реестр вместо FindObjectsByType<DoorController> — 2 800 дверей давали
            // массив 21.94 KB на каждый кадр (5 000 KB за сессию замера G).
            return InteractableManager.HasDoorInRange(position, doorInteractRange);
        }

        private bool HasNearbyNpcForInteraction(Vector3 position)
        {
            // T-PERF09: реестр вместо полного скана сцены на каждом resolver.
            return ProjectC.Quests.NpcController.FindNearest(position, out _) != null;
        }

        private bool HasNearbyMarketForInteraction(Vector3 position)
        {
            foreach (var pair in MarketZoneRegistry.All)
            {
                var zone = pair.Value;
                if (zone == null || !zone.isActiveAndEnabled || string.IsNullOrEmpty(zone.LocationId))
                    continue;

                float radius = zone.TradeRadius;
                if (radius > 0f && (zone.transform.position - position).sqrMagnitude <= radius * radius)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// T-SHIPDECK-02: восстановить global-поток игрока после выхода из корабля.
        /// Boarding глушит поток через NGO parent-change (StopServer), симметричного
        /// включения в FO не было — метод ReactivateFromCurrentPose существовал, но не
        /// вызывался ниоткуда. Снимает новый world-baseline с текущей позы (уже после
        /// SetParent(null)), затем роль снова Authority и CanSimulate открывает ввод.
        /// Только сервер: активация потока — server-side API.
        /// </summary>
        private void ReactivateGlobalMotionAfterExit()
        {
            var adapter = GetComponent<GlobalMotionPoseAdapter>();
            var nm = NetworkManager.Singleton;
            var world = nm != null ? nm.GetComponent<GlobalMotionWorld>() : null;
            if (adapter == null || world == null)
            {
                Debug.LogWarning("[NetworkPlayer] T-SHIPDECK-02: global motion world/adapter missing — поток после выхода не поднят", this);
                return;
            }

            // Правило-пропуск: WrapRules сам добавляет actor.ValidateCandidate, а null
            // валидатор ActivateServer отвергает для remote-owner (publisher != server).
            if (!world.ReactivateFromCurrentPose(adapter, GlobalMotionAuthority.Owner, _ => true))
                Debug.LogWarning("[NetworkPlayer] T-SHIPDECK-02: reactivate after exit refused — ввод останется мёртвым до следующего ребейса", this);
            else
                Debug.Log("[NetworkPlayer] T-SHIPDECK-02: global stream reactivated after ship exit", this);
        }

        private void ApplyWalkingState()
        {
            if (_myCamera != null)
            {
                _myCamera.SetTargetMode(transform, false);
            }
        }

        private void ApplyShipState()
        {
            if (_currentShip != null && _myCamera != null)
            {
                // COMPOSITE SHIP (Phase 1): камера следит за КОРНЕМ корабля, а не за ShipController
                // (ShipController уже на корне, но явно используем ShipRoot для ясности и для
                // будущей поддержки случая, когда ShipController не на корне).
                _myCamera.SetTargetMode(_currentShip.ShipRoot, true);
            }
        }

        // ==================== ПОДБОР ПРЕДМЕТОВ ====================

        // T-PERF68: покадровый опрос интеракта — 10 Гц (нажатие E/F форсит свежий поиск).
        private float _nextInteractScanAt;

        private void FindNearestInteractable(bool force = false)
        {
            if (!force && Time.unscaledTime < _nextInteractScanAt) return;
            _nextInteractScanAt = Time.unscaledTime + 0.1f;
            _nearestPickup = null;
            _nearestChest = null;
            _nearestNetworkChest = null;
            _nearestNpcLoot = null;

            // T-PERF09: реестр вместо FindObjectsByType<NetworkChestContainer> каждый кадр.
            _nearestNetworkChest = NetworkChestContainer.FindInRange(transform.position);
            if (_nearestNetworkChest != null) return;

            // Fallback: check old ChestContainer
            _nearestChest = InteractableManager.FindNearestChest(transform.position, float.MaxValue);
            
            // Then check pickups if no chest nearby
            if (_nearestChest == null)
            {
                _nearestPickup = InteractableManager.FindNearestPickup(transform.position, pickupRange);
            }

            // T-NPC-03: NpcLootPickup (lower priority than chest/pickup but still within range)
            _nearestNpcLoot = InteractableManager.FindNearestNpcLoot(transform.position, pickupRange);
        }

        // ==================== META REQUIREMENT (E-key для LockBox, дверей и т.д.) ====================

        /// <summary>Возвращает true если нашёл interactable с MetaRequirement и обработал E.
        /// Возвращает false если рядом ничего нет — тогда caller fallback на chest/pickup/market.</summary>
        private bool TryInteractNearestMetaRequirement()
        {
            if (_inShip) return false;
            using var marker = s_PerfMetaInteraction.Auto();

            var all = ProjectC.MetaRequirement.MetaRequirement.Spawned;
            ProjectC.MetaRequirement.MetaRequirement nearest = null;
            float minDist = float.MaxValue;
            Vector3 pos = GetEffectivePosition();
            float range = Mathf.Max(pickupRange, boardDistance); // reuse ranges
            foreach (var mr in all)
            {
                if (mr == null || !mr.IsSpawned || !mr.gameObject.activeInHierarchy) continue;
                // Пропускаем корабли (ShipController) — у них свой flow через F
                if (mr.GetComponent<ShipController>() != null) continue;
                float dist;
                var collider = mr.GetComponentInChildren<Collider>();
                if (collider != null)
                {
                    Vector3 closest = collider.bounds.ClosestPoint(pos);
                    dist = Vector3.Distance(pos, closest);
                }
                else
                {
                    dist = Vector3.Distance(pos, mr.transform.position);
                }
                if (dist < range && dist < minDist)
                {
                    minDist = dist;
                    nearest = mr;
                }
            }
            if (nearest == null) return false;

            // Защита от двойного E
            if (Time.unscaledTime - _lastCanUseRequestTime < CAN_USE_REQUEST_TIMEOUT
                && _pendingCanUseInteractableId == nearest.NetworkObjectId)
            {
                return true; // ещё ждём ответ — НЕ даём fallback-логике отработать
            }
            _lastCanUseRequestTime = Time.unscaledTime;
            _pendingCanUseInteractableId = nearest.NetworkObjectId;
            ProjectC.MetaRequirement.MetaRequirementClientState.Instance?.RequestCanUse(nearest.NetworkObjectId);
            return true;
        }

        // T-G05: Resource gathering. Find nearest ResourceNode, call MetaReq check,
        // и если tool OK → OnAccessAllowed → ResourceNode.OnMetaAccessAllowed → GatheringClientState.RequestStartGather.
        // Если tool нет — MetaReq сам покажет отказ (через MetaRequirementToast).
        // Возвращает true если найден ResourceNode (даже если MetaReq deny — toast всё равно покажется).
        private bool TryGatherNearestNode()
        {
            if (_inShip) return false;

            var gatherState = ProjectC.ResourceNode.GatheringClientState.Instance;
            if (gatherState != null && gatherState.IsGathering)
            {
                // Повторное нажатие F во время активной добычи аккуратно отменяет сбор
                gatherState.RequestCancelGather();
                return true;
            }

            var nearest = InteractableManager.FindNearestResourceNode(GetEffectivePosition(), pickupRange);
            if (nearest == null) return false;

            // Защита от двойного F (тот же паттерн что у MetaRequirement E-key handler).
            // _lastCanUseRequestTime / _pendingCanUseInteractableId — общие с TryInteractNearestMetaRequirement.
            if (Time.unscaledTime - _lastCanUseRequestTime < 0.5f
                && _pendingCanUseInteractableId == nearest.NetworkObjectId)
            {
                return true; // уже ждём ответ сервера на этот нод
            }
            _lastCanUseRequestTime = Time.unscaledTime;
            _pendingCanUseInteractableId = nearest.NetworkObjectId;

            // Если на узле есть активный MetaRequirement с предметами — проверяем через MetaRequirementClientState,
            // иначе сразу отправляем RequestStartGather (1 сетевой RTT вместо 2).
            if (nearest.RequiresMetaCheck())
            {
                ProjectC.MetaRequirement.MetaRequirementClientState.Instance?.RequestCanUse(nearest.NetworkObjectId);
            }
            else
            {
                gatherState?.RequestStartGather(nearest.NetworkObjectId);
            }
            return true;
        }

        // T-C04: Crafting station interaction. F → CraftingClientState.RequestSubscribe → RPC.
        // Snapshot вернётся в OnCraftingSnapshotReceived (T-C05) и откроет CraftingWindow (T-C06).
        private bool TryInteractNearestCraftingStation()
        {
            if (_inShip) return false;
            var nearest = InteractableManager.FindNearestCraftingStation(GetEffectivePosition(), pickupRange);
            if (nearest == null)
            {
                // Один раз в секунду лог чтобы не спамить
                if (ProjectLog.Verbose && Time.unscaledTime - _lastCanUseRequestTime > 1f) Debug.Log($"[NetworkPlayer] F-crafting: no station in range (range={pickupRange}, pos={GetEffectivePosition()})");
                return false;
            }
            Debug.Log($"[NetworkPlayer] F-crafting: found station {nearest.NetworkObjectId} '{nearest.DisplayName}' at {nearest.transform.position}");

            // Защита от двойного F на ту же станцию (race condition)
            if (Time.unscaledTime - _lastCanUseRequestTime < CAN_USE_REQUEST_TIMEOUT
                && _pendingCanUseInteractableId == nearest.NetworkObjectId)
            {
                return true;
            }
            _lastCanUseRequestTime = Time.unscaledTime;
            _pendingCanUseInteractableId = nearest.NetworkObjectId;

            // T-C06: открыть окно или переключить на новую станцию
            var wnd = ProjectC.Crafting.UI.CraftingWindow.Instance;
            if (wnd != null)
            {
                wnd.SwitchStation(nearest.NetworkObjectId, nearest.Config);
            }
            ProjectC.Crafting.CraftingStationAudio.Instance?.NotifyOpened(
                nearest.NetworkObjectId, nearest.Config, nearest.transform.position);
            ProjectC.Crafting.CraftingClientState.Instance?.RequestSubscribe(nearest.NetworkObjectId);
            return true;
        }

        // RepairManager: E-key → открыть окно ремонтного менеджера в доке.
        private bool TryInteractNearestRepairManager()
        {
            if (_inShip) return false;
            using var marker = s_PerfRepairInteraction.Auto();
            var nearest = InteractableManager.FindNearestRepairManager(GetEffectivePosition(), pickupRange);
            if (nearest == null) return false;

            Debug.Log($"[NetworkPlayer] E-repair: found RepairManager '{nearest.DisplayName}' at {nearest.transform.position}");
            nearest.Interact();
            return true;
        }

        // T-CARGO-UI-02: ShipCargoConsole interaction. F → запросить доступ по ключу,
        // окно открывается только после allowed от сервера (T-KEY-11, как кресло пилота).
        // Мутации трюма дополнительно закрыты серверным IsOwnerOfShip в ShipCargoServer.
        private bool TryInteractNearestShipCargoConsole()
        {
            if (_inShip) return false;
            var nearest = InteractableManager.FindNearestShipCargoConsole(GetEffectivePosition(), pickupRange);
            if (nearest == null) return false;

            var ship = nearest.Ship;
            if (ship == null)
            {
                Debug.LogWarning("[NetworkPlayer] ShipCargoConsole found but ShipController is null");
                return false;
            }

            Debug.Log($"[NetworkPlayer] F-cargo-console: found console on ship {ship.NetworkObjectId} '{ship.ShipDisplayName}'");

            // Защита от двойного F (как бординг: ждём ответ сервера).
            if (Time.unscaledTime - _lastCargoConsoleRequestTime < CAN_BOARD_REQUEST_TIMEOUT
                && _pendingCargoConsoleShipId == ship.NetworkObjectId)
            {
                return true;
            }
            _lastCargoConsoleRequestTime = Time.unscaledTime;
            _pendingCargoConsoleShipId = ship.NetworkObjectId;
            _pendingCargoConsoleShipName = ship.ShipDisplayName;

            // T-KEY-11: доступ по ключу через общий MetaRequirement-путь.
            // Deny → тост из MetaRequirementClientState, окно не открывается.
            if (ProjectC.MetaRequirement.MetaRequirementClientState.Instance != null)
            {
                ProjectC.MetaRequirement.MetaRequirementClientState.Instance.RequestCanUse(ship.NetworkObjectId);
            }
            else
            {
                Debug.LogWarning("[NetworkPlayer] MetaRequirementClientState.Instance==null. F-key cargo skipped.");
            }
            return true;
        }

        // COMPOSITE SHIP (Phase 3): Door interaction. F → найти ближайшую дверь → Toggle().
        private bool TryInteractNearestDoor()
        {
            if (_inShip) return false;
            using var marker = s_PerfDoorInteraction.Auto();

            var nearest = InteractableManager.FindNearestDoor(GetEffectivePosition(), doorInteractRange, out float minDist);
            if (nearest == null) return false;

            if (ProjectLog.Verbose) Debug.Log($"[NetworkPlayer:{OwnerClientId}] F → Door '{nearest.name}' (dist={minDist:F2}m)");
            nearest.Toggle();
            return true;
        }

        // T-MINE-GEN01: F → ближайшая кабина/панель вызова шахтного лифта.
        private bool TryInteractNearestMiningElevator()
        {
            if (_inShip) return false;
            using var marker = s_PerfElevatorInteraction.Auto();

            float range = Mathf.Max(pickupRange, boardDistance);
            return MiningElevatorInteractor.TryInteract(GetEffectivePosition(), range);
        }

        // T-VOX10: F → портал воксельной шахты. Направление (вход/выход) решает сервер по контексту.
        private bool TryInteractNearestMinePortal()
        {
            if (_inShip) return false;

            string pairId;
            if (!MinePortalService.TryGetNearestPortalPair(transform.position, MinePortalService.PortalInteractRange, out pairId))
                return false;

            // Защита от двойного F пока переход не завершён/не отклонён.
            if (Time.unscaledTime - _lastMinePortalRequestTime < MINE_PORTAL_REQUEST_TIMEOUT
                && _pendingMinePortalPairId == pairId)
                return true;

            _lastMinePortalRequestTime = Time.unscaledTime;
            _pendingMinePortalPairId = pairId;
            RequestMinePortalRpc(pairId);
            return true;
        }

        // T-Q11b: NPC dialog trigger. Find nearest NpcController, call RequestTalkToNpc.
        // Higher priority than market/chest. Skip если в корабле.
        private bool TryInteractNearestNpc()
        {
            if (_inShip) return false;
            using var marker = s_PerfNpcInteraction.Auto();
            var nearest = ProjectC.Quests.NpcController.FindNearest(GetEffectivePosition(), out float minDist);
            if (nearest == null || string.IsNullOrEmpty(nearest.NpcId)) return false;

            if (ProjectLog.Verbose) Debug.Log($"[NetworkPlayer:{OwnerClientId}] E → NPC '{nearest.NpcId}' (dist={minDist:F2}m)");
            // Forward to QuestServer (server validates + sends DialogStepDto back)
            using (s_PerfNpcTalkRequest.Auto())
                ProjectC.Quests.QuestServer.Instance?.RequestTalkToNpcRpc(nearest.NpcId, null);
            return true;
        }

        private void TryPickup()
        {
            if (_inShip) return;

            // NEW: NetworkChestContainer (priority)
            if (_nearestNetworkChest != null)
            {
                _nearestNetworkChest.TryOpen();
                _nearestNetworkChest = null;
                return;
            }

            // NOTE (cleanup Phase 9, 2026-06-05): старый ChestContainer путь УДАЛЁН.
            // v2 chest = NetworkChestContainer (выше). Legacy ChestContainer.cs оставлен
            // только для ChunkNetworkSpawner (старый API), но TryPickup() не должен к нему
            // обращаться — chest теперь выдаёт loot через NetworkChestContainer.TryOpen →
            // server RPC → InventoryServer.AddItem.

            // PickupItem
            if (_nearestPickup != null)
            {
                // v2 путь: PickupItem.Collect() шлёт RequestPickup через InventoryClientState.
                // Подтверждение через OnInventoryResult → HandlePickupResult деактивирует GO.
                _nearestPickup.Collect();

                // Серверная RPC — скрыть предмет у ВСЕХ
                HidePickupRpc(_nearestPickup.transform.position);
                _nearestPickup = null;
                return;
            }

            // T-NPC-03: NPC loot (credits pickup).
            // Если рядом нет chest и нет PickupItem — пробуем NpcLoot.
            if (_nearestNpcLoot != null)
            {
                // Server-side collection: call NpcLootPickup.Collect(clientId).
                if (IsServer)
                {
                    _nearestNpcLoot.Collect(OwnerClientId);
                }
                else
                {
                    // Клиент отправляет RPC серверу.
                    CollectNpcLootServerRpc(_nearestNpcLoot.NetworkObjectId);
                }
                _nearestNpcLoot = null;
            }
        }

        [Rpc(SendTo.Everyone)]
        private void HidePickupRpc(Vector3 targetPos, RpcParams rpcParams = default)
        {
            var pickups = FindObjectsByType<PickupItem>(FindObjectsInactive.Include);
            foreach (var pickup in pickups)
            {
                if (!pickup.gameObject.activeSelf) continue;
                float dist = Vector3.Distance(targetPos, pickup.transform.position);
                if (dist < 3f)
                {
                    pickup.gameObject.SetActive(false);
                    return;
                }
            }
        }

        // T-NPC-03: client → server RPC для сбора NpcLootPickup credits.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void CollectNpcLootServerRpc(ulong lootNetId, RpcParams rpcParams = default)
        {
            // Найти NpcLootPickup по NetworkObjectId.
            var loot = FindObjectsByType<ProjectC.AI.NpcLootPickup>();
            foreach (var l in loot)
            {
                if (l.NetworkObjectId == lootNetId && l.IsSpawned)
                {
                    ulong clientId = rpcParams.Receive.SenderClientId;
                    l.Collect(clientId);
                    return;
                }
            }
            Debug.LogWarning($"[NetworkPlayer] CollectNpcLootServerRpc: loot {lootNetId} not found.");
        }

        [Rpc(SendTo.Everyone)]
        private void OpenChestRpc(Vector3 targetPos, RpcParams rpcParams = default)
        {
            var chests = FindObjectsByType<ChestContainer>(FindObjectsInactive.Include);
            foreach (var chest in chests)
            {
                if (!chest.gameObject.activeSelf) continue;
                float dist = Vector3.Distance(targetPos, chest.transform.position);
                if (dist < chest.openRadius * 1.5f)
                {
                    chest.Open();
                    if (chest.autoDestroy)
                        chest.gameObject.SetActive(false);
                    return;
                }
            }
        }

        public bool HasNearbyInteractable() => !_inShip && (_nearestPickup != null || _nearestChest != null);
        public string GetNearbyInteractableName()
        {
            if (_inShip) return "";
            if (_nearestChest != null) return "Сундук";
            if (_nearestPickup != null && _nearestPickup.itemData != null) return _nearestPickup.itemData.itemName;
            return "";
        }
        public bool IsNearbyChest() => !_inShip && _nearestChest != null;

        /// <summary>
        /// Вызывается сервером для коррекции позиции клиента при рассинхронизации.
        /// 
        /// ВЫКЛЮЧЕНО: Клиентская коррекция вызывает артефакты при работе с FloatingOriginMP.
        /// При сдвиге мира серверная позиция уже устаревает, и коррекция только мешает.
        /// 
        /// TODO: Если нужна коррекция — реализовать через WorldAware систему.
        /// </summary>
        [Rpc(SendTo.Owner)]
        public void ApplyServerPositionRpc(Vector3 serverPosition, RpcParams rpcParams = default)
        {
            // ОТКЛЮЧЕНО: Полностью игнорируем серверную коррекцию позиции
            // Это решает проблему артефактов при работе с FloatingOriginMP
            // Debug.Log($"[NetworkPlayer] ApplyServerPositionRpc: игнорируем (серверная позиция={serverPosition})");
        }

        // ==================== LEGACY TRADE/CONTRACT RPC REMOVED (C1-cleanup 2026-06-05) ====================
        // C1-cleanup: удалены 9 legacy RPC:
        //   - Trade: TradeBuyServerRpc, TradeSellServerRpc, TradeResultClientRpc
        //   - Contracts: ContractRequestServerRpc, ContractAcceptServerRpc, ContractCompleteServerRpc,
        //                ContractFailServerRpc, ContractListClientRpc, ContractResultClientRpc
        // Все они проксировали в v1 TradeMarketServer / ContractSystem / ContractBoardUI,
        // которые удалены в C1. v2-цепочка идёт через:
        //   - MarketServer.RequestBuyRpc / RequestSellRpc / RequestLoadToShipRpc / RequestUnloadFromShipRpc
        //     + NetworkPlayer.ReceiveMarketSnapshotTargetRpc / ReceiveTradeResultTargetRpc
        //   - ContractServer.RequestListRpc / RequestAcceptRpc / RequestCompleteRpc / RequestFailRpc
        //     + NetworkPlayer.ReceiveContractSnapshotTargetRpc / ReceiveContractResultTargetRpc
        // (см. docs/dev/C1_CLEANUP_PLAN_2026-06-05.md и MARKETS_V2_AUDIT_2026-06-05.md §2.1 C4/C5)

        public new bool IsLocalPlayer => IsOwner;
        public ulong GetOwnerId() => OwnerClientId;

        // ==================== TELEPORT RPC (Phase 2) ====================

        /// <summary>
        /// Телепортировать игрока — вызывается с клиента (любой клиент может телепортировать)
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void TeleportServerRpc(Vector3 position)
        {
            TeleportToPosition(position);
        }

        // ==================== T-P05: JUMP RPC (Character Progression) ====================
        // Server-не знает о прыжках (spaceKey.wasPressedThisFrame читается только на owner).
        // Owner→server RPC: нотифицируем сервер о прыжке → publish PlayerJumpedEvent →
        // StatsServer.OnJumped → ApplyXp(JumpXp) → DEX.

        /// <summary>
        /// Owner→server notification: "я только что прыгнул". Вызывается из Update() на
        /// owner client когда _jumpPressed=true. Публикует PlayerJumpedEvent, StatsServer
        /// подписан и начисляет DEX XP.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void SubmitJumpRpc(RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            ProjectC.Core.WorldEventBus.Publish(new ProjectC.Core.PlayerJumpedEvent
            {
                PlayerId = clientId,
                TimestampUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            });
        }

        /// <summary>
        /// Телепортировать всех на позицию — вызывается с сервера
        /// </summary>
        [Rpc(SendTo.Everyone)]
        public void TeleportAllClientRpc(Vector3 position, RpcParams rpcParams = default)
        {
            if (RejectLegacyCoordinateWrite(nameof(TeleportAllClientRpc))) return;
            // Для non-owned объектов просто устанавливаем позицию
            if (!IsOwner)
            {
                _controller.enabled = false;
                transform.position = position;
                _controller.enabled = true;
            }
        }

        /// <summary>
        /// Телепортировать на позицию (серверная логика)
        /// </summary>
        public void TeleportToPosition(Vector3 position)
        {
            if (RejectLegacyCoordinateWrite(nameof(TeleportToPosition))) return;
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("player", "LegacyTeleport.begin", $"position={transform.position} target={position} isOwner={IsOwner} isServer={IsServer} isClient={IsClient}");
            Debug.Log($"[NetworkPlayer] Teleport to {position}");

            // Отключаем CharacterController чтобы избежать коллизий
            _controller.enabled = false;
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("player", "LegacyTeleport.beforePositionWrite", $"target={position} controllerEnabled={_controller.enabled}");
            transform.position = position;
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("player", "LegacyTeleport.afterPositionWrite", $"position={transform.position}");
            _controller.enabled = true;

            // Сбрасываем velocity
            _velocity = Vector3.zero;

            // Сбрасываем серверную позицию для коррекции
            _serverPosition = position;
            _hasServerPosition = true;

            // Оповещаем всех клиентов
            TeleportAllClientRpc(position);

            // Immediately reset _hasServerPosition to prevent position correction
            // from dragging player back to old position during scene transitions
            _hasServerPosition = false;
        }

        /// <summary>
        /// Телепортировать локального игрока (вызов с владельца)
        /// </summary>
        private bool RejectLegacyCoordinateWrite(string operation)
        {
            if (!UsesGlobalCoordinates) return false;
            Debug.LogWarning($"[T-FO04D] {operation} blocked for global-coordinate actor: use a server-issued global baseline, not a legacy Vector3 teleport.", this);
            return true;
        }

        public void TeleportLocal(Vector3 position)
        {
            if (RejectLegacyCoordinateWrite(nameof(TeleportLocal))) return;
            if (IsOwner)
            {
                TeleportServerRpc(position);
            }
        }

        // ==================== TRADE V2 RPC TARGETS ====================
        // MarketServer (server-only singleton) вызывает эти методы НА конкретном
        // NetworkPlayer, чтобы доставить snapshot / trade result именно этому
        // клиенту. NGO 2.x нативно поддерживает SendTo.Owner — нужно лишь
        // вызвать метод на player-owned NetworkObject с сервера.

        [Rpc(SendTo.Owner)]
        public void ReceiveMarketSnapshotTargetRpc(MarketSnapshotDto snapshot, RpcParams rpcParams = default)
        {
            Debug.Log($"[NetworkPlayer:{OwnerClientId}] ReceiveMarketSnapshotTargetRpc: loc={snapshot.locationId} items={(snapshot.items?.Length ?? 0)}");
            ProjectC.Trade.Client.MarketClientState.Instance?.OnSnapshotReceived(snapshot);
        }

        [Rpc(SendTo.Owner)]
        public void ReceiveTradeResultTargetRpc(TradeResultDto result, RpcParams rpcParams = default)
        {
            ProjectC.Trade.Client.MarketClientState.Instance?.OnTradeResultReceived(result);
        }

        /// <summary>
        /// Клиентский вызов — попросить сервер установить множитель времени рынка.
        /// </summary>
        public void RequestSetMarketTimeMultiplier(float multiplier)
        {
            if (MarketServer.Instance != null)
            {
                MarketServer.Instance.RequestSetTimeMultiplierRpc(multiplier);
            }
        }

        // ==================== CONTRACT V2 RPC TARGETS ====================
        // ContractServer (server-only singleton) вызывает эти методы НА конкретном
        // NetworkPlayer, чтобы доставить snapshot / result именно этому клиенту.
        // Аналог ReceiveMarketSnapshotTargetRpc / ReceiveTradeResultTargetRpc.
        // Добавлено в C2-этапе миграции контрактов на v2-архитектуру.
        // Legacy RPC ContractListClientRpc / ContractResultClientRpc (lines 788, 804)
        // продолжают работать параллельно для регресса v1-подсистемы; удаляются в C5.

        [Rpc(SendTo.Owner)]
        public void ReceiveContractSnapshotTargetRpc(ProjectC.Trade.Dto.ContractSnapshotDto snapshot, RpcParams rpcParams = default)
        {
            ProjectC.Trade.Client.ContractClientState.Instance?.OnSnapshotReceived(snapshot);
        }

        [Rpc(SendTo.Owner)]
        public void ReceiveContractResultTargetRpc(ProjectC.Trade.Dto.ContractResultDto result, RpcParams rpcParams = default)
        {
            ProjectC.Trade.Client.ContractClientState.Instance?.OnTradeResultReceived(result);
        }

        // ==================== INVENTORY V2 RPC TARGETS ====================
        // Phase 1 (INVENTORY_V2_REFACTOR.md): InventoryServer (server-only singleton) вызывает
        // эти методы НА конкретном NetworkPlayer, чтобы доставить inventory snapshot / result
        // именно этому клиенту. Аналог ReceiveContract*TargetRpc выше.
        //
        // Legacy RPC: НЕТ. Старая NetworkInventory (Assets/_Project/Scripts/Core/NetworkInventory.cs)
        // использовала NetworkVariable<InventoryData> для авто-синхронизации ВСЕМ клиентам —
        // новый дизайн шлёт snapshot ТОЛЬКО Owner'у (security: не светим чужие инвентари).

        [Rpc(SendTo.Owner)]
        public void ReceiveInventorySnapshotTargetRpc(ProjectC.Items.Dto.InventorySnapshotDto snapshot, RpcParams rpcParams = default)
        {
            ProjectC.Items.Client.InventoryClientState.Instance?.OnSnapshotReceived(snapshot);
        }

        [Rpc(SendTo.Owner)]
        public void ReceiveInventoryResultTargetRpc(ProjectC.Items.Dto.InventoryResultDto result, RpcParams rpcParams = default)
        {
            ProjectC.Items.Client.InventoryClientState.Instance?.OnResultReceived(result);
        }

        // ==================== META REQUIREMENT RPCs (Target, Owner) ====================
        // Доставка ответа от MetaRequirementRegistry (после RequestCanUseRpc) и реестра требований.
        // Вызываются через netPlayer.ReceiveMetaRequirement*TargetRpc(...) из
        // ProjectC.MetaRequirement.MetaRequirementRegistry.

        [Rpc(SendTo.Owner)]
        public void ReceiveMetaRequirementResponseTargetRpc(ulong interactableNetworkObjectId, bool allowed, string reason, RpcParams rpcParams = default)
        {
            // Сбрасываем race-protection. Клиентский OnUseAllowed (например, LockBox-анимация)
            // дёргается изнутри MetaRequirementClientState.OnCanUseResponse.
            _lastCanUseRequestTime = -10f;
            _pendingCanUseInteractableId = ulong.MaxValue;
            ProjectC.MetaRequirement.MetaRequirementClientState.Instance?.OnCanUseResponse(interactableNetworkObjectId, allowed, reason);

            // T-KEY-07: если ответ на F-key ship boarding (allowed) — садим в корабль.
            // _pendingCanBoardShipId устанавливается в Update() при нажатии F.
            if (allowed && _pendingCanBoardShipId == interactableNetworkObjectId)
            {
                _pendingCanBoardShipId = ulong.MaxValue;
                _lastCanBoardRequestTime = -10f;
                Debug.Log($"[NetworkPlayer] MetaRequirement allowed for ship (netId={interactableNetworkObjectId}). Calling SubmitSwitchModeRpc.");
                SubmitSwitchModeRpc();
            }

            // T-KEY-11: если ответ на F-key грузовой консоли (allowed) — открываем окно.
            // Deny уже показан тостом внутри MetaRequirementClientState.OnCanUseResponse.
            if (allowed && _pendingCargoConsoleShipId == interactableNetworkObjectId)
            {
                ulong shipNetId = _pendingCargoConsoleShipId;
                string shipName = _pendingCargoConsoleShipName;
                _pendingCargoConsoleShipId = ulong.MaxValue;
                _lastCargoConsoleRequestTime = -10f;
                _pendingCargoConsoleShipName = "";
                Debug.Log($"[NetworkPlayer] MetaRequirement allowed for cargo console (netId={shipNetId}). Opening window.");
                var wnd = ProjectC.Trade.Client.ShipCargoConsoleWindow.Instance;
                if (wnd != null)
                {
                    wnd.Show(shipNetId, shipName);
                }
                else
                {
                    Debug.LogWarning("[NetworkPlayer] ShipCargoConsoleWindow.Instance == null");
                }
            }
        }

        /// <summary>
        /// Bulk-push реестра требований с сервера на клиента. Параметр itemIdsArr —
        /// "jagged array" int[][], сериализуется NGO как массив массивов. Для
        /// совместимости с NGO 2.x: используем стандартный механизм сериализации
        /// (читаем/пишем длину + плоский массив).
        /// </summary>
        [Rpc(SendTo.Owner)]
        public void ReceiveMetaRequirementBindingsTargetRpc(
            ulong[] netIds,
            Unity.Collections.FixedString64Bytes[] displayNames,
            int[][] itemIdsArr,
            byte[] logics,
            int[] requiredCounts,
            bool[] consumeOnUses,
            RpcParams rpcParams = default)
        {
            ProjectC.MetaRequirement.MetaRequirementClientState.Instance?.OnRequirementsPushed(
                netIds, displayNames, itemIdsArr, logics, requiredCounts, consumeOnUses);
        }

        // ==================== QUEST V2 RPC TARGETS ====================
        // T-Q07: QuestServer (server-only singleton) вызывает эти методы НА конкретном
        // NetworkPlayer, чтобы доставить snapshot / result именно этому клиенту.
        // Pattern: ReceiveContractSnapshotTargetRpc / ReceiveContractResultTargetRpc (line 848/854).
        // Клиентский state: ProjectC.Quests.Client.QuestClientState.

        [Rpc(SendTo.Owner)]
        public void ReceiveQuestSnapshotTargetRpc(ProjectC.Quests.Dto.QuestSnapshotDto snapshot, RpcParams rpcParams = default)
        {
            ProjectC.Quests.Client.QuestClientState.Instance?.OnQuestSnapshotReceived(snapshot);
        }

        [Rpc(SendTo.Owner)]
        public void ReceiveReputationSnapshotTargetRpc(ProjectC.Quests.Dto.ReputationSnapshotDto snapshot, RpcParams rpcParams = default)
        {
            ProjectC.Reputation.ReputationClientState.Instance?.OnReputationSnapshotReceived(snapshot);
        }

        [Rpc(SendTo.Owner)]
        public void ReceiveNpcAttitudeSnapshotTargetRpc(ProjectC.Quests.Dto.NpcAttitudeSnapshotDto snapshot, RpcParams rpcParams = default)
        {
            ProjectC.Reputation.NpcAttitudeClientState.Instance?.OnNpcAttitudeSnapshotReceived(snapshot);
        }

        // T-KNFACT01: знания о заводах VEIL (сервер → клиент, как knownNpcIds выше).
        [Rpc(SendTo.Owner)]
        public void ReceiveFactoryKnowledgeTargetRpc(ProjectC.Quests.Dto.FactoryKnowledgeSnapshotDto snapshot, RpcParams rpcParams = default)
        {
            ProjectC.Knowledge.FactoryKnowledgeClientState.Instance?.OnFactoryKnowledgeSnapshotReceived(snapshot);
        }

        // T-G03: Gather result — server pushes tick updates to owner client.
        // GatheringClientState (T-G04) подпишется на это и поднимет events для UI.
        [Rpc(SendTo.Owner)]
        public void ReceiveGatherResultTargetRpc(ProjectC.ResourceNode.GatherResult result, RpcParams rpcParams = default)
        {
            ProjectC.ResourceNode.GatheringClientState.Instance?.OnGatherResultReceived(result);
        }

        // ==================== MINE PORTAL RPC (T-VOX10) ====================
        // Портал отдельной сцены шахты. RPC на существующем NetworkPlayer:
        // новый NetworkObject в каталогных сценах на старте = fail-closed гейт B.

        // Клиент -> сервер: запрос перехода (направление решает серверный контекст).
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestMinePortalRpc(string pairId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (clientId != OwnerClientId) return;
            MinePortalService.HandleRequest(this, pairId ?? "");
        }

        // Клиент -> сервер: локальная перепривязка готова (или провалена) — можно публиковать baseline.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void ArrivedMinePortalRpc(string pairId, bool enteredMine, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (clientId != OwnerClientId) return;
            MinePortalService.HandleArrived(this, pairId ?? "", enteredMine);
        }

        // Сервер -> владелец: команда портала (грузи сцену/перевяжись или отказ).
        [Rpc(SendTo.Owner)]
        public void ReceiveMinePortalCommandTargetRpc(string pairId, byte action, string reason, RpcParams rpcParams = default)
        {
            MinePortalService.Ensure(null, null)?.OnPortalCommand(pairId ?? "", (MinePortalAction)action, reason ?? "");
        }

        // Сервер -> конкретный клиент: визуально подгрузить сцену шахты (кто-то вошёл без вас).
        [Rpc(SendTo.SpecifiedInParams)]
        public void ReceiveMinePortalPreloadTargetRpc(string pairId, RpcParams rpcParams = default)
        {
            MinePortalService.Ensure(null, null)?.EnsureMineSceneLoadedVisual(pairId ?? "");
        }

        // T-P06: Stats snapshot — server pushes PlayerStats update to owner client.
        // StatsClientState (T-P04) примет snapshot и fire'ит OnStatsUpdated event.
        // CharacterWindow (T-P16) подпишется для отображения progress bars / tier class.
        [Rpc(SendTo.Owner)]
        public void ReceiveStatsSnapshotTargetRpc(ProjectC.Stats.Dto.StatsSnapshotDto snapshot, RpcParams rpcParams = default)
        {
            ProjectC.Stats.StatsClientState.Instance?.OnStatsSnapshotReceived(snapshot);
        }

        // T-P09: Equipment snapshot — server pushes EquipmentData update to owner client.
        // EquipmentClientState (T-P08 stub, T-P10 full) примет snapshot. T-P17 UI подпишется.
        [Rpc(SendTo.Owner)]
        public void ReceiveEquipmentSnapshotTargetRpc(ProjectC.Equipment.Dto.EquipmentSnapshotDto snapshot, RpcParams rpcParams = default)
        {
            ProjectC.Equipment.EquipmentClientState.Instance?.OnEquipmentSnapshotReceived(snapshot);
        }

        // T-P09: Equipment equip result (ack/deny of RequestEquip/RequestUnequip RPC).
        // EquipmentClientState (T-P08 stub) примет result. T-P17 UI покажет toast.
        [Rpc(SendTo.Owner)]
        public void ReceiveEquipResultTargetRpc(ProjectC.Equipment.Dto.EquipResultDto result, RpcParams rpcParams = default)
        {
            ProjectC.Equipment.EquipmentClientState.Instance?.OnEquipResultReceived(result);
        }

        // T-P13: Skills snapshot — server pushes learned skills to owner client.
        // SkillsClientState (T-P13) примет snapshot и fire'ит OnSkillsUpdated event.
        // CharacterWindow (T-P14) подпишется для отображения skill rows с LOCKED/AVAILABLE/LEARNED states.
        [Rpc(SendTo.Owner)]
        public void ReceiveSkillsSnapshotTargetRpc(ProjectC.Skills.Dto.SkillsSnapshotDto snapshot, RpcParams rpcParams = default)
        {
            ProjectC.Skills.SkillsClientState.Instance?.OnSkillsSnapshotReceived(snapshot);
        }

        // T-P13: Skills learn/forget result (ack/deny of RequestLearnSkillRpc/RequestForgetSkillRpc).
        // SkillsClientState (T-P13) примет result. T-P14 UI покажет toast.
        [Rpc(SendTo.Owner)]
        public void ReceiveSkillResultTargetRpc(ProjectC.Skills.Dto.SkillResultDto result, RpcParams rpcParams = default)
        {
            ProjectC.Skills.SkillsClientState.Instance?.OnSkillResultReceived(result);
        }

        // T-CB20/K11: смерть забрала знания — тост с числом потерь (сервер → владелец после респавна-логики).
        [Rpc(SendTo.Owner)]
        public void ReceiveDeathKnowledgeLossTargetRpc(int lostCount, RpcParams rpcParams = default)
        {
            if (lostCount <= 0) return;
            string msg = ProjectC.Localization.Loc.Get("ui.knowledge.death_loss_toast", "Забыто знаний: {0}")
                .Replace("{0}", lostCount.ToString());
            ProjectC.Knowledge.KnowledgeToast.Instance?.ShowSystemToast(msg);
        }

        // T-C03: Crafting result — server pushes ack/deny/progress to owner client.
        // CraftingClientState (T-C05) подпишется на это и поднимет events для CraftingProgressController.
        [Rpc(SendTo.Owner)]
        public void ReceiveCraftingResultTargetRpc(ProjectC.Crafting.CraftingResultDto result, RpcParams rpcParams = default)
        {
            if (Debug.isDebugBuild) Debug.Log($"[NetworkPlayer] ReceiveCraftingResultTargetRpc CALLED: station={result.stationNetId} code={result.code} msg={result.message}");
            var inst = ProjectC.Crafting.CraftingClientState.Instance;
            if (inst != null) inst.OnCraftingResultReceived(result);
        }

        // T-C03: Crafting snapshot — full state of one station (sent on subscribe + after each mutation).
        [Rpc(SendTo.Owner)]
        public void ReceiveCraftingSnapshotTargetRpc(ProjectC.Crafting.CraftingSnapshotDto snapshot, RpcParams rpcParams = default)
        {
            if (Debug.isDebugBuild) Debug.Log($"[NetworkPlayer] ReceiveCraftingSnapshotTargetRpc CALLED: station={snapshot.stationNetId} state={snapshot.jobState} owner={snapshot.ownerClientId} recipe={snapshot.activeRecipeId}");
            var inst = ProjectC.Crafting.CraftingClientState.Instance;
            if (inst != null) inst.OnCraftingSnapshotReceived(snapshot);
        }

        [Rpc(SendTo.Owner)]
        public void ReceiveQuestResultTargetRpc(ProjectC.Quests.Dto.QuestResultDto result, RpcParams rpcParams = default)
        {
            ProjectC.Quests.Client.QuestClientState.Instance?.OnQuestResultReceived(result);
        }

        [Rpc(SendTo.Owner)]
        public void ReceiveReputationResultTargetRpc(ProjectC.Quests.Dto.ReputationResultDto result, RpcParams rpcParams = default)
        {
            ProjectC.Quests.Client.QuestClientState.Instance?.OnReputationResultReceived(result);
        }

        // Server-push notification: EventDriven quest auto-discovered.
        [Rpc(SendTo.Owner)]
        public void ReceiveQuestDiscoveredTargetRpc(string questId, string displayName, RpcParams rpcParams = default)
        {
            // T-Q11: QuestClientState.OnQuestDiscovered (UI "New Quest!" toast).
            // T-Q07: route через QuestClientState.RaiseOnQuestDiscovered (event'ы в .NET — only raisable from declaring type).
            if (Debug.isDebugBuild) Debug.Log($"[NetworkPlayer:{OwnerClientId}] ReceiveQuestDiscovered: {questId} '{displayName}'");
            ProjectC.Quests.Client.QuestClientState.Instance?.RaiseOnQuestDiscovered(questId, displayName);
        }

        // ==================== EXCHANGE (Resources Exchanger) RPC TARGETS ====================
        // T-E03: ExchangeServer вызывает этот метод НА конкретном NetworkPlayer,
        // чтобы доставить результат Pack/Unpack именно этому клиенту.
        // Аналог ReceiveTradeResultTargetRpc / ReceiveCraftingResultTargetRpc.
        // Паттерн: TargetRpc на owner'а.

        [Rpc(SendTo.Owner)]
        public void ReceiveExchangeResultTargetRpc(ProjectC.Trade.Dto.ExchangeResultDto result, RpcParams rpcParams = default)
        {
            ProjectC.Trade.Client.ExchangeClientState.Instance?.OnExchangeResultReceived(result);
        }

        // T-CARGO-UI-02: ShipCargo result receiver.
        [Rpc(SendTo.Owner)]
        public void ReceiveShipCargoResultTargetRpc(ProjectC.Trade.Dto.ShipCargoResultDto result, RpcParams rpcParams = default)
        {
            ProjectC.Trade.Client.ShipCargoClientState.Instance?.OnShipCargoResultReceived(result);
        }

        // T-CARGO-UI-03: приватные детали трюма (targeted, только владельцу).
        [Rpc(SendTo.Owner)]
        public void ReceiveShipCargoDetailTargetRpc(ulong shipNetId, ProjectC.Ship.Network.ShipCargoDetailState detail, bool success, string reason, RpcParams rpcParams = default)
        {
            ProjectC.Trade.Client.ShipCargoClientState.Instance?.OnCargoDetailReceived(shipNetId, detail, success, reason ?? "");
        }

        // ==================== DIALOG V2 RPC TARGETS ====================
        // T-Q10: QuestServer (server-only singleton) шлёт dialog steps конкретному клиенту.
        // Клиентский handler: T-Q11 UI binding (DialogWindow.OnStepReceived).

        [Rpc(SendTo.Owner)]
        public void ReceiveDialogStepTargetRpc(ProjectC.Quests.Dto.DialogStepDto step, RpcParams rpcParams = default)
        {
            if (ProjectLog.Verbose) Debug.Log($"[NetworkPlayer:{OwnerClientId}] ReceiveDialogStep: tree={step.treeId} node={step.nodeId} options={step.options?.Length ?? 0} isEnd={step.isEnd}");
            ProjectC.Quests.Client.QuestClientState.Instance?.RaiseOnDialogStepReceived(step);
        }

        [Rpc(SendTo.Owner)]
        public void ReceiveDialogActionResultTargetRpc(ProjectC.Quests.Dto.DialogActionResultDto result, RpcParams rpcParams = default)
        {
            if (Debug.isDebugBuild && ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[NetworkPlayer:{OwnerClientId}] ReceiveDialogActionResult: type={result.actionType} success={result.success}");
            ProjectC.Quests.Client.QuestClientState.Instance?.RaiseOnDialogActionResultReceived(result);
        }

        [Rpc(SendTo.Owner)]
        public void ReceiveMerchantShopSnapshotTargetRpc(ProjectC.Quests.Dto.MerchantShopSnapshotDto snapshot, RpcParams rpcParams = default)
        {
            ProjectC.Quests.Client.QuestClientState.Instance?.RaiseOnMerchantShopReceived(snapshot);
        }

        [Rpc(SendTo.Owner)]
        public void ReceiveMerchantTradeResultTargetRpc(ProjectC.Quests.Dto.MerchantTradeResultDto result, RpcParams rpcParams = default)
        {
            ProjectC.Quests.Client.QuestClientState.Instance?.RaiseOnMerchantTradeResultReceived(result);
        }

        [Rpc(SendTo.Owner)]
        public void ReceiveBlacksmithShopSnapshotTargetRpc(ProjectC.Quests.Dto.BlacksmithShopSnapshotDto snapshot, RpcParams rpcParams = default)
        {
            ProjectC.Quests.Client.QuestClientState.Instance?.RaiseOnBlacksmithShopReceived(snapshot);
        }

        [Rpc(SendTo.Owner)]
        public void ReceiveBlacksmithUpgradeResultTargetRpc(ProjectC.Quests.Dto.BlacksmithUpgradeResultDto result, RpcParams rpcParams = default)
        {
            ProjectC.Quests.Client.QuestClientState.Instance?.RaiseOnBlacksmithUpgradeResultReceived(result);
        }

        public void RequestEndConversation()
        {
            ProjectC.Quests.QuestServer.Instance?.RequestEndConversationRpc();
        }

        /// <summary>T-Q11a: client-side wrappers для E-key trigger.</summary>
        public void RequestTalkToNpc(string npcId, string treeIdHint = null)
        {
            ProjectC.Quests.QuestServer.Instance?.RequestTalkToNpcRpc(npcId, treeIdHint);
        }

        public void RequestAdvanceDialogue(string treeId, string nodeId, int optionIndex, string npcId)
        {
            ProjectC.Quests.QuestServer.Instance?.RequestAdvanceDialogueRpc(treeId, nodeId, optionIndex, npcId);
        }

        // ==========================================================
        // T-KNOWLEDGE-V2: Recipe knowledge RPC
        // ==========================================================

        [Rpc(SendTo.Owner)]
        public void ReceiveRecipeKnowledgeTargetRpc(ProjectC.Crafting.Dto.RecipeKnowledgeDto dto, RpcParams rpcParams = default)
        {
            // T-CONSOLE01: лог только на финальной странице (при 3187 id страниц ~50).
            bool isFinalChunk = dto.chunkCount <= 1 || dto.chunkIndex >= dto.chunkCount - 1;
            if (isFinalChunk && Debug.isDebugBuild) Debug.Log($"[NetworkPlayer:{OwnerClientId}] ReceiveRecipeKnowledge: {dto.knownRecipeIds?.Length ?? 0} recipes known (final chunk {dto.chunkIndex + 1}/{System.Math.Max(1, dto.chunkCount)})");
            ProjectC.Crafting.RecipeKnowledgeClientState.Instance?.OnRecipeKnowledgeReceived(dto);
        }

        // ==========================================================
        // T-COMP01: companion binder (owner-only)
        // ==========================================================

        private void InitializeCompanionBinder()
        {
            if (GetComponent<CompanionInventoryBinder>() == null)
                gameObject.AddComponent<CompanionInventoryBinder>();
        }

        // ==========================================================
        // T-G07: Gather animation (player scale pulse)
        // ==========================================================

        /// <summary>Подписка на GatheringClientState события (вызывается в OnNetworkSpawn).</summary>
        private void TrySubscribeToGatherClientState()
        {
            if (_subscribedToGather) return;
            var state = ProjectC.ResourceNode.GatheringClientState.Instance;
            if (state == null) return;
            state.OnGatherProgress += OnGatherProgress;
            state.OnGatherCompleted += OnGatherEnded;
            state.OnGatherInterrupted += OnGatherEnded;
            state.OnGatherDenied += OnGatherEnded;
            state.OnGatherCancelled += OnGatherCancelled;
            _subscribedToGather = true;
        }

        private void UnsubscribeFromGatherClientState()
        {
            if (!_subscribedToGather) return;
            var state = ProjectC.ResourceNode.GatheringClientState.Instance;
            if (state != null)
            {
                state.OnGatherProgress -= OnGatherProgress;
                state.OnGatherCompleted -= OnGatherEnded;
                state.OnGatherInterrupted -= OnGatherEnded;
                state.OnGatherDenied -= OnGatherEnded;
                state.OnGatherCancelled -= OnGatherCancelled;
            }
            _subscribedToGather = false;
            StopGatherPulse();
        }

        private void OnGatherProgress(float progress)
        {
            if (_gatherActive) return;
            _gatherActive = true;
            _originalScale = transform.localScale;

            // T-G09: основной путь — Animator.SetTrigger по типу узла.
            // PlayerAnimation.controller имеет state'ы Mine/Lumber/Gather (по триггерам MinePlay/LumberPlay/GatherPlay),
            // каждый из них возвращается в Idle по exitTime=0.95 → цикл повторяется на следующий progress-tick.
            // (SetTrigger ставится ОДИН раз — Animator держит state до exit-transition и пересобирается триггером,
            // но мы не повторяем — иначе цикл сбросится на каждом 0.5s tick.)
            string trigger = ResolveGatherTriggerForCurrentNode();
            if (_animator != null && !string.IsNullOrEmpty(trigger))
            {
                if (_activeGatherTrigger != trigger)
                {
                    // Первый запуск сбора этого типа — SetTrigger
                    if (!string.IsNullOrEmpty(_activeGatherTrigger))
                        _animator.ResetTrigger(_activeGatherTrigger);  // сбросить предыдущий тип (если был)
                    _activeGatherTrigger = trigger;
                    _animator.SetTrigger(trigger);
                }
                // Анимация уже играет (state активен) — на следующих tick-ах ничего не делаем.
                return;
            }

            // FALLBACK: Animator не настроен или GatherType не определён → старый scale-pulse.
            StartGatherPulse();
        }

        /// <summary>
        /// T-G09: Найти ResourceNode, на котором сейчас идёт сбор (GatheringClientState.CurrentNodeNetId),
        /// и вернуть имя Animator-trigger'а по его GatherType.
        /// null если нод не найден или Animator отсутствует (→ fallback на scale-pulse).
        /// </summary>
        private string ResolveGatherTriggerForCurrentNode()
        {
            var clientState = ProjectC.ResourceNode.GatheringClientState.Instance;
            if (clientState == null) return null;
            ulong nodeNetId = clientState.CurrentNodeNetId;
            if (nodeNetId == 0) return null;
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null) return null;
            if (!nm.SpawnManager.SpawnedObjects.TryGetValue(nodeNetId, out var no)) return null;
            if (no == null) return null;
            var node = no.GetComponent<ProjectC.ResourceNode.ResourceNode>();
            if (node == null || node.Config == null) return null;
            switch (node.Config.GatherType)
            {
                case ProjectC.ResourceNode.GatherType.Mining: return "MinePlay";
                case ProjectC.ResourceNode.GatherType.Lambering: return "LumberPlay";
                case ProjectC.ResourceNode.GatherType.Gathering: return "GatherPlay";
                default: return null;
            }
        }

        private void OnGatherEnded(string _unused1, int _unused2, bool _unused3)
        {
            EndGatherAnim();
        }

        private void OnGatherEnded(string _unused)
        {
            EndGatherAnim();
        }

        private void OnGatherCancelled()
        {
            EndGatherAnim();
        }

        private void EndGatherAnim()
        {
            // T-G09: общий cleanup — сбрасывает и Animator-trigger, и fallback scale-pulse.
            if (_animator != null && !string.IsNullOrEmpty(_activeGatherTrigger))
            {
                _animator.ResetTrigger(_activeGatherTrigger);
                _activeGatherTrigger = null;
            }
            if (_gatherActive) StopGatherPulse();
        }

        private void StartGatherPulse()
        {
            if (_gatherPulseCoroutine != null) StopCoroutine(_gatherPulseCoroutine);
            _gatherPulseCoroutine = StartCoroutine(GatherPulseLoop());
        }

        private void StopGatherPulse()
        {
            _gatherActive = false;
            if (_gatherPulseCoroutine != null)
            {
                StopCoroutine(_gatherPulseCoroutine);
                _gatherPulseCoroutine = null;
            }
            transform.localScale = _originalScale;
        }

        private System.Collections.IEnumerator GatherPulseLoop()
        {
            if (_gatherScaleAmplitude <= 0f) yield break;
            float amp = _gatherScaleAmplitude;
            float period = Mathf.Max(0.01f, _gatherPulsePeriod);
            while (true)
            {
                float t = Mathf.Sin(Time.time * (2f * Mathf.PI / period));
                transform.localScale = _originalScale * (1.0f + amp * t);
                yield return null;
            }
        }

        // ==================== INPUT BINDINGS HELPERS (T-INP-14) ====================
        // Читают клавиши из InputBindingsConfig вместо хардкода.
        // Позволяют игроку переназначать клавиши движения.

        private bool IsActionHeld(InputBindingsConfig.GameAction action)
        {
            using var _ = s_PerfInputHeld.Auto();
            var rt = ProjectC.Input.InputBindingsRuntime.Instance;
            var cfg = rt?.Config;
            if (cfg == null) return false;
            var binding = cfg.FindActionBinding(action);
            if (binding == null) return false;
            var b = binding.Value;

            // Mouse button held
            if (b.mouseButtonRaw != 0 && Mouse.current != null)
            {
                if (b.mouseButtonRaw == 1 && Mouse.current.leftButton.isPressed) return true;
                if (b.mouseButtonRaw == 2 && Mouse.current.rightButton.isPressed) return true;
                if (b.mouseButtonRaw == 3 && Mouse.current.middleButton.isPressed) return true;
            }
            // Keyboard key held
            if (b.key != Key.None && Keyboard.current != null && Keyboard.current[b.key].isPressed) return true;
            return false;
        }

        private bool IsActionJustPressed(InputBindingsConfig.GameAction action)
        {
            using var _ = s_PerfInputJustPressed.Auto();
            var rt = ProjectC.Input.InputBindingsRuntime.Instance;
            var cfg = rt?.Config;
            if (cfg == null) return false;
            var binding = cfg.FindActionBinding(action);
            if (binding == null) return false;
            var b = binding.Value;

            if (b.mouseButtonRaw != 0 && Mouse.current != null)
            {
                if (b.mouseButtonRaw == 1 && Mouse.current.leftButton.wasPressedThisFrame) return true;
                if (b.mouseButtonRaw == 2 && Mouse.current.rightButton.wasPressedThisFrame) return true;
                if (b.mouseButtonRaw == 3 && Mouse.current.middleButton.wasPressedThisFrame) return true;
            }
            if (b.key != Key.None && Keyboard.current != null && Keyboard.current[b.key].wasPressedThisFrame) return true;
            return false;
        }

        /// <summary>
        /// T-UI22 S7 (финал): легаси-окно персонажа на P выключено — P открывает Cloud Navigator
        /// (CloudyNavigatorHotkey, Key.P). Код окна не удалён: вернуть — поменять константу на true.
        /// </summary>
        private const bool LegacyCharacterWindowEnabled = false;

        /// <summary>
        /// T-QKN01: фокус в текстовом поле карты/P-окна. Сырые хоткеи P/M без этого гарда
        /// срабатывали от букв при печати (M в названии метки закрывал карту).
        /// T-UI22 S1: поверх точечных проверок — единый гард по всем панелям
        /// (UIManager.IsAnyTextInputFocused: UITK focusController + uGUI), иначе буква
        /// в поиске CN/Craft/Market открывала P/M поверх.
        /// </summary>
        private bool IsTextInputFocusedForWindowToggle()
        {
            if (ProjectC.UI.UIManager.IsAnyTextInputFocused()) return true;
            var chart = ProjectC.UI.Chart.ChartWindow.Instance;
            if (chart != null && chart.IsPlaceNameFocused()) return true;
            var cw = ProjectC.UI.Client.CharacterWindow.Instance;
            if (cw != null && cw.IsFilterSearchFocused()) return true;
            return false;
        }

        /// <summary>
        /// T-INP-08 fix: ищет первый Animator с непустым runtimeAnimatorController.
        /// На префабе NetworkPlayer первый Animator (на root) часто без controller —
        /// реальный Animator на child mesh (Visual_Model). Без этого fallback SetTrigger
        /// попадает в пустой Animator и триггер не срабатывает.
        /// </summary>
        private Animator FindFirstValidAnimator()
        {
            var animators = GetComponentsInChildren<Animator>(true);
            Animator fallback = null;
            foreach (var a in animators)
            {
                if (a == null) continue;
                if (a.runtimeAnimatorController != null) return a; // первый непустой — winner
                if (fallback == null) fallback = a; // запоминаем на крайний случай
            }
            return fallback;
        }
    }
}
