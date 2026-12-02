using UnityEngine;
using Unity.Netcode;
using System.Collections;
using System.Collections.Generic;
using ProjectC.Ship;
using ProjectC.Ship.Network;  // T-KEY-07: ShipTelemetryState
using ProjectC.Ship.Key;     // T-KEY-07: KeyRodInstanceWorld
using ProjectC.Ship.Client;  // T-KEY-07: ShipTelemetryClientState
using ProjectC.Trade.Core; // T-CARGO-02: ShipClass, TradeWorld, ShipClassLimits
using ProjectC.Ship.Combat; // T-HULL: ShipHull, ShipDamageConfig, HullState
using Unity.Profiling;
using ProjectC.Core;
using ProjectC.World.FloatingOrigin;
using ProjectC.World.FloatingOrigin.Network;

namespace ProjectC.Player
{
    /// <summary>
    /// Классы кораблей для физики полёта — определяют характеристики движения.
    /// НЕ путать с ProjectC.Trade.Core.ShipClass (грузовые характеристики,
    /// маппинг через ShipClassMappingConfig).
    /// </summary>
    public enum ShipFlightClass
    {
        Light,      // Лёгкий: маневренный, быстрый, слабый
        Medium,     // Средний: баланс (дефолт)
        Heavy,      // Тяжёлый: медленный, устойчивый, мощный
        HeavyII     // Тяжёлый II: очень медленный, очень устойчивый
    }

    /// <summary>
    /// Сетевой контроллер корабля v2.1 — "Живые Баржи" + Altitude Corridor System (Сессия 2)
    /// Smooth movement с Mathf.SmoothDamp для frame-rate независимого сглаживания.
    /// Кооп-пилотирование: несколько игроков могут управлять одновременно.
    /// Ввод суммируется на сервере. NetworkTransform(ServerAuthority) реплицирует всем.
    ///
    /// Сессия 1: Core Smooth Movement — плавные баржи, не истребители.
    /// Сессия 2: Altitude Corridor System — коридоры высот, турбулентность, деградация.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(NetworkObject))]
    public class ShipController : NetworkBehaviour, IGlobalMotionActorParticipant
    {
        [Header("Класс Корабля")]
        [Tooltip("Класс определяет характеристики полёта. НЕ путать с грузовым классом (Trade.Core.ShipClass, маппинг в ShipClassMappingConfig).")]
        [SerializeField] private ShipFlightClass shipFlightClass = ShipFlightClass.Medium;

        /// <summary>
        /// Публичный геттер физического класса корабля. T-CARGO-01:
        /// ShipClassMappingConfig маппит это в ProjectC.Trade.Core.ShipClass
        /// (для лимитов трюма). Не дублировать — менять через инспектор.
        /// </summary>
        public ShipFlightClass ShipFlightClass => shipFlightClass;


        [Header("Debug")]
        [Tooltip("Включить подробные логи в консоль.")]
        [SerializeField] private bool _debugLog = false;

        [Header("Key (R2-SHIP-KEY-003, P1-refactor)")]
        [Tooltip("ItemData ключа для этого корабля. OnNetworkSpawn создаёт KeyRodInstance.")]
        [SerializeField] private ProjectC.Items.ItemData _keyItemData;

        /// <summary>ItemData уникального ключа, назначенного этому кораблю.</summary>
        public ProjectC.Items.ItemData KeyItemData => _keyItemData;

        [Header("Display Name (R2-SHIP-KEY-003, Q6)")]
        [Tooltip("Человекочитаемое имя корабля для UI/HUD/toast'ов. " +
                 "Если пусто — клиент сгенерирует fallback из класса (Light/Medium/Heavy/HeavyII). " +
                 "Подтягивается к KeyRodInstance через TelemetryState.displayName (см. 22_SHIP_TELEMETRY_PLAN.md §2.3).")]
        [SerializeField] private string _customDisplayName = "";

        /// <summary>Custom display name из инспектора, или пустая строка (клиент сам сделает fallback).
        /// Доступно с клиента и сервера — обычное string поле, не требует серверной синхронизации
        /// (клиент видит тот же инспектор, что и сервер, scene-placed object).</summary>
        public string CustomDisplayName => _customDisplayName;

        [Header("Persistence (T-PERSIST)")]
        [Tooltip("Стабильный идентификатор для сохранения позиции. "
            + "Если пусто — генерируется автоматически при первом чтении: sceneName/gameObject.name.")]
        [SerializeField] private string _shipPersistentId = "";

        /// <summary>
        /// Стабильный идентификатор корабля для persistence (T-PERSIST).
        /// Если не задан в инспекторе — авто-генерация: sceneName/gameObject.name.
        /// T-SHIP-FIX12: чистый геттер без сайд-эффектов (поле больше не мутирует при чтении).
        /// </summary>
        public string ShipPersistentId
        {
            get
            {
                if (!string.IsNullOrEmpty(_shipPersistentId))
                    return _shipPersistentId!;
                var scene = gameObject.scene;
                return $"{scene.name}/{gameObject.name}";
            }
        }

        // T-DOCK-09: Docking state (Q15 bool-flag)
        /// <summary>Сервер-авторитативный NetworkVariable: пристыкован ли корабль.</summary>
        private readonly NetworkVariable<bool> _netIsDocked = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // ENGINE-STATE: состояние двигателя (включён/выключен).
        /// <summary>Сервер-авторитативный NetworkVariable: запущен ли двигатель.</summary>
        private readonly NetworkVariable<bool> _netEngineRunning = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        /// <summary>Локальный кеш _netEngineRunning (server-only).</summary>
        private bool _engineRunning = false;

        // === T-HULL: Damage subsystem ===
        /// <summary>Кеш ShipHull на этом корабле (server-only).</summary>
        private ShipHull _hull;

        /// <summary>Серверный флаг: корпус сломан (0 HP). Умножает скорости на brokenSpeedMultiplier.</summary>
        private bool _hullBroken = false;

        /// <summary>Публичный геттер для ShipModuleServer.</summary>
        public bool IsHullBroken => _hullBroken;

        /// <summary>Публичный геттер ShipHull (может быть null если компонент не добавлен).</summary>
        public ShipHull Hull => _hull;

        /// <summary>Публичный геттер. Клиент видит NetworkVariable, сервер — локальный кеш.</summary>
        public bool IsEngineRunning => _netEngineRunning.Value;

        /// <summary>Быстрый геттер (локальное значение, синхронизированное).</summary>
        public bool IsDocked => _netIsDocked.Value;

        /// <summary>Вызвать на сервере при успешной стыковке.</summary>
                public void EnterDocked()
                {
                    if (!IsServer) return;
                    _netIsDocked.Value = true;
                    // T-DOCK-09: физическая блокировка — двигатель заблокирован.
                    // Также обнуляем linearVelocity чтобы корабль не «прыгнул» при
                    // последующем physics-step (см. AUDIT_AND_REFACTOR.md §6 R3).
                    if (_rb != null && !_rb.isKinematic)
                    {
                        _rb.linearVelocity = Vector3.zero;
                        _rb.angularVelocity = Vector3.zero;
                        _rb.isKinematic = true;
                    }
                    if (_debugLog) Debug.Log($"[ShipController:{name}] EnterDocked — engine locked");

                }

                /// <summary>Server-only: время последней отстыковки (для грейс-периода урона корпусу).</summary>
                private float _lastUndockTime = -999f;

                /// <summary>Публичный геттер для ShipHull — грейс-период урона после отстыковки.</summary>
                public float LastUndockTime => _lastUndockTime;

                /// <summary>Вызвать на сервере при отстыковке.</summary>
                public void ExitDocked()
                {
                    if (!IsServer) return;
                    _netIsDocked.Value = false;
                    _lastUndockTime = Time.time; // T-HULL: старт грейс-периода урона корпусу
                    // T-DOCK-09: снимаем kinematic — корабль снова под управлением.
                    if (_rb != null && _rb.isKinematic)
                    {
                        _rb.isKinematic = false;
                    }
                    if (_debugLog) Debug.Log($"[ShipController:{name}] ExitDocked — engine unlocked");
                }

        // ========================================================
        // T-HULL: Damage subsystem — реакция на изменение HP корпуса
        // ========================================================

        /// <summary>
        /// Server-only обработчик события ShipHull.OnHullChanged.
        /// При 0 HP: корабль «сломан» — скорости ×0.1, груз обнулён.
        /// При ремонте: снимает состояние «сломан».
        /// </summary>
        private void OnHullChanged(int newHull, int deltaHp, HullState state)
        {
            if (!IsServer) return;

            if (state == HullState.Broken && !_hullBroken)
            {
                _hullBroken = true;
                Debug.Log($"[ShipController:{name}] HULL BROKEN — speeds ×{_hull.Config.brokenSpeedMultiplier}, cargo wiped");

                // Обнулить груз через TradeWorld
                WipeCargo();
            }
            else if (state == HullState.Operational && _hullBroken)
            {
                _hullBroken = false;
                Debug.Log($"[ShipController:{name}] HULL REPAIRED — operational");
            }
        }

        /// <summary>
        /// Server-only: обнулить груз корабля (вызывается при поломке корпуса).
        /// </summary>
        private void WipeCargo()
        {
            if (TradeWorld.Instance == null) return;
            var cargo = TradeWorld.Instance.GetOrLoadCargo(NetworkObjectId, _resolvedCargoClass);
            if (cargo == null) return;
            if (cargo.Items.Count > 0)
            {
                cargo.Clear();
                TradeWorld.Instance.NotifyCargoChanged(NetworkObjectId);
                Debug.Log($"[ShipController:{name}] Cargo wiped (ship broken)");
            }
        }

        /// <summary>
        /// Server-only: снять состояние «сломан» (вызывается из ShipModuleServer после ремонта).
        /// </summary>
        public void ClearHullBroken()
        {
            if (!IsServer) return;
            _hullBroken = false;
        }

        /// <summary>
        /// T-SHIP-FIX09: пересверить мезий-состояния после смены модулей.
        /// Вызывается из ShipModuleServer (сервер + клиент). Паттерн ClearHullBroken.
        /// </summary>
        public void RefreshMeziyModules()
        {
            if (meziyActivator != null)
                meziyActivator.RefreshInstalledModules();
        }

                // === T-NS01 (Q1, Q2): NPC-pilot API ===
                // Server-only методы для мирных NPC-кораблей (ProjectC.PeacefulShip).
                // Generic API — может быть использован v2 player autopilot (см. docs/NPC_others_peacfull/pc_ship/03_V2_ARCHITECTURE.md §5).

                /// <summary>
                /// T-NS01 (Q1): Server-only прямой вход в movement input.
                /// Минует _pilots HashSet gate. Используется NPC-pilot и (v2) player autopilot.
                /// Идентично SubmitShipInputRpc (line 1024) но без guard `_pilots.Contains`.
                /// Q8 defense: если Docked — no-op. Если engine stalled — no-op.
                /// T-SHIP-FIX01: новые каналы опциональны (=0/false) — старые вызовы NPC не тронуты.
                /// </summary>
                public void ApplyServerInput(float thrust, float yaw, float pitch, float vertical, bool boost = false,
                    float roll = 0f, float meziyPitch = 0f, float meziyRoll = 0f, float meziyYaw = 0f, float meziyThrust = 0f, bool refuel = false)
                {
                    if (!IsServer || !CanSimulateInCurrentCoordinates) return;
                    if (_netIsDocked.Value) return;   // T-DOCK-09: docked-blocks
                    if (_rb == null || _rb.isKinematic) return;  // safety
                    if (!_engineRunning && !_hasNpcPilot) return; // ENGINE-STATE: двигатель выключен

                    _sumThrust += thrust;
                    _sumYaw += yaw;
                    _sumPitch += pitch;
                    _sumVertical += vertical;
                    _sumRoll += Mathf.Clamp(roll, -1f, 1f);
                    _sumMeziyPitch += Mathf.Clamp(meziyPitch, -1f, 1f);
                    _sumMeziyRoll += Mathf.Clamp(meziyRoll, -1f, 1f);
                    _sumMeziyYaw += Mathf.Clamp(meziyYaw, -1f, 1f);
                    _sumMeziyThrust += Mathf.Clamp(meziyThrust, -1f, 1f);
                    if (boost) _boostCount++;
                    if (refuel) _refuelCount++;
                    _inputCount++;
                }

                /// <summary>
                /// T-NS01 (Q2): включает/выключает NPC-pilot режим (server-only).
                /// Когда true — FixedUpdate применяет _sumXxx даже без игроков в _pilots.
                /// Вызывается из NpcShipController.OnNetworkSpawn / OnNetworkDespawn.
                /// </summary>
                public void EnableNpcPilot(bool enable)
                {
                    if (!IsServer) return;
                    _hasNpcPilot = enable;
                }

                // === ENGINE-STATE: запуск/остановка двигателя ===

                /// <summary>
                /// Сервер-only: установить состояние двигателя.
                /// Вызывается из ToggleEngineServerRpc и NpcShipController.
                /// </summary>
                public void SetEngineRunning(bool value)
                {
                    if (!IsServer) return;
                    _engineRunning = value;
                    _netEngineRunning.Value = value;
                    if (_debugLog) Debug.Log($"[ShipController:{name}] Engine {(value ? "ON" : "OFF")}");
                }

                /// <summary>
                /// ServerRpc: переключить двигатель (только для текущего пилота).
                /// При включении тратит startEngineConsumption топлива.
                /// При недостатке топлива — двигатель не включается.
                /// </summary>
                [Rpc(SendTo.Server)]
                public void ToggleEngineServerRpc(RpcParams rpcParams = default)
                {
                    if (!_pilots.Contains(rpcParams.Receive.SenderClientId)) return;

                    if (_engineRunning)
                    {
                        SetEngineRunning(false);
                        return;
                    }

                    // Включение — проверка топлива
                    if (fuelSystem != null)
                    {
                        float cost = fuelSystem.MaxFuel * fuelSystem.StartEngineConsumption;
                        if (!fuelSystem.ConsumeFuel(cost))
                        {
                            if (_debugLog) Debug.Log($"[ShipController:{name}] Engine start FAILED: not enough fuel (need {cost:F1}, have {fuelSystem.CurrentFuel:F1})");
                            return;
                        }
                    }
                    SetEngineRunning(true);
                }

        [Header("Тяга")]
#pragma warning disable 0414
        [SerializeField] private float thrustForce = 650f;
        [SerializeField] private float maxSpeed = 40f;

        [Header("Вращение")]
        [Tooltip("Сила рыскания (курсовой поворот A/D). ~25°/s для лёгкого корабля")]
        [SerializeField] private float yawForce = 25f;
        [Tooltip("Сила тангажа (нос вверх/вниз мышь). ~20°/s")]
        [SerializeField] private float pitchForce = 20f;

        [Header("Вертикальное движение")]
        [SerializeField] private float verticalForce = 120f;

