using ProjectC.Player;
using ProjectC.Ship;
using ProjectC.Ship.Network;
using UnityEngine;

namespace ProjectC.Core
{
    /// <summary>
    /// T-ALT04: локальная визуальная обратная связь пилота по высотному коридору.
    /// Живёт на камере владельца, работает после <see cref="SpringArmCamera"/> и только
    /// добавляет кадровое смещение поверх уже посчитанной базы. Ничего не читает из мира
    /// и не меняет target/distance/collision/lag пружинной камеры.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class ShipAltitudeCameraFeedback : MonoBehaviour
    {
        private const float WarningRollDegrees = 0.15f;
        private const float WarningFovMin = 0.3f;
        private const float WarningFovMax = 0.5f;
        private const float WarningPulseHz = 0.35f;

        private const float DangerLowerPositionMin = 0.03f;
        private const float DangerLowerPositionMax = 0.10f;
        private const float DangerLowerRotationMin = 0.3f;
        private const float DangerLowerRotationMax = 1.5f;
        private const float DangerLowerFovMin = 1f;
        private const float DangerLowerFovMax = 2f;
        private const float DangerLowerFrequencyMin = 7f;
        private const float DangerLowerFrequencyMax = 9f;

        private const float DangerUpperPositionMin = 0.02f;
        private const float DangerUpperPositionMax = 0.08f;
        private const float DangerUpperRotationMin = 0.5f;
        private const float DangerUpperRotationMax = 2f;
        private const float DangerUpperFovMin = -0.5f;
        private const float DangerUpperFovMax = -1.5f;
        private const float DangerUpperFrequencyMin = 10f;
        private const float DangerUpperFrequencyMax = 14f;
        private const float DangerUpperFovJitter = 0.15f;

        private const float SmoothInMin = 0.2f;
        private const float SmoothInMax = 0.4f;
        private const float PhaseWrap = 1024f;

        private NetworkPlayer _player;
        private ShipController _boundShip;
        private bool _hadShipContext;
        private Camera _camera;
        private float _baseFov = 80f;

        private bool _offsetApplied;
        private Vector3 _appliedWorldOffset;
        private Quaternion _appliedLocalRotation = Quaternion.identity;

        private float _dangerEnvelope;
        private float _severitySmoothed;
        private float _warningPhase;
        private float _phaseX;
        private float _phaseY;
        private float _phaseRoll;
        private float _phasePitch;
        private float _phaseFov;

        private enum FeedbackKind
        {
            None,
            WarningLower,
            WarningUpper,
            DangerLower,
            DangerUpper
        }

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            if (_camera != null) _baseFov = _camera.fieldOfView;
            enabled = false;
        }

        /// <summary>Вызывается NetworkPlayer.SpawnCamera после InitializeCamera().</summary>
        public void Bind(NetworkPlayer player)
        {
            if (player == null || !player.IsOwner)
            {
                Unbind();
                return;
            }

            _player = player;
            _boundShip = null;
            _hadShipContext = false;
            if (_camera == null) _camera = GetComponent<Camera>();
            if (_camera == null)
            {
                Unbind();
                return;
            }

            _baseFov = _camera.fieldOfView;
            ResetState();
            ResetNoisePhases();
            enabled = true;
        }

        private void Unbind()
        {
            ResetState();
            _player = null;
            _boundShip = null;
            _hadShipContext = false;
            enabled = false;
        }

        private void OnDisable()
        {
            ResetState();
        }

        private void OnDestroy()
        {
            ResetState();
        }

        // Undo прошлого кадра ДО SpringArmCamera.LateUpdate: пружина должна стартовать
        // с чистой базы, иначе наш offset попадёт в её SmoothPosition/коллизию.
        private void Update()
        {
            RemoveAppliedOffset();
        }

