using UnityEngine;
using Unity.Netcode;
using System.Collections;
using System.Collections.Generic;
using System.Text; // T-ECON06: SanitizeEconomyKey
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
using ProjectC.World.Clouds;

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

        // T-ECON06: стабильный ключ экономики (груз/бюджеты/расписки) — отдельный от сетевого
        // NetworkObjectId и от позиционного ShipPersistentId. GUID ставится ОДИН РАЗ на инстанс
        // сцены эдитор-патчером (ProjectC/Trade/Ship Economy GUID/Assign Missing GUIDs);
        // на префабах поле обязано оставаться пустым (префаб переиспользуется — GUID инстанса).
        [Tooltip("Стабильный economy-ключ корабля (GUID инстанса сцены, T-ECON06). "
            + "Пусто на префабе; инстансам сцены назначает эдитор-патчер. Не удалять и не дублировать вручную.")]
        [SerializeField] private string _economyShipId = "";

        /// <summary>Сырое значение economy GUID инстанса (может быть пустым до патчера). T-ECON06.</summary>
        public string EconomyShipId => _economyShipId;

        /// <summary>
        /// T-ECON06: ключ персистентности экономики этого корабля. GUID инстанса, а при его
        /// отсутствии (новый инстанс до патчера / динамический спавн) — санитизированный
        /// <see cref="ShipPersistentId"/> (безопасен и для PlayerPrefs, и для имени файла).
        /// </summary>
        public string ResolveEconomyKey()
        {
            if (!string.IsNullOrWhiteSpace(_economyShipId))
                return _economyShipId.Trim();
            return SanitizeEconomyKey(ShipPersistentId);
        }

        /// <summary>T-ECON06: замена недопустимых в ключе/имени файла символов на '_'.</summary>
        public static string SanitizeEconomyKey(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "ship";
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                sb.Append(char.IsLetterOrDigit(ch) || ch == '.' || ch == '_' || ch == '-' ? ch : '_');
            }
            return sb.Length > 0 ? sb.ToString() : "ship";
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
                    ClearCoordinateInput();
                    ResetHelmDrive();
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

                    _serverStepInput.Add(new HelmInput(thrust, yaw, pitch, vertical, boost, roll, meziyPitch, meziyRoll, meziyYaw, meziyThrust, refuel));
                    _serverStepCount++;
                }

                /// <summary>
                /// T-NS01 (Q2): включает/выключает NPC-pilot режим (server-only).
                /// Без игроков-пилотов физикой управляет NavTick, а не штурвал.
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
                    if (!value)
                    {
                        ClearCoordinateInput();
                        ResetHelmDrive();
                    }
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
                        // T-SOC-50: «Экономия топлива» снижает стартовый расход.
                        var social = ProjectC.Skills.SocialSkillService.GetProfile(rpcParams.Receive.SenderClientId);
                        float cost = fuelSystem.MaxFuel * fuelSystem.StartEngineConsumption * social.FuelConsumptionMult;
                        if (!fuelSystem.ConsumeFuel(cost))
                        {
                            // T-SOC-50: «Сигнал бедствия» — аварийная дозаправка 25% бака (кулдаун 120 c).
                            if (social.EmergencyRefuelReady && Time.time >= _nextEmergencyRefuelTime)
                            {
                                _nextEmergencyRefuelTime = Time.time + 120f;
                                fuelSystem.Refuel(fuelSystem.MaxFuel * 0.25f);
                                if (fuelSystem.ConsumeFuel(cost))
                                {
                                    Debug.Log($"[ShipController:{name}] Emergency refuel (skill) — engine started for client {rpcParams.Receive.SenderClientId}");
                                }
                                else
                                {
                                    return;
                                }
                            }
                            else
                            {
                                if (_debugLog) Debug.Log($"[ShipController:{name}] Engine start FAILED: not enough fuel (need {cost:F1}, have {fuelSystem.CurrentFuel:F1})");
                                return;
                            }
                        }
                    }
                    SetEngineRunning(true);
                }

        [Header("Тяга")]