        [Header("Smooth Movement (Lerp)")]
        [Tooltip("Время сглаживания рыскания (курсового поворота)")]
        [SerializeField] private float yawSmoothTime = 0.6f;
        [Tooltip("Время сглаживания тангажа (носа вверх/вниз)")]
        [SerializeField] private float pitchSmoothTime = 0.7f;
        [Tooltip("Время сглаживания лифта (вертикального движения)")]
        [SerializeField] private float liftSmoothTime = 1.0f;
        [Tooltip("Время разгона/торможения тяги")]
        [SerializeField] private float thrustSmoothTime = 0.3f;
#pragma warning restore 0414
        [Tooltip("Время затухания рыскания без ввода (инерция баржи)")]
        [SerializeField] private float yawDecayTime = 1.0f;
        [Tooltip("Время затухания тангажа без ввода")]
        [SerializeField] private float pitchDecayTime = 0.8f;

        [Header("Антигравитация")]
        [SerializeField] [Range(0f, 1.5f)] private float antiGravity = 1f;

        /// <summary>
        /// T-NS01 (Q8): публичный getter/setter для override anti-gravity.
        /// NpcShipController использует для boost на 5 сек после ExitDocked,
        /// чтобы корабль не "упал" пока NPC-pilot не подаст thrust.
        /// Pattern: используется ApplyAntiGravity() в FixedUpdate (line 1067).
        /// </summary>
        public float AntiGravity
        {
            get => antiGravity;
            set => antiGravity = Mathf.Clamp(value, 0f, 1.5f);
        }

        [Header("Масса")]
        [Tooltip("Множитель массы для всех классов. 1.0 = стандарт, 5.0 = защита от толчков игрока.")]
        [SerializeField] private float massMultiplier = 10f;

        [Tooltip("Базовая масса Light класса (до множителя)")]
        [SerializeField] private float massLight = 800f;
        [Tooltip("Базовая масса Medium класса (до множителя)")]
        [SerializeField] private float massMedium = 1000f;
        [Tooltip("Базовая масса Heavy класса (до множителя)")]
        [SerializeField] private float massHeavy = 1500f;
        [Tooltip("Базовая масса HeavyII класса (до множителя)")]
        [SerializeField] private float massHeavyII = 2000f;

        [Header("Физические ограничения")]
        [Tooltip("Ограничения Rigidbody. FreezePositionXZ = корабль не сдвинуть горизонтально толчками.")]
        [SerializeField] private RigidbodyConstraints shipConstraints = RigidbodyConstraints.None;

        // === T-NS01 (Q2): NPC-pilot mode ===
        // Сервер-only флаг. Когда true — FixedUpdate применяет _sumXxx даже без _pilots.
        private bool _hasNpcPilot = false;

        [Header("Аэродинамика")]
        [SerializeField] private float linearDrag = 0.4f;
        [SerializeField] private float angularDrag = 8.0f;

        [Header("Стабилизация")]
        [Tooltip("Сила стабилизации тангажа (возврат к горизонту)")]
        [SerializeField] private float pitchStabForce = 15.0f;
        [Tooltip("Сила стабилизации крена (возврат к 0)")]
        [SerializeField] private float rollStabForce = 20.0f;
        [Tooltip("Максимальный угол тангажа (±градусы)")]
        [SerializeField] private float maxPitchAngle = 20f;
        [Tooltip("Автоматическая стабилизация при отсутствии ввода")]
        [SerializeField] private bool autoStabilize = true;

        [Header("Коридор Высот (Сессия 2)")]
        [Tooltip("Ссылка на систему коридоров (назначить из сцены или оставить null для автопоиска)")]
        [SerializeField] private AltitudeCorridorSystem corridorSystem;

        [Header("Ветер и Окружающая Среда (Сессия 3)")]
        [Tooltip("Влияние ветра на корабль (1.0 = полный снос, 0.0 = игнор)")]
        [SerializeField] private float windInfluence = 0.5f;
        [Tooltip("Экспозиция к ветру (зависит от класса: Light=1.2, Medium=1.0, Heavy=0.7, HeavyII=0.5)")]
        [SerializeField] private float windExposure = 1.0f;
        [Tooltip("Время затухания ветра при выходе из зоны")]
        [SerializeField] private float windDecayTime = 1.5f;

        [Header("Глобальный Ветер (WindManager)")]
        [Tooltip("Включить влияние глобального ветра (WindManager) на этот корабль. Локальные WindZone работают независимо и складываются аддитивно.")]
        [SerializeField] private bool _globalWindEnabled = true;
        [Tooltip("Коэффициент силы глобального ветра: ньютонов на 1 м/с скорости ветра. Итоговая сила = dir * speed * этот коэффициент, затем * windInfluence * windExposure.")]
        [SerializeField] private float _globalWindForceScale = 8f;
        [Range(0f, 1f)]
        [Tooltip("Доля вертикальной составляющей глобального ветра (0 = только горизонт, не конфликтует с коридорами высот; 1 = полный 3D-снос).")]
        [SerializeField] private float _globalWindVerticalFactor = 0f;


        [Header("Cargo (T-CARGO-06, базовые лимиты)")]
        [Tooltip("Базовое максимальное количество грузовых слотов. Модули с cargoSlotsBonus добавляют flat.")]
        [Min(0)] [SerializeField] private int baseMaxCargoSlots = 4;
        [Tooltip("Базовый максимальный вес груза (кг). Модули с cargoWeightBonus добавляют flat.")]
        [Min(0f)] [SerializeField] private float baseMaxCargoWeight = 100f;
        [Tooltip("Базовый максимальный объём груза (м³). Модули с cargoVolumeBonus добавляют flat.")]
        [Min(0f)] [SerializeField] private float baseMaxCargoVolume = 3f;
        [Tooltip("Базовый коэффициент штрафа скорости от груза (0..1). Модули с cargoPenaltyReduction (отрицательный) уменьшают.")]
        [Range(0f, 1f)] [SerializeField] private float baseCargoPenaltyFactor = 0.05f;

        [Header("Модули (Сессия 4)")]
        [Tooltip("Менеджер модулей корабля")]
        [SerializeField] private ShipModuleManager moduleManager;

        [Header("Мезиевая Тяга (Сессия 5)")]
        [Tooltip("Активатор мезиевых модулей")]
        [SerializeField] private MeziyModuleActivator meziyActivator;

        [Tooltip("Система топлива корабля")]
        [SerializeField] private ShipFuelSystem fuelSystem;

        [Tooltip("Визуал сопел при мезиевой тяге (опционально)")]
        [SerializeField] private MeziyThrusterVisual meziyVisual;

        // Модификаторы от модулей (применяются в FixedUpdate)
        private float _moduleThrustMult = 1f;
        private float _moduleYawMult = 1f;
        private float _modulePitchMult = 1f;
        private float _moduleRollMult = 1f;
        private float _moduleLiftMult = 1f;
        private float _moduleMaxSpeedMod = 0f;
        private float _moduleWindExposureMod = 0f;

        // Состояние мезиевой тяги
        private bool _rollUnlocked = false;  // Разблокировка крена через MODULE_ROLL
        private Vector3 _activeMeziyTorque;  // Применяемый момент от мезиевой тяги
        private bool _meziyActive = false;    // Флаг активной мезиевой тяги

        // T-FO04D: native physics must be prepared externally; no fake undocking or pilot removal.
        private GlobalMotionActorLink _coordinateLink;
        private GlobalMotionActorLink Coordinates => _coordinateLink ??= new GlobalMotionActorLink(this);
        public bool CanSimulateInCurrentCoordinates => Coordinates.CanSimulate;
        public bool CanObserveInCurrentCoordinates => Coordinates.CanObserve;
        public bool CanApplyGlobalBaseline(MotionPoseRole role) => _rb != null && _rb.isKinematic;
        public bool IsGlobalMotionReady(MotionPoseRole role) => _rb != null &&
            (role == MotionPoseRole.Authority ? Coordinates.State.NativePreparedFor(Coordinates.State.AppliedBinding) : _rb.isKinematic);
        public bool ConfirmGlobalPhysicsPrepared(MotionStreamBinding binding)
        {
            // The future physics bridge restores body/region/caches first, then confirms this exact binding.
            return IsServer && _rb != null && Coordinates.ConfirmNativePrepared(binding);
        }
        public void OnGlobalBaselineApplied(MotionStreamBinding binding)
        {
            Coordinates.State.RecordBaseline(binding);
            ClearCoordinateInput();
            // Physical velocities, smoothing state, docking, pilots, cargo and engine remain unchanged.
        }
        private void ClearCoordinateInput()
        {
            _sumThrust = 0f; _sumYaw = 0f; _sumPitch = 0f; _sumVertical = 0f;
            _sumRoll = 0f; _sumMeziyPitch = 0f; _sumMeziyRoll = 0f; _sumMeziyYaw = 0f; _sumMeziyThrust = 0f;
            _boostCount = 0; _refuelCount = 0; _inputCount = 0;
        }

        // Rigidbody
        private Rigidbody _rb;

        // Список пилотов (кооп-управление)
        private HashSet<ulong> _pilots = new HashSet<ulong>();

        // T-PLAYER-PERSIST (D1, D6): заморозка при отсутствии пилотов
        private bool _frozenByNoPilot = false;

        // Накопленный ввод от всех пилотов (сервер)
        // T-SHIP-FIX01: roll/meziy/refuel — тоже от пилотов через RPC, не с клавиатуры хоста.
        private float _sumThrust, _sumYaw, _sumPitch, _sumVertical;
        private float _sumRoll, _sumMeziyPitch, _sumMeziyRoll, _sumMeziyYaw, _sumMeziyThrust;
        private int _boostCount, _refuelCount, _inputCount;

        // Smooth state — текущие сглаженные значения (сохраняются между кадрами)
        private float _currentYawRate;
        private float _currentPitchRate;
        private float _currentLiftForce;
        private float _currentThrust;
        private float _currentRollRate;  // Сессия 5: roll для MODULE_ROLL

        // Velocity tracking для SmoothDamp (ref параметры)
        private float _yawVelocitySmooth;
        private float _pitchVelocitySmooth;
        private float _liftVelocitySmooth;
        private float _thrustVelocitySmooth;
        private float _rollVelocitySmooth;  // Сессия 5: roll smooth

        // Таймер отсутствия ввода (для стабилизации)
        private float _noInputTimer = 0f;

        // Сессия 2: Система коридоров высот
        private AltitudeStatus _currentAltitudeStatus = AltitudeStatus.Safe;
        private TurbulenceEffect _turbulence;
        private SystemDegradationEffect _degradation;
        private DegradationModifiers _currentDegradationModifiers = DegradationModifiers.Identity;

        // Активный коридор (обновляется каждый кадр)
        private AltitudeCorridorData _activeCorridor;

        // T-ALT02: эффективные границы после AltitudePermit (только для корабля с игроком-пилотом)
        private float _altitudeEffectiveMin;
        private float _altitudeEffectiveMax;
        private byte _altitudeSeverity;
        private bool _altitudeLowerUnlimited;
        private bool _altitudeUpperUnlimited;
        private bool _altitudeUpperLimitOverridden;

        // Wind state — зарегистрированные зоны
        private List<ProjectC.Ship.ShipWindZone> _activeWindZones = new();
        private Vector3 _currentWindForce;

        // Глобальный ветер (WindManager) — сглаженная текущая сила и дроссель логов
        private Vector3 _currentGlobalWindForce = Vector3.zero;
        private float _lastGlobalWindLogTime = -10f;


        private void Awake()
        {
            _coordinateLink = new GlobalMotionActorLink(this);
            _rb = GetComponent<Rigidbody>();
            if (_rb != null)
            {
                _rb.linearDamping = linearDrag;
                _rb.angularDamping = angularDrag;
                _rb.useGravity = true;
                _rb.constraints = shipConstraints;

                // T-KEY-07: подписка на _telemetryState.OnValueChanged — клиент получает deltas от сервера
                _telemetryState.OnValueChanged += HandleTelemetryValueChanged;

                // T-SHIP-FIX07: подписка на cargo-detail (обновляется по событиям, не 5 Hz)
                _telemetryCargoState.OnValueChanged += HandleCargoValueChanged;

                // T-CARGO-04-debug: Continuous ловит тонкие/быстрые столкновения
                // которые Discrete пропускает (стены при скорости, ребра пиков).
                // T-PERF26: кораблей на сцене ~23; режим дальше ведёт RefreshCollisionDetectionMode
                // (kinematic → Speculative, frozen → Discrete, иначе Continuous).
                // T-PERF27: начинаем с Discrete — тяжёлые корабли имеют 124-250 BoxCollider.
                _rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
                _appliedCollisionMode = CollisionDetectionMode.Discrete;
                _rb.interpolation = RigidbodyInterpolation.Interpolate;
            }

            // Сессия 2: Инициализация системы коридоров
            InitializeAltitudeSystem();

            // Применить пресет класса корабля
            ApplyShipClass();

            // Инициализация модулей (Сессия 4)
            InitializeModules();

            // Инициализация топлива (Сессия 5)
            InitializeFuelSystem();

            // Инициализация между (Сессия 5_2)
            InitializeMeziySystem();

        // Инициализация ветра
            _currentWindForce = Vector3.zero;

            // REFACTORED: Register with InteractableManager for trigger-based ship detection
            Core.InteractableManager.RegisterShip(this);

            // T-KEY-08: авто-добавление ShipOwnershipRequirement — каждый корабль
            // получает проверку владения ключом без ручных действий.
            // Добавляется в Awake (до NetworkSpawn), безопасно для уже существующих.
            if (GetComponent<ProjectC.Ship.Key.ShipOwnershipRequirement>() == null)
            {
                gameObject.AddComponent<ProjectC.Ship.Key.ShipOwnershipRequirement>();
                if (_debugLog) Debug.Log($"[ShipController] Auto-added ShipOwnershipRequirement on {gameObject.name}");
            }
        }

        private new void OnDestroy()
        {
            // Cleanup: unregister from InteractableManager
            Core.InteractableManager.UnregisterShip(this);
        }