        private void LateUpdate()
        {
            if (_player == null || !_player.IsOwner)
            {
                ResetState();
                return;
            }

            if (!TryGetShipContext(out ShipController ship, out ShipTelemetryState telemetry))
            {
                if (_hadShipContext)
                {
                    _hadShipContext = false;
                    _boundShip = null;
                    ResetNoisePhases();
                }
                ResetState();
                return;
            }

            _hadShipContext = true;
            if (ship != _boundShip)
            {
                _boundShip = ship;
                ResetState();
                ResetNoisePhases();
            }

            FeedbackKind kind = ResolveFeedback(telemetry);
            if (kind == FeedbackKind.None)
            {
                ResetState();
                return;
            }

            float dt = Time.deltaTime;
            if (kind == FeedbackKind.WarningLower || kind == FeedbackKind.WarningUpper)
            {
                // Предупреждение: только очень лёгкий крен и FOV-пульс, без позиционной тряски.
                _dangerEnvelope = 0f;
                _severitySmoothed = 0f;
                ApplyWarning(dt);
                return;
            }

            ApplyDanger(kind, telemetry.altitudeSeverity * (1f / 255f), dt);
        }

        private bool TryGetShipContext(out ShipController ship, out ShipTelemetryState telemetry)
        {
            ship = null;
            telemetry = default;

            if (!_player.IsInShip) return false;
            ship = _player.CurrentShip;
            if (ship == null) return false;

            // docked/frozen/без пилота/меню — эффекты не включаем вообще.
            if (ship.IsDocked || ship.IsFrozenByNoPilot) return false;
            if (!ship.HasPilot(_player.OwnerClientId)) return false;
            if (Cursor.lockState != CursorLockMode.Locked) return false;

            telemetry = ship.TelemetryState;
            return telemetry.hasAltitudeCorridor && telemetry.lastUpdateServerTime > 0d;
        }

        private static FeedbackKind ResolveFeedback(ShipTelemetryState telemetry)
        {
            if (telemetry.altitudeStatus > (byte)AltitudeStatus.DangerUpper)
                return FeedbackKind.None;

            switch ((AltitudeStatus)telemetry.altitudeStatus)
            {
                case AltitudeStatus.WarningLower:
                    return telemetry.altitudeLowerUnlimited
                        ? FeedbackKind.None
                        : FeedbackKind.WarningLower;

                case AltitudeStatus.WarningUpper:
                    return telemetry.altitudeUpperUnlimited
                        ? FeedbackKind.None
                        : FeedbackKind.WarningUpper;

                case AltitudeStatus.DangerLower:
                    return telemetry.altitudeLowerUnlimited
                        ? FeedbackKind.None
                        : FeedbackKind.DangerLower;

                case AltitudeStatus.DangerUpper:
                    return telemetry.altitudeUpperUnlimited
                        ? FeedbackKind.None
                        : FeedbackKind.DangerUpper;

                default:
                    return FeedbackKind.None;
            }
        }

        private void ApplyWarning(float dt)
        {
            _warningPhase = WrapPhase(_warningPhase + dt * WarningPulseHz);
            float wave = Mathf.Sin(_warningPhase * Mathf.PI * 2f);

            float roll = SettingsManager.ReduceMotion ? 0f : WarningRollDegrees * wave;
            float fov = Mathf.Lerp(WarningFovMin, WarningFovMax, 0.5f + 0.5f * wave);

            ApplyCameraOffset(Vector3.zero, Quaternion.Euler(0f, 0f, roll), fov);
        }

