using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using Unity.Netcode;
using ProjectC.UI;
using ProjectC.World.FloatingOrigin;
using ProjectC.World.FloatingOrigin.Network;

namespace ProjectC.Core
{
    /// <summary>
    /// Spring Arm камера от третьего лица.
    /// Архитектура: независимый корневой объект (НЕ дочерний игроку — FloatingOriginMP).
    /// Pipeline: ReadInput → ModeTransition → CameraLag → ComputeDesired
    ///        → ResolveCollision(chain-cast+AntiPop+nearClip) → AdaptiveDistance
    ///        → SmoothPosition(dead-zone+Recovery) → LookAt(сглаженный)
    /// Lag = инерция (walk 0.15s, ship откл). SmoothDamp = anti-jitter (0.04s).
    /// При падении — вертикальный lag ускоряется в 2.5x (гистерезис вкл/выкл).
    /// Dead-zone 3mm — убивает микро-осцилляции.
    /// T-CAM17: Adaptive — 3 состояния SHRINK/REST/RECOVER. REST (у стены, но дистанция
    /// влезает) — точка покоя: ничего не делает. Переключение больше не на ratio,
    /// а на условие влезания + устойчивые таймеры — реле-цикл T-CAM16 устранён.
    /// T-CAM14: near-clip constraint вынесен в ResolveCollision (единый источник),
    /// AdaptiveDistance работает поверх отдельной пользовательской zoom-дистанции,
    /// positionSmoothTime 0.08→0.04 (возврат к задумке T-CAM10: Lag/Smooth 3.75×).
    /// T-CAM22: вход лага — интерполированный сэмпл цели (гасит ступеньки сетевых
    /// тиков движущихся платформ), anti-pop держится относительно цели, а не мира.
    /// T-CAM23: если персонаж на движущейся платформе, риг едет с ней 1:1, а лаг
    /// применяется только к локальному движению по палубе (камера не «догоняет» паром).
    /// T-CAM26: зум колёсиком — нотч = 1.0 (Input System нормализует в −1..1; деление
    /// на 120 из T-CAM17 душило шаг в 120 раз), шаг мультипликативный, приближение
    /// без вето (ResolveCollision клампит у стены), follow ускоряется на время спина.
    /// </summary>
    public class SpringArmCamera : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField] private Transform target;

        [Header("Orbit")]
        [SerializeField] private float distance = 5f;
        [SerializeField] private float shipDistance = 18f;
        [SerializeField] private float height = 2f;
        [SerializeField] private float shipHeight = 6f;
        [SerializeField] private float minVerticalAngle = -80f;
        [SerializeField] private float maxVerticalAngle = 80f;

        [Header("Sensitivity")]
        [SerializeField] private float mouseSensitivity = 3f;
        [SerializeField] private bool invertY = false;

        [Header("Collision Avoidance")]
        [SerializeField] private float sphereCastRadius = 0.4f;
        [Tooltip("Не исключайте слой Default — на нём вся геометрия мира!")]
        [SerializeField] private LayerMask collisionMask = ~0;
        [Tooltip("Не считать NPC с NavMeshAgent препятствием для камеры")]
        [SerializeField] private bool ignoreNavMeshAgents = true;
        [SerializeField] private float wallOffset = 0.3f;

        [Header("Anti-Pop")]
        [Tooltip("Гистерезис при выходе из коллизии (сек)")]
        [SerializeField] private float antiPopTime = 0.2f;
        [Tooltip("T-CAM17: не держать замороженную точку, если цель ушла дальше этого (м) — stale-guard")]
        [SerializeField] private float antiPopStaleDistance = 0.35f;
        [Tooltip("T-CAM22: держать anti-pop точку ОТНОСИТЕЛЬНО цели, а не мира. На движущейся платформе мировая точка уезжает вместе с паромом → камера дёргается. Выкл = старое поведение.")]
        [SerializeField] private bool antiPopFollowTarget = true;

        [Header("Target Signal")]
        [Tooltip("T-CAM22: интерполировать позицию цели по истории сэмплов. Убирает ступеньки сетевых тиков (паром/корабли на клиенте) из входа лага и оценки скорости.")]
        [SerializeField] private bool targetSignalInterpolation = true;
        [Tooltip("T-CAM22: на сколько камера отстаёт от цели, сек. Должно быть ≥ 1 сетевого тика (30 Гц ≈ 0.033; дефолт 0.07 с запасом). 0 = выкл.")]
        [SerializeField] private float targetSignalDelay = 0.07f;

        [Header("Moving Platform")]
        [Tooltip("T-CAM23: камера едет с платформой под целью 1:1, лаг применяется только к локальному движению персонажа по палубе. Без этого камера догоняет паром и дрожит от микроколебаний персонажа относительно палубы.")]
        [SerializeField] private bool platformFollowEnabled = true;

        [Header("High Speed")]
        [Tooltip("T-CAM25: потолок отставания лаг-цели от цели, м. На высокой скорости (админ-бег/noclip) лаг 0.15 с уводил камеру на 7–8 м. 0 = без потолка.")]
        [SerializeField] private float maxLagDistance = 2.5f;
        [Tooltip("T-CAM25: с этой скорости (м/с) задержка интерполяции цели начинает уменьшаться (на высокой скорости нужна нулевая задержка).")]
        [SerializeField] private float targetDelayFadeStartSpeed = 10f;
        [Tooltip("T-CAM25: на этой скорости (м/с) задержка интерполяции цели = 0.")]
        [SerializeField] private float targetDelayFadeEndSpeed = 25f;
        [Tooltip("T-CAM25: с этой скорости (м/с) ужимается сглаживание позиции камеры.")]
        [SerializeField] private float smoothTightenStartSpeed = 10f;
        [Tooltip("T-CAM25: на этой скорости (м/с) сглаживание позиции = positionSmoothTime × smoothTightenMinFactor.")]
        [SerializeField] private float smoothTightenEndSpeed = 30f;
        [Tooltip("T-CAM25: во сколько раз можно ужать positionSmoothTime на максимальной скорости.")]
        [Range(0.05f, 1f)] [SerializeField] private float smoothTightenMinFactor = 0.25f;
        [Tooltip("Маска зонда платформы под целью (палубы/кабинки парома).")]
        [SerializeField] private LayerMask platformProbeMask = ~0;
        [Tooltip("Радиус зонда платформы, м.")]
        [SerializeField] private float platformProbeRadius = 0.35f;
        [Tooltip("Глубина зонда ниже низа коллайдера цели, м.")]
        [SerializeField] private float platformProbeDepth = 0.8f;
        [Tooltip("Сколько терпеть промах зонда, прежде чем отцепиться (сек) — против фликера на краю палубы.")]
        [SerializeField] private float platformGraceTime = 0.1f;
        [Tooltip("Максимальный скачок платформы за кадр (м); выше — телепорт/restore, follow в этом кадре не применяется.")]
        [SerializeField] private float platformMaxDelta = 2f;

        [Header("Diagnostics")]
        [Tooltip("T-CAM24: раз в секунду печатать метрики дрожания (шаг цели/камеры, разброс дистанции, dt, follow). Поведение не меняет — только лог.")]
        [SerializeField] private bool debugJitterProbe = false;

        [Header("Wall Recovery")]
        [Tooltip("Максимальная скорость восстановления позиции (m/s)")]
        [SerializeField] private float recoverySpeed = 10f;
        [Tooltip("Порог срабатывания recovery: отношение actualDist/desiredDist")]
        [SerializeField] private float recoveryRatio = 0.4f;

        [Header("Camera Lag")]
        [Tooltip("Инерция камеры: отставание от цели при движении")]
        [SerializeField] private bool lagEnabled = true;
        [Tooltip("Время отставания по горизонтали XZ (walk)")]
        [SerializeField] private float lagHorizontalTime = 0.15f;
        [Tooltip("Время отставания по вертикали Y (walk)")]
        [SerializeField] private float lagVerticalTime = 0.05f;
        [Tooltip("Меньше отставания при беге + быстрее Vertical при падении")]
        [SerializeField] private bool dynamicLagEnabled = true;
        [Tooltip("T-CAM17: порог входа в быстрый вертикальный режим (м/с)")]
        [SerializeField] private float vertBoostEnterSpeed = 6.5f;
        [Tooltip("T-CAM17: порог выхода из быстрого вертикального режима (м/с)")]
        [SerializeField] private float vertBoostExitSpeed = 3.5f;

        [Header("Adaptive Distance")]
        [Tooltip("T-CAM17: SHRINK (не влезает) / REST (точка покоя у стены) / RECOVER (свободно)")]
        [SerializeField] private bool adaptiveDistanceEnabled = true;
        [Tooltip("Дедбенд покоя: shrink только если цель больше фактической дистанции на это (м)")]
        [SerializeField] private float adaptiveFitDeadband = 0.3f;
        [Tooltip("Устойчивая коллизия перед shrink (сек)")]
        [SerializeField] private float shrinkDelay = 0.2f;
        [Tooltip("Устойчивый просвет перед recovery (сек)")]
        [SerializeField] private float recoverDelay = 0.3f;
        [Tooltip("T-CAM18: перед recovery проверять лучом на полной дистанции — иначе «мячик»")]
        [SerializeField] private bool adaptiveProbeEnabled = true;
        [Tooltip("T-CAM20: шаг пробного луча вперёд от текущей цели (м) — расти можно, пока свободно")]
        [SerializeField] private float adaptiveProbeStep = 1f;
        [Tooltip("Скорость уменьшения дистанции")]
        [SerializeField] private float adaptiveSpeed = 3f;
        [Tooltip("Скорость восстановления дистанции")]
        [SerializeField] private float adaptiveRecoverySpeed = 2f;

        [Header("Smoothing")]
        [Tooltip("Anti-jitter сглаживание позиции камеры (быстрое — инерция в Lag)")]
        [SerializeField] private float positionSmoothTime = 0.04f;
        [SerializeField] private float modeSwitchSmoothTime = 0.5f;
        [Tooltip("T-CAM17: окно медленного следования дистанции после смены режима (сек)")]
        [SerializeField] private float modeSwitchWindow = 1f;
        [Tooltip("T-CAM17: быстрое следование дистанции за целью/зумом (сек)")]
        [SerializeField] private float zoomFollowTime = 0.15f;
        [Tooltip("T-CAM17: сглаживание точки взгляда — убивает 1-кадровые щелчки горизонта (сек)")]
        [SerializeField] private float lookSmoothTime = 0.03f;

        [Header("LookAt")]
        [SerializeField] private float lookAtHeightWalk = 1.5f;
        [SerializeField] private float lookAtHeightShip = 4f;

        [Header("Zoom")]
        [Tooltip("Минимальная дистанция камеры (зум колёсиком)")]
        [SerializeField] private float zoomMinDistance = 0.5f;
        [Tooltip("Максимальная дистанция камеры (зум колёсиком)")]
        [SerializeField] private float zoomMaxDistance = 50f;
        [Tooltip("Минимальная дистанция в режиме корабля")]
        [SerializeField] private float zoomMinDistanceShip = 2f;
        [Tooltip("Максимальная дистанция в режиме корабля")]
        [SerializeField] private float zoomMaxDistanceShip = 350f;
        [Tooltip("T-VOX10j: кап дистанции камеры в mine-режиме (шахта), м")]
        [SerializeField] private float mineDistance = 2.8f;
        [Tooltip("T-VOX10j: высота камеры в mine-режиме")]
        [SerializeField] private float mineHeight = 1.6f;
        [Tooltip("T-VOX10j: точка взгляда в mine-режиме")]
        [SerializeField] private float mineLookAtHeight = 1.4f;
        [Tooltip("T-CAM26: шаг колеса — логарифмический (% дистанции/нотч при чувств. 3). 0.2 = ×0.82 внутрь / ×1.22 наружу за нотч")]
        [SerializeField] private float zoomStepPercent = 0.2f;
        [Tooltip("T-CAM21: скорость догона камеры за колесом при отдалении (exp/с). Приближение — сразу, recovery после стен — отдельно, медленнее")]
        [SerializeField] private float zoomChaseSpeed = 8f;
        [Tooltip("T-CAM26: окно быстрого следования дистанции после прокрутки колеса (сек)")]
        [SerializeField] private float zoomActiveWindow = 0.2f;
        [Tooltip("T-CAM26: во сколько раз ужимать zoomFollowTime, пока крутится колесо")]
        [Range(0.1f, 1f)] [SerializeField] private float zoomActiveFollowScale = 0.35f;

        private float _yaw, _pitch;
        private float _currentDistance, _currentHeight, _currentLookAtHeight;
        private float _targetDistance, _targetHeight, _targetLookAtHeight;
        private float _userDistance;
        private bool _isShip;
        private bool _isMine;
        private float _savedUserDistance;
        private bool _hasSavedUserDistance;

        private float _distanceVelocity, _heightVelocity, _lookAtVelocity;

        private Vector3 _lagTargetPos;
        private float _lagSpeed;
        private float _shrinkTimer;
        private float _recoverTimer;

        private float _collisionExitTime;
        private bool _wasColliding;
        private Vector3 _lastCollisionPos;
        private Vector3 _collisionLagPos;

        private Vector3 _smoothLookPos;
        private bool _vertBoostActive;
        private float _modeSwitchTimer;
        // T-CAM26: оставшееся окно быстрого следования дистанции после спина колеса.
        private float _zoomActiveTime;

        // T-CAM22: история позиции цели для интерполяции ступенчатого сигнала
        // (сетевые тики парохода/кораблей). Лаг читает _sampledTargetPos, не target.position.
        private struct TargetSample
        {
            public float Time;
            public Vector3 Position;
        }

        private const float TeleportSnapDistance = 10f;
        private readonly List<TargetSample> _targetSamples = new List<TargetSample>(32);
        private Vector3 _sampledTargetPos;
        private Vector3 _prevSampledTargetPos;
        private Vector3 _sampledTargetVelocity;

        // T-CAM23: платформа под целью и её кадровое смещение (камера едет с ней 1:1).
        private Transform _platform;
        private Vector3 _platformLastPos;
        private float _platformMissTime;
        private float _platformMoveLatch;
        private bool _platformFollowing;
        private Vector3 _platformLocalOffset;
        private Vector3 _platformLocalVelocity;
        private Collider _targetCollider;

        // T-CAM25: скорость цели (для отключения задержки/сглаживания на высокой скорости)
        // и кадровый шаг цели (отличает телепорт от лага — старый «снап по дистанции лага»
        // на 10 м телепортировал камеру при быстром движении).
        private Vector3 _prevRawTargetPos;
        private bool _hasRawTargetPos;
        private float _targetSpeedSmoothed;
        private float _lastTargetFrameStep;

        // T-CAM24: пробник дрожания (только при debugJitterProbe, поведение не меняет).
        private Vector3 _probeLastTargetPos;
        private Vector3 _probeLastCamPos;
        private Vector3 _probeLastPlatformPos;
        private bool _probeHasPlatformPos;
        private float _probeDistMin, _probeDistMax;
        private float _probeMaxTargetStep, _probeMaxCamStep, _probeMaxPlatformStep, _probeMaxDt;
        private int _probeFrames, _probeHitches, _probeFollowFrames;
        private float _probeNextLogTime;

        private InputAction _lookAction;
        private InputAction _zoomAction;
        private Vector2 _lookInput;
        private float _zoomInput;
        private bool _cameraInitialized;
        private Camera _camera;
        private AudioListener _audioListener;
        // T-PHOTO01: внешний владелец позы камеры (фоторежим). LateUpdate штатно пропускается,
        // внутренние поля/цель/коллизия не трогаются; выход — Snap() + SetExternalCameraControl(false).
        private bool _externalControl;
        private static Camera _parkedBootstrapCamera;
        private static SpringArmCamera _parkingOwner;
        private bool _screenWasOwned;

        private ProjectC.UI.ControlHintsUI _cachedControlHintsUI;
        private Canvas _cachedCanvas;
        private float _cachedMouseSensitivity = 3f;
        private bool _cachedInvertY = false;
        private float _cachedZoomSensitivity = 3f;

        public Camera CameraComponent => _camera;
        public Transform TargetTransform => target;

        /// <summary>
        /// T-PHOTO01: временно передать управление позой/фов камеры внешнему владельцу
        /// (фоторежим). LateUpdate пружины пропускается, внутреннее состояние не меняется;
        /// на выходе вызывающий обязан вернуть false и вызвать Snap().
        /// </summary>
        public void SetExternalCameraControl(bool active)
        {
            _externalControl = active;
        }

        // T-FO06Y: read-only runtime evidence surface for camera ownership/history capture.
        public bool CameraInitialized => _cameraInitialized;
        public Vector3 LagTargetPosition => _lagTargetPos;
        public float LagSpeed => _lagSpeed;
        public bool WasColliding => _wasColliding;
        public Vector3 LastCollisionPosition => _lastCollisionPos;
        public float CollisionExitTime => _collisionExitTime;
        public bool IsShipMode => _isShip;
        public bool IsMineMode => _isMine;

        /// <summary>
        /// Explicit floating-origin camera-history snapshot. This API is dormant until a reviewed
        /// native adapter invokes it; ordinary camera update flow does not call it.
        /// </summary>
        public readonly struct GlobalMotionCameraHistorySnapshot
        {
            public readonly Vector3 Position;
            public readonly Quaternion Rotation;
            public readonly Vector3 LagTargetPosition;
            public readonly float LagSpeed;
            public readonly bool WasColliding;
            public readonly Vector3 LastCollisionPosition;
            public readonly float CollisionExitTime;
            public readonly bool IsShipMode;
            public readonly bool CameraInitialized;
            public readonly ulong CameraInstanceId;
            public readonly ulong TargetInstanceId;
            public readonly bool BillboardBound;

            public GlobalMotionCameraHistorySnapshot(
                Vector3 position,
                Quaternion rotation,
                Vector3 lagTargetPosition,
                float lagSpeed,
                bool wasColliding,
                Vector3 lastCollisionPosition,
                float collisionExitTime,
                bool isShipMode,
                bool cameraInitialized,
                ulong cameraInstanceId,
                ulong targetInstanceId,
                bool billboardBound)
            {
                Position = position;
                Rotation = rotation;
                LagTargetPosition = lagTargetPosition;
                LagSpeed = lagSpeed;
                WasColliding = wasColliding;
                LastCollisionPosition = lastCollisionPosition;
                CollisionExitTime = collisionExitTime;
                IsShipMode = isShipMode;
                CameraInitialized = cameraInitialized;
                CameraInstanceId = cameraInstanceId;
                TargetInstanceId = targetInstanceId;
                BillboardBound = billboardBound;
            }
        }

        public bool IsGlobalMotionCameraReady =>
            isActiveAndEnabled &&
            _cameraInitialized &&
            _camera != null &&
            _camera.enabled &&
            target != null &&
            Billboard.ActiveCamera == transform;

        public bool TryCaptureGlobalMotionCameraHistory(
            out GlobalMotionCameraHistorySnapshot snapshot,
            out string error)
        {
            snapshot = default;
            if (!TryValidateGlobalMotionCameraState(out error)) return false;

            snapshot = new GlobalMotionCameraHistorySnapshot(
                transform.position,
                transform.rotation,
                _lagTargetPos,
                _lagSpeed,
                _wasColliding,
                _lastCollisionPos,
                _collisionExitTime,
                _isShip,
                _cameraInitialized,
                UnityEngine.EntityId.ToULong(_camera.GetEntityId()),
                UnityEngine.EntityId.ToULong(target.GetEntityId()),
                Billboard.ActiveCamera == transform);
            return true;
        }

        public bool TryApplyGlobalMotionCameraTranslation(Vector3 translation, out string error)
        {
            error = null;
            if (!GlobalPosition.IsFiniteValue(translation.x) ||
                !GlobalPosition.IsFiniteValue(translation.y) ||
                !GlobalPosition.IsFiniteValue(translation.z))
            {
                error = "camera_translation_not_finite";
                return false;
            }
            if (!TryValidateGlobalMotionCameraState(out error)) return false;

            transform.position += translation;
            _lagTargetPos += translation;
            // T-FO06DE: безусловно — stale точка при colliding=False только мусорила
            // в evidence-лог (f8_6: collisionPos навсегда в досдвиговых координатах),
            // а потребляется значение лишь в anti-pop окне при _wasColliding.
            _lastCollisionPos += translation;
            // T-CAM17: stale-guard и сглаженный взгляд — тоже мировые точки, едут со сдвигом.
            _collisionLagPos += translation;
            _smoothLookPos += translation;
            // T-CAM22: история сэмплов цели — тот же мировой контракт.
            _sampledTargetPos += translation;
            _prevSampledTargetPos += translation;
            // T-CAM23: кэш позиции платформы — иначе после ребейза получим фальшивую дельту.
            _platformLastPos += translation;
            for (int i = 0; i < _targetSamples.Count; i++)
            {
                TargetSample s = _targetSamples[i];
                s.Position += translation;
                _targetSamples[i] = s;
            }
            return IsFiniteGlobalMotionCameraState(out error);
        }

        public bool TryRestoreGlobalMotionCameraHistory(
            GlobalMotionCameraHistorySnapshot snapshot,
            out string error)
        {
            if (!TryValidateGlobalMotionCameraState(out error)) return false;
            if (UnityEngine.EntityId.ToULong(_camera.GetEntityId()) != snapshot.CameraInstanceId ||
                UnityEngine.EntityId.ToULong(target.GetEntityId()) != snapshot.TargetInstanceId ||
                !snapshot.CameraInitialized ||
                !snapshot.BillboardBound)
            {
                error = "camera_history_identity_mismatch";
                return false;
            }

            transform.SetPositionAndRotation(snapshot.Position, snapshot.Rotation);
            _lagTargetPos = snapshot.LagTargetPosition;
            _lagSpeed = snapshot.LagSpeed;
            _wasColliding = snapshot.WasColliding;
            _lastCollisionPos = snapshot.LastCollisionPosition;
            _collisionExitTime = snapshot.CollisionExitTime;
            _isShip = snapshot.IsShipMode;
            _cameraInitialized = snapshot.CameraInitialized;
            // T-CAM17: структура снапшота не тронута — новые точки консервативно
            // привязываем к текущей цели (stale-guard и взгляд стартуют без рывка).
            _collisionLagPos = _lagTargetPos;
            _smoothLookPos = _lagTargetPos + Vector3.up * _currentLookAtHeight;
            // T-CAM22: историю цели восстановить нельзя (вне структуры снапшота) —
            // стартуем с текущей лаг-цели, чтобы не было рывка из прошлой жизни.
            ResetTargetSamples(_lagTargetPos);
            ResetPlatformFollow();
            return IsFiniteGlobalMotionCameraState(out error);
        }

        public bool TryValidateGlobalMotionCameraHistory(out string error)
        {
            return TryValidateGlobalMotionCameraState(out error) &&
                IsFiniteGlobalMotionCameraState(out error);
        }

        private bool TryValidateGlobalMotionCameraState(out string error)
        {
            error = null;
            if (!isActiveAndEnabled)
            {
                error = "camera_component_inactive";
                return false;
            }
            if (!_cameraInitialized)
            {
                error = "camera_not_initialized";
                return false;
            }
            if (_camera == null || !_camera.enabled)
            {
                error = "camera_component_not_ready";
                return false;
            }
            if (target == null)
            {
                error = "camera_target_missing";
                return false;
            }
            if (Billboard.ActiveCamera != transform)
            {
                error = "camera_billboard_binding_missing";
                return false;
            }
            return true;
        }

        private bool IsFiniteGlobalMotionCameraState(out string error)
        {
            error = null;
            if (!IsFinite(transform.position) || !IsFinite(transform.rotation) ||
                !IsFinite(_lagTargetPos) || !IsFinite(_lastCollisionPos) ||
                !IsFinite(_collisionLagPos) || !IsFinite(_smoothLookPos) ||
                !IsFinite(_sampledTargetPos) || !IsFinite(_prevSampledTargetPos) ||
                !GlobalPosition.IsFiniteValue(_lagSpeed) ||
                !GlobalPosition.IsFiniteValue(_collisionExitTime))
            {
                error = "camera_history_state_not_finite";
                return false;
            }
            return true;
        }

        private static bool IsFinite(Vector3 value) =>
            GlobalPosition.IsFiniteValue(value.x) &&
            GlobalPosition.IsFiniteValue(value.y) &&
            GlobalPosition.IsFiniteValue(value.z);

        private static bool IsFinite(Quaternion value) =>
            GlobalPosition.IsFiniteValue(value.x) &&
            GlobalPosition.IsFiniteValue(value.y) &&
            GlobalPosition.IsFiniteValue(value.z) &&
            GlobalPosition.IsFiniteValue(value.w);

        public Vector3 CameraForward
        {
            get
            {
                float r = _yaw * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(r), 0, Mathf.Cos(r));
            }
        }

        public Vector3 CameraRight
        {
            get
            {
                float r = _yaw * Mathf.Deg2Rad;
                return new Vector3(Mathf.Cos(r), 0, -Mathf.Sin(r));
            }
        }

        public void SetTarget(Transform newTarget)
        {
            if (newTarget != null)
            {
                target = newTarget;
                _lagTargetPos = target.position;
                _smoothLookPos = target.position + Vector3.up * _currentLookAtHeight;
                ResetTargetSamples(target.position);
                ResetPlatformFollow();
            }
        }

        /// <summary>
        /// Мгновенно привязать камеру к цели (без пружины).
        /// Вызывать после телепорта/респавна/загрузки сохранения.
        /// </summary>
        public void Snap()
        {
            if (target == null) return;
            _lagTargetPos = target.position;
            ResetTargetSamples(target.position);
            SnapCameraToPosition();
        }

        public void SetTargetMode(Transform newTarget, bool isShip)
        {
            SetTarget(newTarget);
            SetShipMode(isShip);
        }

        public void SetShipMode(bool isShip)
        {
            // T-VOX10j: корабль отменяет mine-состояние (сохранённая дистанция умирает вместе с ним).
            _isMine = false;
            _hasSavedUserDistance = false;
            _isShip = isShip;
            _userDistance = _targetDistance = isShip ? shipDistance : distance;
            _targetHeight = isShip ? shipHeight : height;
            _targetLookAtHeight = isShip ? lookAtHeightShip : lookAtHeightWalk;
            _modeSwitchTimer = modeSwitchWindow;

            if (target != null)
            {
                _lagTargetPos = target.position;
                _smoothLookPos = target.position + Vector3.up * _targetLookAtHeight;
                ResetTargetSamples(target.position);
                ResetPlatformFollow();
            }
        }

        // T-VOX10j: mine-режим — камера игнорирует воксель-чанки (ShouldIgnoreCollision)
        // и капится mineDistance, иначе в туннеле 2x2 пружина ужимается в персонажа.
        // Вызывается из VoxelMineWorldView по детекту объёма; корабль приоритетнее (guard).
        public void SetMineMode(bool mine)
        {
            if (_isMine == mine) return;
            if (mine && _isShip) return;
            if (mine && !_cameraInitialized) return;

            _isMine = mine;
            if (mine)
            {
                _savedUserDistance = _userDistance;
                _hasSavedUserDistance = true;
                _userDistance = _targetDistance = Mathf.Min(_userDistance, mineDistance);
                _targetHeight = mineHeight;
                _targetLookAtHeight = mineLookAtHeight;
            }
            else
            {
                if (_hasSavedUserDistance)
                {
                    _userDistance = _savedUserDistance;
                    _hasSavedUserDistance = false;
                }

                _targetHeight = height;
                _targetLookAtHeight = lookAtHeightWalk;
            }

            _modeSwitchTimer = modeSwitchWindow;
            _shrinkTimer = 0f;
            _recoverTimer = 0f;
        }

        public void InitializeCamera()
        {
            if (_cameraInitialized) return;
            if (target == null)
            {
                Debug.LogWarning("[SpringArmCamera] InitializeCamera called before SetTarget!");
                return;
            }

            _yaw = 0f;
            _pitch = 15f;
            _currentDistance = _userDistance = _targetDistance = distance;
            _currentHeight = _targetHeight = height;
            _currentLookAtHeight = _targetLookAtHeight = lookAtHeightWalk;
            _lagTargetPos = target.position;
            _smoothLookPos = target.position + Vector3.up * _currentLookAtHeight;
            _shrinkTimer = 0f;
            _recoverTimer = 0f;
            ResetTargetSamples(target.position);

            bool inGame = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            Cursor.lockState = inGame ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !inGame;

            SnapCameraToPosition();
            CreateControlHintsUI();
            EnsureAudioListener();
            _cameraInitialized = true;

            Billboard.ActiveCamera = transform;
            UpdateBootstrapCamera();
            RefreshSettings();
            SettingsManager.OnMouseSensitivityChanged += v => _cachedMouseSensitivity = v;
            SettingsManager.OnInvertYChanged += v => _cachedInvertY = v;
            SettingsManager.OnCameraZoomSensitivityChanged += v => _cachedZoomSensitivity = v;
        }

        private void RefreshSettings()
        {
            _cachedMouseSensitivity = SettingsManager.MouseSensitivity;
            _cachedInvertY = SettingsManager.InvertY;
            _cachedZoomSensitivity = SettingsManager.CameraZoomSensitivity;
        }

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            if (_camera != null)
            {
                _camera.farClipPlane = ProjectC.World.ViewDistanceApplier.ResolveCameraFar(); // T-LOD01: far из пресета дальности (было 1000000)
                // 0.5f не позволяет физически приблизить камеру к zoomMinDistance=0.5.
                _camera.nearClipPlane = 0.1f;
            }
            _cachedMouseSensitivity = mouseSensitivity;
            _cachedInvertY = invertY;
            _cachedZoomSensitivity = SettingsManager.CameraZoomSensitivity;
            if (target != null) ResetTargetSamples(target.position);
            _lookAction = new InputAction("Look", binding: "<Mouse>/delta", expectedControlType: "Vector2");
            _zoomAction = new InputAction("Zoom", binding: "<Mouse>/scroll/y", expectedControlType: "Float");
        }

        private void OnEnable() { _lookAction.Enable(); _zoomAction.Enable(); }
        private void OnDisable()
        {
            _lookAction.Disable(); _zoomAction.Disable();
            _screenWasOwned = false;
            ReleaseBootstrapCamera();
        }

        private void UpdateBootstrapCamera()
        {
            bool ownsScreen = _cameraInitialized && Billboard.ActiveCamera == transform && target != null &&
                NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening &&
                _camera != null && _camera.enabled && _camera.CompareTag("MainCamera") && _camera.targetTexture == null &&
                _camera.rect == new Rect(0f, 0f, 1f, 1f) &&
                (_camera.clearFlags == CameraClearFlags.Skybox || _camera.clearFlags == CameraClearFlags.SolidColor);
            if (ownsScreen == _screenWasOwned) return;
            _screenWasOwned = ownsScreen;
            if (!ownsScreen) { ReleaseBootstrapCamera(); return; }
            if (_parkedBootstrapCamera != null && _parkedBootstrapCamera.targetDisplay == _camera.targetDisplay)
            {
                _parkingOwner = this;
                return;
            }
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath("Assets/_Project/Scenes/BootstrapScene.unity");
            if (!scene.IsValid() || !scene.isLoaded) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name != "MainCamera" || !root.CompareTag("MainCamera") || !root.TryGetComponent(out Camera parking) ||
                    !parking.isActiveAndEnabled || parking == _camera || parking.targetTexture != null ||
                    parking.targetDisplay != _camera.targetDisplay || parking.depth > _camera.depth) continue;
                parking.enabled = false;
                _parkedBootstrapCamera = parking;
                _parkingOwner = this;
                break;
            }
        }

        private void ReleaseBootstrapCamera()
        {
            if (_parkingOwner != this) return;
            if (_parkedBootstrapCamera != null) _parkedBootstrapCamera.enabled = true;
            _parkedBootstrapCamera = null;
            _parkingOwner = null;
        }

        private void OnDestroy()
        {
            ReleaseAudioListener();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>
        /// T-SOUND03: слушатель обязан ехать с камерой игрока. В проекте единственный
        /// AudioListener исторически висел на MainCamera в BootstrapScene (позиция меню,
        /// ~200 км от PRIMUM), поэтому все 3D-источники были недостижимы. Здесь камера
        /// игрока забирает слушатель, а прежние (меню) выключаются до её уничтожения.
        /// </summary>
        private void EnsureAudioListener()
        {
            _audioListener = GetComponent<AudioListener>();
            if (_audioListener == null) _audioListener = gameObject.AddComponent<AudioListener>();
            _audioListener.enabled = true;

            AudioListener[] listeners = FindObjectsByType<AudioListener>(FindObjectsInactive.Include);
            for (int i = 0; i < listeners.Length; i++)
            {
                if (listeners[i] != null && listeners[i] != _audioListener) listeners[i].enabled = false;
            }
        }

        private void ReleaseAudioListener()
        {
            if (_audioListener == null) return;
            _audioListener.enabled = false;
        }

        private void Start()
        {
            if (!_cameraInitialized && target != null)
                InitializeCamera();
        }

        private void LateUpdate()
        {
            UpdateBootstrapCamera();
            if (target == null || _externalControl || Cursor.lockState != CursorLockMode.Locked)
            {
                if (GlobalMotionRuntimeEvidenceProbe.IsActive)
                    GlobalMotionRuntimeEvidenceProbe.RecordEvent("camera", "LateUpdate.skip", $"target={(target != null ? target.name : "<none>")} cursor={Cursor.lockState}");
                return;
            }

            if (GlobalMotionRuntimeEvidenceProbe.IsActive)
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("camera", "LateUpdate.begin", $"target={target.name} lagTarget={_lagTargetPos} colliding={_wasColliding}");

            // T-CAM23: сначала подтягиваем риг платформой (если персонаж на движущейся палубе),
            // потом читаем цель. Так платформа двигает камеру 1:1, и лаг работает только
            // по локальному движению персонажа относительно палубы.
            ApplyPlatformFollow();

            // T-CAM22: цель читаем через интерполяцию по истории сэмплов.
            // У клиента кабинка парома двигается ступеньками сетевых тиков (30 Гц),
            // и лаг/оценка скорости видели «0 → 18 м/с → 0» каждый тик.
            SampleTargetPosition();

            // Auto-snap ТОЛЬКО на телепорт: кадровый шаг цели. Раньше сравнивалась дистанция
            // «лаг-цель ↔ цель» с 10 м — при высокой скорости (30–50 м/с) лаг честно уезжал
            // за 10 м и снап срабатывал каждый кадр: визуально камера «прыгает и не успевает».
            // T-CAM25.
            if (_lastTargetFrameStep > TeleportSnapDistance)
            {
                _lagTargetPos = target.position;
                SnapCameraToPosition();
            }

            ReadInput();
            // T-CAM26: зум — ДО перехода дистанции, иначе ввод применялся на кадр позже.
            UpdateZoom();
            UpdateModeTransition();

            // Не позволяем орбите уйти ближе пользовательского минимума.
            // Раньше здесь использовалась сумма near-clip + sphereCastRadius + buffer,
            // поэтому zoomMinDistance=0.5 фактически был недостижим.
            float minDist = Mathf.Max(0.1f, GetMinimumCameraDistance());
            float heightDiff = _currentHeight - _currentLookAtHeight;
            float minHorizontalDist = Mathf.Sqrt(Mathf.Max(0f, minDist * minDist - heightDiff * heightDiff));
            _currentDistance = Mathf.Max(_currentDistance, minHorizontalDist);

            UpdateLag();
            Vector3 desiredPos = ComputeDesiredPosition();
            Vector3 resolvedPos = ResolveCollision(desiredPos);
            UpdateAdaptiveDistance();
            SmoothPosition(resolvedPos);
            UpdateLookAt();
            if (debugJitterProbe) AccumulateJitterProbe();
            if (GlobalMotionRuntimeEvidenceProbe.IsActive)
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("camera", "LateUpdate.end", $"pos={transform.position} lagTarget={_lagTargetPos} colliding={_wasColliding} collisionPos={_lastCollisionPos}");
        }

        private void ReadInput()
        {
            _lookInput = _lookAction.ReadValue<Vector2>();

            // Dead-zone: убиваем шум сенсора (~0.01 magnitude)
            const float deadZone = 0.01f;
            if (_lookInput.sqrMagnitude < deadZone * deadZone)
                return;

            float sens = _cachedMouseSensitivity;
            float inv = _cachedInvertY ? -1f : 1f;
            _yaw += _lookInput.x * sens;
            _pitch -= _lookInput.y * sens * inv;
            _pitch = Mathf.Clamp(_pitch, minVerticalAngle, maxVerticalAngle);
        }

        private void UpdateModeTransition()
        {
            // T-CAM17: дистанция следует быстро (зум/адаптив отзывчивы), медленно —
            // только в окне после смены режима walk↔ship. Высота/взгляд меняются лишь
            // при смене режима — им оставлен медленный переход.
            _modeSwitchTimer = Mathf.Max(0f, _modeSwitchTimer - Time.deltaTime);
            float distTime = _modeSwitchTimer > 0f ? modeSwitchSmoothTime : zoomFollowTime;
            // T-CAM26: пока колесо крутится (и короткий хвост после), дистанция следует
            // заметно быстрее — иначе каскад chase→SmoothDamp→position отставал от спина
            // на ~0.3 с и зум ощущался вязким. Скорость сглаживания при этом не меняется
            // скачком позиции (SmoothDamp хранит velocity), только smoothTime.
            _zoomActiveTime = Mathf.Max(0f, _zoomActiveTime - Time.deltaTime);
            if (_zoomActiveTime > 0f && _modeSwitchTimer <= 0f)
                distTime = Mathf.Min(distTime, zoomFollowTime * zoomActiveFollowScale);
            _currentDistance = Mathf.SmoothDamp(_currentDistance, _targetDistance, ref _distanceVelocity, distTime);
            _currentHeight = Mathf.SmoothDamp(_currentHeight, _targetHeight, ref _heightVelocity, modeSwitchSmoothTime);
            _currentLookAtHeight = Mathf.SmoothDamp(_currentLookAtHeight, _targetLookAtHeight, ref _lookAtVelocity, modeSwitchSmoothTime);
        }

        private void UpdateZoom()
        {
            _zoomInput = _zoomAction.ReadValue<float>();

            // Dead-zone: отсекаем шум скролла
            if (Mathf.Abs(_zoomInput) < 0.001f) return;

            _zoomActiveTime = zoomActiveWindow;

            // T-CAM26: Input System по умолчанию (ScrollDeltaBehavior.
            // UniformAcrossAllPlatforms — дефолт пакета, проект не переопределяет)
            // нормализует колесо в −1..1: 1 физический нотч = 1.0. Деление на 120
            // (T-CAM17) трактовало значение как сырое Windows (120/нотч) и душило
            // шаг в 120 раз (~8 мм/нотч на 5 м). Страховка: если когда-либо включат
            // NativePlatformSpecific, значения >10 снова делим на 120.
            float notches = Mathf.Abs(_zoomInput) > 10f ? _zoomInput / 120f : _zoomInput;
            float sensScale = _cachedZoomSensitivity / 3f;

            // T-CAM26: шаг мультипликативный (exp), а не вычитание % от текущей:
            // симметрично внутрь/наружу, одна шкала на пеший (0.5–50 м) и корабельный
            // (2–350 м) диапазоны, не глохнет у zoomMin. Вверх — ближе.
            float minDist = _isShip ? zoomMinDistanceShip : zoomMinDistance;
            float maxDist = _isShip ? zoomMaxDistanceShip : (_isMine ? mineDistance : zoomMaxDistance);
            _userDistance = Mathf.Clamp(
                _userDistance * Mathf.Exp(-notches * zoomStepPercent * sensScale),
                minDist, maxDist);

            if (_userDistance < _targetDistance)
            {
                // T-CAM26: приближение — без вето. Внутрь лететь безопасно: камера
                // движется к персонажу вдоль того же луча, а ResolveCollision в любом
                // случае клампит позицию у стены/пола (как T-CAM20 для adaptive).
                // Раньше _wasColliding полностью отключал догон, и зум внутрь умирал
                // до медленного recovery-тракта adaptive (0.3 c + 2/с).
                _targetDistance = _userDistance;
            }
            else if (!_wasColliding && !(adaptiveProbeEnabled && IsBlockedAtDistance(_userDistance)))
            {
                // T-CAM21: отдаление — быстрая догонялка только при свободной орбите.
                // Медленный recovery (0.3с + 2/с) хорош для отъезда от стен, но душит
                // ручной зум; в стену не влетим — probe ветирует, adaptive-shrink/REST
                // остаётся владельцем T («мячик» T-CAM18 не возвращается).
                _targetDistance = Mathf.Lerp(
                    _targetDistance, _userDistance,
                    Mathf.Min(1f, zoomChaseSpeed * Time.deltaTime));
            }
        }

        /// <summary>
        /// T-CAM23: зонд платформы под целью. Паром/корабль = коллайдер с Rigidbody под ногами
        /// (та же дисциплина, что в NetworkPlayer.DetectGroundPlatform). Статичная геометрия
        /// без Rigidbody платформой не считается.
        /// </summary>
        private Transform ProbePlatform()
        {
            if (target == null) return null;

            // T-CAM24: приоритет — CharacterController цели. GetComponentInChildren<Collider>()
            // может вернуть коллайдер снаряжения/хитбокса в детях, тогда bounds не про ноги
            // и зонд уходит не туда (platformFollow молча не включается).
            if (_targetCollider == null)
            {
                _targetCollider = target.GetComponentInChildren<CharacterController>();
                if (_targetCollider == null) _targetCollider = target.GetComponentInChildren<Collider>();
            }

            // Старт зонда — от СЕРЕДИНЫ коллайдера цели (SphereCast не видит коллайдеры,
            // с которыми сфера пересекается в начале свипа — иначе пол под ногами
            // собственного персонажа «съедался» бы стартовым перекрытием).
            Vector3 origin;
            float distance;
            if (_targetCollider != null)
            {
                Bounds bounds = _targetCollider.bounds;
                origin = new Vector3(bounds.center.x, bounds.center.y, bounds.center.z);
                distance = (bounds.center.y - bounds.min.y) + platformProbeDepth;
            }
            else
            {
                origin = target.position + Vector3.up * 0.5f;
                distance = 0.5f + platformProbeDepth;
            }

            if (distance <= 0f) return null;
            if (!Physics.SphereCast(origin, platformProbeRadius, Vector3.down, out RaycastHit hit,
                    distance, platformProbeMask, QueryTriggerInteraction.Ignore))
                return null;

            Collider collider = hit.collider;
            if (collider == null) return null;
            if (collider.transform == target || collider.transform.IsChildOf(target)) return null;
            // Чужие персонажи не платформа.
            if (collider.GetComponentInParent<CharacterController>() != null) return null;

            Rigidbody rb = collider.attachedRigidbody;
            return rb != null ? rb.transform : null;
        }

        /// <summary>
        /// T-CAM23: переносим ВСЁ состояние рига на кадровое смещение платформы под целью.
        /// Зачем: персонаж на палубе = движение платформы + микроколебания относительно неё
        /// (лаг физики палубы, кэп/остаток carry, прижим CharacterController). Пока камера
        /// «догоняет» сумму этих двух слагаемых через лаг, она физически не может быть
        /// ровной. Передав платформенную часть камере напрямую, оставляем лагу только
        /// локальное движение — и оно гасится, а не превращается в дрожь мира.
        /// Локальная скорость (_platformLocalVelocity) затем используется вместо мировой
        /// скорости цели в dynamic lag / vert-boost: 9 м/с парома — это не скорость персонажа.
        /// </summary>
        private void ApplyPlatformFollow()
        {
            if (!platformFollowEnabled || _isShip || target == null)
            {
                _platform = null;
                _platformFollowing = false;
                _platformLocalVelocity = Vector3.zero;
                return;
            }

            Transform probe = ProbePlatform();
            if (probe != null)
            {
                _platformMissTime = 0f;
                if (probe != _platform)
                {
                    // Первичная привязка/смена платформы — кэш без рывка.
                    _platform = probe;
                    _platformLastPos = probe.position;
                    _platformLocalOffset = target.position - probe.position;
                    _platformLocalVelocity = Vector3.zero;
                    _platformMoveLatch = 0f;
                    _platformFollowing = false;
                    return;
                }
            }
            else
            {
                if (_platform == null)
                {
                    _platformFollowing = false;
                    _platformLocalVelocity = Vector3.zero;
                    return;
                }
                // Одиночный промах зонда (край палубы, флип) не должен рвать follow:
                // иначе камера теряет кадр платформы и дёргается на догоне.
                _platformMissTime += Time.deltaTime;
                if (_platformMissTime > platformGraceTime)
                {
                    _platform = null;
                    _platformFollowing = false;
                    _platformMoveLatch = 0f;
                    _platformLocalVelocity = Vector3.zero;
                    return;
                }
            }

            Vector3 delta = _platform.position - _platformLastPos;
            _platformLastPos = _platform.position;

            float sqr = delta.sqrMagnitude;
            bool teleport = sqr > platformMaxDelta * platformMaxDelta;
            if (teleport)
                delta = Vector3.zero; // restore/rebase — камеру рывком не тащим

            // Защёлка «платформа реально едет»: на клиенте её трансформ обновляется тиками,
            // между тиками дельта = 0. Без защёлки режим follow (и delay = 0) флипал бы
            // каждый тик — это само по себе дрожь.
            if (sqr > 1e-8f || teleport)
                _platformMoveLatch = 0.3f;
            else
                _platformMoveLatch = Mathf.Max(0f, _platformMoveLatch - Time.deltaTime);
            _platformFollowing = _platformMoveLatch > 0f;

            if (delta.sqrMagnitude > 0f)
            {
                transform.position += delta;
                _lagTargetPos += delta;
                _smoothLookPos += delta;
                _lastCollisionPos += delta;
                _collisionLagPos += delta;
                _sampledTargetPos += delta;
                _prevSampledTargetPos += delta;
                for (int i = 0; i < _targetSamples.Count; i++)
                {
                    TargetSample s = _targetSamples[i];
                    s.Position += delta;
                    _targetSamples[i] = s;
                }
            }

            // Локальное смещение относительно палубы и его скорость (для dynamic lag).
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 local = target.position - _platform.position;
            _platformLocalVelocity = teleport ? Vector3.zero : (local - _platformLocalOffset) / dt;
            _platformLocalOffset = local;
        }

        /// <summary>
        /// T-CAM22: копит историю позиции цели и возвращает сэмпл на <see cref="targetSignalDelay"/>
        /// назад. Зачем: позиция игрока на движущейся платформе (паром, палуба корабля на
        /// клиенте) — ступенчатая функция сетевого тика. Лаг и оценка скорости по такому
        /// сигналу дрожат («0 м/с → 18 м/с» каждый тик), а каскад exp-фильтров даёт
        /// пилообразный «туда-сюда». Линейная интерполяция между двумя сэмплами
        /// превращает ступеньку в равномерное движение — ценой задержки в один тик.
        /// T-CAM23: когда камера уже едет с платформой 1:1, остаток сигнала (локальное
        /// движение персонажа) гладкий — задержка не нужна, отдаём его напрямую.
        /// </summary>
        private void SampleTargetPosition()
        {
            Vector3 raw = target.position;
            float now = Time.time;

            // T-CAM25: скорость цели (сглаженная) + кадровый шаг.
            // Шаг нужен для детекта телепорта, скорость — чтобы гасить задержку/сглаживание
            // на высокой скорости (12–50 м/с: админ-бег, noclip, транспорт).
            float rawDt = Mathf.Max(Time.deltaTime, 0.0001f);
            if (_hasRawTargetPos)
            {
                _lastTargetFrameStep = Vector3.Distance(raw, _prevRawTargetPos);
                float stepSpeed = Mathf.Min(_lastTargetFrameStep / rawDt, 200f);
                float speedLerp = 1f - Mathf.Exp(-rawDt / 0.15f);
                _targetSpeedSmoothed = Mathf.Lerp(_targetSpeedSmoothed, stepSpeed, speedLerp);
            }
            _prevRawTargetPos = raw;
            _hasRawTargetPos = true;

            // Задержка интерполяции нужна, чтобы гасить ступеньки сети на обычных скоростях.
            // На высокой скорости она даёт чистое отставание v·0.07 (3.4 м на 48 м/с) — гасим.
            float delayScale = 1f - Mathf.InverseLerp(targetDelayFadeStartSpeed, targetDelayFadeEndSpeed, _targetSpeedSmoothed);
            float delay = (_isShip || _platformFollowing) ? 0f : targetSignalDelay * delayScale;

            if (targetSignalInterpolation)
            {
                // T-CAM24: историю копим ВСЕГДА, даже когда задержка не нужна (follow/ship).
                // Иначе при выходе из follow (паром встал на стоянку) буфер оказывался пустым,
                // и первые ~0.07 с камера держала точку цели — разовый «залип» при остановке.
                if (_targetSamples.Count > 0)
                {
                    Vector3 last = _targetSamples[_targetSamples.Count - 1].Position;
                    // Телепорт/респавн — историю не интерполируем (иначе камера поедет через мир).
                    if (Vector3.Distance(raw, last) > TeleportSnapDistance)
                        _targetSamples.Clear();
                }

                _targetSamples.Add(new TargetSample { Time = now, Position = raw });

                float keepFrom = now - Mathf.Max(Mathf.Max(delay, targetSignalDelay) * 2f, 0.2f);
                while (_targetSamples.Count > 2 && _targetSamples[0].Time < keepFrom)
                    _targetSamples.RemoveAt(0);
            }
            else
            {
                _targetSamples.Clear();
            }

            _sampledTargetPos = delay > 0f ? EvaluateTargetSample(now - delay) : raw;

            // T-CAM22: скорость цели считаем по СГЛАЖЕННОМУ сэмплу, а не по сырому
            // per-frame delta. Раньше «скорость» = |target - lagTarget| / dt — это
            // не скорость, а остаток пружины: на ступенчатом сигнале она скакала
            // 0↔18 м/с и дёргала dynamic lag и гистерезис vert-boost.
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            _sampledTargetVelocity = (_sampledTargetPos - _prevSampledTargetPos) / dt;
            _prevSampledTargetPos = _sampledTargetPos;
        }

        private Vector3 EvaluateTargetSample(float time)
        {
            int count = _targetSamples.Count;
            if (count == 0) return target != null ? target.position : Vector3.zero;
            if (count == 1) return _targetSamples[0].Position;
            if (time <= _targetSamples[0].Time) return _targetSamples[0].Position;

            for (int i = count - 1; i >= 0; i--)
            {
                if (_targetSamples[i].Time > time) continue;
                if (i == count - 1) return _targetSamples[i].Position;
                TargetSample a = _targetSamples[i];
                TargetSample b = _targetSamples[i + 1];
                float span = b.Time - a.Time;
                float u = span > 0.0001f ? (time - a.Time) / span : 1f;
                return Vector3.LerpUnclamped(a.Position, b.Position, u);
            }
            return _targetSamples[0].Position;
        }

        /// <summary>
        /// T-CAM22: сброс истории цели (смена цели, телепорт, restore, выход из корабля).
        /// Один сэмпл = немедленное включение без «догонялки» из прошлой жизни.
        /// </summary>
        private void ResetTargetSamples(Vector3 position)
        {
            _targetSamples.Clear();
            _targetSamples.Add(new TargetSample { Time = Time.time, Position = position });
            _sampledTargetPos = position;
            _prevSampledTargetPos = position;
            _sampledTargetVelocity = Vector3.zero;
            // T-CAM25: без сброса первый кадр после Snap/телепорта дал бы ложную скорость
            // (шаг от прошлой точки) и снап/ужатие сработали бы зря.
            _prevRawTargetPos = position;
            _hasRawTargetPos = true;
            _targetSpeedSmoothed = 0f;
            _lastTargetFrameStep = 0f;
        }

        /// <summary>
        /// T-CAM23: сброс привязки к платформе (смена цели, телепорт, restore, ship-режим).
        /// </summary>
        private void ResetPlatformFollow()
        {
            _platform = null;
            _platformFollowing = false;
            _platformMissTime = 0f;
            _platformMoveLatch = 0f;
            _platformLocalOffset = Vector3.zero;
            _platformLocalVelocity = Vector3.zero;
            _targetCollider = null;
        }

        private void UpdateLag()
        {
            if (!lagEnabled || _isShip || target == null)
            {
                _lagTargetPos = _sampledTargetPos;
                return;
            }

            float initDist = Vector3.Distance(_lagTargetPos, _sampledTargetPos);
            if (initDist > 100f || _lagTargetPos == Vector3.zero)
            {
                _lagTargetPos = _sampledTargetPos;
                return;
            }

            Vector3 delta = _sampledTargetPos - _lagTargetPos;

            float lagXZ, lagY;
            float effXZ, effY;
            // T-CAM23: на платформе скорость — локальная (по палубе). Иначе 9 м/с парома
            // разгоняли dynamic lag и выключали сглаживание как раз для микродрожи.
            Vector3 speedVector = _platformFollowing ? _platformLocalVelocity : _sampledTargetVelocity;
            if (dynamicLagEnabled)
            {
                // T-CAM22: скорость — из сглаженного сэмпла цели (см. SampleTargetPosition),
                // не из остатка пружины. Иначе на ступеньках сети лаг дребезжит.
                float rawSpeed = Mathf.Min(speedVector.magnitude, 30f);
                float speedLerp = 1f - Mathf.Exp(-Time.deltaTime / 0.1f);
                _lagSpeed = Mathf.Lerp(_lagSpeed, rawSpeed, speedLerp);
                float speedFactor = Mathf.InverseLerp(0f, 10f, _lagSpeed);
                float dynamicMul = Mathf.Lerp(1f, 0.3f, speedFactor);
                effXZ = lagHorizontalTime * dynamicMul;
                effY = lagVerticalTime * dynamicMul;

                // T-CAM17: гистерезис вместо дискретного порога 5 м/с — иначе дребезг
                // вкл/выкл ровно перед приземлением, где уже активны коллизия+adaptive.
                float vertSpeed = Mathf.Abs(speedVector.y);
                if (_vertBoostActive)
                {
                    if (vertSpeed < vertBoostExitSpeed)
                        _vertBoostActive = false;
                }
                else if (vertSpeed > vertBoostEnterSpeed)
                {
                    _vertBoostActive = true;
                }
                if (_vertBoostActive)
                    effY *= 0.4f;
            }
            else
            {
                effXZ = lagHorizontalTime;
                effY = lagVerticalTime;
            }

            // T-CAM22: задержка сэмпла цели уже съедает отзывчивость — вычитаем её из
            // времени лага, чтобы суммарная инерция осталась спроектированной
            // (walk 0.15/0.05), а не складывалась с ней. Пол 20% — микро-сглаживание.
            // T-CAM23: при follow платформы задержка сэмпла не используется (delay = 0).
            bool sampledDelayActive = targetSignalInterpolation && !_platformFollowing && !_isShip && targetSignalDelay > 0f;
            if (sampledDelayActive)
            {
                effXZ = Mathf.Max(effXZ * 0.2f, effXZ - targetSignalDelay);
                effY = Mathf.Max(effY * 0.2f, effY - targetSignalDelay);
            }

            lagXZ = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(effXZ, 0.001f));
            lagY = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(effY, 0.001f));

            _lagTargetPos.x += delta.x * lagXZ;
            _lagTargetPos.z += delta.z * lagXZ;
            _lagTargetPos.y += delta.y * lagY;

            // T-CAM25: потолок отставания ПО ДИСТАНЦИИ, а не по времени.
            // На 30–50 м/с (админ-бег/noclip) лаг 0.15 с давал 4.5–7.5 м отставания, а при
            // ~10 м старый клэмп ещё и телепортировал лаг-цель — отсюда «прыгает».
            // На walk/run (0.75–1.2 м) потолок не срабатывает. 0 = без потолка.
            if (maxLagDistance > 0f)
            {
                Vector3 gap = _sampledTargetPos - _lagTargetPos;
                float gapLen = gap.magnitude;
                if (gapLen > maxLagDistance)
                    _lagTargetPos = _sampledTargetPos - gap * (maxLagDistance / gapLen);
            }
        }

        private Vector3 ComputeDesiredPosition()
        {
            float yr = _yaw * Mathf.Deg2Rad;
            float pr = _pitch * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(-Mathf.Sin(yr) * Mathf.Cos(pr), Mathf.Sin(pr), -Mathf.Cos(yr) * Mathf.Cos(pr));
            return _lagTargetPos + dir * _currentDistance + Vector3.up * _currentHeight;
        }

        private Vector3 ResolveCollision(Vector3 desiredPos)
        {
            Vector3 lookTarget = _lagTargetPos + Vector3.up * _currentLookAtHeight;
            Vector3 from = lookTarget;
            Vector3 dir = (desiredPos - from).normalized;
            float maxDist = Vector3.Distance(from, desiredPos);
            if (maxDist < 0.01f) return desiredPos;

            float currentTime = Time.time;
            float remainingDist = maxDist;
            Vector3 castOrigin = from;

            // T-CAM14: единый near-clip constraint — здесь, а не в SmoothPosition.
            // ResolveCollision — authority по позиции: если resolvedPos ближе minDist,
            // выталкиваем СРАЗУ, чтобы exp-Lerp в SmoothPosition не боролся с push'ем.
            float nearClipMin = Mathf.Max(0.1f, GetMinimumCameraDistance());

            for (int i = 0; i < 8; i++)
            {
                if (!Physics.SphereCast(castOrigin, sphereCastRadius, dir, out RaycastHit hitInfo, remainingDist, collisionMask, QueryTriggerInteraction.Ignore))
                {
                    if (UseAntiPopHold(currentTime))
                        return ClampNearClip(GetAntiPopPosition(), lookTarget, nearClipMin);
                    _wasColliding = false;
                    return ClampNearClip(desiredPos, lookTarget, nearClipMin);
                }

                if (!ShouldIgnoreCollision(hitInfo.collider))
                {
                    _wasColliding = true;
                    _collisionExitTime = currentTime;
                    _lastCollisionPos = hitInfo.point + hitInfo.normal * (sphereCastRadius + wallOffset);
                    _collisionLagPos = _lagTargetPos;
                    return ClampNearClip(_lastCollisionPos, lookTarget, nearClipMin);
                }

                float distToHit = hitInfo.distance;
                remainingDist -= (distToHit + sphereCastRadius + 0.1f);
                if (remainingDist <= 0f) break;
                castOrigin = castOrigin + dir * (distToHit + sphereCastRadius + 0.1f);
            }

            if (UseAntiPopHold(currentTime))
                return ClampNearClip(GetAntiPopPosition(), lookTarget, nearClipMin);
            _wasColliding = false;
            return ClampNearClip(desiredPos, lookTarget, nearClipMin);
        }

        /// <summary>
        /// T-CAM17: держать замороженную точку, только если она свежая.
        /// Если лаг-цель уехала (падение, отъезд от стены) — холд протух, иначе камера
        /// стоит в воздухе/у стены, пока игрок уходит, и затем срывается рывком.
        /// T-CAM22: с antiPopFollowTarget точка живёт в системе КООРДИНАТ ЦЕЛИ, поэтому
        /// «протухание» по мировому расстоянию не нужно и вредно: на пароме (9 м/с)
        /// stale-guard 0.35 м истекает за ~40 мс, холд фактически отключён, и камера
        /// каждый кадр прыгает между стеной и свободной позицией. Держим окно по времени.
        /// </summary>
        private bool UseAntiPopHold(float currentTime)
        {
            if (!_wasColliding || currentTime - _collisionExitTime >= antiPopTime)
                return false;
            if (antiPopFollowTarget) return true;
            return Vector3.Distance(_lagTargetPos, _collisionLagPos) < antiPopStaleDistance;
        }

        /// <summary>
        /// T-CAM22: позиция anti-pop холда. При antiPopFollowTarget — точка коллизии,
        /// перенесённая в текущую систему цели (камера едет вместе с платформой и
        /// сохраняет дистанцию до неё), иначе — старое поведение (мировая заморозка).
        /// </summary>
        private Vector3 GetAntiPopPosition()
        {
            return antiPopFollowTarget
                ? _lagTargetPos + (_lastCollisionPos - _collisionLagPos)
                : _lastCollisionPos;
        }

        private float GetMinimumCameraDistance()
        {
            return _isShip ? zoomMinDistanceShip : zoomMinDistance;
        }

        private bool ShouldIgnoreCollision(Collider collider)
        {
            if (collider == null) return false;

            Transform hitTransform = collider.transform;
            if (hitTransform == target || (target != null && hitTransform.IsChildOf(target)))
                return true;

            // NPC-префабы проекта используют NavMeshAgent + CharacterController.
            // Их тела не должны быть spring-arm препятствием в толпе.
            if (ignoreNavMeshAgents && collider.GetComponentInParent<UnityEngine.AI.NavMeshAgent>() != null)
                return true;
            // T-VOX10j: в mine-режиме камера проходит сквозь воксель-чанки шахты
            // (односторонние грани мешера: ближняя стена — backface и не рендерится).
            if (_isMine && collider.GetComponentInParent<ProjectC.World.VoxelMine.VoxelChunkView>() != null)
                return true;

            // T-CAM17: чужие игроки (CharacterController без NavMeshAgent) — тоже не
            // препятствие: иначе в толпе камера упирается в соседей и дёргается за ними.
            return collider.GetComponentInParent<CharacterController>() != null;
        }

        /// <summary>
        /// T-CAM14: near-clip constraint — единая точка применения.
        /// Если позиция ближе minDist к lookTarget — выталкиваем наружу.
        /// </summary>
        private static Vector3 ClampNearClip(Vector3 pos, Vector3 lookTarget, float minDist)
        {
            float dist = Vector3.Distance(pos, lookTarget);
            if (dist < minDist && dist > 0.001f)
                return lookTarget + (pos - lookTarget).normalized * minDist;
            return pos;
        }

        /// <summary>
        /// T-CAM17: три состояния вместо реле T-CAM16.
        /// SHRINK — дистанция не влезает (упираемся): стягивать после устойчивой коллизии.
        /// REST — у стены, но дистанция влезает: ТОЧКА ПОКОЯ, держать (таймеры в ноль).
        /// RECOVER — свободно: восстанавливать к зуму после устойчивого просвета.
        /// Переключение на условии влезания (с дедбендом), а не на ratio.
        /// T-CAM18: recovery дополнительно gated пробным лучом на _userDistance —
        /// иначе при крутом pitch/дальней стене короткий луч очищается сам и цикл
        /// «мячик» возвращается. С probe у статической геометрии есть fixed point.
        /// </summary>
        private void UpdateAdaptiveDistance()
        {
            if (!adaptiveDistanceEnabled)
            {
                _targetDistance = _userDistance;
                _shrinkTimer = 0f;
                _recoverTimer = 0f;
                return;
            }

            float actualDist = Vector3.Distance(transform.position, _lagTargetPos);

            if (_wasColliding && _targetDistance > actualDist + adaptiveFitDeadband)
            {
                // SHRINK: цель не влезает в доступное место.
                _recoverTimer = 0f;
                _shrinkTimer += Time.deltaTime;
                if (_shrinkTimer >= shrinkDelay)
                {
                    float minDist = Mathf.Max(GetMinimumCameraDistance(), actualDist - wallOffset - sphereCastRadius);
                    float collisionTarget = Mathf.Min(_targetDistance, minDist);
                    _targetDistance = Mathf.Lerp(
                        _targetDistance, collisionTarget,
                        adaptiveSpeed * Time.deltaTime);
                }
            }
            else if (!_wasColliding)
            {
                // RECOVER: свободно — но только после устойчивого просвета, иначе
                // дребезг на тонких препятствиях (столбы, листва) качает камеру.
                // T-CAM18: плюс probe на дистанции роста. При крутом pitch вниз луч
                // сам очищается на малой C (высота перевешивает), и вырастание C снова
                // втыкается в пол — цикл «мячик». То же для дальней стены.
                // T-CAM20: проверять НЕ полную _userDistance (на корабле это до 350м —
                // сзади почти всегда террейн, и зум умирал в обе стороны), а точку
                // роста min(U, T+step). Приближение (U<T) вето не ловит никогда:
                // внутрь лететь безопасно, резолв всё равно клампит. Отдаление растёт,
                // пока свободно прямо впереди, и встаёт за метр до препятствия.
                _shrinkTimer = 0f;
                float probeDist = Mathf.Min(_userDistance, _targetDistance + adaptiveProbeStep);
                if (adaptiveProbeEnabled && IsBlockedAtDistance(probeDist))
                {
                    _recoverTimer = 0f;
                }
                else
                {
                    _recoverTimer += Time.deltaTime;
                    if (_recoverTimer >= recoverDelay)
                    {
                        _targetDistance = Mathf.Lerp(
                            _targetDistance, _userDistance,
                            adaptiveRecoverySpeed * Time.deltaTime);
                    }
                }
            }
            else
            {
                // REST: упираемся, но дистанция уже влезает — стоим, это и есть покой.
                _shrinkTimer = 0f;
                _recoverTimer = 0f;
            }
        }

        /// <summary>
        /// T-CAM18/20: пробный луч вдоль текущей орбиты на заданной дистанции.
        /// Текущий короткий луч мог очиститься сам (пол при крутом pitch, дальняя стена),
        /// а дальше препятствие всё ещё там — вырастать нельзя, держим T.
        /// Один SphereCast/кадр, персонажи игнорятся как в основном резолве.
        /// </summary>
        private bool IsBlockedAtDistance(float dist)
        {
            if (target == null) return false;
            Vector3 lookTarget = _lagTargetPos + Vector3.up * _currentLookAtHeight;
            float yr = _yaw * Mathf.Deg2Rad;
            float pr = _pitch * Mathf.Deg2Rad;
            Vector3 dirAngles = new Vector3(-Mathf.Sin(yr) * Mathf.Cos(pr), Mathf.Sin(pr), -Mathf.Cos(yr) * Mathf.Cos(pr));
            Vector3 probeDesired = _lagTargetPos + dirAngles * dist + Vector3.up * _currentHeight;
            Vector3 ray = probeDesired - lookTarget;
            float len = ray.magnitude;
            if (len < 0.05f) return false;
            if (Physics.SphereCast(lookTarget, sphereCastRadius, ray / len, out RaycastHit hit, len, collisionMask, QueryTriggerInteraction.Ignore))
                return !ShouldIgnoreCollision(hit.collider);
            return false;
        }

        private void SmoothPosition(Vector3 cameraTargetPos)
        {
            // Dead-zone 3mm: убиваем микро-осцилляции когда почти на месте
            if (Vector3.Distance(transform.position, cameraTargetPos) < 0.003f)
                return;

            float actualDist = Vector3.Distance(cameraTargetPos, _lagTargetPos);
            float desiredDist = _targetDistance;
            float ratio = actualDist / Mathf.Max(desiredDist, 0.1f);

            // Экспоненциальный decay (Lerp) вместо SmoothDamp:
            // SmoothDamp — critically-damped spring, может давать резонанс
            // в каскаде с UpdateLag (тоже exp). Exp+exp гарантированно без осцилляций.
            // T-CAM14: near-clip constraint вынесен в ResolveCollision — здесь
            // только чистый exp-Lerp, без дополнительных push'ей.
            float smoothTime = ratio < recoveryRatio ? positionSmoothTime * 0.3f : positionSmoothTime;

            // T-CAM25: на высокой скорости сглаживание само по себе даёт хвост v·τ
            // (48 м/с × 0.04 = 1.9 м). Ужимаем его по скорости — к 30 м/с до 25%.
            float tighten = Mathf.InverseLerp(smoothTightenStartSpeed, smoothTightenEndSpeed, _targetSpeedSmoothed);
            smoothTime *= Mathf.Lerp(1f, smoothTightenMinFactor, tighten);
            float t = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(smoothTime, 0.001f));
            Vector3 newPos = Vector3.Lerp(transform.position, cameraTargetPos, t);

            // Clamp к recoverySpeed при восстановлении после коллизии
            if (ratio < recoveryRatio)
            {
                float maxStep = recoverySpeed * Time.deltaTime;
                Vector3 step = newPos - transform.position;
                if (step.magnitude > maxStep)
                    newPos = transform.position + step.normalized * maxStep;
            }

            transform.position = newPos;
        }

        private void UpdateLookAt()
        {
            // T-CAM17: точка взгляда сглажена exp-фильтром (~2 кадра при 0.03с).
            // Мгновенный LookAt превращал любую дрожь _lagTargetPos (ступеньки
            // CharacterController, переключение vert-boost, стоп при приземлении)
            // 1:1 в дрожь горизонта — отсюда «тошнота». Позиция и так фильтруется.
            Vector3 lookPoint = _lagTargetPos + Vector3.up * _currentLookAtHeight;
            if (_smoothLookPos == Vector3.zero)
                _smoothLookPos = lookPoint;
            float t = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(lookSmoothTime, 0.001f));
            _smoothLookPos = Vector3.Lerp(_smoothLookPos, lookPoint, t);
            transform.LookAt(_smoothLookPos);
        }

        /// <summary>
        /// T-CAM24: пробник дрожи. Раз в секунду печатает шаг цели / шаг камеры (макс за кадр),
        /// разброс дистанции камера↔цель, dt и число гичхей, кадры в follow платформы,
        /// максимальный шаг платформы. Читается однозначно:
        ///  • цель шагает, камера гладкая → дрожит ИСТОЧНИК (сеть/платформа/carry);
        ///  • цель гладкая, шаг камеры большой или большой разброс dist → дрожит КАМЕРА (фильтр/коллизия);
        ///  • оба гладкие, а по экрану дёргает → не камера (рендер/перф/UI).
        /// Поведение не меняет.
        /// </summary>
        private void AccumulateJitterProbe()
        {
            float dt = Time.deltaTime;
            Vector3 targetPos = target.position;

            if (_probeFrames == 0)
            {
                _probeLastTargetPos = targetPos;
                _probeLastCamPos = transform.position;
                _probeLastPlatformPos = _platform != null ? _platform.position : Vector3.zero;
                _probeHasPlatformPos = _platform != null;
                _probeDistMin = _probeDistMax = Vector3.Distance(targetPos, transform.position);
                _probeMaxTargetStep = _probeMaxCamStep = _probeMaxPlatformStep = _probeMaxDt = 0f;
                _probeHitches = 0;
                _probeFollowFrames = 0;
            }
            else
            {
                float targetStep = Vector3.Distance(targetPos, _probeLastTargetPos);
                float camStep = Vector3.Distance(transform.position, _probeLastCamPos);
                if (targetStep > _probeMaxTargetStep) _probeMaxTargetStep = targetStep;
                if (camStep > _probeMaxCamStep) _probeMaxCamStep = camStep;
                if (dt > _probeMaxDt) _probeMaxDt = dt;
                if (dt > 0.05f) _probeHitches++;
                if (_platformFollowing) _probeFollowFrames++;

                float dist = Vector3.Distance(targetPos, transform.position);
                if (dist < _probeDistMin) _probeDistMin = dist;
                if (dist > _probeDistMax) _probeDistMax = dist;

                if (_platformFollowing && _platform != null)
                {
                    if (_probeHasPlatformPos)
                    {
                        float platStep = (_probeLastPlatformPos - _platform.position).magnitude;
                        if (platStep > _probeMaxPlatformStep) _probeMaxPlatformStep = platStep;
                    }
                    _probeLastPlatformPos = _platform.position;
                    _probeHasPlatformPos = true;
                }
            }

            _probeLastTargetPos = targetPos;
            _probeLastCamPos = transform.position;
            _probeFrames++;

            if (Time.unscaledTime < _probeNextLogTime) return;
            _probeNextLogTime = Time.unscaledTime + 1f;

            if (_probeFrames > 1)
            {
                Debug.Log($"[CAM-JITTER] frames={_probeFrames} follow={_probeFollowFrames} " +
                          $"targetStepMax={_probeMaxTargetStep * 1000f:F0}mm camStepMax={_probeMaxCamStep * 1000f:F0}mm " +
                          $"dist={_probeDistMin:F2}..{_probeDistMax:F2}m (spread={(_probeDistMax - _probeDistMin) * 1000f:F0}mm) " +
                          $"platStepMax={_probeMaxPlatformStep * 1000f:F0}mm dtMax={_probeMaxDt * 1000f:F0}ms hitches={_probeHitches} " +
                          $"lagSpeed={_lagSpeed:F1} colliding={_wasColliding} target={target.name}", this);
            }

            _probeFrames = 0;
        }

        private void SnapCameraToPosition()
        {
            float yr = _yaw * Mathf.Deg2Rad;
            float pr = _pitch * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(-Mathf.Sin(yr) * Mathf.Cos(pr), Mathf.Sin(pr), -Mathf.Cos(yr) * Mathf.Cos(pr));
            _lagTargetPos = target.position;
            _smoothLookPos = target.position + Vector3.up * _currentLookAtHeight;
            ResetTargetSamples(target.position);
            ResetPlatformFollow();
            transform.position = target.position + dir * _currentDistance + Vector3.up * _currentHeight;
            transform.LookAt(_smoothLookPos);
        }

        private void CreateControlHintsUI()
        {
            if (_cachedControlHintsUI != null) return;
            var existing = FindObjectsByType<ProjectC.UI.ControlHintsUI>(FindObjectsInactive.Include);
            if (existing != null && existing.Length > 0) { _cachedControlHintsUI = existing[0]; return; }

            var hud = ProjectC.UI.HUDManager.EnsureExists();
            _cachedCanvas = hud.GetOrCreateHUDCanvas();
            var (_, _, tmp) = hud.CreateHUDText("ControlHintsText", null, 14, Color.white, TextAlignmentOptions.TopLeft,
                new Vector2(20, -20), new Vector2(300, 300));
            var go = new GameObject("ControlHintsUI");
            go.transform.SetParent(_cachedCanvas.transform);
            _cachedControlHintsUI = go.AddComponent<ProjectC.UI.ControlHintsUI>();
            _cachedControlHintsUI.hintsText = tmp;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (target == null) return;
            float lh = Application.isPlaying ? _currentLookAtHeight : lookAtHeightWalk;
            float d = Application.isPlaying ? _currentDistance : distance;
            float h = Application.isPlaying ? _currentHeight : height;
            float yr = _yaw * Mathf.Deg2Rad, pr = _pitch * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(-Mathf.Sin(yr) * Mathf.Cos(pr), Mathf.Sin(pr), -Mathf.Cos(yr) * Mathf.Cos(pr));
            Vector3 origin = Application.isPlaying ? _lagTargetPos : target.position;
            Vector3 from = origin + Vector3.up * lh;
            Vector3 desired = origin + dir * d + Vector3.up * h;

            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(from, sphereCastRadius);
            Gizmos.DrawLine(from, desired);

            Gizmos.color = _wasColliding ? Color.red : Color.green;
            Gizmos.DrawWireSphere(transform.position, sphereCastRadius);

            if (Application.isPlaying && lagEnabled && !_isShip)
            {
                Gizmos.color = Color.gray;
                Gizmos.DrawWireSphere(_lagTargetPos, 0.3f);
                Gizmos.DrawLine(target.position, _lagTargetPos);
            }
        }
#endif
    }
}