        private void OnTriggerEnter(Collider other)
        {
            // Also register with InteractableManager when player enters trigger
            // T-PERF04: IsPlayerCollider вместо GetComponent — GetComponent на чужом коллайдере
            // строит null-сообщение (~0.64 КБ); в захвате 2026-11-22 этот колбэк давал
            // 16.1 МБ мусора на 24 434 вызова.
            if (IsPlayerCollider(other))
            {
                Core.InteractableManager.RegisterShip(this);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            // Unregister when player exits trigger
            if (IsPlayerCollider(other))
            {
                Core.InteractableManager.UnregisterShip(this);
            }
        }

        /// <summary>
        /// T-PERF04: коллайдер принадлежит игроку (есть CharacterController или тег Player).
        /// TryGetComponent — аллокационно-свободный путь: GetComponent на отсутствующем компоненте
        /// строит null-сообщение, и эти четыре триггер-колбэка давали 65 МБ мусора за сессию
        /// (половину всех аллокаций в замере 2026-11-22).
        /// </summary>
        private static bool IsPlayerCollider(Collider other)
            => other.CompareTag("Player") || other.TryGetComponent(out CharacterController _);

        // ========================================================
        // T-CARGO-04: Повреждение груза при столкновении
        // ========================================================
        // Только на сервере (NGO 2.x паттерн: мутации только в server context).
        // Использует ShipCollisionDamageConfig (SO) для параметров.
        // Энергия = impulse.magnitude. col.relativeVelocity не подходит —
        // зависит от массы обоих тел и масштабирования, impulse стабильнее.
        //
        // FIX (T-CARGO-04-debug): ранее ранний return на !_cargoRegistered
        // блокировал любой удар ДО окончания корутины регистрации. Теперь
        // если cargo ещё не зарегистрирован — пробуем ленивую синхронную
        // регистрацию, и только если не вышло — skip.
        // ========================================================
        private void OnCollisionEnter(Collision col)
        {
            if (!IsServer) return;
            if (TradeWorld.Instance == null) return;

            // T-HULL/NPC: NPC-пилот без игроков — столкновения не наносят урон ни грузу, ни корпусу.
            // Когда игрок садится за штурвал (_pilots.Count > 0) — полный урон применяется.
            if (_hasNpcPilot && _pilots.Count == 0) return;

            // Ленивая регистрация если корутина ещё не отработала
            if (!_cargoRegistered)
            {
                var lazyCargo = TradeWorld.Instance.GetOrLoadCargo(NetworkObjectId, _resolvedCargoClass);
                if (lazyCargo == null) return;
                _cargoRegistered = true;
                RecalculateCargoPenalty(NetworkObjectId);
            }

            var cfg = ShipCollisionDamageConfig.Default;
            float energy = col.impulse.magnitude;
            if (cfg.verboseLogging)
            {
                Debug.Log($"[ShipController] OnCollisionEnter shipId={NetworkObjectId} energy={energy:F2} threshold={cfg.impactEnergyThreshold} other={col.gameObject.name}");
            }

            var p = new ProjectC.Trade.Core.TradeWorld.CollisionDamageParams
            {
                impactEnergy = energy,
                impactEnergyThreshold = cfg.impactEnergyThreshold,
                leakChancePerDangerous = cfg.leakChancePerDangerous,
                leakPercentOfStack = cfg.leakPercentOfStack,
                fragileChancePerItem = cfg.fragileChancePerItem,
                verboseLogging = cfg.verboseLogging,
            };

            TradeWorld.Instance.TryDamageCargo(
                NetworkObjectId, _resolvedCargoClass, p,
                out int leaked, out int damaged, out bool processed);

            if (processed && (leaked > 0 || damaged > 0))
            {
                if (_debugLog) Debug.Log($"[ShipController] damage applied shipId={NetworkObjectId} energy={energy:F1} leaked={leaked} damaged={damaged} class={_resolvedCargoClass}");
                // _serverCargoPenalty обновится автоматически через OnCargoChanged → RecalculateCargoPenalty
            }

            // T-HULL: урон корпусу от столкновения (с защитами)
            if (_hull != null)
            {
                var dmgCfg = ShipDamageConfig.Default;
                // Фильтр: мин. скорость сближения для real удара (не penetration resolution)
                float relSpeed = col.relativeVelocity.magnitude;
                if (relSpeed >= dmgCfg.minCollisionRelativeSpeed)
                {
                    _hull.ApplyCollisionDamage(energy);
                }
            }
        }

        /// <summary>
        /// Сессия 2: Инициализация системы коридоров высот.
        /// Находит AltitudeCorridorSystem на сцене или использует fallback.
        /// </summary>
        private void InitializeAltitudeSystem()
        {
            // Находим систему коридоров
            if (corridorSystem == null)
            {
                corridorSystem = FindAnyObjectByType<AltitudeCorridorSystem>();
            }

            if (corridorSystem == null && IsServer)
            {
                Debug.LogWarning("[ShipController] AltitudeCorridorSystem not found! Corridor validation disabled.");
            }

            // Создаём эффекты
            if (_rb != null)
            {
                _turbulence = new TurbulenceEffect(_rb, transform);
                _turbulence.SetShipClassMultiplier(shipFlightClass);
                _degradation = new SystemDegradationEffect(_rb, transform);
            }

        }

        /// <summary>
        /// Применить пресет параметров в зависимости от класса корабля.
        /// Вызывается в Awake() и при смене shipClass в Inspector.
        /// T-CARGO-EXTRA: больше НЕ перезаписывает thrustForce/maxSpeed/yawForce/pitchForce/verticalForce
        /// (это editable per-instance поля). Только _rb.mass, *SmoothTime/DecayTime, windExposure —
        /// это характеристики "как корабль себя ведёт" (баржа vs истребитель), они класс-специфичны.
        /// Физические силы — в инспекторе.
        /// </summary>
        private void ApplyShipClass()
        {
            // Пресеты основаны на параметрах пользователя (скриншот 11.04.2026)
            // Medium = текущие значения пользователя (баланс)
            switch (shipFlightClass)
            {
                case ShipFlightClass.Light:
                    // Лёгкий: маневренный, быстрый, слабый
                    yawSmoothTime = 0.25f;
                    pitchSmoothTime = 0.6f;
                    liftSmoothTime = 0.8f;
                    thrustSmoothTime = 0.2f;
                    yawDecayTime = 0.8f;
                    windExposure = 1.2f;
                    if (_rb != null) _rb.mass = massLight * massMultiplier;
                    break;

                case ShipFlightClass.Medium:
                    // Средний: баланс (параметры пользователя)
                    yawSmoothTime = 0.3f;
                    pitchSmoothTime = 0.7f;
                    liftSmoothTime = 1.0f;
                    thrustSmoothTime = 0.3f;
                    yawDecayTime = 1.0f;
                    windExposure = 1.0f;
                    if (_rb != null) _rb.mass = massMedium * massMultiplier;
                    break;

                case ShipFlightClass.Heavy:
                    // Тяжёлый: медленный, устойчивый, мощный
                    yawSmoothTime = 0.5f;
                    pitchSmoothTime = 0.9f;
                    liftSmoothTime = 1.2f;
                    thrustSmoothTime = 0.4f;
                    yawDecayTime = 1.5f;
                    windExposure = 0.7f;
                    if (_rb != null) _rb.mass = massHeavy * massMultiplier;
                    break;

                case ShipFlightClass.HeavyII:
                    // Тяжёлый II: очень медленный, очень устойчивый
                    yawSmoothTime = 0.7f;
                    pitchSmoothTime = 1.1f;
                    liftSmoothTime = 1.5f;
                    thrustSmoothTime = 0.5f;
                    yawDecayTime = 2.0f;
                    windExposure = 0.5f;
                    if (_rb != null) _rb.mass = massHeavyII * massMultiplier;
                    break;
            }

            // Обновить Rigidbody если есть
            if (_rb != null)
            {
                _rb.linearDamping = linearDrag;
                _rb.angularDamping = angularDrag;
            }

        }

        // ========================================================
        // T-CARGO-02: Регистрация корабля в TradeWorld._cargoCache
        // ========================================================
        // NGO не гарантирует порядок OnNetworkSpawn между NetworkObjects —
        // TradeWorld.Instance может быть ещё null (MarketServer.OnNetworkSpawn
        // не отработал). Поэтому используем корутину с таймаутом (паттерн
        // ExchangeServer.cs:76-90).
        // ========================================================

        private ShipClass _resolvedCargoClass = ShipClass.Light;
        private bool _cargoRegistered = false;

        public ShipClass ResolvedCargoClass => _resolvedCargoClass;
        public bool IsCargoRegistered => _cargoRegistered;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Coordinates.State.ResetLifetime();

            // T-PERF-opt: регистрация в статическом реестре SplineWindZone (все корабли, не только сервер)
            SplineWindZone.AllShips.Add(this);

            if (!IsServer) return;

            ProjectCPerfCounters.ActiveShips++;

            // Резолвим CargoClass сразу — дешёвая операция, можно даже на клиенте
            _resolvedCargoClass = ShipClassMappingConfig.Default.Resolve(shipFlightClass) ?? ShipClass.Light;

            // T-CARGO-06: регистрация в ShipCargoRegistry — TradeWorld читает лимиты
            // через этот реестр (per-instance, с учётом модулей).
            ShipCargoRegistry.Register(this);

            // T-HULL: кешируем ShipHull и подписываемся на изменения HP
            _hull = GetComponent<ShipHull>();
            if (_hull != null)
            {
                _hull.OnHullChanged += OnHullChanged;
            }

            // T-CARGO-03: подписка на OnCargoChanged — реагируем на мутации cargo
            // (Load/Unload/Damage). Подписка ДО корутины, т.к. GetOrLoadCargo
            // может сразу вызвать event, если в репозитории были данные.
            if (TradeWorld.Instance != null)
            {
                TradeWorld.Instance.OnCargoChanged += RecalculateCargoPenalty;
            }

            // Регистрация в TradeWorld — отложенная (TradeWorld может быть не готов)
            StartCoroutine(RegisterCargoWhenReady());

            // P1-refactor: создать KeyRodInstance (с ожиданием инициализации KeyRodInstanceWorld).
            // KeyRodInstanceWorld может быть ещё не готов — отложенное создание через корутину.
            if (_keyItemData != null)
                StartCoroutine(CreateKeyInstanceWhenReady());

            // T-KEY-07: клиент-сайд подписка на ShipTelemetryClientState
            // Выполняется и на Host (т.к. IsClient true), и на чистом клиенте.
            if (IsClient)
            {
                ShipTelemetryClientState.Instance?.SubscribeToShip(this);

                // Применить сохранённый цвет корабля (если есть)
                var ts = TelemetryState;
                if (ts.shipColorR != 0 || ts.shipColorG != 0 || ts.shipColorB != 0)
                    ApplyShipColor(new Color32(ts.shipColorR, ts.shipColorG, ts.shipColorB, 255));
            }
        }


        public override void OnNetworkDespawn()
        {
            Coordinates.State.ResetLifetime();
            // T-PERF-opt: удаление из статического реестра SplineWindZone
            SplineWindZone.AllShips.Remove(this);

            if (IsServer) ProjectCPerfCounters.ActiveShips--;

            // T-CARGO-06: отписка из registry (важно: до base.OnNetworkDespawn,
            // чтобы NetworkObjectId ещё был валиден)
            ShipCargoRegistry.Unregister(NetworkObjectId);

            if (IsServer && _cargoRegistered && TradeWorld.Instance != null)
            {
                TradeWorld.Instance.InvalidateCargo(NetworkObjectId);
                if (_debugLog) Debug.Log($"[ShipController] OnNetworkDespawn: invalidate cargo shipId={NetworkObjectId} class={_resolvedCargoClass}");
                _cargoRegistered = false;
            }
            // T-CARGO-03: отписка от event
            if (TradeWorld.Instance != null)
            {
                TradeWorld.Instance.OnCargoChanged -= RecalculateCargoPenalty;
            }
            base.OnNetworkDespawn();
        }

        /// <summary>P1-refactor: ожидает готовности KeyRodInstanceWorld и создаёт instance.</summary>
        private System.Collections.IEnumerator CreateKeyInstanceWhenReady()
        {
            float timeout = 5f;
            while (!KeyRodInstanceWorld.IsInitialized && timeout > 0f)
            {
                yield return null;
                timeout -= Time.deltaTime;
            }

            if (!KeyRodInstanceWorld.IsInitialized)
            {
                Debug.LogWarning($"[ShipController] KeyRodInstanceWorld not initialized after 5s. ship={NetworkObjectId}");
                yield break;
            }

            if (_keyItemData == null) yield break;

            int itemId = ProjectC.Items.InventoryWorld.Instance != null
                ? ProjectC.Items.InventoryWorld.Instance.GetOrRegisterItemId(_keyItemData) : -1;
            if (itemId > 0)
            {
                int instId = KeyRodInstanceWorld.CreateInstance(itemId, NetworkObjectId, KeyRodInstance.OWNER_NONE, ShipPersistentId);
                if (Debug.isDebugBuild && ProjectC.Core.ProjectLog.Verbose)
                    Debug.Log($"[ShipController] Created KeyRodInstance: id={instId}, ship={NetworkObjectId}, persistentId='{ShipPersistentId}', item={_keyItemData.name}");
            }
        }

        private IEnumerator RegisterCargoWhenReady()
        {
            float timeout = 5f;
            while (TradeWorld.Instance == null && timeout > 0f)
            {
                yield return null;
                timeout -= Time.deltaTime;
            }

            if (TradeWorld.Instance == null)
            {
                Debug.LogError($"[ShipController] TradeWorld not initialized after 5s timeout. shipId={NetworkObjectId} cargo NOT registered.");
                yield break;
            }

            // Touch cache — создаёт CargoData, загружает из repository
            var cargo = TradeWorld.Instance.GetOrLoadCargo(NetworkObjectId, _resolvedCargoClass);
            _cargoRegistered = cargo != null;

            if (_cargoRegistered)
            {
                if (_debugLog) Debug.Log($"[ShipController] OnNetworkSpawn: registered cargo shipId={NetworkObjectId} class={_resolvedCargoClass} items={cargo.Items.Count}");
                // T-CARGO-03: сразу считаем penalty (1.0 если пусто, иначе по формуле)
                RecalculateCargoPenalty(NetworkObjectId);
                // T-SHIP-FIX07: первичная публикация деталей груза (дальше — по OnCargoChanged)
                PublishCargoDetail();
            }
        }

