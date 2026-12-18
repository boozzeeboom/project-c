using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Collections;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace ProjectC.World.FloatingOrigin.Network
{
    /// <summary>
    /// T-FO06CY: first concrete, user-controlled floating-origin vertical slice.
    /// It moves only the explicitly loaded WorldScene_0_0 roots and the local player when
    /// the player is not already contained by one of those roots. It never performs discovery
    /// outside the configured scene and never starts automatically.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(31000)]
    public sealed class GlobalMotionControlledRebaseSlice : MonoBehaviour
    {
        [Header("Explicit scope")]
        [SerializeField] private string _worldScenePath = "Assets/_Project/Scenes/World/WorldScene_0_0.unity";
        [SerializeField] private bool _includeAllWorldSceneRoots = true;
        [SerializeField] private Transform _additionalParticipantRoot;

        // T-VOX11: отдельная сцена шахты — её корни едут участниками транзакции (co-shift).
        // Поле отсутствует в старой сериализации Bootstrap — пустая строка => дефолт ниже.
        [SerializeField] private string _mineScenePath = "Assets/_Project/Scenes/World/MineScene_0_0.unity";
        private const string MineScenePathDefault = "Assets/_Project/Scenes/World/MineScene_0_0.unity";

        [Header("Frame policy")]
        [SerializeField] private double _initialOriginX;
        [SerializeField] private double _initialOriginY;
        [SerializeField] private double _initialOriginZ;
        [SerializeField, Min(1024f)] private float _maxLocalCoordinate = 100000f;
        [SerializeField, Min(1f)] private float _threshold = 256f;
        [SerializeField, Min(1f)] private float _quantum = 256f;

        [Header("User-controlled triggers")]
        [SerializeField] private KeyCode _successKey = KeyCode.F8;
        [SerializeField] private KeyCode _rollbackKey = KeyCode.F9;

        [Header("Automatic threshold trigger (T-FO09B)")]
        [Tooltip("T-FO09B: автосдвиг при выходе фокуса за порог. Тот же путь транзакции, что F8.")]
        [SerializeField] private bool _autoRebaseEnabled = true;
        [SerializeField, Min(1f), Tooltip("Пешком после первой центровки, вне транспорта. F8/F9 используют обычный порог.")]
        private float _walkingAutoThreshold = 1024f;
        private static bool _hasCommittedRebase;
        private static readonly ProfilerMarker AutoShiftMarker = new("FO.Rebase.Automatic");
        [SerializeField, Min(1f)] private float _autoCheckIntervalSec = 5f;
        [Tooltip("T-FO09B: пауза после Completed/Rollback. 35с > 30с кулдауна палуб (06DF).")]
        [SerializeField, Min(1f)] private float _autoCooldownSec = 35f;
        private float _lastShiftEndTime = -1000f;
        private float _nextAutoCheckTime;

        private readonly List<SceneParticipant> _participants = new List<SceneParticipant>();
        private readonly HashSet<Transform> _participantRoots = new();
        private static readonly ProfilerMarker BuildParticipantsMarker = new("FO.Rebase.BuildParticipants");
        private static readonly ProfilerMarker NetworkTeleportMarker = new("FO.Rebase.PublishNetworkTeleport");
        private static readonly ProfilerMarker CarryMarker = new("FO.Rebase.ShiftCarryCaches");
        private static readonly ProfilerMarker ParticlesMarker = new("FO.Rebase.ClearParticles");
        private LocalCoordinateFrame _frame;
        private ulong _frameGeneration;
        private bool _initialized;
        private bool _transactionActive;
        private bool _rollbackNextValidation;
        private CharacterController _frozenController;
        private bool _controllerWasEnabled;
        // T-FO06DB: корень игрока активной транзакции — для сдвига deathY при rollback.
        private Transform _rollbackPlayerRoot;
        // T-FO06DC: прямой сдвиг deathY был применён (только success-путь).
        // Без флага F9-поток сдвигал deathY назад, хотя вперёд его не двигали.
        private bool _respawnShiftApplied;
        // T-FO06DD: прямой сдвиг камеры был применён (только success-путь).
        // Тот же флаг-паттерн, что и для deathY: rollback сдвигает назад только при флаге.
        private bool _cameraShiftApplied;
        // T-FO09O: блок локального состояния (carry/NPC/storms/wind/corridors/
        // respawn-points) был применён в success-пути. Rollback при
        // apply/rebuild/validate-refused (сдвиги НЕ выполнялись) обязан его
        // пропустить — иначе -T отравляет кэши, ассеты и клиентов без +T.
        private bool _localStateShifted;

        // T-FO-PERSIST01: суммарный сдвиг мира, записанный в сейв (ShipPositions.json).
        // Свежий старт грузит мир в исходном origin — restore вычитает кумулятив.
        // Статика живёт сессию; свежий старт = нули = исходный origin. Консистентно.
        // T-FO-RESET: НО статика переживает rehost в том же процессе (editor Play
        // без reload domain, host→menu→host): мир грузится свежий (origin-0),
        // а кумулятив остаётся от прошлой сессии. Сейв тегируется надутым rb,
        // restore сдвигает на надутый live — ошибка компаундится каждый рехост
        // (~40-80км за цикл, "теряется всё вообще"). Сбрасывать ОБЯЗАТЕЛЬНО
        // в PrepareForServerStart (ShipPositionServer) до любых restore/save.
        public static Vector3 CumulativeRebaseOffset { get; private set; }
        public static int CumulativeRebaseFrame { get; private set; }

        /// <summary>
        /// T-FO-RESET: сброс кумулятива под свежий мир (origin-0). Вызывать только
        /// на старте server-сессии (PrepareForServerStart), никогда mid-session.
        /// </summary>
        public static void ResetCumulativeRebase()
        {
            CumulativeRebaseOffset = Vector3.zero;
            CumulativeRebaseFrame = 0;
            _hasCommittedRebase = false;
        }

        // T-FO06DH: именованный канал сдвига для второго клиента.
        private const string RebaseShiftMessageName = "FO06_REBASE_SHIFT";

        /// <summary>
        /// T-FO06DH: payload broadcast сдвига. Сериализация только через
        /// проверенные overloads NGO (BufferSerializer.SerializeValue для float,
        /// WriteValueSafe/ReadValueSafe для INetworkSerializable).
        /// </summary>
        private struct RebaseShiftMessage : INetworkSerializable
        {
            public float Dx;
            public float Dy;
            public float Dz;
            public ulong FrameGeneration;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Dx);
                serializer.SerializeValue(ref Dy);
                serializer.SerializeValue(ref Dz);
                serializer.SerializeValue(ref FrameGeneration);
            }
        }

        public LocalCoordinateFrame CurrentFrame => _frame;
        public ulong FrameGeneration => _frameGeneration;
        public bool IsTransactionActive => _transactionActive;
        public int RegisteredParticipantCount => _participants.Count;

        private void Awake()
        {
            _frame = new LocalCoordinateFrame(
                new GlobalPosition(_initialOriginX, _initialOriginY, _initialOriginZ),
                _maxLocalCoordinate);
            _frameGeneration = 1;
            _initialized = true;
            GlobalMotionRuntimeEvidenceProbe.RecordEvent(
                "runtimeRebase", "FrameInitialized",
                "origin=" + _frame.Origin + ";maxLocal=" + _frame.MaxLocalCoordinate.ToString("R", CultureInfo.InvariantCulture));
        }

        private void Update()
        {
            if (!Application.isPlaying || !_initialized || _transactionActive)
                return;

            TryRegisterShiftHandler();

            if (IsKeyPressed(_successKey))
                RequestControlledRebase(false);
            else if (IsKeyPressed(_rollbackKey))
                RequestControlledRebase(true);
            else
                TryAutoRebase();
        }

        /// <summary>
        /// T-FO09B: авто-проверка порога. Только сервер; кулдаун после сдвигов;
        /// готовность плана проверяет тот же TryCreate (гистерезис бесплатен).
        /// Маркер Requested несёт reason=auto_threshold.
        /// </summary>
        private void TryAutoRebase()
        {
            if (!_autoRebaseEnabled || Time.unscaledTime < _nextAutoCheckTime) return;
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer) return;
            // T-FO09J: слот проверки не расходуется до появления игрока.
            if (!TryResolveLocalPlayer(out Transform playerRoot, out _)) return;
            _nextAutoCheckTime = Time.unscaledTime + _autoCheckIntervalSec;
            if (Time.unscaledTime - _lastShiftEndTime < _autoCooldownSec) return;
            // T-FO09H-fix: вне фрейма обычный TryCreate молчит — recover даёт шанс.
            Vector3 focus = playerRoot.position;
            float threshold = _threshold;
            if (_hasCommittedRebase && playerRoot.TryGetComponent<ProjectC.Player.NetworkPlayer>(out var player)
                && !player.IsInShip && !player.DiagnosticOnPlatform)
                threshold = Mathf.Clamp(_walkingAutoThreshold, _threshold, _frame.MaxLocalCoordinate);
            bool shouldShift = _frame.ContainsLocal(focus)
                ? OriginRebasePlan.TryCreate(_frame, focus, threshold, _quantum, out _)
                : OriginRebasePlan.TryCreateRecover(_frame, focus, _threshold, _quantum, out _);
            if (shouldShift)
                using (AutoShiftMarker.Auto()) RequestControlledRebase(false, "auto_threshold");
        }

        // T-FO06DH: приём серверного broadcast сдвига (Host + второй клиент).
        // OnEnable может сработать до появления Singleton — Update добирает регистрацию.
        private bool _shiftHandlerRegistered;

        private void OnEnable()
        {
            TryRegisterShiftHandler();
        }

        private void OnDisable()
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (_shiftHandlerRegistered && manager != null && manager.CustomMessagingManager != null)
                manager.CustomMessagingManager.UnregisterNamedMessageHandler(RebaseShiftMessageName);
            _shiftHandlerRegistered = false;
        }

        private void TryRegisterShiftHandler()
        {
            if (_shiftHandlerRegistered) return;
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || manager.CustomMessagingManager == null) return;
            manager.CustomMessagingManager.RegisterNamedMessageHandler(RebaseShiftMessageName, OnRebaseShiftMessage);
            _shiftHandlerRegistered = true;
        }

        private static bool IsKeyPressed(KeyCode key)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return false;

            switch (key)
            {
                case KeyCode.F8:
                    return keyboard.f8Key.wasPressedThisFrame;
                case KeyCode.F9:
                    return keyboard.f9Key.wasPressedThisFrame;
                default:
                    return false;
            }
        }

        [ContextMenu("Request Controlled Rebase")]
        public void RequestControlledRebase()
        {
            RequestControlledRebase(false);
        }

        [ContextMenu("Request Controlled Rebase With Rollback")]
        public void RequestControlledRebaseWithRollback()
        {
            RequestControlledRebase(true);
        }

        public void RequestControlledRebase(bool forceValidationFailure, string reason = "user_controlled")
        {
            if (_transactionActive)
            {
                Debug.LogWarning("[T-FO06CY] Rebase request rejected: transaction already active.", this);
                return;
            }

            // T-FO06DH: транзакция — серверная. Клиент, нажавший F8, отклоняется:
            // локальный apply без authority рассинхронизировал бы сцену.
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer)
            {
                Reject("rebase_requires_server");
                return;
            }

            _transactionActive = true;
            _rollbackNextValidation = forceValidationFailure;
            _rollbackPlayerRoot = null;
            _respawnShiftApplied = false;
            _cameraShiftApplied = false;
            _localStateShifted = false;
            try
            {
                ExecuteTransaction(reason);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "Faulted", exception.GetType().Name);
            }
            finally
            {
                _rollbackNextValidation = false;
                _transactionActive = false;
                _rollbackPlayerRoot = null;
            }
        }

        /// <summary>
        /// T-PERF25: повторный «фокус внутри фрейма» больше не пишет Warning каждый раз
        /// (в захвате 19-38-45 таких было 4 из 4 — один и тот же штатный случай).
        /// </summary>
        private bool _inFrameRejectLogged;

        // T-VOX11: корни mine-сцены — участники транзакции (co-shift), игрок+шахта едут вместе.
        // Гард T-VOX10c снят; провайдер нужен только для fail-closed ветки «занята, но сцена не загружена».
        public static Func<bool> MineOccupiedProbe;

        private void ExecuteTransaction(string reason)
        {
            if (!TryResolveLocalPlayer(out Transform playerRoot, out string playerError))
            {
                Reject("local_player_unavailable:" + playerError);
                return;
            }
            _rollbackPlayerRoot = playerRoot;

            Vector3 localFocus = playerRoot.position;
            bool recovered = false;
            if (!OriginRebasePlan.TryCreate(_frame, localFocus, _threshold, _quantum, out OriginRebasePlan plan))
            {
                // T-FO09H-fix: фокус вне фрейма — обычный план невозможен, но
                // молчать нельзя (CanSimulate=false навсегда). Recover — ТОЛЬКО
                // вне ContainsLocal; внутри фрейма в пределах порога — честный отказ.
                if (_frame.ContainsLocal(localFocus))
                {
                    // T-PERF25: фокус внутри фрейма — штатный отказ «сдвигать нечего» (T-FO09H-fix),
                    // план не нужен и мир остаётся как есть. В evidence пишем всегда, в консоль — один раз
                    // за сессию: после T-FO09H-fix2 это больше не признак сломанного FO.
                    GlobalMotionRuntimeEvidenceProbe.RecordEvent(
                        "runtimeRebase", "Rejected", "no_rebase_plan:localFocus=" + localFocus);
                    if (!_inFrameRejectLogged)
                    {
                        _inFrameRejectLogged = true;
                        Debug.LogWarning(
                            "[T-FO06CY] Controlled rebase rejected: no_rebase_plan:localFocus=" + localFocus +
                            " (фокус внутри фрейма — сдвигать нечего; повторы только в evidence)", this);
                    }
                    return;
                }
                if (!ProjectC.World.FloatingOrigin.OriginRebasePlan.TryCreateRecover(_frame, localFocus, _threshold, _quantum, out plan))
                {
                    Reject("no_rebase_plan:localFocus=" + localFocus);
                    return;
                }
                recovered = true;
            }

            if (!TryBuildParticipants(playerRoot, NetworkManager.Singleton, out GlobalMotionRebaseParticipantSet participantSet, out string participantError))
            {
                Reject("participant_scope_refused:" + participantError);
                return;
            }

            var request = GlobalMotionRebaseRequest.Create(
                checked(_frameGeneration + 1),
                plan,
                participantSet.Count,
                BuildParticipantDigest());

            GlobalMotionRuntimeEvidenceProbe.RecordEvent(
                "runtimeRebase", "Requested",
                "transaction=" + request.TransactionId.ToString("N") + ";frame=" + request.FrameGeneration +
                ";reason=" + reason + (recovered ? ";recovered=true" : "") + ";focus=" + localFocus + ";translation=" + plan.LocalTranslation);

            var coordinator = new GlobalMotionRebaseCoordinator(new FreezeGate(this, playerRoot));
            if (!coordinator.TryPrepare(request, participantSet, out string error))
            {
                Reject("prepare_refused:" + error);
                return;
            }
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "FramePrepared", "participants=" + participantSet.Count);

            if (!ApplyParticipants(request, out error))
            {
                Rollback(coordinator, request, "apply_refused:" + error);
                return;
            }
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "Applied", "translation=" + plan.LocalTranslation);

            Physics.SyncTransforms();
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "PhysicsSynchronized", "scene=" + _worldScenePath);

            if (!RebuildParticipants(request, out error))
            {
                Rollback(coordinator, request, "rebuild_refused:" + error);
                return;
            }
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "Rebuilt", "participants=" + _participants.Count);

            if (!ValidateParticipants(request, out error))
            {
                Rollback(coordinator, request, "validate_refused:" + error);
                return;
            }
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "Validated", "localFocusAfter=" + playerRoot.position);

            // T-FO06DA: сброс интерполяции stock NetworkTransform после сдвига мира.
            PublishNetworkTeleport();

            // T-FO06DB: увести deathY вместе с миром, иначе легитимная земля
            // окажется ниже порога и игрок будет ретелепортироваться каждые 0.5с.
            ShiftPlayerFrameReferences(playerRoot, plan.LocalTranslation);
            _respawnShiftApplied = true;

            // T-FO06DD: увести камеру вместе с миром через dormant API.
            if (ShiftCameraHistory(plan.LocalTranslation))
                _cameraShiftApplied = true;

            // T-FO06DF: сбросить кулдаун пере-регистрации палуб — иначе повторный
            // сдвиг в пределах 30с дрейф-детектор проглотит и палубы останутся на stale-навмеше.
            NotifyDeckRebase();

            // T-FO07C: погасить висящие world-space частицы.
            ClearShiftedParticles();

            // T-FO07E: сдвинуть кэши carry пикапов/NPC (до кадров LateUpdate/FixedUpdate).
            ShiftCarryCaches(plan.LocalTranslation);

            // T-FO09L: сдвинуть AABB сплайн-зон ветра (иначе предфильтр калит).
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "WindShifted",
                "zones=" + ShiftWindZones(plan.LocalTranslation));
            // WORLD-MAP-TRACKS: сдвинуть журнал карты (треки + метки) вместе с миром.
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "ChartTracksShifted",
                "entries=" + ShiftChartJournal(plan.LocalTranslation));
            // T-NS-WF03: сдвинуть мировые Nav-кэши NPC-кораблей (CruiseTargetPos и др.).
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "NpcShipNavShifted",
                "ships=" + ShiftNpcShipNav(plan.LocalTranslation));
            // T-NS-WF10: сдвинуть позиции слотов теснин (иначе мьютекс врёт после F8).
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "TrafficSlotsShifted",
                "slots=" + ShiftTrafficSlots(plan.LocalTranslation));
            // T-FO-SAVE-GUARD-FIX: сдвинуть кэш «последней хорошей» точки игрока.
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "PlayerSaveCacheShifted",
                "points=" + ShiftPlayerSaveCaches(plan.LocalTranslation));
            // T-FO09O: блок локального состояния применён полностью — rollback
            // вправе вернуть его назад. До этой точки отказ = сдвигов не было.
            _localStateShifted = true;

            _frame = plan.After;
            _frameGeneration = request.FrameGeneration;
            // T-FO-PERSIST01: транзакция завершена — сдвиг входит в кумулятив сейва.
            // T-FO09K: симметричное вычитание — в Rollback при revertLocalState.
            CumulativeRebaseOffset += plan.LocalTranslation;
            CumulativeRebaseFrame = (int)_frameGeneration;
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "StormShifted",
                "cells=" + ShiftStormCells(plan.LocalTranslation));
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "VeilShifted",
                "layers=" + RefreshVeilPlane());
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "WaterShifted",
                "planes=" + RefreshWaterPlane());
            GlobalMotionRuntimeEvidenceProbe.RecordEvent(
                "runtimeRebase", "Published",
                "origin=" + _frame.Origin + ";localFocusAfter=" + playerRoot.position);

            if (!coordinator.TryCommit(out error))
            {
                Rollback(coordinator, request, "commit_refused:" + error);
                return;
            }

            GlobalMotionRuntimeEvidenceProbe.RecordEvent(
                "runtimeRebase", "Completed",
                "transaction=" + request.TransactionId.ToString("N") + ";frame=" + _frameGeneration +
                ";origin=" + _frame.Origin);
            _hasCommittedRebase = true;
            Debug.Log("[T-FO06CY] Controlled rebase completed: translation=" + plan.LocalTranslation + ";origin=" + _frame.Origin + ";reason=" + reason, this);
            // T-FO09B: точка кулдауна автотриггера (второй конец — конец Rollback).
            _lastShiftEndTime = Time.unscaledTime;
            // T-FO06DH: уведомить второго клиента о сдвиге (только success-путь).
            BroadcastRebaseShift(NetworkManager.Singleton, plan.LocalTranslation, request.FrameGeneration);
            // T-FO07B: drain акторов → сдвиг фреймов → перепривязка (best-effort).
            RebindActorsAcrossFrameShift(plan.LocalTranslation);
        }

        private bool ApplyParticipants(GlobalMotionRebaseRequest request, out string error)
        {
            error = null;
            for (int i = 0; i < _participants.Count; i++)
            {
                if (!_participants[i].TryApply(request, out error))
                    return false;
            }

            if (_rollbackNextValidation)
            {
                error = "forced_user_validation_failure";
                return false;
            }
            return true;
        }

        private bool RebuildParticipants(GlobalMotionRebaseRequest request, out string error)
        {
            error = null;
            for (int i = 0; i < _participants.Count; i++)
            {
                if (!_participants[i].TryRebuild(request, out error))
                    return false;
            }
            return true;
        }

        private bool ValidateParticipants(GlobalMotionRebaseRequest request, out string error)
        {
            error = null;
            for (int i = 0; i < _participants.Count; i++)
            {
                if (!_participants[i].TryValidate(request, out error))
                    return false;
            }
            return true;
        }

        private void Rollback(GlobalMotionRebaseCoordinator coordinator, GlobalMotionRebaseRequest request, string reason)
        {
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "RollbackRequested", reason);
            bool restored = coordinator.TryAbort(out string error);
            Physics.SyncTransforms();
            // T-FO-PERSIST01-note: кумулятив сейва трогает только Completed.
            // Любой Rollback означает, что Completed этой транзакции не было:
            // мир возвращён в пре-транзакционное состояние, которое кумулятив
            // уже отражает через ранние Completed. Вычитать нечего (F9 net zero,
            // apply/commit_refused — симметрично).
            // T-FO06DA: тот же сброс интерполяции после возврата позиций.
            PublishNetworkTeleport();
            // T-FO06DB: вернуть deathY назад вместе с миром.
            // T-FO06DC: только если прямой сдвиг был применён — в F9-потоке
            // success-путь не выполняется, без флага deathY уходил бы в +2560.
            if (_respawnShiftApplied)
            {
                ShiftPlayerFrameReferences(_rollbackPlayerRoot, -request.Plan.LocalTranslation);
                _respawnShiftApplied = false;
            }
            // T-FO06DD: вернуть камеру назад только если прямой сдвиг был применён.
            if (_cameraShiftApplied)
            {
                ShiftCameraHistory(-request.Plan.LocalTranslation);
                _cameraShiftApplied = false;
            }
            // T-FO06DF: тот же сброс кулдауна после возврата позиций.
            NotifyDeckRebase();
            // T-FO07C: тот же clear после возврата.
            ClearShiftedParticles();
            // T-FO09O: -T блок — только если success-путь сдвиги применил.
            // Иначе откат apply/rebuild/validate-refused отравил бы кэши,
            // шторма, ветер, fallback-точки и клиентов без +T.
            // Флаги respawn/camera выше — более тонкие, остаются как есть.
            bool revertLocalState = restored && _localStateShifted;
            if (revertLocalState)
            {
                // T-FO07E: вернуть кэши carry назад вместе с миром.
                ShiftCarryCaches(-request.Plan.LocalTranslation);
                // T-FO09L: вернуть AABB зон назад.
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "WindShifted",
                    "zones=" + ShiftWindZones(-request.Plan.LocalTranslation));
                // WORLD-MAP-TRACKS: вернуть журнал карты назад.
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "ChartTracksShifted",
                    "entries=" + ShiftChartJournal(-request.Plan.LocalTranslation));
                // T-NS-WF03: вернуть Nav-кэши NPC-кораблей назад.
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "NpcShipNavShifted",
                    "ships=" + ShiftNpcShipNav(-request.Plan.LocalTranslation));
                // T-NS-WF10: вернуть позиции слотов теснин назад.
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "TrafficSlotsShifted",
                    "slots=" + ShiftTrafficSlots(-request.Plan.LocalTranslation));
                // T-FO-SAVE-GUARD-FIX: вернуть кэш «последней хорошей» точки назад.
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "PlayerSaveCacheShifted",
                    "points=" + ShiftPlayerSaveCaches(-request.Plan.LocalTranslation));
                _localStateShifted = false;
            }
            else
            {
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "LocalRevertSkipped",
                    "restored=" + restored + ";shifted=" + _localStateShifted);
            }
            // T-FO08D: откат тоже рассылать клиентам (-T). Клиентский handler уже
            // применил +T к пикапам/штормам/частицам; без обратного сообщения они
            // навсегда в сдвинутом состоянии (сервер net zero, клиенты нет).
            // Сервер свои broadcast игнорирует (OnRebaseShiftMessage: IsServer →
            // return), двойного применения на хосте нет. Best-effort.
            if (revertLocalState)
            {
                // T-FO09K: откат возвращает и книги. TryAbort вернул контент,
                // но _frame/cumulative оставались "сдвинутыми": каждый F9 растил
                // кумулятив сейва фантомом → спавн в пустоте через сессии
                // (ф8_34: global 80035 против города 40000). Дизайн PERSIST01
                // требовал -= T, реализация отсутствовала.
                // _frameGeneration монотонна (lineage 07B), откатываем origin.
                // T-FO09O: только при revertLocalState — без success-сдвигов
                // вычитать нечего (иначе фантом в обратную сторону).
                _frame = request.Plan.Before;
                CumulativeRebaseOffset -= request.Plan.LocalTranslation;
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "StormShifted",
                    "cells=" + ShiftStormCells(-request.Plan.LocalTranslation));
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "VeilShifted",
                    "layers=" + RefreshVeilPlane());
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "WaterShifted",
                    "planes=" + RefreshWaterPlane());
                BroadcastRebaseShift(NetworkManager.Singleton, -request.Plan.LocalTranslation, request.FrameGeneration);
            }
            GlobalMotionRuntimeEvidenceProbe.RecordEvent(
                "runtimeRebase",
                restored ? "RollbackCompleted" : "RollbackFaulted",
                "reason=" + reason + ";error=" + (error ?? "none"));
            // T-FO09B: откат тоже закрывает окно кулдауна автотриггера.
            _lastShiftEndTime = Time.unscaledTime;
            Debug.LogWarning("[T-FO06CY] Controlled rebase rolled back: " + reason + ";restore=" + restored, this);
        }

        /// <summary>
        /// T-FO06DA: сброс интерполяции stock NetworkTransform после сдвига/возврата мира.
        /// Значения не меняются — только флаг телепорта, иначе клиенты интерполируют
        /// сдвиг в десятки километров как обычное движение. Best-effort: ошибки и
        /// отсутствие authority уходят в счётчики evidence, транзакцию не валят.
        /// Поток пилота (GlobalMotionReplicator, global-координаты) инвариантен к сдвигу.
        /// </summary>
        private void PublishNetworkTeleport()
        {
            using var sample = NetworkTeleportMarker.Auto();
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer)
            {
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "NetworkPublished", "skipped:no_server_authority");
                return;
            }
            int teleported = 0, skipped = 0, errors = 0;
            // T-PERF70: Resources.FindObjectsOfTypeAll<NetworkTransform>() обходил все
            // загруженные объекты проекта (~18 мс на rebase). NetworkTransform — на спавн-
            // объектах NGO, берём их через SpawnManager.SpawnedObjects; на случай отсутствия
            // SpawnManager оставлен fallback по активной сцене.
            var seen = new HashSet<NetworkTransform>();
            var spawned = manager.SpawnManager != null ? manager.SpawnManager.SpawnedObjects : null;
            if (spawned != null)
            {
                foreach (var kv in spawned)
                {
                    var netObj = kv.Value;
                    if (netObj == null) continue;
                    var transforms = netObj.GetComponentsInChildren<NetworkTransform>(true);
                    for (int i = 0; i < transforms.Length; i++)
                    {
                        var nt = transforms[i];
                        if (nt == null || !seen.Add(nt)) continue;
                        PublishNetworkTeleportOne(nt, ref teleported, ref skipped, ref errors);
                    }
                }
            }
            else
            {
                var all = FindObjectsByType<NetworkTransform>(FindObjectsInactive.Exclude);
                for (int i = 0; i < all.Length; i++)
                    PublishNetworkTeleportOne(all[i], ref teleported, ref skipped, ref errors);
            }
            GlobalMotionRuntimeEvidenceProbe.RecordEvent(
                "runtimeRebase", "NetworkPublished",
                "teleported=" + teleported + ";skipped=" + skipped + ";errors=" + errors);
        }

        private void PublishNetworkTeleportOne(NetworkTransform nt, ref int teleported, ref int skipped, ref int errors)
        {
            if (nt == null || !IsActiveParticipantComponent(nt)) return;
            if (!nt.IsSpawned) { skipped++; return; }
            try
            {
                if (!nt.CanCommitToTransform) { skipped++; return; }
                Transform target = nt.transform;
                nt.Teleport(target.position, target.rotation, target.localScale);
                teleported++;
            }
            catch (Exception) { errors++; }
        }

        /// <summary>
        /// T-FO06DB: сдвиг абсолютного порога падения игрока вместе с миром.
        /// T-FO06DG: плюс сдвиг кэша платформы (иначе флинг на translation
        /// первым кадром на палубе). No-op при отсутствии компонентов.
        /// </summary>
        private void ShiftPlayerFrameReferences(Transform playerRoot, Vector3 translation)
        {
            if (playerRoot == null) return;
            var tracker = playerRoot.GetComponent<ProjectC.Player.PlayerRespawnTracker>();
            if (tracker != null) tracker.ApplyRebaseTranslation(translation);
            var player = playerRoot.GetComponent<ProjectC.Player.NetworkPlayer>();
            if (player != null) player.ApplyRebaseTranslation(translation);
            GlobalMotionRuntimeEvidenceProbe.RecordEvent(
                "runtimeRebase", "RespawnShifted",
                "dy=" + translation.y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// T-FO06DD: сдвиг истории камеры (позиция + lag + точка коллизии) вместе с миром
        /// через dormant API SpringArmCamera. Без этого камера в anti-pop окне
        /// (столкновение в момент F8) возвращается к досдвиговой collisionPos —
        /// визуальный поп на десятки километров. Best-effort: неуспех — в маркер,
        /// транзакцию не валит (камера догоняет через snap).
        /// </summary>
        private bool ShiftCameraHistory(Vector3 translation)
        {
            ProjectC.Core.SpringArmCamera camera = FindAnyObjectByType<ProjectC.Core.SpringArmCamera>();
            if (camera == null)
            {
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "CameraShifted", "ok=False;error=camera_not_found");
                return false;
            }
            if (!camera.TryApplyGlobalMotionCameraTranslation(translation, out string error))
            {
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "CameraShifted", "ok=False;error=" + error);
                return false;
            }
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "CameraShifted", "ok=True");
            return true;
        }

        /// <summary>
        /// T-FO06DF: уведомление палуб о мировом сдвиге (сброс 30с кулдауна).
        /// Саму пере-регистрацию выполняет штатный дрейф-детектор в LateUpdate
        /// (Unregister + очередь 1/кадр). Здесь только гарантия, что сдвиг
        /// не будет проглочен кулдауном. Без флага: идемпотентно и безопасно
        /// в обоих путях (успех/rollback).
        /// </summary>

        /// <summary>
        /// T-FO06DH: приём серверного сдвига вторым клиентом. Сервер входящее
        /// игнорирует (применил синхронно). Клиент сдвигает ТОЛЬКО локальное
        /// состояние: камеру и deathY/платформу локального игрока. Телепорт NT,
        /// палубы и позиции игроков — серверные, клиент их не трогает.
        /// Флаги транзакции не затрагиваются (своей транзакции у клиента нет).
        /// </summary>
        private void OnRebaseShiftMessage(ulong senderClientId, FastBufferReader reader)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || manager.IsServer) return;
            try
            {
                reader.ReadValueSafe(out RebaseShiftMessage message);
                var translation = new Vector3(message.Dx, message.Dy, message.Dz);
                if (!GlobalPosition.IsFiniteValue(translation.x) ||
                    !GlobalPosition.IsFiniteValue(translation.y) ||
                    !GlobalPosition.IsFiniteValue(translation.z))
                {
                    GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "ClientShiftApplied", "ok=False;error=translation_not_finite");
                    return;
                }
                // T-FO09T: клиентские authored→runtime пересчёты используют тот же
                // кумулятив, что и сервер. Обновить ДО сдвига локальных участников,
                // чтобы их немедленный re-push в шейдер увидел новый runtime-origin.
                CumulativeRebaseOffset += translation;
                CumulativeRebaseFrame = (int)message.FrameGeneration;
                ShiftCameraHistory(translation);
                if (TryResolveLocalPlayer(out Transform playerRoot, out _))
                    ShiftPlayerFrameReferences(playerRoot, translation);
                // T-FO07C: у клиента нет списка участников — clear всех активных систем сцены.
                int cleared = 0;
                ParticleSystem[] clientSystems = FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < clientSystems.Length; i++)
                {
                    if (clientSystems[i] == null) continue;
                    try { clientSystems[i].Clear(); cleared++; }
                    catch (Exception) { }
                }
                // T-FO09O: сервер гасит и шлейфы (09B-батч) — клиент зеркалит,
                // иначе stale-точки висят после сдвига.
                TrailRenderer[] clientTrails = FindObjectsByType<TrailRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < clientTrails.Length; i++)
                {
                    if (clientTrails[i] == null) continue;
                    try { clientTrails[i].Clear(); cleared++; }
                    catch (Exception) { }
                }
                LineRenderer[] clientLines = FindObjectsByType<LineRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < clientLines.Length; i++)
                {
                    if (clientLines[i] == null) continue;
                    try { clientLines[i].positionCount = 0; cleared++; }
                    catch (Exception) { }
                }
                // T-FO07E: carry пикапов считается локально на каждом пире (L3) —
                // сдвинуть кэши; NPC-carry серверный, клиент его не трогает.
                int clientPickups = 0;
                ProjectC.Core.PickupDeckRide[] clientRides = FindObjectsByType<ProjectC.Core.PickupDeckRide>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < clientRides.Length; i++)
                {
                    if (clientRides[i] == null) continue;
                    // T-ITEM-VIS02: рантайм-дропы (корень сцены, без родителя) никто
                    // не двигает родителем — сдвигаем их transform; authored-pickup'ы
                    // под WorldScene-рутами едут вместе с рутом, им только кэши.
                    bool moveTransform = clientRides[i].transform.parent == null;
                    try { clientRides[i].ApplyRebaseTranslation(translation, moveTransform); clientPickups++; }
                    catch (Exception) { }
                }
                GlobalMotionRuntimeEvidenceProbe.RecordEvent(
                    "runtimeRebase", "ClientShiftApplied",
                    "ok=True;frame=" + message.FrameGeneration + ";from=" + senderClientId + ";particles=" + cleared + ";pickups=" + clientPickups + ";storms=" + ShiftStormCells(translation) + ";veil=" + RefreshVeilPlane() + ";water=" + RefreshWaterPlane() + ";journal=" + ShiftChartJournal(translation));
            }
            catch (Exception e)
            {
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "ClientShiftApplied", "ok=False;error=" + e.GetType().Name);
            }
        }

        /// <summary>
        /// T-FO06DH: broadcast сдвига всем клиентам после Completed.
        /// T-FO08D: откат тоже рассылается (с -T) — иначе клиентский handler
        /// навсегда остаётся в +T (пикапы/штормы), пока сервер net zero.
        /// Сервер свои сообщения игнорирует, двойного применения нет.
        /// </summary>
        private void BroadcastRebaseShift(NetworkManager manager, Vector3 translation, ulong frameGeneration)
        {
            if (manager == null || manager.CustomMessagingManager == null)
            {
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "BroadcastShifted", "sent=False;error=no_messaging_manager");
                return;
            }
            try
            {
                var message = new RebaseShiftMessage
                {
                    Dx = translation.x,
                    Dy = translation.y,
                    Dz = translation.z,
                    FrameGeneration = frameGeneration
                };
                using (var writer = new FastBufferWriter(32, Allocator.Temp))
                {
                    writer.WriteValueSafe(message);
                    manager.CustomMessagingManager.SendNamedMessageToAll(RebaseShiftMessageName, writer);
                }
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "BroadcastShifted", "sent=True;frame=" + frameGeneration);
            }
            catch (Exception e)
            {
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "BroadcastShifted", "sent=False;error=" + e.GetType().Name);
            }
        }

        /// <summary>
        /// T-FO07A: сдвиг origin зарегистрированных фреймов вслед за контентом.
        /// Инвариант global: newOrigin = oldOrigin.Translated(-translation).
        /// Порядок на фрейм: сначала реестр, затем definition в bootstrap
        /// (иначе EnsureFrames уронит сессию). Живой bound актор даёт честный отказ
        /// frame_has_bound_actors; T-FO07B сначала делает drain через
        /// RebindActorsAcrossFrameShift, затем вызывает этот метод.
        /// Best-effort, результат каждого фрейма в маркере.
        /// </summary>

        /// <summary>
        /// T-FO07B: drain → shift → rebind живых акторов-игроков через сдвиг фрейма.
        /// Порядок: отвязка всех адаптеров → ShiftWorldFrameOrigins (теперь без
        /// bound — проходит) → привязка каждого назад + рестарт потока с той же
        /// global (newOrigin + local_new = old global, захват заранее не нужен).
        /// Ошибка актора — best-effort в маркер, остальных не блокирует.
        /// </summary>
        private void RebindActorsAcrossFrameShift(Vector3 translation)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer)
            {
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "ActorRebind", "skipped:no_server_authority");
                return;
            }
            GlobalMotionWorld world = GetComponent<GlobalMotionWorld>();
            if (world == null)
            {
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "ActorRebind", "skipped:no_world");
                return;
            }
            var drained = new System.Collections.Generic.List<DrainedActor>();
            foreach (var clientEntry in manager.ConnectedClients)
            {
                NetworkClient client = clientEntry.Value;
                if (client == null || client.PlayerObject == null) continue;
                var adapter = client.PlayerObject.GetComponent<GlobalMotionPoseAdapter>();
                if (adapter == null || adapter.World != world) continue;
                int frameId = adapter.Frame != null ? adapter.Frame.Id : 0;
                if (frameId <= 0) continue;
                try
                {
                    adapter.Unbind();
                    drained.Add(new DrainedActor(adapter, frameId));
                    GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "ActorDrained",
                        "object=" + adapter.name + ";frame=" + frameId);
                }
                catch (Exception e)
                {
                    GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "ActorDrained",
                        "object=" + adapter.name + ";ok=False:" + e.GetType().Name);
                }
            }

            ShiftWorldFrameOrigins(translation);

            foreach (var record in drained)
            {
                if (record.Adapter == null) continue;
                try
                {
                    if (!record.Adapter.Bind(world, record.FrameId))
                    {
                        GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "ActorRebound",
                            "object=" + record.Adapter.name + ";ok=False:bind_refused");
                        continue;
                    }
                    if (!record.Adapter.TryCaptureWorld(out GlobalPosition truth, out Quaternion rotation, out Vector3 scale))
                    {
                        GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "ActorRebound",
                            "object=" + record.Adapter.name + ";ok=False:capture_refused");
                        continue;
                    }
                    if (!world.StartWorldStream(record.Adapter, GlobalMotionAuthority.Owner, truth, rotation, scale, null))
                    {
                        GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "ActorRebound",
                            "object=" + record.Adapter.name + ";ok=False:stream_refused;status=" + record.Adapter.Status);
                        continue;
                    }
                    record.Adapter.PrepareBaseline();
                    GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "ActorRebound",
                        "object=" + record.Adapter.name + ";ok=True;placed=" + record.Adapter.IsBaselinePlaced);
                }
                catch (Exception e)
                {
                    GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "ActorRebound",
                        "object=" + (record.Adapter != null ? record.Adapter.name : "<null>") + ";ok=False:" + e.GetType().Name);
                }
            }
        }

        private sealed class DrainedActor
        {
            public readonly GlobalMotionPoseAdapter Adapter;
            public readonly int FrameId;
            public DrainedActor(GlobalMotionPoseAdapter adapter, int frameId) { Adapter = adapter; FrameId = frameId; }
        }

        private void ShiftWorldFrameOrigins(Vector3 translation)
        {
            GlobalMotionWorld world = GetComponent<GlobalMotionWorld>();
            GlobalMotionPlayerBootstrap bootstrap = GetComponent<GlobalMotionPlayerBootstrap>();
            if (world == null || bootstrap == null)
            {
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "WorldFrameShifted", "skipped:no_frame_pipeline");
                return;
            }
            var negated = new Vector3(-translation.x, -translation.y, -translation.z);
            foreach (int id in world.RegisteredFrameIds())
            {
                if (!world.TryGetFrame(id, out var frame))
                {
                    GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "WorldFrameShifted", "id=" + id + ";ok=False:frame_not_current");
                    continue;
                }
                GlobalPosition newOrigin = frame.Coordinates.Origin.Translated(negated);
                if (!world.TryShiftFrameOrigin(id, newOrigin, out string error))
                {
                    GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "WorldFrameShifted", "id=" + id + ";ok=False:" + error);
                    continue;
                }
                if (!world.TryGetFrame(id, out var shifted) ||
                    !bootstrap.TryUpdateFrameDefinition(id, shifted.Coordinates, out error))
                {
                    GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "WorldFrameShifted", "id=" + id + ";ok=False:" + error);
                    continue;
                }
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "WorldFrameShifted", "id=" + id + ";ok=True");
            }
        }

        /// <summary>
        /// T-FO07C: clear world-space частиц после сдвига/возврата мира.
        /// Эмиттеры едут с корнями, но просимулированные world-частицы остаются
        /// в старых координатах (молнии veil/storm висят в десятках км до смерти).
        /// Best-effort, число в маркере. Локальные системы Clear переживают незаметно.
        /// </summary>

        /// <summary>
        /// T-FO07E: сдвиг кэшей platform-carry пикапов и NPC вместе с миром.
        /// Без этого первый кадр после F8 прибавляет stale-дельту ≈ translation
        /// (двойной сдвиг): pickup улетает с палубы, NPC fallback-carry — тоже.
        /// Вызывать синхронно в транзакции (до LateUpdate/FixedUpdate кадров).
        /// Best-effort, счётчики в маркере.
        /// </summary>

        /// <summary>
        /// T-FO07F: сдвиг штормовых ячеек (чистые мировые данные + шейдер).
        /// Директор — синглтон, работает на всех пирах: сервер сдвигает в транзакции,
        /// клиент — в broadcast-handler. Best-effort, число в маркере.
        /// </summary>
        private int ShiftStormCells(Vector3 translation)
        {
            var director = ProjectC.World.Clouds.StormCellDirector.Instance;
            if (director == null) return 0;
            try { return director.ApplyRebaseTranslation(translation); }
            catch (Exception) { return 0; }
        }

        /// <summary>
        /// T-FO09L: сдвиг кэшей WindManager (world-AABB сплайн-зон) вместе с миром.
        /// Синглтон в BootstrapScene — вне участников, резолв напрямую.
        /// Best-effort, число в маркере. Вызывать вне циклов (один раз на путь).
        /// </summary>
        private int ShiftWindZones(Vector3 translation)
        {
            var manager = ProjectC.Core.WindManager.Instance;
            if (manager == null) return 0;
            try { return manager.ApplyRebaseTranslation(translation); }
            catch (Exception) { return 0; }
        }

        /// <summary>
        /// T-FO09P/09W: обновить высоту Veil после публикации нового cumulative offset.
        /// </summary>
        private int RefreshVeilPlane()
        {
            var veil = ProjectC.World.Clouds.VeilRaymarchMeshController.Instance;
            if (veil == null) return 0;
            try { return veil.RefreshRuntimeHeight(); }
            catch (Exception) { return 0; }
        }

        /// <summary>T-WATER03: обновить высоту плоскости моря после публикации кумулятива.</summary>
        private int RefreshWaterPlane()
        {
            var water = ProjectC.World.Water.GlobalWaterSurfaceController.Instance;
            if (water == null) return 0;
            try { return water.RefreshRuntimeHeight(); }
            catch (Exception) { return 0; }
        }

        /// <summary>
        /// T-NS-WF03: сдвиг мировых Nav-кэшей NPC-кораблей вместе с миром
        /// (CruiseTargetPos, _avoidFromPos, _wallEntryY, LiftStartY).
        /// Состояние WallFollow (сторона/таймеры) — не мировые данные, хука не требует.
        /// Контроллеры scene-placed (едут с корнями), резолв — один FindObjectsByType
        /// на путь (урок T-FO09G-fix). Клиентам не рассылается: NavTick server-only,
        /// на клиентах контроллер выключен. Best-effort, число в маркере.
        /// </summary>
        private int ShiftNpcShipNav(Vector3 translation)
        {
            int shifted = 0;
            var ships = UnityEngine.Object.FindObjectsByType<ProjectC.PeacefulShip.Stations.NpcShipController>(
                UnityEngine.FindObjectsSortMode.None);
            for (int i = 0; i < ships.Length; i++)
            {
                if (ships[i] == null) continue;
                try { shifted += ships[i].ApplyRebaseTranslation(translation); }
                catch (Exception) { }
            }
            return shifted;
        }

        /// <summary>
        /// T-NS-WF10: сдвиг позиций wall-слотов TrafficManager вместе с миром.
        /// Синглтон в BootstrapScene — резолв напрямую. Best-effort.
        /// </summary>
        private int ShiftTrafficSlots(Vector3 translation)
        {
            var tm = ProjectC.PeacefulShip.Network.NpcShipTrafficManager.Instance;
            if (tm == null) return 0;
            try { return tm.ApplyRebaseTranslation(translation); }
            catch (Exception) { return 0; }
        }

        /// <summary>
        /// T-FO-SAVE-GUARD-FIX: сдвиг кэша «последней хорошей» позиции игрока вместе с миром.
        /// PlayerPositionServer живёт в DontDestroyOnLoad (вне участников), резолв по синглтону.
        /// Без этого вертикальный ребейс выглядит как падение на 768–2560 м и в сейв
        /// уезжает ДОсдвиговая точка с новым rbx → следующий старт — спавн в воздухе
        /// над городом и падение в пустоту, лечится только кнопкой спасения.
        /// Best-effort, число точек в маркере.
        /// </summary>
        private int ShiftPlayerSaveCaches(Vector3 translation)
        {
            var server = ProjectC.Core.ShipPosition.PlayerPositionServer.Instance;
            if (server == null) return 0;
            try { return server.ApplyRebaseTranslation(translation); }
            catch (Exception) { return 0; }
        }

        /// <summary>
        /// WORLD-MAP-TRACKS: сдвиг журнала карты вместе с миром (треки + метки).
        /// Синглтоны (DontDestroyOnLoad, создаются ChartWindow) — резолв напрямую.
        /// Best-effort, число в маркере. Вызывать на всех путях (success/rollback/broadcast).
        /// </summary>
        private int ShiftChartJournal(Vector3 translation)
        {
            int shifted = 0;
            var recorder = ProjectC.World.ChartTrackRecorder.Instance;
            if (recorder != null)
            {
                try { shifted += recorder.ApplyRebaseTranslation(translation); }
                catch (Exception) { }
            }
            var marks = ProjectC.World.ChartMarkManager.Instance;
            if (marks != null)
            {
                try { shifted += marks.ApplyRebaseTranslation(translation); }
                catch (Exception) { }
            }
            // T-QKN01: дома на карте (ApplyRebaseTranslation существовал, но никем не вызывался —
            // после ребайза в той же сессии точки домов уезжали); клиентский ChartWindow singleton.
            var houses = ProjectC.World.HouseDiscovery.Instance;
            if (houses != null)
            {
                try { shifted += houses.ApplyRebaseTranslation(translation); }
                catch (Exception) { }
            }
            var chartWindow = ProjectC.UI.Chart.ChartWindow.Instance;
            if (chartWindow != null)
            {
                try { shifted += chartWindow.ApplyRebaseTranslation(translation); }
                catch (Exception) { }
            }
            return shifted;
        }

        private void ShiftCarryCaches(Vector3 translation)
        {
            using var sample = CarryMarker.Auto();
            int pickups = 0, npcs = 0;
            // T-PERF70: оба Resources.FindObjectsOfTypeAll сканировали все загруженные
            // объекты проекта (~55 мс на rebase). Нужны только активные объекты сцены:
            // один FindObjectsByType(Exclude) для PickupDeckRide (участники + рантайм-дропы
            // вне корней) и один для NpcBrain.
            var sceneRides = FindObjectsByType<ProjectC.Core.PickupDeckRide>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < sceneRides.Length; i++)
            {
                var ride = sceneRides[i];
                if (ride == null) continue;
                if (IsActiveParticipantComponent(ride))
                {
                    try { ride.ApplyRebaseTranslation(translation); pickups++; }
                    catch (Exception) { }
                }
                else if (!IsContainedByRegisteredRoot(ride.transform))
                {
                    // T-ITEM-VIS02: рантайм-дропы (InventoryServer.Instantiate в корень сцены)
                    // не покрыты участниками — сдвигаем transform вместе с кэшами.
                    try { ride.ApplyRebaseTranslation(translation, true); pickups++; }
                    catch (Exception) { }
                }
            }
            var sceneBrains = FindObjectsByType<ProjectC.AI.NpcBrain>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < sceneBrains.Length; i++)
            {
                var brain = sceneBrains[i];
                if (!IsActiveParticipantComponent(brain)) continue;
                try { brain.ApplyRebaseTranslation(translation); npcs++; }
                catch (Exception) { }
            }
            // T-FO09G-fix: RespawnManager сдвигается ОДИН раз на вызов, ВНЕ цикла
            // по участникам. Внутри цикла FindObjectsByType находил тот же
            // manager на каждой итерации — fallback уезжал на N×translation
            // (ф8_26: 58×, точка (-2276453,-145947,-2276285)).
            // manager лежит в BootstrapScene, обход поддеревьев WorldScene-корней
            // его не покрывает, поэтому резолв по всей сцене здесь, один раз.
            int respawnShifted = 0;
            ProjectC.World.RespawnManager[] allRespawns = UnityEngine.Object.FindObjectsByType<ProjectC.World.RespawnManager>(UnityEngine.FindObjectsSortMode.None);
            for (int j = 0; j < allRespawns.Length; j++)
            {
                if (allRespawns[j] == null) continue;
                try { allRespawns[j].ApplyRebaseTranslation(translation); respawnShifted++; }
                catch (Exception) { }
            }
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "RespawnPointsShifted", "managers=" + respawnShifted);
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "CarryCachesShifted",
                "pickups=" + pickups + ";npcs=" + npcs);
        }

        private void ClearShiftedParticles()
        {
            using var sample = ParticlesMarker.Auto();
            int cleared = 0;
            // T-PERF70: активные сцены вместо Resources.FindObjectsOfTypeAll (тот же паттерн,
            // что и ShiftCarryCaches): сканы ограничены загруженными сценами.
            var systems = FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude);
            for (int i = 0; i < systems.Length; i++)
            {
                var system = systems[i];
                if (!IsActiveParticipantComponent(system)) continue;
                try { system.Clear(); cleared++; }
                catch (Exception) { }
            }
            var trails = FindObjectsByType<TrailRenderer>(FindObjectsInactive.Exclude);
            for (int i = 0; i < trails.Length; i++)
            {
                var trail = trails[i];
                if (!IsActiveParticipantComponent(trail)) continue;
                try { trail.Clear(); cleared++; }
                catch (Exception) { }
            }
            var lines = FindObjectsByType<LineRenderer>(FindObjectsInactive.Exclude);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (!IsActiveParticipantComponent(line)) continue;
                try { line.positionCount = 0; cleared++; }
                catch (Exception) { }
            }
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "ParticlesCleared", "n=" + cleared);
        }

        private void NotifyDeckRebase()
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer)
            {
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "DecksNotified", "skipped:no_server_authority");
                return;
            }
            int notified = ProjectC.Ship.ShipDeckNav.NotifyWorldRebased();
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "DecksNotified", "decks=" + notified);
        }

        private bool TryBuildParticipants(
            Transform playerRoot,
            NetworkManager manager,
            out GlobalMotionRebaseParticipantSet participantSet,
            out string error)
        {
            using var sample = BuildParticipantsMarker.Auto();
            participantSet = new GlobalMotionRebaseParticipantSet();
            error = null;
            _participants.Clear();
            _participantRoots.Clear();

            UnityEngine.SceneManagement.Scene worldScene = SceneManager.GetSceneByPath(_worldScenePath);
            if (!worldScene.IsValid() || !worldScene.isLoaded)
            {
                error = "world_scene_not_loaded:" + _worldScenePath;
                return false;
            }

            if (_includeAllWorldSceneRoots)
            {
                GameObject[] roots = worldScene.GetRootGameObjects();
                Array.Sort(roots, CompareNames);
                var skippedInactive = new List<string>();
                for (int i = 0; i < roots.Length; i++)
                {
                    if (roots[i] == null || roots[i].transform == null)
                        continue;
                    // T-FO06CZ: coordinator admission requires every participant to be current
                    // (activeInHierarchy). Inactive executor-managed roots (e.g. disabled
                    // SPAWN_TEST cult) are not rebase participants; including them fails
                    // preparation with stale_participant and blocks F8/F9 entirely.
                    if (!roots[i].activeInHierarchy)
                    {
                        skippedInactive.Add(roots[i].name);
                        continue;
                    }
                    // T-VOX10i (аудит дублей): индекс в ID — прецедент T-FO09O (NPC_RUNTIME).
                    // В сцене есть два authored-корня с одним именем (обе пустые оболочки
                    // NgoMetricsCollector (Admin), каталогизированы ≤2026-12-13) — name-only ID
                    // валил КАЖДУЮ транзакцию (авторебейз каждые 5 с, мир не мог ребейзиться вообще).
                    if (!AddParticipant("WORLD_SCENE_ROOT/" + i + "/" + roots[i].name, roots[i].transform, GlobalMotionRebaseParticipantKind.CityStatic, participantSet, out error))
                        return false;
                }
                if (skippedInactive.Count > 0)
                    Debug.Log("[T-FO06CZ] Inactive scene roots excluded from rebase scope: " + string.Join(", ", skippedInactive), this);
            }

            // T-VOX11 (co-shift): корни загруженной сцены шахты — участники наравне с мировыми.
            // Сцена не загружена: пропуск допустим только если шахта никем не занята —
            // занятость определяет внешний вотчер портала по позициям реплик (MineOccupiedProbe, только для этого фолбэка).
            {
                string minePath = string.IsNullOrEmpty(_mineScenePath) ? MineScenePathDefault : _mineScenePath;
                UnityEngine.SceneManagement.Scene mineScene = SceneManager.GetSceneByPath(minePath);
                if (mineScene.IsValid() && mineScene.isLoaded)
                {
                    GameObject[] mineRoots = mineScene.GetRootGameObjects();
                    Array.Sort(mineRoots, CompareNames);
                    var skippedMineInactive = new List<string>();
                    for (int i = 0; i < mineRoots.Length; i++)
                    {
                        if (mineRoots[i] == null || mineRoots[i].transform == null)
                            continue;
                        if (!mineRoots[i].activeInHierarchy)
                        {
                            skippedMineInactive.Add(mineRoots[i].name);
                            continue;
                        }

                        if (!AddParticipant("MINE_SCENE_ROOT/" + i + "/" + mineRoots[i].name, mineRoots[i].transform, GlobalMotionRebaseParticipantKind.CityStatic, participantSet, out error))
                            return false;
                    }

                    if (skippedMineInactive.Count > 0)
                        Debug.Log("[T-VOX11] Inactive mine roots excluded from rebase scope: " + string.Join(", ", skippedMineInactive), this);
                }
                else if (MineOccupiedProbe != null && MineOccupiedProbe())
                {
                    error = "mine_scene_not_loaded_while_occupied";
                    return false;
                }
            }

            if (playerRoot != null && !IsContainedByRegisteredRoot(playerRoot))
            {
                if (!AddParticipant("PLAYER_FRAME/LOCAL", playerRoot, GlobalMotionRebaseParticipantKind.PlayerFrame, participantSet, out error))
                    return false;
            }

            // T-FO06DH: остальные подключённые игроки — иначе сервер оставит
            // их PlayerObject в старых координатах, пока мир уехал.
            if (manager != null)
            {
                foreach (var clientEntry in manager.ConnectedClients)
                {
                    NetworkClient remoteClient = clientEntry.Value;
                    if (remoteClient == null || remoteClient.PlayerObject == null) continue;
                    Transform remoteRoot = remoteClient.PlayerObject.transform;
                    if (remoteRoot == null || remoteRoot == playerRoot || IsContainedByRegisteredRoot(remoteRoot)) continue;
                    if (!AddParticipant("PLAYER_FRAME/REMOTE_" + clientEntry.Key, remoteRoot,
                            GlobalMotionRebaseParticipantKind.PlayerFrame, participantSet, out error))
                        return false;
                }
            }

            // T-FO08B: рантайм-NPC, которых NpcSpawner инстанцирует в активную
            // сцену (BootstrapScene, не под корни WorldScene) и которые не покрыты
            // зарегистрированными корнями (палубные едут с кораблём и отсекаются
            // IsContainedByRegisteredRoot). Без этого тела остаются в старых
            // координатах, пока мир и навмеш уехали, — гуляющие по городу NPC
            // «пропадают». Едут штатным путём (position + NetworkTeleport).
            int runtimeNpcIndex = 0;
            foreach (var runtimeBrain in UnityEngine.Object.FindObjectsByType<ProjectC.AI.NpcBrain>(UnityEngine.FindObjectsSortMode.None))
            {
                if (runtimeBrain == null || runtimeBrain.transform == null) continue;
                Transform npcTransform = runtimeBrain.transform;
                if (IsContainedByRegisteredRoot(npcTransform)) continue;
                // T-FO09O: суффикс-индекс — спавнерные клоны делят имена
                // ("Citizen(Clone)" × N); дубли ID валят всю транзакцию
                // (duplicate_participant_id), падая на подготовке.
                // (GetInstanceID deprecated CS0619 — индекса вызова достаточно.)
                if (!AddParticipant("NPC_RUNTIME/" + (runtimeNpcIndex++) + "/" + npcTransform.name, npcTransform,
                        GlobalMotionRebaseParticipantKind.NetworkGameplayRoot, participantSet, out error))
                    return false;
            }

            if (_additionalParticipantRoot != null && !IsContainedByRegisteredRoot(_additionalParticipantRoot))
            {
                if (!AddParticipant("EXPLICIT_ADDITIONAL/" + _additionalParticipantRoot.name, _additionalParticipantRoot,
                        GlobalMotionRebaseParticipantKind.WorldAnchor, participantSet, out error))
                    return false;
            }

            if (_participants.Count == 0)
            {
                error = "participant_scope_empty";
                return false;
            }

            return true;
        }

        private bool AddParticipant(
            string id,
            Transform target,
            GlobalMotionRebaseParticipantKind kind,
            GlobalMotionRebaseParticipantSet set,
            out string error)
        {
            error = null;
            var participant = new SceneParticipant(id, kind, target);
            if (!set.TryAdd(participant, out error))
                return false;
            _participants.Add(participant);
            _participantRoots.Add(target);
            return true;
        }

        private bool IsActiveParticipantComponent(Component component) => component != null
            && component.gameObject.activeInHierarchy && IsContainedByRegisteredRoot(component.transform);

        private bool IsContainedByRegisteredRoot(Transform candidate)
        {
            for (Transform ancestor = candidate; ancestor != null; ancestor = ancestor.parent)
                if (_participantRoots.Contains(ancestor)) return true;
            return false;
        }

        private bool TryResolveLocalPlayer(out Transform playerRoot, out string error)
        {
            playerRoot = null;
            error = null;
            NetworkManager manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsListening)
            {
                error = "network_manager_not_listening";
                return false;
            }
            if (!manager.ConnectedClients.TryGetValue(manager.LocalClientId, out NetworkClient client) || client.PlayerObject == null)
            {
                error = "local_player_object_missing";
                return false;
            }
            playerRoot = client.PlayerObject.transform;
            return true;
        }

        private string BuildParticipantDigest()
        {
            var builder = new System.Text.StringBuilder();
            for (int i = 0; i < _participants.Count; i++)
            {
                if (i > 0) builder.Append('|');
                builder.Append(_participants[i].ParticipantId);
            }
            return builder.ToString();
        }

        private void Reject(string reason)
        {
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "Rejected", reason);
            Debug.LogWarning("[T-FO06CY] Controlled rebase rejected: " + reason, this);
        }

        private void FreezeController(Transform playerRoot)
        {
            _frozenController = playerRoot != null ? playerRoot.GetComponent<CharacterController>() : null;
            _controllerWasEnabled = _frozenController != null && _frozenController.enabled;
            if (_controllerWasEnabled) _frozenController.enabled = false;
        }

        private void ReleaseController()
        {
            if (_frozenController != null) _frozenController.enabled = _controllerWasEnabled;
            _frozenController = null;
            _controllerWasEnabled = false;
        }

        private static int CompareNames(GameObject left, GameObject right)
        {
            return string.CompareOrdinal(left != null ? left.name : string.Empty, right != null ? right.name : string.Empty);
        }

        private sealed class FreezeGate : IGlobalMotionRebaseGate
        {
            private readonly GlobalMotionControlledRebaseSlice _owner;
            private readonly Transform _playerRoot;

            public FreezeGate(GlobalMotionControlledRebaseSlice owner, Transform playerRoot)
            {
                _owner = owner;
                _playerRoot = playerRoot;
            }

            public bool TryFreeze(GlobalMotionRebaseRequest request, out string error)
            {
                error = null;
                _owner.FreezeController(_playerRoot);
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "Frozen", "controllerDisabled=" + (_owner._frozenController != null));
                return true;
            }

            public bool TryRelease(GlobalMotionRebaseRequest request, out string error)
            {
                error = null;
                _owner.ReleaseController();
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("runtimeRebase", "Released", null);
                return true;
            }
        }

        private sealed class SceneParticipant : IGlobalMotionRebaseParticipant
        {
            private Snapshot _snapshot;
            private bool _captured;

            public string ParticipantId { get; }
            public GlobalMotionRebaseParticipantKind Kind { get; }
            public Transform Target { get; }
            public bool IsCurrent => Target != null && Target.gameObject.activeInHierarchy;

            public SceneParticipant(string participantId, GlobalMotionRebaseParticipantKind kind, Transform target)
            {
                ParticipantId = participantId;
                Kind = kind;
                Target = target;
            }

            public bool TryPreflight(GlobalMotionRebaseRequest request, out string error)
            {
                error = null;
                if (!request.IsValid) { error = "request_invalid"; return false; }
                if (!IsCurrent) { error = "target_missing_or_inactive"; return false; }
                if (Target.lossyScale == Vector3.zero) { error = "target_scale_invalid"; return false; }
                return true;
            }

            public bool TryCapture(GlobalMotionRebaseRequest request, out IGlobalMotionRebaseSnapshot snapshot, out string error)
            {
                snapshot = null;
                error = null;
                if (!TryPreflight(request, out error)) return false;
                _snapshot = new Snapshot(ParticipantId, Target.position, Target.rotation, Target.localScale);
                _captured = true;
                snapshot = _snapshot;
                return true;
            }

            public bool TryApply(GlobalMotionRebaseRequest request, out string error)
            {
                error = null;
                if (!_captured || !TryPreflight(request, out error)) return false;
                Target.position += request.Plan.LocalTranslation;
                return IsFinite(Target.position) && IsFinite(Target.rotation) && IsFinite(Target.localScale);
            }

            public bool TryRebuild(GlobalMotionRebaseRequest request, out string error)
            {
                error = null;
                if (!_captured || !TryPreflight(request, out error)) return false;
                return true;
            }

            public bool TryValidate(GlobalMotionRebaseRequest request, out string error)
            {
                error = null;
                if (!_captured || !TryPreflight(request, out error)) return false;
                return IsFinite(Target.position) && IsFinite(Target.rotation) && IsFinite(Target.localScale);
            }

            public bool TryRestore(GlobalMotionRebaseRequest request, IGlobalMotionRebaseSnapshot snapshot, out string error)
            {
                error = null;
                if (!(snapshot is Snapshot typed) || !string.Equals(typed.ParticipantId, ParticipantId, StringComparison.Ordinal))
                {
                    error = "snapshot_identity_mismatch";
                    return false;
                }
                if (!IsCurrent) { error = "target_missing_or_inactive"; return false; }
                Target.SetPositionAndRotation(typed.Position, typed.Rotation);
                if (!Target.localScale.Equals(typed.LocalScale)) Target.localScale = typed.LocalScale;
                _captured = false;
                return true;
            }

            private static bool IsFinite(Vector3 value) =>
                GlobalPosition.IsFiniteValue(value.x) && GlobalPosition.IsFiniteValue(value.y) && GlobalPosition.IsFiniteValue(value.z);

            private static bool IsFinite(Quaternion value) =>
                GlobalPosition.IsFiniteValue(value.x) && GlobalPosition.IsFiniteValue(value.y) &&
                GlobalPosition.IsFiniteValue(value.z) && GlobalPosition.IsFiniteValue(value.w);

            private sealed class Snapshot : IGlobalMotionRebaseSnapshot
            {
                public string ParticipantId { get; }
                public Vector3 Position { get; }
                public Quaternion Rotation { get; }
                public Vector3 LocalScale { get; }

                public Snapshot(string participantId, Vector3 position, Quaternion rotation, Vector3 localScale)
                {
                    ParticipantId = participantId;
                    Position = position;
                    Rotation = rotation;
                    LocalScale = localScale;
                }
            }
        }
    }
}