        private void ApplyDanger(FeedbackKind kind, float severity, float dt)
        {
            bool lower = kind == FeedbackKind.DangerLower;
            float sev = Mathf.Clamp01(severity);
            float smoothTime = Mathf.Lerp(SmoothInMin, SmoothInMax, sev);
            _severitySmoothed = Mathf.MoveTowards(_severitySmoothed, sev, dt / smoothTime);
            _dangerEnvelope = Mathf.MoveTowards(_dangerEnvelope, 1f, dt / smoothTime);

            float frequency = lower
                ? Mathf.Lerp(DangerLowerFrequencyMin, DangerLowerFrequencyMax, _severitySmoothed)
                : Mathf.Lerp(DangerUpperFrequencyMin, DangerUpperFrequencyMax, _severitySmoothed);
            AdvanceNoise(dt, frequency);

            float shake = Mathf.Clamp01(SettingsManager.ShipCameraShake);
            float positionAmplitude = (lower
                ? Mathf.Lerp(DangerLowerPositionMin, DangerLowerPositionMax, _severitySmoothed)
                : Mathf.Lerp(DangerUpperPositionMin, DangerUpperPositionMax, _severitySmoothed))
                * _dangerEnvelope * shake;

            float rotationAmplitude = (lower
                ? Mathf.Lerp(DangerLowerRotationMin, DangerLowerRotationMax, _severitySmoothed)
                : Mathf.Lerp(DangerUpperRotationMin, DangerUpperRotationMax, _severitySmoothed))
                * _dangerEnvelope * shake;

            float fovBase = lower
                ? Mathf.Lerp(DangerLowerFovMin, DangerLowerFovMax, _severitySmoothed)
                : Mathf.Lerp(DangerUpperFovMin, DangerUpperFovMax, _severitySmoothed);
            float fovJitter = lower
                ? 0f
                : DangerUpperFovJitter * SignedNoise(_phaseFov, 7.31f) * _dangerEnvelope * shake;

            Vector3 offset = (transform.right * SignedNoise(_phaseX, 0.13f) +
                              transform.up * SignedNoise(_phaseY, 2.71f)) * positionAmplitude;
            float pitch = rotationAmplitude * SignedNoise(_phasePitch, 4.19f);
            float roll = rotationAmplitude * SignedNoise(_phaseRoll, 5.73f);
            float fov = fovBase * _dangerEnvelope + fovJitter;

            if (SettingsManager.ReduceMotion)
            {
                offset = Vector3.zero;
                pitch = 0f;
                roll = 0f;
                fov = fovBase * _dangerEnvelope;
            }

            ApplyCameraOffset(offset, Quaternion.Euler(pitch, 0f, roll), fov);
        }

        private void ApplyCameraOffset(Vector3 worldOffset, Quaternion localRotation, float fovOffset)
        {
            RemoveAppliedOffset();

            bool hasPosition = worldOffset.sqrMagnitude > 0.0000001f;
            bool hasRotation = localRotation != Quaternion.identity;
            bool hasFov = Mathf.Abs(fovOffset) > 0.0001f;

            if (hasPosition) transform.position += worldOffset;
            if (hasRotation) transform.rotation *= localRotation;
            if (_camera != null) _camera.fieldOfView = _baseFov + fovOffset;

            _appliedWorldOffset = worldOffset;
            _appliedLocalRotation = localRotation;
            _offsetApplied = hasPosition || hasRotation || hasFov;
        }

        private void RemoveAppliedOffset()
        {
            if (!_offsetApplied)
            {
                if (_camera != null && !Mathf.Approximately(_camera.fieldOfView, _baseFov))
                    _camera.fieldOfView = _baseFov;
                return;
            }

            transform.position -= _appliedWorldOffset;
            transform.rotation *= Quaternion.Inverse(_appliedLocalRotation);
            if (_camera != null) _camera.fieldOfView = _baseFov;

            _appliedWorldOffset = Vector3.zero;
            _appliedLocalRotation = Quaternion.identity;
            _offsetApplied = false;
        }

        private void ResetState()
        {
            RemoveAppliedOffset();
            _dangerEnvelope = 0f;
            _severitySmoothed = 0f;
            _warningPhase = 0f;
        }

        private void ResetNoisePhases()
        {
            _phaseX = 0f;
            _phaseY = 17.3f;
            _phaseRoll = 41.7f;
            _phasePitch = 73.1f;
            _phaseFov = 91.9f;
            _warningPhase = 0f;
        }

        private void AdvanceNoise(float dt, float frequency)
        {
            _phaseX = WrapPhase(_phaseX + dt * frequency * 1.00f);
            _phaseY = WrapPhase(_phaseY + dt * frequency * 1.13f);
            _phaseRoll = WrapPhase(_phaseRoll + dt * frequency * 0.87f);
            _phasePitch = WrapPhase(_phasePitch + dt * frequency * 1.07f);
            _phaseFov = WrapPhase(_phaseFov + dt * frequency * 1.19f);
        }

        private static float SignedNoise(float phase, float seed)
        {
            return Mathf.PerlinNoise(phase, seed) * 2f - 1f;
        }

        private static float WrapPhase(float phase)
        {
            return phase >= PhaseWrap ? phase - PhaseWrap : phase;
        }
    }
}
