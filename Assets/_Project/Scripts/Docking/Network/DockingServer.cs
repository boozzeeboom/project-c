// T-DOCK-01: DockingServer — server hub для подсистемы стыковочных портов.
// NetworkBehaviour singleton, scene-placed в BootstrapScene. Auto-spawn через ScenePlacedObjectSpawner.
// Паттерн: см. Assets/_Project/Quests/Network/QuestServer.cs (rate limit, OnNetworkSpawn, RPCs).
//
// Q3 (принято 2026-06-19): Сервер — SOT. Клиент не хранит занятость, получает push по RPC.
// Q7 (принято 2026-06-19): RequestConfirmAssignmentRpc — двусторонняя связь обязательна.
// Q8 (2026-06-19): RequestTakeoffRpc ТОЛЬКО для отстыковки из Docked. Вылет из OuterCommZone
//      через запрос разрешения — это отдельная подсистема Departure (T-DEPART-*), не docking.

using System.Collections.Generic;
using ProjectC.Docking.Core;     // DockingWorld
using ProjectC.Docking.Dto;      // DTO + DockingStatus
using ProjectC.Docking.Network;  // DockStationController, DockingZoneRegistry
using ProjectC.Player;            // ShipController, NetworkPlayer
using Unity.Netcode;
using UnityEngine;

namespace ProjectC.Docking.Network
{
    [RequireComponent(typeof(NetworkObject))]
    public class DockingServer : NetworkBehaviour
    {
        public static DockingServer Instance { get; private set; }

        [Header("Rate Limiting")]
        [Tooltip("Макс операций в минуту на клиента (0 = без лимита).")]
        [SerializeField, Min(0)] private int maxOpsPerMinute = 30;

        [Header("Debug")]
        [SerializeField] private bool debugMode = true;

        // Per-client rate limiting (copy-paste из QuestServer:54-55)
        private readonly Dictionary<ulong, List<float>> _opTimestamps = new Dictionary<ulong, List<float>>();

        // ============================================================
        // LIFECYCLE
        // ============================================================

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (Instance == null) Instance = this;
            else if (Instance != this)
            {
                Debug.LogWarning("[DockingServer] Second instance detected, ignoring", this);
                return;
            }

            if (!IsServer)
            {
                enabled = false;
                return;
            }

            // Init server state machine
            DockingWorld.CreateAndInitialize();

            // T-DOCKPAD02: истечение pending/окна — уведомляем клиента Cancelled, иначе
            // UI висел в «ждём подтверждения» при мёртвом назначении.
            if (DockingWorld.Instance != null)
            {
                DockingWorld.Instance.OnAssignmentExpired += OnWorldAssignmentExpired;
                // T-DOCKPAD03: платформа доехала в парк — завершаем отложенную отстыковку.
                DockingWorld.Instance.OnPlatformParked += OnWorldPlatformParked;
            }

            // Cleanup on disconnect
            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;
            }