#pragma warning disable 0414
        [Min(0f), Tooltip("Номинальная тяга двигателя, Н. Ускорение при полном газе показано в инспекторе.")]
        [SerializeField] private float thrustForce = 650f;
        [SerializeField] private float maxSpeed = 40f;

        [Header("Вращение")]
        [Tooltip("Скорость курса при полном руле, °/с. Если стоит 0 или меньше — подставляется классовое значение.")]
        [SerializeField] private float _yawRateDegPerSecond = -1f;
        [Min(0f), Tooltip("Масштаб времени разгона и наката: 0 — по классу; 1 — без замедления. Не меняет массу столкновений.")]
        [SerializeField] private float _handlingTimeOverride;
        [Min(0f), Tooltip("Скорость тангажа при установленном MODULE_PITCH_ENH, °/с до классового замедления.")]
        [SerializeField] private float pitchForce = 20f;

        public float HandlingTimeScale => _handlingTimeOverride > 0f ? Mathf.Max(0.1f, _handlingTimeOverride) : shipFlightClass switch
        {
            ShipFlightClass.Light => 1f, ShipFlightClass.Heavy => 2.5f, ShipFlightClass.HeavyII => 8f, _ => 1.5f
        };

        public float ClassYawRate => shipFlightClass switch
        {
            ShipFlightClass.Light => 24f, ShipFlightClass.Heavy => 7f, ShipFlightClass.HeavyII => 2f, _ => 15f
        };

        public float HelmYawRate => _yawRateDegPerSecond > 0f ? _yawRateDegPerSecond : ClassYawRate;

        public float LateralGripRate => shipFlightClass switch
        {
            ShipFlightClass.Light => 2.2f, ShipFlightClass.Heavy => 0.8f, ShipFlightClass.HeavyII => 0.45f, _ => 1.5f
        };

        public float ConfiguredMassKg => massMultiplier * (shipFlightClass switch
        {
            ShipFlightClass.Light => massLight, ShipFlightClass.Heavy => massHeavy, ShipFlightClass.HeavyII => massHeavyII, _ => massMedium
        });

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
        [Tooltip("Максимальная скорость выравнивания тангажа, °/с до классового замедления.")]
        [SerializeField] private float pitchStabForce = 15.0f;
        [Tooltip("Максимальная скорость выравнивания крена, °/с до классового замедления.")]
        [SerializeField] private float rollStabForce = 20.0f;
        [Tooltip("Максимальный угол тангажа (±градусы)")]
        [SerializeField] private float maxPitchAngle = 20f;
        [Tooltip("Возврат к горизонту по отпущенной оси, в том числе при тяге и курсовом повороте.")]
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
        [Min(0)] [SerializeField] private int baseMaxCargoSlots = 48; // T-ECON02 лестница §10 (Light)
        [Tooltip("Базовый максимальный вес груза (кг). Модули с cargoWeightBonus добавляют flat.")]
        [Min(0f)] [SerializeField] private float baseMaxCargoWeight = 400f;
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
        private ShipModuleManager.FlightModifiers _driveMods = ShipModuleManager.FlightModifiers.Neutral;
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
            _nextHelmHeartbeat = 0d;
            // Physical velocities, smoothing state, docking, pilots, cargo and engine remain unchanged.
        }
        private void ClearCoordinateInput()
        {
            _pilotInputs.Clear();
            _serverStepInput = default;
            _serverStepCount = 0;
        }

        private struct HelmInput
        {
            public Vector4 motion, attitude;
            public float jetThrust;
            public bool boost, refuel;
            public double receivedAt;

            public HelmInput(float thrust, float yaw, float pitch, float lift, bool boost, float roll,
                float jetPitch, float jetRoll, float jetYaw, float jetThrust, bool refuel)
            {
                motion = new Vector4(Axis(thrust), Axis(yaw), Axis(pitch), Axis(lift));
                attitude = new Vector4(Axis(roll), Axis(jetPitch), Axis(jetRoll), Axis(jetYaw));
                this.jetThrust = Axis(jetThrust);
                this.boost = boost;
                this.refuel = refuel;
                receivedAt = Time.unscaledTimeAsDouble;
            }

            private static float Axis(float value) => float.IsFinite(value) ? Mathf.Clamp(value, -1f, 1f) : 0f;

            public bool SameControls(HelmInput other) => motion == other.motion && attitude == other.attitude &&
                jetThrust == other.jetThrust && boost == other.boost && refuel == other.refuel;

            public void Add(HelmInput other)
            {
                motion += other.motion;
                attitude += other.attitude;
                jetThrust += other.jetThrust;
                boost |= other.boost;
                refuel |= other.refuel;
            }
        }

        private readonly Dictionary<ulong, HelmInput> _pilotInputs = new();
        private HelmInput _serverStepInput, _lastSentHelm;
        private int _serverStepCount;
        private double _nextHelmHeartbeat;
        private const double HelmHeartbeatSeconds = 0.1d;
        private const double HelmTimeoutSeconds = 0.4d;

        // Rigidbody
        private Rigidbody _rb;

        // Список пилотов (кооп-управление)
        private HashSet<ulong> _pilots = new HashSet<ulong>();

        // T-SOC-50: «Сигнал бедствия» — не чаще одного раза в 2 минуты.
        private float _nextEmergencyRefuelTime;

        /// <summary>T-SOC-50: социальный профиль первого пилота (скорость, топливо, шторм, высота).</summary>
        private ProjectC.Skills.SocialSkillProfile GetPilotSocialProfile()
        {
            foreach (var pilotId in _pilots)
                if (pilotId != 0) return ProjectC.Skills.SocialSkillService.GetProfile(pilotId);
            return ProjectC.Skills.SocialSkillProfile.Default;
        }

        // T-PLAYER-PERSIST (D1, D6): заморозка при отсутствии пилотов
        private bool _frozenByNoPilot = false;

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

        private float _unpilotedDamping;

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
        /// T-CARGO-EXTRA: тяга и времена сглаживания берутся из настроек корпуса.
        /// </summary>
        private void ApplyShipClass()
        {
            if (_yawRateDegPerSecond <= 0f) _yawRateDegPerSecond = ClassYawRate;
            windExposure = shipFlightClass switch
            {
                ShipFlightClass.Light => 1.2f, ShipFlightClass.Heavy => 0.7f, ShipFlightClass.HeavyII => 0.5f, _ => 1f
            };
            if (_rb != null)
            {
                _rb.mass = ConfiguredMassKg;
                _rb.linearDamping = _pilots.Count > 0 && IsServer ? linearDrag / HandlingTimeScale : linearDrag;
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
            if (IsServer && _pilots.Count > 0 && _rb != null) _rb.linearDamping = _unpilotedDamping;
            _pilots.Clear();
            ClearCoordinateInput();
            ResetHelmDrive();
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
        private ShipFlightClass _cachedFlightClass = (ShipFlightClass)(-1);
        private string _cachedFlightClassName = string.Empty;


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

            int installedModulesCount = 0;
            if (moduleManager != null && moduleManager.slots != null)
            {
                foreach (var s in moduleManager.slots)
                    if (s != null && s.isOccupied) installedModulesCount++;
            }

            if (_cachedFlightClass != shipFlightClass || string.IsNullOrEmpty(_cachedFlightClassName))
            {
                _cachedFlightClass = shipFlightClass;
                _cachedFlightClassName = shipFlightClass.ToString();
            }

            _telemetryState.Value = new ShipTelemetryState
            {
                shipNetworkObjectId   = NetworkObjectId,
                keyInstanceId         = keyInstanceId,
                displayName           = ShipDisplayName,
                className             = _cachedFlightClassName,
                position              = transform.position,
                rotationEuler         = transform.rotation.eulerAngles,
                fuelNormalized        = fuelNormalized,
                fuelMax               = fuelMax,
                hullCurrent           = hullCurrent,
                hullMax               = hullMax,
                cargoUsed             = cargoUsedSlots,
                cargoMax              = cargoMaxSlots,
                moduleCount           = installedModulesCount,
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

            if (_pilots.Count == 0 && (_hasNpcPilot || !_engineRunning))
            {
                _serverStepInput = default;
                _serverStepCount = 0;
                return;
            }

            bool isIdle = _pilots.Count == 0;
            float dt = Time.fixedDeltaTime;
            HelmInput input = _serverStepInput;
            int count = _serverStepCount;
            _serverStepInput = default;
            _serverStepCount = 0;
            double now = Time.unscaledTimeAsDouble;
            foreach (var sample in _pilotInputs.Values)
            {
                if (now - sample.receivedAt > HelmTimeoutSeconds) continue;
                input.Add(sample);
                count++;
            }
            bool motionAvailable = !IsDocked && !_rb.isKinematic;
            float weight = motionAvailable && !isIdle && _engineRunning && count > 0 ? 1f / count : 0f;
            float avgThrust = input.motion.x * weight, avgYaw = input.motion.y * weight;
            float avgPitch = input.motion.z * weight, avgVertical = input.motion.w * weight;
            float avgRoll = input.attitude.x * weight, avgMeziyPitch = input.attitude.y * weight;
            float avgMeziyRoll = input.attitude.z * weight, avgMeziyYaw = input.attitude.w * weight;
            float avgMeziyThrust = input.jetThrust * weight;
            bool anyRefuel = weight > 0f && input.refuel;

            // 1.5. Применяем модификаторы модулей (Сессия 4)
            ApplyModuleModifiers();
            if (!_driveMods.hasRoll) avgRoll = 0f;
            if (!_driveMods.hasPitch) avgPitch = 0f;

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
                // T-SOC-50: социальные навыки экономии топлива.
                fuelSystem.ConsumeFuel(fuelSystem.IdleConsumptionRate * dt * GetPilotFuelConsumptionMult());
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
            if (meziyActivator != null && weight > 0f && !engineStalled && fuelSystem != null && fuelSystem.CurrentFuel >= 5f)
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

            if (fuelSystem != null)
            {
                float activity = Mathf.Abs(avgThrust) + Mathf.Abs(avgYaw) + Mathf.Abs(avgPitch) + Mathf.Abs(avgVertical) + Mathf.Abs(avgRoll);
                if (engineStalled || activity < 0.01f) fuelSystem.RegenFuel(dt);
                else fuelSystem.ConsumeFuelPerSecond(dt, Mathf.Clamp01(activity * 0.25f), GetPilotFuelConsumptionMult());
            }

            // T-HULL: если корпус сломан — множитель скоростей
            float hullSpeedMult = _hullBroken ? _hull.Config.brokenSpeedMultiplier : 1f;

            ValidateAndApplyAltitudeEffects(dt);
            Vector3 jets = ApplyMeziyEffects(dt);
            bool powered = motionAvailable && _engineRunning && !engineStalled && !_frozenByNoPilot;
            if (powered)
            {
                float timeScale = HandlingTimeScale;
                float targetThrust = avgThrust * thrustForce * _driveMods.thrust * hullSpeedMult / timeScale;
                _currentThrust = Mathf.SmoothDamp(_currentThrust, targetThrust, ref _thrustVelocitySmooth, thrustSmoothTime);
                ApplyThrustForce(_currentThrust * _currentDegradationModifiers.thrust);

                float targetLift = avgVertical * verticalForce * _driveMods.lift * hullSpeedMult / timeScale;
                _currentLiftForce = Mathf.SmoothDamp(_currentLiftForce, targetLift, ref _liftVelocitySmooth, liftSmoothTime);
                ApplyLiftForce(_currentLiftForce * _currentDegradationModifiers.vertical, dt);

                float yaw = (avgYaw * HelmYawRate * _driveMods.yaw + jets.y / timeScale) * _currentDegradationModifiers.yaw;
                float pitch = (-avgPitch * pitchForce * _driveMods.pitch + jets.x) * _currentDegradationModifiers.pitch / timeScale;
                float roll = (-avgRoll * 16f * _driveMods.roll + jets.z) / timeScale;
                ApplyHelmRotation(yaw * hullSpeedMult, pitch * hullSpeedMult, roll * hullSpeedMult, timeScale, dt);
            }
            else
            {
                ResetHelmDrive();
            }
            if (!motionAvailable) return;
            ApplyAntiGravity();

            // 9.6. Ветер (Сессия 3)
            // T-PLAYER-PERSIST: frozen = ветер не применяется
            if (!_frozenByNoPilot)
            {
                ApplyWind(dt);

                // 9.65. Глобальный ветер из WindManager (аддитивно к зонам)
                ApplyGlobalWind(dt);
            }

            // T-SHIP-FLIGHT01: корпус не летит боком. Нос повернулся рулём — скорость
            // догоняет его с классовой задержкой: Light быстро, HeavyII широко.
            if (powered) ApplyLateralGrip(dt);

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

            // T-P05: начисляем дистанцию пилотирования (INT XP) по реальной скорости судна (FO-safe)
            if (powered && _pilots.Count > 0 && _rb != null)
            {
                float speed = _rb.linearVelocity.magnitude;
                float deltaDist = speed * dt;
                if (deltaDist > 0.02f)
                {
                    float perPilotDist = deltaDist / _pilots.Count;
                    long nowUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    foreach (var pilotId in _pilots)
                    {
                        ProjectC.Core.WorldEventBus.Publish(new ProjectC.Core.ShipPilotTickEvent
                        {
                            PlayerId = pilotId,
                            DeltaDistance = perPilotDist,
                            TimestampUnix = nowUnix
                        });
                    }
                }
            }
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

                    if (!_engineRunning) return;
                    _pilotInputs[rpcParams.Receive.SenderClientId] = new HelmInput(thrust, yaw, pitch, vertical, boost,
                        roll, meziyPitch, meziyRoll, meziyYaw, meziyThrust, refuel);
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
                    var sample = new HelmInput(thrust, yaw, pitch, vertical, boost, roll, meziyPitch, meziyRoll, meziyYaw, meziyThrust, refuel);
                    if (sample.receivedAt < _nextHelmHeartbeat && sample.SameControls(_lastSentHelm)) return;
                    _lastSentHelm = sample;
                    _nextHelmHeartbeat = sample.receivedAt + HelmHeartbeatSeconds;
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
            if (!_engineRunning) return;
            float gravityCompensation = _rb.mass * Mathf.Abs(Physics.gravity.y) * antiGravity;
            _rb.AddForce(Vector3.up * gravityCompensation, ForceMode.Force);
        }

        private void ApplyLiftForce(float force, float dt)
        {
            if (Mathf.Abs(force) < 0.01f) return;
            float direction = Mathf.Sign(force);
            float liftLimit = _activeCorridor != null && _activeCorridor.isGlobal ? 2.5f : 2f;
            float headroom = Mathf.Max(0f, liftLimit - direction * _rb.linearVelocity.y);
            float allowedForce = _rb.mass * headroom / dt;
            _rb.AddForce(Vector3.up * (direction * Mathf.Min(Mathf.Abs(force), allowedForce)), ForceMode.Force);
        }

        private void ResetHelmDrive()
        {
            _currentThrust = _currentLiftForce = _currentYawRate = _currentPitchRate = _currentRollRate = 0f;
            _thrustVelocitySmooth = _liftVelocitySmooth = _yawVelocitySmooth = _pitchVelocitySmooth = _rollVelocitySmooth = 0f;
            if (_meziyActive && meziyActivator != null)
            {
                meziyActivator.Deactivate("MODULE_MEZIY_PITCH");
                meziyActivator.Deactivate("MODULE_MEZIY_ROLL");
                meziyActivator.Deactivate("MODULE_MEZIY_YAW");
                meziyActivator.Deactivate("MODULE_MEZIY_THRUST");
                if (meziyVisual != null) meziyVisual.Deactivate();
                _meziyActive = false;
            }
        }

        private void ApplyHelmRotation(float yaw, float pitch, float roll, float timeScale, float dt)
        {
            Quaternion pose = _rb.rotation;
            Vector3 angles = pose.eulerAngles;
            float pitchAngle = Mathf.DeltaAngle(0f, angles.x);
            float rollAngle = Mathf.DeltaAngle(0f, angles.z);
            if (autoStabilize)
            {
                if (Mathf.Abs(pitch) < 0.001f) pitch = Mathf.Clamp(-pitchAngle, -pitchStabForce, pitchStabForce) / timeScale;
                if (Mathf.Abs(roll) < 0.001f) roll = Mathf.Clamp(-rollAngle, -rollStabForce, rollStabForce) / timeScale;
            }
            _currentYawRate = Mathf.SmoothDamp(_currentYawRate, yaw, ref _yawVelocitySmooth,
                (Mathf.Abs(yaw) > 0.001f ? yawSmoothTime : yawDecayTime) * timeScale);
            _currentPitchRate = Mathf.SmoothDamp(_currentPitchRate, pitch, ref _pitchVelocitySmooth,
                (Mathf.Abs(pitch) > 0.001f ? pitchSmoothTime : pitchDecayTime) * timeScale);
            _currentRollRate = Mathf.SmoothDamp(_currentRollRate, roll, ref _rollVelocitySmooth, 0.4f * timeScale);
            float limit = Mathf.Abs(maxPitchAngle);
            float limitedPitch = Mathf.Clamp(_currentPitchRate, -limit - pitchAngle, limit - pitchAngle);
            Vector3 targetRate = (Vector3.up * _currentYawRate + pose * new Vector3(limitedPitch, 0f, _currentRollRate)) * Mathf.Deg2Rad;
            float damping = _rb.angularDamping;
            float retention = Mathf.Max(0.1f, 1f - damping * dt);
            Vector3 acceleration = targetRate * (damping / retention) + (targetRate - _rb.angularVelocity) / Mathf.Max(0.25f, dt);
            if (acceleration.sqrMagnitude > 1e-8f) _rb.AddTorque(acceleration, ForceMode.Acceleration);
        }

        /// <summary>
        /// T-SHIP-FLIGHT01: гашение поперечной скорости вдоль борта. Продольный ход и
        /// высоту не трогает — это не тормоз, а сцепление корпуса с набегающим потоком.
        /// </summary>
        private void ApplyLateralGrip(float dt)
        {
            Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up);
            if (right.sqrMagnitude < 1e-4f) return;
            right.Normalize();
            float sideSpeed = Vector3.Dot(_rb.linearVelocity, right);
            if (Mathf.Abs(sideSpeed) < 0.02f) return;
            float keep = Mathf.Exp(-LateralGripRate * dt);
            _rb.linearVelocity -= right * (sideSpeed * (1f - keep));
        }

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
            _driveMods = moduleManager != null ? moduleManager.GetFlightModifiers() : ShipModuleManager.FlightModifiers.Neutral;
            if (moduleManager == null || meziyActivator == null) return;
            _driveMods.pitch *= meziyActivator.GetPassiveModifier(MeziyAxis.Pitch);
            _driveMods.roll *= meziyActivator.GetPassiveModifier(MeziyAxis.Roll);
            _driveMods.yaw *= meziyActivator.GetPassiveModifier(MeziyAxis.Yaw);
            _driveMods.thrust *= meziyActivator.GetPassiveModifier(MeziyAxis.Thrust);
        }

        private void ClampVelocity(bool isRefueling = false)
        {
            // Базовая maxSpeed + модификатор от модулей
            float effectiveMaxSpeed = (maxSpeed + _driveMods.maxSpeedBonus) * (_hullBroken ? _hull.Config.brokenSpeedMultiplier : 1f);

            // T-SOC-50: «Пилотаж I–III» и «Память маршрутов» повышают предельную скорость.
            effectiveMaxSpeed *= GetPilotSocialProfile().ShipSpeedMult;

            // T-COMP03: бонус скорости корабля от компаньона пилота.
            ulong companionPilot = GetPrimaryPilotClientId();
            if (companionPilot != 0)
                effectiveMaxSpeed *= ProjectC.Companions.CompanionBonusService
                    .GetShipBonuses(companionPilot).ShipSpeedMult;

            // Штраф к скорости при атмосферной дозаправке
            if (isRefueling && fuelSystem != null)
                effectiveMaxSpeed *= fuelSystem.speedPenaltyMult;

            effectiveMaxSpeed = Mathf.Max(0f, effectiveMaxSpeed);
            Vector3 velocity = _rb.linearVelocity;
            if (velocity.sqrMagnitude > effectiveMaxSpeed * effectiveMaxSpeed)
                _rb.linearVelocity = Vector3.ClampMagnitude(velocity, effectiveMaxSpeed);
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

            bool canApplyTurbulence = _rb != null && !_rb.isKinematic && !IsDocked &&
                                      !_frozenByNoPilot && _pilots.Count > 0;

            // T-CLOUD60: штормовые ячейки трясут только корабль игрока.
            // NPC-корабли (включая автопилот) пока не затрагиваем.
            float stormSeverity = 0f;
            if (canApplyTurbulence && !_hasNpcPilot && StormCellDirector.Instance != null)
            {
                var storm = StormCellDirector.Instance;
                if (storm.AffectPlayerShips)
                {
                    stormSeverity = storm.SampleTurbulence01(transform.position) * storm.TurbulenceStrength;
                }
            }

            // T-SOC-50: «Чтение погоды» и «Штормовой пилот» гасят турбулентность.
            var socialAltitude = GetPilotSocialProfile();
            stormSeverity *= 1f - Mathf.Clamp01(socialAltitude.StormResist);

            if (_activeCorridor == null)
            {
                // Шторм работает и вне коридоров высоты.
                ApplyTurbulence(stormSeverity, dt);
                return;
            }

            if (!canApplyTurbulence)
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

            float corridorSeverity = 0f;
            if (!eval.lowerUnlimited && eval.status == AltitudeStatus.DangerLower)
            {
                corridorSeverity = TurbulenceEffect.CalculateSeverity(currentAlt, eval.effectiveMin, 200f)
                    * (1f - socialAltitude.AltitudeTolerance);
            }

            ApplyTurbulence(Mathf.Max(corridorSeverity, stormSeverity), dt);

            if (!eval.upperUnlimited && _degradation != null && eval.status == AltitudeStatus.DangerUpper)
            {
                float criticalAlt = eval.effectiveMax + _activeCorridor.criticalUpperMargin;
                float severity = SystemDegradationEffect.CalculateSeverity(currentAlt, criticalAlt, 500f)
                    * (1f - socialAltitude.AltitudeTolerance);
                _currentDegradationModifiers = _degradation.GetModifiers(severity);
                _degradation.ApplyExtraDrag(severity);
            }
        }

        private void ApplyTurbulence(float severity, float dt)
        {
            if (_turbulence == null) return;
            if (severity > 0.001f) _turbulence.Update(severity, dt);
            else _turbulence.Reset();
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

        /// <summary>T-COMP03: первый пилот (для бонусов компаньонов). 0 = нет пилота.</summary>
        public ulong GetPrimaryPilotClientId()
        {
            foreach (ulong id in _pilots)
                if (id != 0) return id;
            return 0;
        }

        /// <summary>T-COMP03: расход топлива с учётом «экономии» компаньона пилота.</summary>
        private float GetPilotFuelConsumptionMult()
        {
            float mult = GetPilotSocialProfile().FuelConsumptionMult;
            ulong pilot = GetPrimaryPilotClientId();
            if (pilot != 0)
                mult *= ProjectC.Companions.CompanionBonusService.GetShipBonuses(pilot).FuelConsumptionMult;
            return Mathf.Max(0.05f, mult);
        }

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
            if (_pilots.Add(clientId) && _pilots.Count == 1 && IsServer && _rb != null)
            {
                _unpilotedDamping = _rb.linearDamping;
                _rb.linearDamping = linearDrag / HandlingTimeScale;
            }
            _nextHelmHeartbeat = 0d;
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
            _pilotInputs.Remove(clientId);
            if (_pilots.Remove(clientId) && _pilots.Count == 0)
            {
                if (IsServer && _rb != null) _rb.linearDamping = _unpilotedDamping;
                ClearCoordinateInput();
                ResetHelmDrive();
            }

            // T-PLAYER-PERSIST: если пилотов не осталось и двигатель включён — заморозка
            if (_pilots.Count == 0 && _engineRunning && !_hasNpcPilot && !_frozenByNoPilot)
            {
                if (_rb != null && !_rb.isKinematic)
                {
                    _rb.linearVelocity = Vector3.zero;
                    _rb.angularVelocity = Vector3.zero;
                }
                _frozenByNoPilot = true;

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
            ClearCoordinateInput();
            ResetHelmDrive();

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
        private Vector3 ApplyMeziyEffects(float dt)
        {
            if (meziyActivator == null) return Vector3.zero;

            // Расход топлива для активных модулей (пассивные НЕ расходуют)
            meziyActivator.ConsumeFuelForActiveModules(dt);

            _meziyActive = false;
            Vector3 rates = Vector3.zero;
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
                        rates.x += module.meziyTurnRateDegPerSecond * dir;
                        break;

                    case "MODULE_MEZIY_ROLL":
                        rates.z -= module.meziyTurnRateDegPerSecond * dir;
                        break;

                    case "MODULE_MEZIY_YAW":
                        rates.y += module.meziyTurnRateDegPerSecond * dir;
                        break;

                    case "MODULE_MEZIY_THRUST":
                        // Thrust — не torque, а сила вдоль оси transform.forward
                        // dir = +1 (вперёд, Shift+W) или -1 (назад/торможение, Shift+S)
                        meziyThrustForce += module.meziyForce * dir;
                        _meziyActive = true;
                        break;
                }
            }

            // Применить meziy thrust boost (MODULE_MEZIY_THRUST)
            // T-SHIP-FIX05: без * dt — ForceMode.Force уже интегрирует за fixedDeltaTime
            // (как все остальные AddForce в файле). Было dt^2 — тяга слабее в ~50 раз.
            if (Mathf.Abs(meziyThrustForce) > 0.01f && _engineRunning && !_rb.isKinematic && !IsDocked && !_frozenByNoPilot)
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
            return rates;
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
            float effectiveWindExposure = windExposure + _driveMods.windExposureBonus;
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
            float effectiveWindExposure = windExposure + _driveMods.windExposureBonus;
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

            // Если пристыкован — отстыковать И освободить pad в SOT.
            // T-DOCKPAD02 (P0-1): раньше был только ExitDocked — при used=true окно никогда
            // не истекало, пад навсегда оставался занят в DockingWorld и визуале.
            if (_netIsDocked.Value)
            {
                var dockingWorld = ProjectC.Docking.Core.DockingWorld.Instance;
                if (dockingWorld != null)
                {
                    ulong ownerClientId = NetworkObject != null ? NetworkObject.OwnerClientId : clientId;
                    dockingWorld.ReleaseAssignment(ownerClientId, NetworkObjectId);
                }
                ExitDocked();
            }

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
            // T-DOCKPAD02 (P1-15): IsShipInside локален и не видит назначений — сверяемся с SOT.
            var dockingWorld = ProjectC.Docking.Core.DockingWorld.Instance;
            foreach (var pad in pads)
            {
                if (pad == null || pad.IsShipInside) continue;
                if (dockingWorld != null)
                {
                    var padStation = pad.GetComponentInParent<ProjectC.Docking.Network.DockStationController>();
                    if (padStation != null && dockingWorld.IsPadOccupied(padStation.StationId, pad.PadId)) continue;
                }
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