        // ========================================================
        // T-CARGO-03: NetworkVariable penalty + подписка на OnCargoChanged
        // ========================================================
        // Сервер пишет, все читают. При мутации cargo на сервере (Load/Unload/
        // Damage) TradeWorld вызывает OnCargoChanged → мы пересчитываем penalty.
        // ========================================================
        private readonly NetworkVariable<float> _serverCargoPenalty = new NetworkVariable<float>(
            1.0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>
        /// Текущий штраф скорости от груза (для UI/HUD).
        /// 1.0 = пустой трюм, 0.0 = полный перегруз.
        /// </summary>
        public float ServerCargoPenalty => _serverCargoPenalty.Value;

        // ========================================================
        // T-KEY-07: NetworkVariable<ShipTelemetryState> — server-authoritative
        // ship state для HUD/UI. Server пишет в UpdateTelemetryState() (5 Hz),
        // все клиенты читают через ShipTelemetryClientState.
        // ========================================================
        private readonly NetworkVariable<ShipTelemetryState> _telemetryState = new NetworkVariable<ShipTelemetryState>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>Server-authoritative state этого корабля. Клиент читает через
        /// ShipTelemetryClientState (агрегатор всех кораблей).</summary>
        public ShipTelemetryState TelemetryState => _telemetryState.Value;

        // ========================================================
        // T-SHIP-FIX07: NetworkVariable<ShipCargoDetailState> — детали груза отдельно.
        // Server пишет ТОЛЬКО при смене содержимого трюма (PublishCargoDetail).
        // T-CARGO-UI-03: клиенты broadcast-детали больше НЕ читают/не кэшируют
        // (приватность) — окно берёт их через приватный канал ShipCargoClientState.
        // Удаление самой NV — Phase 2 (отдельный тикет).
        // ========================================================
        private readonly NetworkVariable<ShipCargoDetailState> _telemetryCargoState = new NetworkVariable<ShipCargoDetailState>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>Server-authoritative детали груза этого корабля (обновляется по событиям).</summary>
        public ShipCargoDetailState TelemetryCargoState => _telemetryCargoState.Value;

        /// <summary>T-SHIP-FIX07: event для клиентов. Подписка из ShipTelemetryClientState.SubscribeToShip().</summary>
        public event System.Action<ShipCargoDetailState, ShipCargoDetailState> OnTelemetryCargoChanged;

        /// <summary>T-KEY-07: event для клиентов. Вызывается когда NetworkVariable.Value изменилась.
        /// Подписка из ShipTelemetryClientState.SubscribeToShip().</summary>
        public event System.Action<ShipTelemetryState, ShipTelemetryState> OnTelemetryStateChanged;

        /// <summary>T-SHIP-FIX07: forward cargo-detail deltas в user-facing event.</summary>
        private void HandleCargoValueChanged(ShipCargoDetailState prev, ShipCargoDetailState next)
        {
            // Срабатывает на клиенте при server delta. Forward в user-facing event.
            OnTelemetryCargoChanged?.Invoke(prev, next);
        }

        // Ship repainting: локальный кеш цвета (server-authoritative)
        private Color _shipColor = Color.black;


        // ========================================================
        // T-KEY-07: подписка на _telemetryState.OnValueChanged (клиент-сайд).
        // Вызывается в Awake() ниже (после _rb = GetComponent&lt;Rigidbody&gt;()).
        // ========================================================
        private void HandleTelemetryValueChanged(ShipTelemetryState prev, ShipTelemetryState next)
        {
            // Срабатывает на клиенте при server delta. Forward в user-facing event.
            OnTelemetryStateChanged?.Invoke(prev, next);

            // Ship repainting: применить цвет если изменился
            if (prev.shipColorR != next.shipColorR ||
                prev.shipColorG != next.shipColorG ||
                prev.shipColorB != next.shipColorB)
            {
                if (next.shipColorR != 0 || next.shipColorG != 0 || next.shipColorB != 0)
                    ApplyShipColor(new Color32(next.shipColorR, next.shipColorG, next.shipColorB, 255));
            }
        }


        // ========================================================
        // Ship Repainting
        // ========================================================

        /// <summary>Server-only: установить цвет корабля. Триггерит UpdateTelemetryState.</summary>
        public void SetShipColor(Color color)
        {
            if (!IsServer) return;
            _shipColor = color;
            // Форсируем немедленное обновление telemetry (сброс throttle)
            _lastTelemetryUpdate = -10f;
        }

        /// <summary>Применить цвет ко всем MeshRenderer на корабле (клиент + сервер).</summary>
        public void ApplyShipColor(Color color)
        {
            var renderers = GetComponentsInChildren<MeshRenderer>(true);
            if (renderers == null || renderers.Length == 0)
            {
                // Fallback: попробовать SkinnedMeshRenderer (если корабль — скелетная модель)
                var skinned = GetComponentsInChildren<SkinnedMeshRenderer>(true);
                foreach (var smr in skinned)
                {
                    var mpb = new MaterialPropertyBlock();
                    smr.GetPropertyBlock(mpb);
                    mpb.SetColor("_BaseColor", color); // URP
                    mpb.SetColor("_Color", color);     // Built-in fallback
                    smr.SetPropertyBlock(mpb);
                }
                return;
            }

            foreach (var r in renderers)
            {
                var mpb = new MaterialPropertyBlock();
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", color); // URP Lit shader
                mpb.SetColor("_Color", color);     // Built-in Standard shader fallback
                r.SetPropertyBlock(mpb);
            }

            if (_debugLog)
                Debug.Log($"[ShipController:{name}] ApplyShipColor: rgb({color.r:F2},{color.g:F2},{color.b:F2}) to {renderers.Length} renderers");
        }

        // Throttle для UpdateTelemetryState (5 Hz = 200ms interval)
        private float _lastTelemetryUpdate = -10f;
        private const float TELEMETRY_UPDATE_INTERVAL = 0.2f;


        /// <summary>Server-only: обновление telemetry state. Throttled до 5 Hz чтобы
        /// не грузить сеть. Читает fuel/cargo/modules из существующих систем.</summary>
        private void UpdateTelemetryState()
        {
            if (!IsServer) return;
            if (Time.time - _lastTelemetryUpdate < TELEMETRY_UPDATE_INTERVAL) return;
            _lastTelemetryUpdate = Time.time;

            // Резолвим owner через KeyRodInstanceWorld (если есть)
            ulong ownerId = KeyRodInstance.OWNER_NONE;
            int keyInstanceId = 0;
            if (KeyRodInstanceWorld.IsInitialized)
            {
                int foundInstanceId = KeyRodInstanceWorld.GetInstanceIdForShip(NetworkObjectId);
                if (foundInstanceId > 0)
                {
                    var inst = KeyRodInstanceWorld.GetInstance(foundInstanceId);
                    if (inst != null)
                    {
                        ownerId = inst.ownerPlayerId;
                        keyInstanceId = inst.instanceId;
                    }
                }
            }

            // Fuel (если есть ShipFuelSystem) — fallback на 1.0/0 если нет
            float fuelNormalized = 1f;
            float fuelMax = 0f;
            if (fuelSystem != null)
            {
                fuelMax = fuelSystem.MaxFuel;
                fuelNormalized = fuelSystem.CurrentFuel / Mathf.Max(fuelMax, 1f);
            }

            // T-HULL: hull HP (-1/0 если ShipHull не установлен)
            int hullCurrent = -1;
            int hullMax = 0;
            if (_hull != null)
            {
                hullCurrent = _hull.CurrentHull;
                hullMax = _hull.MaxHull;
            }

            // T-CARGO-UI-01: cargoUsed/cargoMax — лёгкие счётчики, остаются в быстром снапшоте.
            // T-SHIP-FIX07: детали груза (cargoDetail[]) уехали в отдельный NetworkVariable
            // (PublishCargoDetail, по событиям) — здесь их больше не строим.
            // cargoUsed = sum(qty * slots) — соответствует GDD-логике slot-ёмкости.
            // cargoMax = GetEffectiveCargoLimits().maxSlots (per-instance + модули).
            int cargoUsedSlots = 0;
            int cargoMaxSlots = 0;

            if (TradeWorld.Instance != null)
            {
                var cargo = TradeWorld.Instance.GetOrLoadCargo(NetworkObjectId, _resolvedCargoClass);
                if (cargo != null)
                {
                    // T-CARGO-UI-01: cargoMax через ShipCargoRegistry (per-instance + module bonuses).
                    // Fallback на статический ShipClassLimits если корабль не зарегистрирован.
                    var effLimits = ShipCargoRegistry.GetEffectiveLimits(NetworkObjectId);
                    cargoMaxSlots = effLimits?.maxSlots
                                    ?? ShipClassLimits.Get(_resolvedCargoClass).maxSlots;
                    cargoUsedSlots = cargo.ComputeTotalSlots(TradeWorld.Instance.Resolver);
                }
            }

            _telemetryState.Value = new ShipTelemetryState
            {
                shipNetworkObjectId   = NetworkObjectId,
                keyInstanceId         = keyInstanceId,
                displayName           = ShipDisplayName,
                className             = shipFlightClass.ToString(),
                position              = transform.position,
                rotationEuler         = transform.rotation.eulerAngles,
                fuelNormalized        = fuelNormalized,
                fuelMax               = fuelMax,
                hullCurrent           = hullCurrent,
                hullMax               = hullMax,
                cargoUsed             = cargoUsedSlots,
                cargoMax              = cargoMaxSlots,
                moduleCount           = moduleManager != null && moduleManager.slots != null ? moduleManager.slots.Count : 0,
                state                 = 0,  // (byte)CurrentState — пока 0, расширим в Phase 2
                hasAltitudeCorridor   = _activeCorridor != null,
                altitudeStatus        = (byte)_currentAltitudeStatus,
                altitudeCorridorId    = _activeCorridor != null ? _activeCorridor.corridorId ?? string.Empty : string.Empty,
                altitudeCorridorName  = _activeCorridor != null ? _activeCorridor.displayName ?? string.Empty : string.Empty,
                altitudeWorld         = WorldAltitude.FromRuntimeY(transform.position.y),
                altitudeMin           = _activeCorridor != null ? _altitudeEffectiveMin : 0f,
                altitudeMax           = _activeCorridor != null ? _altitudeEffectiveMax : 0f,
                altitudeEffectiveMax  = _activeCorridor != null ? _altitudeEffectiveMax : 0f,
                altitudeSeverity      = _activeCorridor != null ? _altitudeSeverity : (byte)0,
                altitudeLowerUnlimited = _activeCorridor != null && _altitudeLowerUnlimited,
                altitudeUpperUnlimited = _activeCorridor != null && _altitudeUpperUnlimited,
                altitudeUpperLimitOverridden = _activeCorridor != null && _altitudeUpperLimitOverridden,
                ownerClientId         = ownerId,
                lastUpdateServerTime  = NetworkManager != null && NetworkManager.ServerTime.Time > 0
                    ? NetworkManager.ServerTime.Time
                    : Time.timeAsDouble,
                shipColorR            = (byte)(_shipColor.r * 255),
                shipColorG            = (byte)(_shipColor.g * 255),
                shipColorB            = (byte)(_shipColor.b * 255),
                flags                 = (fuelSystem != null && fuelSystem.isRefueling)
                    ? ShipTelemetryState.FlagRefueling : (byte)0, // T-SHIP-FIX06

            };
        }

        /// <summary>
        /// T-SHIP-FIX07: server-only публикация деталей груза в отдельный NetworkVariable.
        /// Вызывается ТОЛЬКО при смене содержимого трюма (конец RegisterCargoWhenReady +
        /// RecalculateCargoPenalty через OnCargoChanged), а не 5 Hz.
        /// </summary>
        private void PublishCargoDetail()
        {
            if (!IsServer) return;
            if (TradeWorld.Instance == null) return;

            var next = new ShipCargoDetailState
            {
                shipNetworkObjectId = NetworkObjectId,
                cargoDetail = BuildCargoDetailDto(),
            };
            // NetworkVariable сама suppresses resend при Equals, но сравниваем явно,
            // чтобы не дёргать сеть тем же содержимым.
            if (!next.Equals(_telemetryCargoState.Value))
                _telemetryCargoState.Value = next;
        }

        /// <summary>
        /// T-CARGO-UI-03: server-only снапшот деталей трюма для приватного канала
        /// (targeted snapshot только владельцу — вместо чтения broadcast-NV).
        /// Тонкая обёртка над BuildCargoDetailDto.</summary>
        public ProjectC.Ship.Network.ShipCargoDetailState BuildCargoDetailSnapshot()
        {
            if (!IsServer) return default;
            return new ProjectC.Ship.Network.ShipCargoDetailState
            {
                shipNetworkObjectId = NetworkObjectId,
                cargoDetail = BuildCargoDetailDto(),
            };
        }

        /// <summary>
        /// T-SHIP-FIX07: построить детальный список items трюма (cap 32).
        /// Вынесено из UpdateTelemetryState — теперь вызывается только по событиям груза.
        /// </summary>
        private ProjectC.Ship.Network.CargoDetailDto[] BuildCargoDetailDto()
        {
            if (TradeWorld.Instance == null) return System.Array.Empty<ProjectC.Ship.Network.CargoDetailDto>();
            var cargo = TradeWorld.Instance.GetOrLoadCargo(NetworkObjectId, _resolvedCargoClass);
            if (cargo == null) return System.Array.Empty<ProjectC.Ship.Network.CargoDetailDto>();

            var items = cargo.Items;
            if (items == null || items.Count == 0)
                return System.Array.Empty<ProjectC.Ship.Network.CargoDetailDto>();

            const int CARGO_DETAIL_CAP = 32;
            int cap = System.Math.Min(items.Count, CARGO_DETAIL_CAP);
            var cargoDetail = new ProjectC.Ship.Network.CargoDetailDto[cap];
            var resolver = TradeWorld.Instance.Resolver;
            for (int i = 0; i < cap; i++)
            {
                var e = items[i];
                ProjectC.Trade.TradeItemDefinition def = null;
                bool hasDef = resolver != null && resolver.TryGet(e.itemId, out def) && def != null;
                byte flags = 0;
                string dn = e.itemId;
                float uw = 0f;
                if (hasDef)
                {
                    if (def.isDangerous) flags |= 0x01;
                    if (def.isFragile)   flags |= 0x02;
                    if (!string.IsNullOrEmpty(def.displayName)) dn = def.displayName;
                    uw = def.weight;
                }
                cargoDetail[i] = new ProjectC.Ship.Network.CargoDetailDto
                {
                    itemId      = e.itemId ?? string.Empty,
                    displayName = new Unity.Collections.FixedString64Bytes(dn.Length > 60 ? dn.Substring(0, 60) : dn),
                    quantity    = e.quantity,
                    unitWeight  = uw,
                    flags       = flags,
                };
            }
            return cargoDetail;
        }

        /// <summary>Кастомное имя из инспектора. Если пусто — автогенерация из class + instanceId
        /// (Q6, 2026-06-18: подтягивается к ключу).</summary>
        public string ShipDisplayName
        {
            get
            {
                if (!string.IsNullOrEmpty(_customDisplayName)) return _customDisplayName;
                if (KeyRodInstanceWorld.IsInitialized)
                {
                    int instId = KeyRodInstanceWorld.GetInstanceIdForShip(NetworkObjectId);
                    if (instId > 0)
                    {
                        var inst = KeyRodInstanceWorld.GetInstance(instId);
                        if (inst != null) return $"{shipFlightClass} #{inst.instanceId:D4}";
                    }
                }
                return $"{shipFlightClass} #{NetworkObjectId}";
            }
        }

        /// <summary>
        /// Обработчик OnCargoChanged. Только сервер пишет в NetworkVariable.
        /// </summary>
        private void RecalculateCargoPenalty(ulong shipId)
        {
            if (!IsServer) return;
            if (shipId != NetworkObjectId) return; // не наш корабль
            if (TradeWorld.Instance == null) return;

            float newPenalty = TradeWorld.Instance.GetSpeedPenalty(NetworkObjectId, _resolvedCargoClass);
            float oldPenalty = _serverCargoPenalty.Value;
            if (!Mathf.Approximately(oldPenalty, newPenalty))
            {
                _serverCargoPenalty.Value = newPenalty;
                if (_debugLog) Debug.Log($"[ShipController] cargoPenalty shipId={NetworkObjectId} {oldPenalty:F3}→{newPenalty:F3} class={_resolvedCargoClass}");
            }

            // T-SHIP-FIX07: груз изменился — опубликовать детали (все мутации идут через OnCargoChanged)
            PublishCargoDetail();
        }

        // ========================================================
        // T-CARGO-06: Эффективные лимиты трюма (base + module bonuses)
        // ========================================================
        // TradeWorld/TradeData вызывают это через ShipCargoRegistry.
        // На клиенте тоже работает (для UI/HUD).
        // ========================================================

        /// <summary>
        /// Получить эффективные лимиты трюма с учётом бонусов модулей.
        /// </summary>
        public CargoLimits GetEffectiveCargoLimits()
        {
            int slots = baseMaxCargoSlots;
            float weight = baseMaxCargoWeight;
            float volume = baseMaxCargoVolume;
            float penalty = baseCargoPenaltyFactor;

            if (moduleManager != null)
            {
                slots += moduleManager.GetCargoSlotsBonus();
                weight += moduleManager.GetCargoWeightBonus();
                volume += moduleManager.GetCargoVolumeBonus();
                // penaltyReduction — отрицательный = уменьшает штраф (стабилизатор).
                // Отрицательное суммируется → итоговый penalty меньше.
                penalty += moduleManager.GetCargoPenaltyReduction();
            }

            return new CargoLimits
            {
                maxSlots = Mathf.Max(0, slots),
                maxWeight = Mathf.Max(0f, weight),
                maxVolume = Mathf.Max(0f, volume),
                penaltyFactor = Mathf.Clamp(penalty, 0f, 1f),
            };
        }

#if UNITY_EDITOR
        /// <summary>
        /// Вызывается при изменении shipClass в Inspector (Editor only).
        /// </summary>
        private void OnValidate()
        {
            // Применить пресет только если корабль уже инициализирован
            if (_rb != null)
            {
                ApplyShipClass();
            }
        }
#endif

        // T-PERF26: захват 2026-11-26_14-13-12 — 23 корабля с Continuous CCD давали 1 236 CCD-пар
        // (ScScene.updateCCDSinglePassStage3 до 1.5 мс/шаг). Запаркованному (frozen, скорость = 0)
        // кораблю sweep не нужен; kinematic поддерживает только Speculative (иначе Unity понижает сам).
        private CollisionDetectionMode _appliedCollisionMode;

        private void RefreshCollisionDetectionMode()
        {
            // T-PERF27: у тяжёлых кораблей 124-250 BoxCollider на одном Rigidbody.
            // Sweep Continuous и Speculative на kinematic давали 250-570 CCD overlaps и >2.5 мс/кадр.
            // Корабли крупные и медленные — Discrete достаточно до 20 м/с, выше — ContinuousSpeculative.
            CollisionDetectionMode wanted = CollisionDetectionMode.Discrete;
            if (!_rb.isKinematic && !_frozenByNoPilot && _rb.linearVelocity.sqrMagnitude > 400f)
                wanted = CollisionDetectionMode.ContinuousSpeculative;
            if (wanted == _appliedCollisionMode) return;
            _appliedCollisionMode = wanted;
            _rb.collisionDetectionMode = wanted;
        }

        private void FixedUpdate()
        {
            using var _ = ProjectCPerfCounters.ShipControllerFixedUpdate.Auto();
            if (_rb == null) return;
            if (!CanSimulateInCurrentCoordinates) { ClearCoordinateInput(); return; }

            RefreshCollisionDetectionMode();

            // T-KEY-07: telemetry update — server-only, throttled внутри метода.
            if (IsServer)
            {
                RefreshAltitudeState();
                UpdateTelemetryState();
            }

            if (!IsServer) return;

            // ENGINE-STATE: если двигатель выключен И нет NPC-пилота.
            // Если пилотов нет — чистый return (корабль падает сам).
            // Если пилоты есть — обнуляем ввод, antiGravity будет пропущен.
            if (!_engineRunning && !_hasNpcPilot)
            {
                if (_pilots.Count == 0) return;
                // Пилоты есть, но двигатель выключен — обнуляем ввод.
                // antiGravity пропускается в ApplyAntiGravity().
            }

            // M3.2: если NPC-pilot активен и нет пилотов-игроков — вся физика через NavTick.
            // ShipController.ApplyServerInput -> SmoothDamp -> AddTorque(ForceMode.Force)
            // НЕ работает для mass=2000 (torque=Н⋅м, angular accel ~0.02°/с²).
            // NavTick управляет Rigidbody напрямую: MoveRotation + linearVelocity.
            if (_hasNpcPilot && _pilots.Count == 0) return;

            // IDLE: двигатель включён, пилотов нет, NPC нет — корабль завис.
            // antiGravity работает, idle топливо тратится, ветер применяется.
            bool isIdle = _engineRunning && _pilots.Count == 0 && !_hasNpcPilot;

            float dt = Time.fixedDeltaTime;

            // 1. Усредняем ввод от всех пилотов
            // T-SHIP-FIX01: roll/meziy/refuel — тоже средние от пилотов, не клавиатура хоста.
            int n = Mathf.Max(1, _inputCount);
            float avgThrust = isIdle ? 0f : _sumThrust / n;
            float avgYaw = isIdle ? 0f : _sumYaw / n;
            float avgPitch = isIdle ? 0f : _sumPitch / n;
            float avgVertical = isIdle ? 0f : _sumVertical / n;
            float avgRoll = isIdle ? 0f : _sumRoll / n;
            float avgMeziyPitch = isIdle ? 0f : _sumMeziyPitch / n;
            float avgMeziyRoll = isIdle ? 0f : _sumMeziyRoll / n;
            float avgMeziyYaw = isIdle ? 0f : _sumMeziyYaw / n;
            float avgMeziyThrust = isIdle ? 0f : _sumMeziyThrust / n;
            bool anyBoost = isIdle ? false : _boostCount > 0;
            bool anyRefuel = isIdle ? false : _refuelCount > 0;

            // Если двигатель выключен — обнуляем ввод принудительно
            if (!_engineRunning && !_hasNpcPilot)
            {
                avgThrust = 0f; avgYaw = 0f; avgPitch = 0f; avgVertical = 0f; anyBoost = false;
                avgRoll = 0f; avgMeziyPitch = 0f; avgMeziyRoll = 0f; avgMeziyYaw = 0f; avgMeziyThrust = 0f;
                anyRefuel = false;
            }

            // 1.5. Применяем модификаторы модулей (Сессия 4)
            ApplyModuleModifiers();

            // 1.6. Обновить между состояния (Сессия 5_2 -- continuous mode)
            if (meziyActivator != null)
                meziyActivator.Tick(dt);

            // 1.7. Проверить топливо — если пусто или ниже порога, отключить управление (Сессия 5)
            // Порог: корабль заблокирован пока fuel < 10 (≈33 секунды regen для Medium класса)
            const float controlThreshold = 10f;
            bool engineStalled = false;
            if (fuelSystem != null && fuelSystem.CurrentFuel < controlThreshold)
            {
                engineStalled = true;
                avgThrust = 0f;
                avgYaw = 0f;
                avgPitch = 0f;
                avgVertical = 0f;
                anyBoost = false;
                avgRoll = 0f; avgMeziyPitch = 0f; avgMeziyRoll = 0f; avgMeziyYaw = 0f; avgMeziyThrust = 0f;
                anyRefuel = false;

                // ENGINE-STATE: авто-выключение при пустом топливе
                if (_engineRunning && fuelSystem.IsEmpty)
                {
                    SetEngineRunning(false);
                    if (_debugLog) Debug.Log($"[ShipController:{name}] Engine auto-OFF: fuel depleted");
                }
            }

            // ENGINE-STATE: idle расход топлива (двигатель включён, ввода нет)
            // T-PLAYER-PERSIST: frozen = топливо не тратится
            if (_engineRunning && !_hasNpcPilot && fuelSystem != null && !engineStalled && isIdle && !_frozenByNoPilot)
            {
                fuelSystem.ConsumeFuel(fuelSystem.IdleConsumptionRate * dt);
            }

            // 1.8. Атмосферная дозаправка (T-SHIP-FIX01: интент L от пилотов, не клавиатура хоста).
            // РАБОТАЕТ ТОЛЬКО когда корабль неподвижен (velocity ~ 0, thrust ~ 0)
            bool isRefueling = false;
            if (fuelSystem != null && !engineStalled)
            {
                bool isStationary = _rb.linearVelocity.magnitude < 1f && Mathf.Abs(_currentThrust) < 1f;

                if (isStationary)
                {
                    if (anyRefuel)
                    {
                        fuelSystem.RefuelAtmospheric(dt);
                        isRefueling = true;
                    }
                    else
                    {
                        fuelSystem.StopRefueling();
                    }
                }
                else
                {
                    fuelSystem.StopRefueling();
                }
            }

            // 1.85. Между passive/active mode (Сессия 5_3 — обновлённый маппинг)
            // Принцип: модуль установлен = пассивный эффект (бесплатно, без частиц)
            // Клавиша направления зажата = активный выхлоп (расход топлива, частицы, torque)
            // Перегрев после 10 сек непрерывного активного использования → кулдаун 15 сек
            //
            // Интенты (T-SHIP-FIX01: средние от пилотов, маппинг как был с клавиатуры):
            //   MODULE_MEZIY_PITCH:  C (нос вверх, dir=-1), V (нос вниз, dir=+1)
            //   MODULE_MEZIY_ROLL:   Z (крен влево, dir=-1), X (крен вправо, dir=+1)
            //   MODULE_MEZIY_YAW:    Shift+A (влево), Shift+D (вправо)
            //   MODULE_MEZIY_THRUST: Shift+W (ускорение), Shift+S (торможение) — если будет добавлен
            if (meziyActivator != null && !engineStalled && fuelSystem != null && fuelSystem.CurrentFuel >= 5f)
            {
                // T-SHIP-FIX01: интенты — средние от пилотов (был опрос клавиатуры хоста).

                // MODULE_MEZIY_PITCH: C/V
                if (meziyActivator.IsModuleInstalled("MODULE_MEZIY_PITCH"))
                {
                    if (avgMeziyPitch < -0.01f)
                        meziyActivator.TryActivate("MODULE_MEZIY_PITCH", -1f);
                    else if (avgMeziyPitch > 0.01f)
                        meziyActivator.TryActivate("MODULE_MEZIY_PITCH", +1f);
                    else
                        meziyActivator.Deactivate("MODULE_MEZIY_PITCH");
                }

                // MODULE_MEZIY_ROLL: Z/X
                if (meziyActivator.IsModuleInstalled("MODULE_MEZIY_ROLL"))
                {
                    if (avgMeziyRoll < -0.01f)
                        meziyActivator.TryActivate("MODULE_MEZIY_ROLL", -1f);
                    else if (avgMeziyRoll > 0.01f)
                        meziyActivator.TryActivate("MODULE_MEZIY_ROLL", +1f);
                    else
                        meziyActivator.Deactivate("MODULE_MEZIY_ROLL");
                }

                // MODULE_MEZIY_YAW: Shift+A / Shift+D
                if (meziyActivator.IsModuleInstalled("MODULE_MEZIY_YAW"))
                {
                    if (avgMeziyYaw < -0.01f)
                        meziyActivator.TryActivate("MODULE_MEZIY_YAW", -1f);
                    else if (avgMeziyYaw > 0.01f)
                        meziyActivator.TryActivate("MODULE_MEZIY_YAW", +1f);
                    else
                        meziyActivator.Deactivate("MODULE_MEZIY_YAW");
                }

                // MODULE_MEZIY_THRUST: Shift+W (ускорение) / Shift+S (торможение)
                if (meziyActivator.IsModuleInstalled("MODULE_MEZIY_THRUST"))
                {
                    if (avgMeziyThrust > 0.01f)
                        meziyActivator.TryActivate("MODULE_MEZIY_THRUST", +1f);
                    else if (avgMeziyThrust < -0.01f)
                        meziyActivator.TryActivate("MODULE_MEZIY_THRUST", -1f);
                    else
                        meziyActivator.Deactivate("MODULE_MEZIY_THRUST");
                }
            }
            else if (meziyActivator != null)
            {
                // Нет топлива или engine stalled -- деактивируем всё
                meziyActivator.Deactivate("MODULE_MEZIY_PITCH");
                meziyActivator.Deactivate("MODULE_MEZIY_ROLL");
                meziyActivator.Deactivate("MODULE_MEZIY_YAW");
                meziyActivator.Deactivate("MODULE_MEZIY_THRUST");
            }

            // 1.9. Определяем hasInput переменные заранее (для fuel check и таймера)
            bool hasYawInputCheck = Mathf.Abs(avgYaw) > 0.01f;
            bool hasPitchInputCheck = Mathf.Abs(avgPitch) > 0.01f;
            bool hasRollInputCheck = false;
            if (_rollUnlocked && !engineStalled)
            {
                hasRollInputCheck = Mathf.Abs(avgRoll) > 0.01f;
            }

            // Расход/регенерация топлива (Сессия 5)
            // Топливо тратится от ВСЕХ действий: thrust, yaw, pitch, lift, roll
            if (fuelSystem != null)
            {
                bool hasAnyAction = Mathf.Abs(avgThrust) > 0.01f
                    || hasYawInputCheck || hasPitchInputCheck
                    || Mathf.Abs(avgVertical) > 0.01f
                    || hasRollInputCheck;

                if (engineStalled || !hasAnyAction)
                {
                    // Нет ввода — регенерация
                    fuelSystem.RegenFuel(dt);
                }
                else
                {
                    // Есть ввод — расход (сумма всех действий)
                    float totalActivity = Mathf.Abs(avgThrust)
                        + Mathf.Abs(avgYaw) + Mathf.Abs(avgPitch)
                        + Mathf.Abs(avgVertical);
                    // Нормализуем: 4 канала → множитель ~0.25 чтобы базовый расход при full thrust
                    float activityFactor = Mathf.Clamp01(totalActivity * 0.25f);
                    fuelSystem.ConsumeFuelPerSecond(dt, activityFactor);
                }
            }

            // T-HULL: если корпус сломан — множитель скоростей
            float hullSpeedMult = _hullBroken ? _hull.Config.brokenSpeedMultiplier : 1f;

            // 2. Smooth thrust ramp-up (0.3s до полной тяги)
            // thrustPenalty применяется при дозаправке отдельно в ClampVelocity
            float targetThrust = avgThrust * thrustForce * _moduleThrustMult * hullSpeedMult;
            _currentThrust = Mathf.SmoothDamp(_currentThrust, targetThrust, ref _thrustVelocitySmooth, thrustSmoothTime);

            // 3. Smooth yaw с затуханием (0.6s smooth, 1.0s decay)
            float targetYawRate = avgYaw * yawForce * _moduleYawMult * hullSpeedMult;
            bool hasYawInput = Mathf.Abs(avgYaw) > 0.01f;
            _currentYawRate = hasYawInput
                ? Mathf.SmoothDamp(_currentYawRate, targetYawRate, ref _yawVelocitySmooth, yawSmoothTime)
                : Mathf.SmoothDamp(_currentYawRate, 0f, ref _yawVelocitySmooth, yawDecayTime);

            // 4. Smooth pitch с затуханием (0.7s smooth, 0.8s decay)
            float targetPitchRate = avgPitch * pitchForce * _modulePitchMult * hullSpeedMult;
            bool hasPitchInput = Mathf.Abs(avgPitch) > 0.01f;
            _currentPitchRate = hasPitchInput
                ? Mathf.SmoothDamp(_currentPitchRate, targetPitchRate, ref _pitchVelocitySmooth, pitchSmoothTime)
                : Mathf.SmoothDamp(_currentPitchRate, 0f, ref _pitchVelocitySmooth, pitchDecayTime);

            // 5. Smooth lift (очень медленно, 1.0s)
            float targetLift = avgVertical * verticalForce * _moduleLiftMult * hullSpeedMult;
            _currentLiftForce = Mathf.SmoothDamp(_currentLiftForce, targetLift, ref _liftVelocitySmooth, liftSmoothTime);
            // Clamp к максимальной скорости лифта (Сессия 2: используем активный коридор)
            float maxLiftSpeed = (_activeCorridor != null && _activeCorridor.isGlobal) ? 2.5f : 2.0f;
            float maxLiftForce = maxLiftSpeed * _rb.mass * Mathf.Abs(Physics.gravity.y);
            _currentLiftForce = Mathf.Clamp(_currentLiftForce, -maxLiftForce, maxLiftForce);

            // 5.5. Roll (T-SHIP-FIX01: интент Z/C от пилотов) -- непрерывный крен
            float rollForce = _rb.mass * 0.2f * _moduleRollMult;  // 200 для Medium * roll modifier
            bool hasRollInput = false;
            if (!engineStalled)
            {
                hasRollInput = Mathf.Abs(avgRoll) > 0.01f;
                float targetRollRate = avgRoll * rollForce;
                _currentRollRate = hasRollInput
                    ? Mathf.SmoothDamp(_currentRollRate, targetRollRate, ref _rollVelocitySmooth, 0.4f)
                    : Mathf.SmoothDamp(_currentRollRate, 0f, ref _rollVelocitySmooth, 0.8f);
            }
            else
            {
                // Roll заблокирован -- затухаем к 0
                _currentRollRate = Mathf.SmoothDamp(_currentRollRate, 0f, ref _rollVelocitySmooth, 0.5f);
            }

            // 6. Обновляем таймер отсутствия ввода
            bool hasAnyInput = Mathf.Abs(avgThrust) > 0.01f || hasYawInput || hasPitchInput || Mathf.Abs(avgVertical) > 0.01f || hasRollInput;
            if (hasAnyInput)
            {
                _noInputTimer = 0f;
            }
            else
            {
                _noInputTimer += dt;
            }

            // 7. Сессия 2: Валидация высоты и применение эффектов
            ValidateAndApplyAltitudeEffects(dt);

            // 8. Применяем силы (с учётом деградации если есть)
            ApplyThrustForce(_currentThrust * _currentDegradationModifiers.thrust);
            ApplyAntiGravity();
            ApplyLiftForce(_currentLiftForce * _currentDegradationModifiers.vertical);
            ApplyRotation(_currentYawRate * _currentDegradationModifiers.yaw,
                _currentPitchRate * _currentDegradationModifiers.pitch, _currentRollRate);

            // 9. Стабилизация (если нет ввода 0.5s+)
            if (autoStabilize && _noInputTimer > 0.5f)
                ApplyStabilization();

            // 9.5. Применить мезиевые эффекты (Сессия 5)
            ApplyMeziyEffects(dt);

            // 9.6. Ветер (Сессия 3)
            // T-PLAYER-PERSIST: frozen = ветер не применяется
            if (!_frozenByNoPilot)
            {
                ApplyWind(dt);

                // 9.65. Глобальный ветер из WindManager (аддитивно к зонам)
                ApplyGlobalWind(dt);
            }


            // 10. Ограничение скорости (с учётом штрафа дозаправки)
            ClampVelocity(isRefueling);

            // T-PLAYER-PERSIST (D1): каждый кадр держим velocity = 0 пока frozen
            if (_frozenByNoPilot && _rb != null && !_rb.isKinematic)
            {
                if (_rb.linearVelocity.sqrMagnitude > 0.001f)
                    _rb.linearVelocity = Vector3.zero;
                if (_rb.angularVelocity.sqrMagnitude > 0.001f)
                    _rb.angularVelocity = Vector3.zero;
            }

            // 11. Ограничение угла тангажа
            ClampPitchAngle();

            // 12. Сброс буфера ввода
            _sumThrust = 0; _sumYaw = 0; _sumPitch = 0; _sumVertical = 0;
            _sumRoll = 0; _sumMeziyPitch = 0; _sumMeziyRoll = 0; _sumMeziyYaw = 0; _sumMeziyThrust = 0;
            _boostCount = 0; _refuelCount = 0; _inputCount = 0;
        }

        /// <summary>
        /// Пилот шлёт ввод на сервер.
        /// T-SHIP-FIX01: roll/meziy/refuel — от пилота; все float clamp [-1,1] (заход на FIX02).
        /// </summary>
        [Rpc(SendTo.Server)]
                private void SubmitShipInputRpc(float thrust, float yaw, float pitch, float vertical, bool boost,
                    float roll, float meziyPitch, float meziyRoll, float meziyYaw, float meziyThrust, bool refuel,
                    RpcParams rpcParams = default)
                {
                    if (!CanSimulateInCurrentCoordinates) return;
                    if (!_pilots.Contains(rpcParams.Receive.SenderClientId)) return;
                    // T-DOCK-09: если корабль пристыкован — двигатель заблокирован, ввод игнорируем.
                    // Defense in depth — owner-side guard есть в SendShipInput, но клиент может
                    // дёрнуть RPC напрямую через модифицированный клиент.
                    if (_netIsDocked.Value) return;

                    _sumThrust += Mathf.Clamp(thrust, -1f, 1f);
                    _sumYaw += Mathf.Clamp(yaw, -1f, 1f);
                    _sumPitch += Mathf.Clamp(pitch, -1f, 1f);
                    _sumVertical += Mathf.Clamp(vertical, -1f, 1f);
                    _sumRoll += Mathf.Clamp(roll, -1f, 1f);
                    _sumMeziyPitch += Mathf.Clamp(meziyPitch, -1f, 1f);
                    _sumMeziyRoll += Mathf.Clamp(meziyRoll, -1f, 1f);
                    _sumMeziyYaw += Mathf.Clamp(meziyYaw, -1f, 1f);
                    _sumMeziyThrust += Mathf.Clamp(meziyThrust, -1f, 1f);
                    if (boost) _boostCount++;
                    if (refuel) _refuelCount++;
                    _inputCount++;
                }

                public void SendShipInput(float thrust, float yaw, float pitch, float vertical, bool boost,
                    float roll, float meziyPitch, float meziyRoll, float meziyYaw, float meziyThrust, bool refuel)
                {
                    // Clients observe a server-authoritative ship; they must not require local authority to submit pilot input.
                    if (!CanObserveInCurrentCoordinates) return;
                    // Guard: не отправляем RPC если NGO не готов или корабль не spawned
                    // (защита от NRE в __endSendRpc при scene transition / shutdown)
                    if (NetworkManager.Singleton == null || !IsSpawned) return;
                    // T-DOCK-09: если корабль пристыкован — двигатель заблокирован.
                    // Игрок должен сначала через T → CommPanel → "Отстыковка" → одобрение,
                    // чтобы снять флаг IsDocked (см. AUDIT_AND_REFACTOR.md §1.3).
                    if (_netIsDocked.Value) return;
                    SubmitShipInputRpc(thrust, yaw, pitch, vertical, boost,
                        roll, meziyPitch, meziyRoll, meziyYaw, meziyThrust, refuel);
                }

        private void ApplyThrustForce(float currentThrust)
        {
            if (Mathf.Abs(currentThrust) < 0.01f) return;

            // T-CARGO-03: штраф скорости от груза с сервера (через NetworkVariable).
            // Источник: TradeWorld.GetSpeedPenalty(), обновляется через OnCargoChanged.
            // legacy ProjectC.Player.CargoSystem удалён в T-CARGO-05.
            float cargoPenalty = _serverCargoPenalty.Value;

            _rb.AddForce(transform.forward * currentThrust * cargoPenalty, ForceMode.Force);
        }

        private void ApplyAntiGravity()
        {
            // T-PLAYER-PERSIST: frozen = антигравитация не нужна (velocity zeroится)
            if (_frozenByNoPilot) return;
            if (antiGravity <= 0f) return;
            // ENGINE-STATE: без двигателя (и без NPC) — не компенсируем гравитацию
            if (!_engineRunning && !_hasNpcPilot) return;
            float gravityCompensation = _rb.mass * Mathf.Abs(Physics.gravity.y) * antiGravity;
            _rb.AddForce(Vector3.up * gravityCompensation, ForceMode.Force);
        }

        private void ApplyLiftForce(float currentLiftForce)
        {
            if (Mathf.Abs(currentLiftForce) < 0.01f) return;
            _rb.AddForce(Vector3.up * currentLiftForce, ForceMode.Force);
        }

        private void ApplyRotation(float yawRate, float pitchRate, float rollRate)
        {
            if (Mathf.Abs(yawRate) > 0.01f)
                _rb.AddTorque(Vector3.up * yawRate, ForceMode.Force);

            if (Mathf.Abs(pitchRate) > 0.01f)
                _rb.AddTorque(transform.right * -pitchRate, ForceMode.Force);

            // Roll: применяем по локальной оси forward
            if (Mathf.Abs(rollRate) > 0.01f)
                _rb.AddTorque(transform.forward * rollRate, ForceMode.Force);
        }

        private void ApplyStabilization()
        {
            // Получаем текущие углы в диапазоне [-180, 180]
            float currentPitch = GetNormalizedPitch();
            float currentRoll = GetNormalizedRoll();

            // Ошибка (отклонение от горизонта)
            float pitchError = currentPitch;  // desired = 0
            float rollError = currentRoll;    // desired = 0

            // MODULE_ROLL: если крен разблокирован, уменьшить стабилизацию крена
            float effectiveRollStabForce = _rollUnlocked ? rollStabForce * 0.3f : rollStabForce;

            // PI-подобный контроллер: возврат к горизонту за ~3с
            Vector3 stabilizationTorque = new Vector3(
                -pitchError * pitchStabForce,   // pitch к 0
                0f,                              // yaw НЕ стабилизируется
                -rollError * effectiveRollStabForce      // roll к 0 (мягче если разблокирован)
            );

            _rb.AddTorque(stabilizationTorque, ForceMode.Force);
        }

        /// <summary>
        /// Получить угол тангажа в диапазоне [-180, 180]
        /// </summary>
        private float GetNormalizedPitch()
        {
            float angle = transform.eulerAngles.x;
            if (angle > 180f) angle -= 360f;
            return angle;
        }

        /// <summary>
        /// Получить угол крена в диапазоне [-180, 180]
        /// </summary>
        private float GetNormalizedRoll()
        {
            float angle = transform.eulerAngles.z;
            if (angle > 180f) angle -= 360f;
            return angle;
        }

        private bool HasNoInput(float t, float y, float p, float v) =>
            Mathf.Abs(t) < 0.01f && Mathf.Abs(y) < 0.01f && Mathf.Abs(p) < 0.01f && Mathf.Abs(v) < 0.01f;

        /// <summary>
        /// Сессия 4: Инициализация системы модулей.
        /// Вызывается из Awake().
        /// </summary>
        private void InitializeModules()
        {
            if (moduleManager != null)
            {
                moduleManager.Initialize(shipFlightClass);
            }
        }

        /// <summary>
        /// Сессия 4: Применить модификаторы от установленных модулей.
        /// Вызывается каждый FixedUpdate после AverageInputs.
        /// Сессия 5_3: добавлены пассивные мезиевые эффекты.
        /// </summary>
        private void ApplyModuleModifiers()
        {
            // Сбросить roll unlock каждый кадр (пересчитывается из слотов)
            _rollUnlocked = false;

            if (moduleManager != null)
            {
                _moduleThrustMult = moduleManager.GetThrustMultiplier();
                _moduleYawMult = moduleManager.GetYawMultiplier();
                _modulePitchMult = moduleManager.GetPitchMultiplier();
                _moduleRollMult = moduleManager.GetRollMultiplier();
                _moduleLiftMult = moduleManager.GetLiftMultiplier();
                _moduleMaxSpeedMod = moduleManager.GetMaxSpeedModifier();
                _moduleWindExposureMod = moduleManager.GetWindExposureModifier();

                // Сессия 5_3: пассивные мезиевые эффекты (умножаются поверх обычных модульных множителей)
                // Сессия 5_4: добавлен Thrust
                if (meziyActivator != null)
                {
                    _modulePitchMult *= meziyActivator.GetPassiveModifier(MeziyAxis.Pitch);
                    _moduleRollMult *= meziyActivator.GetPassiveModifier(MeziyAxis.Roll);
                    _moduleYawMult *= meziyActivator.GetPassiveModifier(MeziyAxis.Yaw);
                    _moduleThrustMult *= meziyActivator.GetPassiveModifier(MeziyAxis.Thrust);
                }

                // Проверить MODULE_ROLL для разблокировки крена
                CheckRollUnlock();
            }
            else
            {
                // Если менеджера нет — базовые значения
                _moduleThrustMult = 1f;
                _moduleYawMult = 1f;
                _modulePitchMult = 1f;
                _moduleRollMult = 1f;
                _moduleLiftMult = 1f;
                _moduleMaxSpeedMod = 0f;
                _moduleWindExposureMod = 0f;
            }
        }

        /// <summary>
        /// Сессия 5: Проверить установлен ли MODULE_ROLL.
        /// Если да — разблокировать крен.
        /// </summary>
        private void CheckRollUnlock()
        {
            if (moduleManager == null) return;

            foreach (var slot in moduleManager.slots)
            {
                if (slot != null && slot.isOccupied && slot.installedModule.moduleId == "MODULE_ROLL")
                {
                    _rollUnlocked = true;
                    return;
                }
            }
        }

        private void ClampVelocity(bool isRefueling = false)
        {
            // Базовая maxSpeed + модификатор от модулей
            float effectiveMaxSpeed = (maxSpeed + _moduleMaxSpeedMod) * (_hullBroken ? _hull.Config.brokenSpeedMultiplier : 1f);

            // Штраф к скорости при атмосферной дозаправке
            if (isRefueling && fuelSystem != null)
                effectiveMaxSpeed *= fuelSystem.speedPenaltyMult;

            if (_rb.linearVelocity.magnitude > effectiveMaxSpeed)
                _rb.linearVelocity = _rb.linearVelocity.normalized * effectiveMaxSpeed;
        }

        /// <summary>
        /// Ограничить угол тангажа ±maxPitchAngle
        /// </summary>
        private void ClampPitchAngle()
        {
            float currentPitch = GetNormalizedPitch();

            if (currentPitch > maxPitchAngle)
            {
                // "Отталкиваем" нос вниз
                float correction = (currentPitch - maxPitchAngle) * 10f;
                _rb.AddTorque(transform.right * correction, ForceMode.Force);
            }
            else if (currentPitch < -maxPitchAngle)
            {
                float correction = (currentPitch + maxPitchAngle) * 10f;
                _rb.AddTorque(transform.right * correction, ForceMode.Force);
            }
        }

        /// <summary>
        /// T-ALT02: permit применяется только к кораблю, которым управляет живой игрок-пилот.
        /// NPC (_hasNpcPilot) и корабль без пилота получают default — прежнее поведение.
        /// </summary>
        private AltitudePermit GetAppliedAltitudePermit()
        {
            if (moduleManager == null || _pilots.Count == 0) return default(AltitudePermit);
            return moduleManager.GetAltitudePermit();
        }

        /// <summary>
        /// Сессия 2: Валидация высоты и применение эффектов коридоров.
        /// Определяет активный коридор, проверяет статус и применяет эффекты.
        /// </summary>
        private void RefreshAltitudeState()
        {
            if (corridorSystem == null) corridorSystem = AltitudeCorridorSystem.Instance;
            _activeCorridor = corridorSystem != null
                ? corridorSystem.GetActiveCorridor(transform.position, _activeCorridor, this)
                : null;

            var permit = GetAppliedAltitudePermit();
            var eval = AltitudePermitEvaluator.Evaluate(_activeCorridor,
                WorldAltitude.FromRuntimeY(transform.position.y), permit);

            _currentAltitudeStatus = eval.status;
            _altitudeEffectiveMin = eval.effectiveMin;
            _altitudeEffectiveMax = eval.effectiveMax;
            _altitudeLowerUnlimited = eval.lowerUnlimited;
            _altitudeUpperUnlimited = eval.upperUnlimited;
            _altitudeUpperLimitOverridden = eval.upperLimitOverridden;
            _altitudeSeverity = (byte)Mathf.Clamp(Mathf.RoundToInt(eval.severity01 * 255f), 0, 255);
        }

        private void ValidateAndApplyAltitudeEffects(float dt)
        {
            _currentDegradationModifiers = DegradationModifiers.Identity;
            if (_activeCorridor == null || _rb == null || _rb.isKinematic || IsDocked ||
                _frozenByNoPilot || _pilots.Count == 0)
            {
                _turbulence?.Reset();
                return;
            }

            float currentAlt = WorldAltitude.FromRuntimeY(transform.position.y);
            var permit = GetAppliedAltitudePermit();
            var eval = AltitudePermitEvaluator.Evaluate(_activeCorridor, currentAlt, permit);
            _currentAltitudeStatus = eval.status;
            _altitudeEffectiveMin = eval.effectiveMin;
            _altitudeEffectiveMax = eval.effectiveMax;
            _altitudeLowerUnlimited = eval.lowerUnlimited;
            _altitudeUpperUnlimited = eval.upperUnlimited;
            _altitudeUpperLimitOverridden = eval.upperLimitOverridden;
            _altitudeSeverity = (byte)Mathf.Clamp(Mathf.RoundToInt(eval.severity01 * 255f), 0, 255);

            if (!eval.lowerUnlimited && _turbulence != null && eval.status == AltitudeStatus.DangerLower)
            {
                float severity = TurbulenceEffect.CalculateSeverity(currentAlt, eval.effectiveMin, 200f);
                _turbulence.Update(severity, dt);
            }
            else
            {
                _turbulence?.Reset();
            }

            if (!eval.upperUnlimited && _degradation != null && eval.status == AltitudeStatus.DangerUpper)
            {
                float criticalAlt = eval.effectiveMax + _activeCorridor.criticalUpperMargin;
                float severity = SystemDegradationEffect.CalculateSeverity(currentAlt, criticalAlt, 500f);
                _currentDegradationModifiers = _degradation.GetModifiers(severity);
                _degradation.ApplyExtraDrag(severity);
            }
        }

        public float CurrentSpeed => _rb != null ? _rb.linearVelocity.magnitude : 0f;
        public bool IsGrounded => Physics.Raycast(transform.position, Vector3.down, out _, 1.5f);

        /// <summary>
        /// T-SHIPDECK-03: точка возврата на палубу (спасение, старые сейвы без
        /// локальной позы). Если у корабля есть PilotSeat — это место у штурвала;
        /// иначе прежний fallback «корень +1.5 м» (у крупных судов может быть
        /// внутри корпуса, но для префабов без кресла другой опоры нет).
        /// </summary>
        public Vector3 GetExitPosition()
        {
            var seat = GetComponentInChildren<PilotSeatController>(true);
            if (seat != null) return seat.transform.position + Vector3.up * 0.1f;
            return transform.position + Vector3.up * 1.5f;
        }

        /// <summary>
        /// T-SHIPDECK-03: поза игрока в системе координат корня корабля.
        /// Локальная поза переживает floating-origin rebase и движение судна:
        /// при ресторре её достаточно перевести через живой ShipRoot.TransformPoint.
        /// </summary>
        public bool TryGetLocalPose(Vector3 worldPosition, Quaternion worldRotation,
            out Vector3 localPosition, out Quaternion localRotation)
        {
            localPosition = Vector3.zero;
            localRotation = Quaternion.identity;
            Transform root = ShipRoot;
            if (root == null) return false;
            localPosition = root.InverseTransformPoint(worldPosition);
            localRotation = Quaternion.Inverse(root.rotation) * worldRotation;
            return float.IsFinite(localPosition.x) && float.IsFinite(localPosition.y) &&
                   float.IsFinite(localPosition.z) && float.IsFinite(localRotation.x) &&
                   float.IsFinite(localRotation.y) && float.IsFinite(localRotation.z) &&
                   float.IsFinite(localRotation.w);
        }

        /// <summary>
        /// T-SHIPDECK-03: server-side определение живого корабля под ногами пешего
        /// игрока. Тот же probe, что и TryResolveDeckShipId, но возвращает сам корабль —
        /// нужен для локальной позы сейва.
        /// </summary>
        public static bool TryResolveDeckShip(Vector3 feetPos, out ShipController ship)
        {
            ship = null;
            if (!Physics.SphereCast(feetPos + Vector3.up * 0.5f, 0.35f, Vector3.down,
                    out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore))
                return false;
            if (hit.collider == null) return false;
            ship = hit.collider.GetComponentInParent<ShipController>();
            return ship != null && ship.IsSpawned;
        }

        /// <summary>
        /// T-SHIPDECK-01: server-side определение корабля, на палубе которого стоит
        /// игрок. Carry считается на owner-стороне, сервер про чужую опору не знает —
        /// probe сам (зеркало ParomRoute.TryResolveRouteId). Только пеший режим:
        /// пилот в кресле идёт inShip-путём.
        /// </summary>
        /// <param name="feetPos">Центр капсулы игрока (transform.position с CharacterController).</param>
        public static bool TryResolveDeckShipId(Vector3 feetPos, out string shipPersistentId)
        {
            shipPersistentId = "";
            // T-SHIPDECK-01-fix: геометрия проверена по сцене — верх палубы
            // Ship_Light_root (`BARGE_MAIN_DECK`) лежит на +0.46 от корня корабля,
            // т.е. ~1 м ниже ступней; у других кораблей и надстроек зазор до 4–5 м.
            // Прежние 2.5 м от pos+1 не дотягивались до палубы (сейв 23.11 20:21:
            // игрок в 3.48 м над корнем → луч останавливался на +1.98).
            if (!TryResolveDeckShip(feetPos, out ShipController ship)) return false;
            shipPersistentId = ship.ShipPersistentId;
            return !string.IsNullOrEmpty(shipPersistentId);
        }

        public int PilotCount => _pilots.Count;
        public bool HasPilot(ulong clientId) => _pilots.Contains(clientId);
        public bool IsFrozenByNoPilot => _frozenByNoPilot;

        // S-HUD-01: Expose данные для ShipHudController (additive, no logic).
        // Никаких переименований, никаких рефакторингов — только геттеры поверх уже существующего состояния.
        public float MaxSpeed => maxSpeed;
        public float PitchAngleDegrees { get { float a = transform.eulerAngles.x; if (a > 180f) a -= 360f; return a; } }
        public float RollAngleDegrees  { get { float a = transform.eulerAngles.z; if (a > 180f) a -= 360f; return a; } }
        public float YawAngleDegrees   => transform.eulerAngles.y;
        public float VerticalSpeed     => _rb != null ? _rb.linearVelocity.y : 0f;
        /// <summary>Компонента скорости вдоль носа корабля (м/с). Положительная = вперёд (W), отрицательная = назад (S).</summary>
        public float ForwardSpeedMps   => _rb != null ? Vector3.Dot(_rb.linearVelocity, transform.forward) : 0f;
        public Vector3 AngularVelocity => _rb != null ? _rb.angularVelocity : Vector3.zero;
        public AltitudeCorridorData ActiveCorridor => _activeCorridor;
        public AltitudeStatus CurrentAltitudeStatus => _currentAltitudeStatus;
        /// <summary>Ссылка на менеджер модулей корабля (для HUD).</summary>
        public ShipModuleManager ShipModuleManager => moduleManager;
        /// <summary>Ссылка на активатор мезиевых модулей (для HUD).</summary>
        public MeziyModuleActivator MeziyModuleActivator => meziyActivator;
        /// <summary>Ссылка на систему топлива (для HUD).</summary>
        public ShipFuelSystem FuelSystem => fuelSystem;

        /// <summary>
        /// Добавить пилота (кооп — несколько могут одновременно).
        /// T-SHIP-FIX02: server-authoritative — мутирует только сервер, всем рассылает broadcast.
        /// Посадка уже ownership-gated выше (SubmitSwitchModeRpc, T-KEY-06).
        /// </summary>
        public void AddPilot(NetworkPlayer pilot)
        {
            if (!IsServer) return;
            // Guard: не отправляем RPC если NGO не готов или корабль не spawned
            // (защита от NRE в __endSendRpc при scene transition / shutdown)
            if (NetworkManager.Singleton == null || !IsSpawned) return;
            AddPilotRpc(pilot.OwnerClientId);
        }

        [Rpc(SendTo.Everyone)]
        private void AddPilotRpc(ulong clientId, RpcParams rpcParams = default)
        {
            // T-SHIP-FIX02: принимать только серверный broadcast (прямые клиентские вызовы = чит).
            if (NetworkManager.Singleton == null ||
                rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId)
            {
                Debug.LogWarning($"[ShipController:{name}] AddPilotRpc denied: sender={rpcParams.Receive.SenderClientId} is not server (client={clientId})");
                return;
            }
            _pilots.Add(clientId);
            _frozenByNoPilot = false; // T-PLAYER-PERSIST: разморозка
            enabled = true;
        }

        /// <summary>
        /// Снять пилота.
        /// T-SHIP-FIX02: server-authoritative — мутирует только сервер, всем рассылает broadcast.
        /// </summary>
        public void RemovePilot(ulong clientId)
        {
            if (!IsServer) return;
            // Guard: не отправляем RPC если NGO не готов или корабль не spawned
            // (защита от NRE в __endSendRpc при scene transition / shutdown)
            if (NetworkManager.Singleton == null || !IsSpawned) return;
            RemovePilotRpc(clientId);
        }

        [Rpc(SendTo.Everyone)]
        private void RemovePilotRpc(ulong clientId, RpcParams rpcParams = default)
        {
            // T-SHIP-FIX02: принимать только серверный broadcast (прямые клиентские вызовы = чит).
            if (NetworkManager.Singleton == null ||
                rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId)
            {
                Debug.LogWarning($"[ShipController:{name}] RemovePilotRpc denied: sender={rpcParams.Receive.SenderClientId} is not server (client={clientId})");
                return;
            }
            _pilots.Remove(clientId);

            // T-PLAYER-PERSIST: если пилотов не осталось и двигатель включён — заморозка
            if (_pilots.Count == 0 && _engineRunning && !_hasNpcPilot && !_frozenByNoPilot)
            {
                if (_rb != null && !_rb.isKinematic)
                {
                    _rb.linearVelocity = Vector3.zero;
                    _rb.angularVelocity = Vector3.zero;
                }
                _frozenByNoPilot = true;

                // Сбросить накопленный ввод
                _sumThrust = 0; _sumYaw = 0; _sumPitch = 0; _sumVertical = 0;
                _sumRoll = 0; _sumMeziyPitch = 0; _sumMeziyRoll = 0; _sumMeziyYaw = 0; _sumMeziyThrust = 0;
                _boostCount = 0; _refuelCount = 0; _inputCount = 0;

                if (_debugLog)
                    Debug.Log($"[ShipController:{name}] Frozen by no pilot. Engine ON, fuel/wind suspended.");
            }
        }

        /// <summary>
        /// T-PLAYER-PERSIST: принудительная заморозка из ShipPositionServer.ApplyRestore.
        /// Вызывается после восстановления engine=ON при старте сервера.
        /// </summary>
        public void ApplyPersistenceFreeze()
        {
            if (!IsServer) return;
            if (_frozenByNoPilot) return; // уже frozen

            _frozenByNoPilot = true;
            _sumThrust = 0; _sumYaw = 0; _sumPitch = 0; _sumVertical = 0;
            _sumRoll = 0; _sumMeziyPitch = 0; _sumMeziyRoll = 0; _sumMeziyYaw = 0; _sumMeziyThrust = 0;
            _boostCount = 0; _refuelCount = 0; _inputCount = 0;

            if (_rb != null && !_rb.isKinematic)
            {
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
            }

            if (_debugLog)
                Debug.Log($"[ShipController:{name}] Persistence freeze applied. Engine ON, ship held in place.");
        }

        /// <summary>
        /// Сессия 5_3: Применить passive/active между эффекты к кораблю.
        /// Вызывается из FixedUpdate после стабилизации.
        /// - Пассивный эффект: бесплатный множитель управления (через ApplyModuleModifiers)
        /// - Активный выхлоп: torque + расход топлива + частицы
        /// - Перегрев: частицы ВЫКЛ, torque ВЫКЛ, кулдаун
        /// </summary>
        private void ApplyMeziyEffects(float dt)
        {
            if (meziyActivator == null) return;

            // Расход топлива для активных модулей (пассивные НЕ расходуют)
            meziyActivator.ConsumeFuelForActiveModules(dt);

            _meziyActive = false;
            _activeMeziyTorque = Vector3.zero;
            float meziyThrustForce = 0f;

            var allStates = meziyActivator.GetActiveStates();

            foreach (var kvp in allStates)
            {
                string moduleId = kvp.Key;
                var state = kvp.Value;

                // Пропускаем неактивные и перегретые
                if (!state.isActive || state.isOnCooldown) continue;

                _meziyActive = true;
                ShipModule module = state.module;

                // Применить torque по направлению из состояния пилота
                float dir = state.activeDirection;
                if (Mathf.Abs(dir) < 0.01f) continue;

                switch (moduleId)
                {
                    case "MODULE_MEZIY_PITCH":
                        _activeMeziyTorque += transform.right * module.meziyForce * dir * _currentDegradationModifiers.pitch;
                        break;

                    case "MODULE_MEZIY_ROLL":
                        _activeMeziyTorque += transform.forward * module.meziyForce * dir;
                        break;

                    case "MODULE_MEZIY_YAW":
                        _activeMeziyTorque += Vector3.up * module.meziyForce * dir * _currentDegradationModifiers.yaw;
                        break;

                    case "MODULE_MEZIY_THRUST":
                        // Thrust — не torque, а сила вдоль оси transform.forward
                        // dir = +1 (вперёд, Shift+W) или -1 (назад/торможение, Shift+S)
                        meziyThrustForce += module.meziyForce * dir;
                        _meziyActive = true;
                        break;
                }
            }

            // Применить torque к Rigidbody
            if (_activeMeziyTorque.sqrMagnitude > 0.01f)
            {
                _rb.AddTorque(_activeMeziyTorque, ForceMode.Force);
            }

            // Применить meziy thrust boost (MODULE_MEZIY_THRUST)
            // T-SHIP-FIX05: без * dt — ForceMode.Force уже интегрирует за fixedDeltaTime
            // (как все остальные AddForce в файле). Было dt^2 — тяга слабее в ~50 раз.
            if (Mathf.Abs(meziyThrustForce) > 0.01f)
            {
                _rb.AddForce(transform.forward * (meziyThrustForce * _currentDegradationModifiers.thrust), ForceMode.Force);
            }

            // Обновить визуал (только при активной тяге, НЕ при перегреве)
            if (meziyVisual != null)
            {
                if (_meziyActive)
                    meziyVisual.Activate();
                else
                    meziyVisual.Deactivate();
            }
        }

        // T-SHIP-FIX01: IsKeyDown/KeyCodeToKey/GetCurrentRollInput/GetCurrentPitchInput/GetCurrentYawInput
        // удалены — сервер клавиатуру не читает, весь ввод идёт от пилотов через SubmitShipInputRpc.

        /// <summary>
        /// Сессия 5: Инициализация системы топлива.
        /// Вызывается из Awake().
        /// </summary>
        private void InitializeFuelSystem()
        {
            if (fuelSystem != null)
            {
                fuelSystem.Initialize(shipFlightClass);
                if (_debugLog) Debug.Log($"[ShipController] Fuel system initialized. Fuel: {fuelSystem.CurrentFuel}/{fuelSystem.MaxFuel}");
            }
            else
            {
            }
        }

        /// <summary>
        /// Сессия 5_3: Инициализация системы между (passive/active режим).
        /// Вызывается из Awake().
        /// </summary>
        private void InitializeMeziySystem()
        {
            if (meziyActivator != null)
            {
                meziyActivator.Initialize();

                // Diagnostic: which meziy modules found
                int pitchFound = meziyActivator.IsModuleInstalled("MODULE_MEZIY_PITCH") ? 1 : 0;
                int rollFound = meziyActivator.IsModuleInstalled("MODULE_MEZIY_ROLL") ? 1 : 0;
                int yawFound = meziyActivator.IsModuleInstalled("MODULE_MEZIY_YAW") ? 1 : 0;
                int thrustFound = meziyActivator.IsModuleInstalled("MODULE_MEZIY_THRUST") ? 1 : 0;

                if (rollFound == 0 || yawFound == 0)
                {
                    // T-PERF05/F: 23 записи за сессию (по одной на корабль) — под общим мастер-флагом.
                    if (Debug.isDebugBuild && ProjectC.Core.ProjectLog.Verbose)
                        Debug.Log("[ShipController] Some meziy modules NOT found!");
                }
            }
        }

        /// <summary>
        /// Применить внешнюю силу (например, ветер из WindZone).
        /// Вызывается только на сервере.
        /// </summary>
        public void ApplyExternalForce(Vector3 force)
        {
            if (!IsServer || _rb == null) return;
            if (_frozenByNoPilot) return; // T-PLAYER-PERSIST: frozen = игнор
            _rb.AddForce(force, ForceMode.Force);
        }

        /// <summary>
        /// Зарегистрировать зону ветра (вызывается из WindZone.OnTriggerEnter)
        /// </summary>
        public void RegisterWindZone(ProjectC.Ship.ShipWindZone zone)
        {
            if (!_activeWindZones.Contains(zone))
            {
                _activeWindZones.Add(zone);
            }
        }

        /// <summary>
        /// Отрегистрировать зону ветра (вызывается из WindZone.OnTriggerExit)
        /// </summary>
        public void UnregisterWindZone(ProjectC.Ship.ShipWindZone zone)
        {
            _activeWindZones.Remove(zone);
        }

        /// <summary>
        /// Получить количество активных зон ветра (для дебага)
        /// </summary>
        public int GetActiveWindZoneCount() => _activeWindZones.Count;

        /// <summary>
        /// Применить силу ветра от всех активных зон.
        /// Ветер суммируется векторно от всех зон, плавный lerp при входе/выходе.
        /// </summary>
        private void ApplyWind(float dt)
        {
            if (_activeWindZones.Count == 0)
            {
                // Затухание к 0 при выходе из всех зон
                _currentWindForce = Vector3.Lerp(_currentWindForce, Vector3.zero, dt / windDecayTime);
            }
            else
            {
                // Суммировать ветер от всех активных зон
                Vector3 totalWind = Vector3.zero;
                foreach (var zone in _activeWindZones)
                {
                    if (zone != null && zone.windData != null)
                    {
                        totalWind += zone.GetWindForceAtPosition(transform.position);
                    }
                }
                // Lerp к целевой силе (плавный переход между зонами)
                _currentWindForce = Vector3.Lerp(_currentWindForce, totalWind, dt / windDecayTime);
            }

            // Применить с учётом влияния и экспозиции (базовая + модификатор модулей)
            float effectiveWindExposure = windExposure + _moduleWindExposureMod;
            Vector3 windEffect = _currentWindForce * windInfluence * effectiveWindExposure;
            if (windEffect.sqrMagnitude > 0.01f)
            {
                _rb.AddForce(windEffect, ForceMode.Force);
            }
        }

        /// <summary>
        /// Применить глобальный ветер из WindManager (в дополнение к локальным WindZone).
        /// Все силы настраиваются в инспекторе: _globalWindForceScale (Н на м/с),
        /// windInfluence, windExposure. Server-only (вызывается из server-блока FixedUpdate).
        /// </summary>
        private void ApplyGlobalWind(float dt)
        {
            float decay = Mathf.Max(0.01f, windDecayTime);

            // Выключено — плавно гасим накопленную силу и выходим.
            if (!_globalWindEnabled)
            {
                _currentGlobalWindForce = Vector3.Lerp(_currentGlobalWindForce, Vector3.zero, dt / decay);
                return;
            }

            var wind = Core.WindManager.Instance;
            if (wind == null)
            {
                if (Time.time - _lastGlobalWindLogTime > 1f)
                {
                    _lastGlobalWindLogTime = Time.time;
                    Debug.LogWarning($"[ShipController:{name}] Global wind enabled, но WindManager.Instance == null — глобальный ветер не применяется.");
                }
                _currentGlobalWindForce = Vector3.Lerp(_currentGlobalWindForce, Vector3.zero, dt / decay);
                return;
            }

            // Направление: приглушаем вертикаль, чтобы не конфликтовать с системой коридоров высот.
            Vector3 dir = wind.CurrentWindDirection;
            dir.y *= _globalWindVerticalFactor;
            if (dir.sqrMagnitude > 0.0001f)
                dir.Normalize();
            else
                dir = Vector3.zero;

            // Целевая сила (Н) = направление * скорость(м/с) * коэффициент(Н на м/с).
                        // Множитель с WindManager (глобальный тюнинг влияния ветра на все корабли).
            Vector3 targetForce = dir * wind.CurrentWindSpeed * _globalWindForceScale * wind.ShipWindMultiplier;

            // Плавный переход (как у зон).
            _currentGlobalWindForce = Vector3.Lerp(_currentGlobalWindForce, targetForce, dt / decay);

            // Классовая экспозиция + модификатор модулей — те же множители, что и у WindZone.
            float effectiveWindExposure = windExposure + _moduleWindExposureMod;
            Vector3 windEffect = _currentGlobalWindForce * windInfluence * effectiveWindExposure;

            if (windEffect.sqrMagnitude > 0.01f)
            {
                _rb.AddForce(windEffect, ForceMode.Force);
            }

            if (Time.time - _lastGlobalWindLogTime > 1f)
            {
                _lastGlobalWindLogTime = Time.time;
                if (_debugLog) Debug.Log($"[ShipController:{name}] GlobalWind dir={dir} speed={wind.CurrentWindSpeed:F1} force={windEffect.magnitude:F1}N");
            }
        }


        // ==================== COMPOSITE SHIP (Phase 0) ====================

        /// <summary>
        /// Корневой Transform корабля. ShipController всегда висит на корне,
        /// но дочерние компоненты (PilotSeat, Door, ModuleSlot) могут обращаться
        /// к корню через эту property.
        /// Phase 0 (Composite Ship).
        /// </summary>
        public Transform ShipRoot => transform.root;

        /// <summary>
        /// Найти ближайшее место пилота к указанной позиции.
        /// Используется NetworkPlayer при посадке, чтобы знать
        /// какое конкретно PilotSeatController было выбрано.
        /// Phase 1 (Composite Ship).
        /// </summary>
        public ProjectC.Ship.PilotSeatController FindNearestPilotSeat(Vector3 position, float maxDistance)
        {
            ProjectC.Ship.PilotSeatController nearest = null;
            float minDist = float.MaxValue;

            // Собираем все PilotSeatController из детей
            var seats = GetComponentsInChildren<ProjectC.Ship.PilotSeatController>(true);
            foreach (var seat in seats)
            {
                if (seat == null || !seat.gameObject.activeSelf) continue;

                var col = seat.GetComponent<Collider>();
                float dist;
                if (col != null)
                {
                    Vector3 closest = col.bounds.ClosestPoint(position);
                    dist = Vector3.Distance(position, closest);
                }
                else
                {
                    dist = Vector3.Distance(position, seat.transform.position);
                }

                if (dist < maxDistance && dist < minDist)
                {
                    minDist = dist;
                    nearest = seat;
                }
            }
            return nearest;
        }

        // ═══════════════════════════════════════════════════════════
        // T-PLAYER-PERSIST: Ship Recall — вызвать корабль на пад
        // ═══════════════════════════════════════════════════════════

        [Header("Ship Recall (серверный авторитет, T-SHIP-FIX04)")]
        [Tooltip("Стоимость вызова корабля на пад. Клиентский cost из RPC игнорируется.")]
        [SerializeField] private int _serverRecallCost = 500;

        /// <summary>
        /// Вызвать корабль на указанную позицию пада. Вызывается из RepairManagerWindow.
        /// Сервер: проверяет владение, списывает СВОЮ цену, сверяет пад со свободными, телепортирует.
        /// T-SHIP-FIX04: padPosition/cost от клиента — display-hint, не авторитет.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RecallShipToPadServerRpc(Vector3 padPosition, int cost, RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            ulong clientId = rpcParams.Receive.SenderClientId;

            // T-SHIP-FIX04: владение — сервер знает shipNetId сам, ключ от клиента не нужен.
            if (!KeyRodInstanceWorld.IsInitialized ||
                !KeyRodInstanceWorld.IsOwnerOfShip(clientId, NetworkObjectId))
            {
                Debug.LogWarning($"[ShipController:{name}] Recall denied: client={clientId} is not owner (ship={NetworkObjectId})");
                return;
            }

            // T-SHIP-FIX04: цена — серверная, клиентский cost игнорируется.
            int serverCost = Mathf.Max(0, _serverRecallCost);
            if (cost != serverCost)
            {
                Debug.LogWarning($"[ShipController:{name}] Recall cost mismatch: client={cost}, " +
                    $"server={serverCost} (client value ignored)");
            }

            // T-SHIP-FIX04: пад — сверяем с серверными свободными падами, телепорт на серверную позицию.
            Vector3 serverPadPosition;
            if (!TryResolveFreePad(padPosition, out serverPadPosition))
            {
                Debug.LogWarning($"[ShipController:{name}] Recall denied: no free pad near {padPosition} (client={clientId})");
                return;
            }

            // Списать кредиты с отправителя (до телепорта)
            if (serverCost > 0)
            {
                var trade = ProjectC.Trade.Core.TradeWorld.Instance;
                if (trade?.Repository != null)
                {
                    if (!trade.Repository.TryModifyCredits(clientId, -serverCost, out float newCredits, out string failReason))
                    {
                        Debug.LogWarning($"[ShipController:{name}] Recall denied: client={clientId}, reason={failReason}");
                        return;
                    }
                    Debug.Log($"[ShipController:{name}] Player {clientId} paid {serverCost} CR for ship recall (new={newCredits:F0})");
                }
            }

            // Если пристыкован — отстыковать
            if (_netIsDocked.Value)
                ExitDocked();

            // Телепорт на серверную позицию свободного пада
            if (_rb != null)
            {
                _rb.position = serverPadPosition;
                if (!_rb.isKinematic)
                {
                    _rb.linearVelocity = Vector3.zero;
                    _rb.angularVelocity = Vector3.zero;
                }
            }

            // Снять freeze
            _frozenByNoPilot = false;

            if (_debugLog)
                Debug.Log($"[ShipController:{name}] Recalled to pad at {serverPadPosition}, cost={serverCost}");
        }

        /// <summary>
        /// T-SHIP-FIX04: найти свободный пад рядом с клиентской точкой.
        /// Возвращает серверную позицию пада (телепорт только на неё).
        /// Редкая операция (только по RPC), FindObjectsByType здесь допустим.
        /// </summary>
        private bool TryResolveFreePad(Vector3 clientPadPosition, out Vector3 serverPadPosition)
        {
            serverPadPosition = Vector3.zero;
            const float kRecallPadTolerance = 15f;
            float bestDistSq = kRecallPadTolerance * kRecallPadTolerance;
            ProjectC.Docking.Stations.DockingPadTriggerBox best = null;

            var pads = FindObjectsByType<ProjectC.Docking.Stations.DockingPadTriggerBox>(
                FindObjectsInactive.Exclude);
            foreach (var pad in pads)
            {
                if (pad == null || pad.IsShipInside) continue;
                float dSq = (pad.transform.position - clientPadPosition).sqrMagnitude;
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    best = pad;
                }
            }

            if (best == null) return false;
            if (best.IsShipInside) return false; // перепроверка флага перед телепортом
            serverPadPosition = best.transform.position;
            return true;
        }
    }
}