            if (debugMode)
            {
                Debug.Log($"[DockingServer] OnNetworkSpawn — IsServer=true, maxOps/min={maxOpsPerMinute}");
            }
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            if (IsServer)
            {
                if (NetworkManager.Singleton != null)
                {
                    NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
                }
                // T-DOCKPAD02: отписка до Shutdown (мир уничтожается целиком).
                if (DockingWorld.Instance != null)
                {
                    DockingWorld.Instance.OnAssignmentExpired -= OnWorldAssignmentExpired;
                    DockingWorld.Instance.OnPlatformParked -= OnWorldPlatformParked;
                }
                DockingWorld.Shutdown();
            }
            if (Instance == this) Instance = null;
        }

        private void OnClientDisconnected(ulong clientId)
        {
            if (DockingWorld.Instance != null)
            {
                // ReleaseAssignment чистит и pending, и confirmed
                DockingWorld.Instance.ReleaseAssignment(clientId, 0);
            }
        }

        // T-DOCKPAD02: истечение окна/pending в DockingWorld → Cancelled конкретному клиенту.
        // NPC-id (сентинл-бит) клиентами не являются — их FSM сам увидит отсутствие assignment.
        private void OnWorldAssignmentExpired(ulong clientId, string stationId, string padId)
        {
            if (clientId > 0x7FFF_FFFF_FFFF_FFFFUL) return;
            if (!IsSpawned) return;
            var status = new DockingStatusDto
            {
                status = DockingStatus.Cancelled,
                stationId = stationId ?? "",
                padId = padId ?? "",
                timestamp = Time.time
            };
            SendDockingStatusTargetRpc(clientId, status, ForClient(clientId));
            if (debugMode) Debug.Log($"[DockingServer] Assignment expired → Cancelled sent to client {clientId} pad={padId}");
        }

        // T-DOCKPAD03: платформа уехала в парк после запроса отстыковки — ТОЛЬКО ТЕПЕРЬ
        // освобождаем SOT и снимаем kinematic (решение пользователя: сначала платформа, потом борт).
        // NPC (сентинл-id) сюда не попадает: их Release/ExitDocked делает FSM своим путём.
        private void OnWorldPlatformParked(ulong clientId, string stationId, string padId, ulong shipNetId)
        {
            if (clientId > 0x7FFF_FFFF_FFFF_FFFFUL) return;
            if (!IsSpawned || DockingWorld.Instance == null) return;

            var assignment = DockingWorld.Instance.GetAssignment(clientId, shipNetId);
            if (!assignment.HasValue) return; // уже освобождено другим путём (recall/abort) — не дублируем

            DockingWorld.Instance.ReleaseAssignment(clientId, shipNetId);
            var ship = FindNetworkObject(shipNetId)?.GetComponent<ShipController>();
            if (ship != null) ship.ExitDocked();
            SendTakeoffApprovedTargetRpc(clientId, shipNetId, ForClient(clientId));
            if (debugMode) Debug.Log($"[DockingServer] Platform parked → takeoff approved client={clientId} pad={padId}");
        }

        // T-DOCKPAD02 (P1-14): сервер доверял любому shipNetId — чужой клиент мог
        // запросить посадку/отстыковку чужого корабля. Проверяем владельца.
        private static bool IsShipOwnedBy(ShipController ship, ulong clientId)
        {
            return ship != null && ship.NetworkObject != null && ship.NetworkObject.OwnerClientId == clientId;
        }

        // ============================================================
        // RATE LIMITING (copy-paste из QuestServer:464-481)
        // ============================================================

        private bool CheckRateLimit(ulong clientId)
        {
            if (maxOpsPerMinute <= 0) return true;
            if (!_opTimestamps.TryGetValue(clientId, out var timestamps))
            {
                timestamps = new List<float>();
                _opTimestamps[clientId] = timestamps;
            }
            timestamps.RemoveAll(t => Time.unscaledTime - t > 60f);
            if (timestamps.Count >= maxOpsPerMinute)
            {
                if (debugMode) Debug.LogWarning($"[DockingServer] Rate limit hit for client {clientId}");
                return false;
            }
            timestamps.Add(Time.unscaledTime);
            return true;
        }

        // ============================================================
        // CLIENT → SERVER RPCs
        // ============================================================

        /// <summary>
        /// Q7: пилот нажал "Запросить посадку". Сервер назначает pad, шлёт
        /// DockingAssignmentDto (через TargetRpc). Клиент должен подтвердить
        /// (RequestConfirmAssignmentRpc) перед тем как pad будет заблокирован.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestDockingRpc(string stationId, ulong shipNetworkObjectId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;

            // FIX T-DOCK-RPC: Pre-build RpcParams for all TargetRpc calls below —
            // NGO 2.x SpecifiedInParams требует явного TargetClientId в RpcParams
            // (вызов изнутри RPC-обработчика не наследует rpcParams автоматически).
            RpcParams targetRpcParams = ForClient(clientId);

            if (debugMode) Debug.Log($"[DockingServer] RequestDockingRpc client={clientId} station={stationId} ship={shipNetworkObjectId}");

            if (!CheckRateLimit(clientId))
            {
                SendDockingAssignmentTargetRpc(clientId, MakeFail("RATE_LIMITED", shipNetworkObjectId), targetRpcParams);
                return;
            }
            if (DockingWorld.Instance == null)
            {
                Debug.LogError("[DockingServer] DockingWorld.Instance is null");
                return;
            }

            var station = DockingZoneRegistry.GetStation(stationId);
            if (station == null)
            {
                if (debugMode) Debug.LogWarning($"[DockingServer] station not found: {stationId}");
                SendDockingAssignmentTargetRpc(clientId, MakeFail("STATION_NOT_FOUND", shipNetworkObjectId), targetRpcParams);
                return;
            }

            var ship = FindNetworkObject(shipNetworkObjectId)?.GetComponent<ShipController>();
            if (ship == null || !ship.IsSpawned)
            {
                if (debugMode) Debug.LogWarning($"[DockingServer] ship not found: {shipNetworkObjectId}");
                SendDockingAssignmentTargetRpc(clientId, MakeFail("SHIP_NOT_FOUND", shipNetworkObjectId), targetRpcParams);
                return;
            }

            // T-DOCKPAD02: чужой корабль запрашивать нельзя (UI уже умеет NOT_YOUR_SHIP).
            if (!IsShipOwnedBy(ship, clientId))
            {
                if (debugMode) Debug.LogWarning($"[DockingServer] RequestDocking rejected: ship {shipNetworkObjectId} not owned by client {clientId}");
                SendDockingAssignmentTargetRpc(clientId, MakeFail("NOT_YOUR_SHIP", shipNetworkObjectId), targetRpcParams);
                return;
            }

            // T-DOCKPAD02 (Repark/двойной клик): предыдущее назначение/pending этого клиента
            // освобождаем ДО нового AssignPad — иначе орфаны в SOT (P0-3, второй слой защиты:
            // RegisterPendingAssignment также чистит свои словари).
            DockingWorld.Instance.ReleaseAssignment(clientId, shipNetworkObjectId);
            DockingWorld.Instance.CancelPendingAssignment(clientId, shipNetworkObjectId);

            // Назначить pad
            var assignment = DockingWorld.Instance.AssignPad(station, ship, ship.ShipFlightClass);
            if (assignment.success)
            {
                // T-SOC-50: «Приоритет стыковки» — диспетчер даёт больше времени на посадку.
                float windowMult = ProjectC.Skills.SocialSkillService.GetProfile(clientId).DockWindowMult;
                if (windowMult > 1f)
                    assignment.landingWindowSeconds *= windowMult;

                // Q7: НЕ занимаем pad сразу. Регистрируем как pending — клиент
                // должен подтвердить за 30 сек.
                DockingWorld.Instance.RegisterPendingAssignment(clientId, shipNetworkObjectId, assignment);
                if (debugMode) Debug.Log($"[DockingServer] Assigned pending: pad={assignment.padId} client={clientId}");
            }
            else
            {
                if (debugMode) Debug.LogWarning($"[DockingServer] AssignPad failed: {assignment.failReason}");
            }
            SendDockingAssignmentTargetRpc(clientId, assignment, targetRpcParams);
        }

        /// <summary>
        /// Q7: игрок подтверждает назначение (Хорошо) или отказывается (Отбой).
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestConfirmAssignmentRpc(ulong shipNetworkObjectId, bool accept, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            RpcParams targetRpcParams = ForClient(clientId);

            if (debugMode) Debug.Log($"[DockingServer] RequestConfirmAssignmentRpc client={clientId} ship={shipNetworkObjectId} accept={accept}");

            if (!CheckRateLimit(clientId)) return;
            if (DockingWorld.Instance == null) return;

            if (accept)
            {
                DockingWorld.Instance.ConfirmAssignment(clientId, shipNetworkObjectId);
                var assignment = DockingWorld.Instance.GetAssignment(clientId, shipNetworkObjectId);
                if (assignment.HasValue)
                {
                    var status = new DockingStatusDto
                    {
                        status = DockingStatus.Assigned,
                        stationId = assignment.Value.stationId,
                        padId = assignment.Value.padId,
                        timestamp = Time.time
                    };
                    if (debugMode) Debug.Log($"[DockingServer] Confirmed: pad={status.padId} client={clientId}");
                    SendDockingStatusTargetRpc(clientId, status, targetRpcParams);
                }
                else
                {
                    // T-DOCKPAD02: Confirm отклонён (expired/гонка) — клиент обязан узнать,
                    // иначе UI останется в AwaitingConfirmation навсегда.
                    var status = new DockingStatusDto
                    {
                        status = DockingStatus.Cancelled,
                        stationId = "",
                        padId = "",
                        timestamp = Time.time
                    };
                    if (debugMode) Debug.LogWarning($"[DockingServer] Confirm rejected (expired/taken) client={clientId}");
                    SendDockingStatusTargetRpc(clientId, status, targetRpcParams);
                }
            }
            else
            {
                // Отбой — освобождаем pending assignment
                DockingWorld.Instance.CancelPendingAssignment(clientId, shipNetworkObjectId);
                var status = new DockingStatusDto
                {
                    status = DockingStatus.Cancelled,
                    stationId = "",
                    padId = "",
                    timestamp = Time.time
                };
                if (debugMode) Debug.Log($"[DockingServer] Cancelled pending for client {clientId}");
                SendDockingStatusTargetRpc(clientId, status, targetRpcParams);
            }
        }

        /// <summary>
        /// Q8: пилот хочет отстыковаться (из Docked состояния). ТОЛЬКО для отстыковки.
        /// Вылет из OuterCommZone — подсистема Departure (T-DEPART-*).
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestTakeoffRpc(ulong shipNetworkObjectId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            RpcParams targetRpcParams = ForClient(clientId);

            if (debugMode) Debug.Log($"[DockingServer] RequestTakeoffRpc client={clientId} ship={shipNetworkObjectId}");

            if (!CheckRateLimit(clientId)) return;
            if (DockingWorld.Instance == null) return;

            // T-DOCKPAD02 (P1-14): отстыковывать можно только свой корабль.
            // Корабль не найден — всё равно чистим assignment клиента (битый shipNetId после recall и т.п.).
            var takingOffShip = FindNetworkObject(shipNetworkObjectId)?.GetComponent<ShipController>();
            if (takingOffShip != null && !IsShipOwnedBy(takingOffShip, clientId))
            {
                if (debugMode) Debug.LogWarning($"[DockingServer] RequestTakeoff rejected: ship {shipNetworkObjectId} not owned by client {clientId}");
                return;
            }

            // T-DOCKPAD03: пристыкованный борт сначала ждёт увода платформы; релиз и
            // ExitDocked придут по OnPlatformParked. Непристыкованный — освобождаем сразу.
            if (DockingWorld.Instance.RequestUndock(clientId, shipNetworkObjectId))
            {
                if (debugMode) Debug.Log($"[DockingServer] Undock requested: platform departing first, client={clientId}");
                return;
            }

            DockingWorld.Instance.ReleaseAssignment(clientId, shipNetworkObjectId);
            if (debugMode) Debug.Log($"[DockingServer] Released assignment for client {clientId}");

            // T-DOCK-09: снимаем флаг IsDocked
            if (takingOffShip != null) takingOffShip.ExitDocked();

            SendTakeoffApprovedTargetRpc(clientId, shipNetworkObjectId, targetRpcParams);
        }

        /// <summary>
        /// Пилот коснулся pad'а (любого). Сервер определяет правильный/чужой
        /// и отвечает DockingStatusDto.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void NotifyTouchedDownRpc(ulong shipNetworkObjectId, string padId, string stationId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            RpcParams targetRpcParams = ForClient(clientId);

            if (debugMode) Debug.Log($"[DockingServer] NotifyTouchedDownRpc client={clientId} ship={shipNetworkObjectId} pad={padId}");

            if (!CheckRateLimit(clientId)) return;
            if (DockingWorld.Instance == null) return;

            // T-DOCKPAD02 (P1-14): touchdown чужого корабля не засчитываем.
            var touchdownShip = FindNetworkObject(shipNetworkObjectId)?.GetComponent<ShipController>();
            if (touchdownShip != null && !IsShipOwnedBy(touchdownShip, clientId))
            {
                if (debugMode) Debug.LogWarning($"[DockingServer] NotifyTouchedDown rejected: ship {shipNetworkObjectId} not owned by client {clientId}");
                return;
            }

            var status = DockingWorld.Instance.ConfirmTouchdown(clientId, shipNetworkObjectId, padId, stationId);
            if (debugMode) Debug.Log($"[DockingServer] Touchdown status: {status.status} client={clientId}");

            // T-DOCK-09: если стыковка успешна — IsDocked = true
            if (status.status == DockingStatus.Docked)
            {
                var dockedShip = FindNetworkObject(shipNetworkObjectId)?.GetComponent<ShipController>();
                if (dockedShip != null) dockedShip.EnterDocked();
            }

            SendDockingStatusTargetRpc(clientId, status, targetRpcParams);
        }

        // ============================================================
        // TARGET RPCs (server → specific client)
        // ============================================================

        [Rpc(SendTo.SpecifiedInParams)]
        private void SendDockingAssignmentTargetRpc(ulong clientId, DockingAssignmentDto assignment, RpcParams rpcParams = default)
        {
            // Клиент: получить назначение → DockingClientState
            var state = ProjectC.Docking.Client.DockingClientState.Instance;
            if (state != null) state.HandleAssignmentReceived(assignment);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void SendDockingStatusTargetRpc(ulong clientId, DockingStatusDto status, RpcParams rpcParams = default)
        {
            var state = ProjectC.Docking.Client.DockingClientState.Instance;
            if (state != null) state.HandleStatusReceived(status);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void SendTakeoffApprovedTargetRpc(ulong clientId, ulong shipNetId, RpcParams rpcParams = default)
        {
            var state = ProjectC.Docking.Client.DockingClientState.Instance;
            if (state != null) state.HandleTakeoffApproved(shipNetId);
        }

        // ============================================================
        // HELPERS
        // ============================================================

        private static DockingAssignmentDto MakeFail(string reason, ulong shipNetId) =>
            new DockingAssignmentDto
            {
                success = false,
                failReason = reason ?? "UNKNOWN",
                shipNetworkObjectId = shipNetId,
                // T-DOCK-RPC-1: инициализируем ВСЕ string-поля пустыми "" — иначе
                // FastBufferWriter.WriteValueSafe(string) кидает NRE при сериализации.
                stationId = "",
                padId = "",
                voiceLine = ""
            };

        private static NetworkObject FindNetworkObject(ulong networkObjectId)
        {
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.SpawnManager == null) return null;
            return NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(networkObjectId, out var no) ? no : null;
        }

        /// <summary>
        /// T-DOCK-RPC: Создаёт RpcParams с TargetClientId для SpecifiedInParams.
        /// NGO 2.x требует явного target при вызове TargetRpc ИЗНУТРИ другого RPC-обработчика.
        /// </summary>
        private static RpcParams ForClient(ulong clientId)
        {
            // NGO 2.x: RpcTarget — это property на NetworkBehaviour/NetworkManager.
            // Single — extension-метод через .Single(clientId, RpcTargetUse).
            var nm = NetworkManager.Singleton;
            if (nm == null) return default;
            return new RpcParams
            {
                Send = new RpcSendParams
                {
                    Target = nm.RpcTarget.Single(clientId, RpcTargetUse.Temp)
                }
            };
        }
    }
}
