// T-DOCK-00: DockingWorld — server-only state machine для стыковочных портов.
// Singleton MonoBehaviour (DontDestroyOnLoad), создаётся из DockingServer.OnNetworkSpawn.
// Паттерн: see Assets/_Project/Quests/Core/QuestWorld.cs (CreateAndInitialize pattern).
//
// Q3 (принято 2026-06-19): Сервер — single source of truth занятости pads.
// Q7 (принято 2026-06-19): Двусторонняя связь — pending assignment (ждёт подтверждения игрока).

using System.Collections.Generic;
using ProjectC.Core;
using ProjectC.Network; // T-PERF70: ZoneActorSnapshot вместо Physics.OverlapBox
using ProjectC.Docking.Dto;
using ProjectC.Docking.Network; // DockStationController
using ProjectC.Docking.Stations; // DockingPadTriggerBox
using ProjectC.Player;
using ProjectC.World.FloatingOrigin;
using Unity.Netcode;  // T-NS03: NetworkManager для ReleaseNpcAssignmentStub
using UnityEngine;
using UnityEngine.Pool;
// NetworkingUtils живёт в ProjectC.Trade.Network — см. MarketTimeService.cs:157.
// Используем fully-qualified name ниже чтобы не пачкать using-секцию.

namespace ProjectC.Docking.Core
{
    public class DockingWorld : MonoBehaviour
    {
        public static DockingWorld Instance { get; private set; }

        // T-DOCKPAD02: срок подтверждения pending-назначения (Q7), сек.
        // Раньше был голый хардкод 30f в Update — теперь единый источник для DTO/UI/сервера.
        public const float PendingConfirmSeconds = 30f;

        /// <summary>Сработало истечение pending/confirmed-окна: server шлёт Cancelled клиенту (T-DOCKPAD02).</summary>
        public delegate void AssignmentExpiredHandler(ulong clientId, string stationId, string padId);
        public event AssignmentExpiredHandler OnAssignmentExpired;

        // T-DOCKPAD02 (P0-2): кто занимает pad — ТИПИЗИРОВАННО, а не голый ulong.
        // Раньше clientId игрока, shipNetId (scan/auto-register) и npcInstanceId с сентинл-битом
        // жили в одном ulong: хост (clientId=0) конфликтовал с сентинелом «никто», disconnect
        // чистил не всё, fallback по shipNetId мог освободить чужой pad по числовому совпадению.
        public enum PadOccupantKind : byte
        {
            PlayerClient = 0,  // id = clientId игрока (хост = 0 — валиден внутри struct)
            NpcInstance = 1,   // id = npcInstanceId (сентинл-бит сохранён для stale-guard NPC)
            ShipPhysical = 2,  // id = shipNetId: корабль физически найден сканом/auto-register без assignment
        }

        public struct PadOccupant
        {
            public ulong id;
            public PadOccupantKind kind;
            public PadOccupant(ulong id, PadOccupantKind kind) { this.id = id; this.kind = kind; }
        }

        // === server-only state (Q3: SOT) ===
        private readonly Dictionary<string, PadOccupant> _occupiedPads = new Dictionary<string, PadOccupant>();

        // Pending assignments: ждут RequestConfirmAssignmentRpc от клиента
        private readonly Dictionary<ulong, ActiveAssignment> _pendingByClient = new Dictionary<ulong, ActiveAssignment>();
        private readonly Dictionary<ulong, ActiveAssignment> _pendingByShip = new Dictionary<ulong, ActiveAssignment>();

        // Confirmed assignments: окно посадки идёт
        private readonly Dictionary<ulong, ActiveAssignment> _assignmentsByClient = new Dictionary<ulong, ActiveAssignment>();
        private readonly Dictionary<ulong, ActiveAssignment> _assignmentsByShip = new Dictionary<ulong, ActiveAssignment>();

        // T-DOCKPAD03: фазы платформ и серверные таймеры переходов.
        // Платформа визуально едет по реплицированной фазе (DockPadPlatformMover), сервер
        // только ведёт таймер: Approaching --(approachSec)--> Docked, Departing --(departSec)--> Parked.
        // Отстыковка игрока НЕ освобождает борт до Parked (решение пользователя): событие
        // OnPlatformParked обрабатывает DockingServer (Release + ExitDocked + TakeoffApproved).
        public delegate void PlatformParkedHandler(ulong clientId, string stationId, string padId, ulong shipNetId);
        public event PlatformParkedHandler OnPlatformParked;

        private sealed class PlatformTransition
        {
            public ulong clientId;
            public ulong shipNetId;
            public byte targetPhase;
            public float endsAt;
        }

        private readonly Dictionary<string, byte> _platformPhases = new Dictionary<string, byte>();
        private readonly Dictionary<string, PlatformTransition> _platformTransitions = new Dictionary<string, PlatformTransition>();

        // Q3 prep: struct ActiveAssignment — public для возврата из GetAssignment.
        public struct ActiveAssignment
        {
            public string stationId;
            public string padId;
            public ulong shipNetId;
            public ulong clientId;       // для NPC (Phase 2): clientId = NpcInstanceId
            public float assignedAt;
            public float landingWindowSec;
            public bool used;             // уже приземлился
        }

        // === Lifecycle ===

        public static void CreateAndInitialize()
        {
            if (Instance != null) return;
            var go = new GameObject("[DockingWorld]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<DockingWorld>();
            Debug.Log("[DockingWorld] Created");
        }

        private void Start()
        {
            // T-DOCK-SRV-6: сканируем пады при старте — корабли, уже стоящие на падах,
            // регистрируются как занятые + получают EnterDocked (блокировка двигателя).
            // Задержка 1 секунда — чтобы все станции успели зарегистрироваться в
            // DockingZoneRegistry через OnEnable.
            StartCoroutine(ScanExistingOccupantsDelayed());
        }

        private System.Collections.IEnumerator ScanExistingOccupantsDelayed()
        {
            yield return new UnityEngine.WaitForSeconds(1f);
            ScanExistingOccupants();
        }

        /// <summary>
        /// T-DOCK-SRV-6: сканирует все зарегистрированные станции, находит корабли
        /// внутри DockingPadTriggerBox и регистрирует их как occupants.
        /// </summary>
        public void ScanExistingOccupants()
        {
            var stations = DockingZoneRegistry.All;
            if (stations == null || stations.Count == 0)
            {
                Debug.Log("[DockingWorld] ScanExistingOccupants: no stations registered");
                return;
            }
            int totalOccupied = 0;
            // T-PERF70: раньше Physics.OverlapBox на каждый из 189 падов + GetComponentInParent
            // на каждый хит давали 36 мс спайка (f147). Берём готовый per-frame снапшот кораблей
            // из ZoneActorSnapshot и проверяем точку в мировом AABB триггера — без физики и аллокаций.
            ZoneActorSnapshot.Refresh();
            var snapshotShips = ZoneActorSnapshot.Ships;
            var spawnManager = NetworkManager.Singleton != null ? NetworkManager.Singleton.SpawnManager : null;
            foreach (var kv in stations)
            {
                var station = kv.Value;
                if (station == null || station.StationDefinition == null) continue;
                var triggerBoxes = station.GetComponentsInChildren<DockingPadTriggerBox>();
                for (int tbi = 0; tbi < triggerBoxes.Length; tbi++)
                {
                    var tb = triggerBoxes[tbi];
                    if (tb == null) continue;
                    string padKey = PadKey(station.StationId, tb.PadId);
                    if (_occupiedPads.ContainsKey(padKey)) continue;

                    Vector3 padWorldPos = tb.transform.position;
                    var box = tb.GetComponent<BoxCollider>();
                    Bounds padBounds = box != null
                        ? box.bounds
                        : new Bounds(padWorldPos, Vector3.one * 10f);

                    for (int i = 0; i < snapshotShips.Count; i++)
                    {
                        var polled = snapshotShips[i];
                        if (!padBounds.Contains(polled.Position)) continue;

                        ShipController ship = null;
                        if (spawnManager != null
                            && spawnManager.SpawnedObjects.TryGetValue(polled.NetworkObjectId, out var netObj)
                            && netObj != null)
                        {
                            ship = netObj.GetComponent<ShipController>();
                            if (ship == null) ship = netObj.GetComponentInChildren<ShipController>();
                        }
                        if (ship == null) continue;

                        ulong shipId = ship.NetworkObject != null ? ship.NetworkObject.NetworkObjectId : 0;
                        // T-DOCKPAD02: физический скан — ShipPhysical, не player/NPC id.
                        _occupiedPads[padKey] = new PadOccupant(shipId, PadOccupantKind.ShipPhysical);
                        // Блокируем двигатель
                        if (ship.IsServer) ship.EnterDocked();
                        totalOccupied++;

                        // T-DOCK-14b: синхронизация визуального маркера
                        var sync = station.GetComponent<PadStateSync>();
                        if (sync != null)
                            sync.UpdatePadState(tb.PadId, isOccupied: true, occupiedByClientId: shipId, occupiedIsNpc: false);
                        break;
                    }
                }
            }
            // quiet

        }

        public static void Shutdown()
        {
            if (Instance != null) Destroy(Instance.gameObject);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // === Public API для DockingServer (T-DOCK-01) ===

        /// <summary>
        /// Назначить свободный pad. НЕ регистрирует сразу — только в pending (Q7).
        /// </summary>
        public DockingAssignmentDto AssignPad(
            DockStationController station,
            ShipController ship,
            ShipFlightClass shipClass)
        {
            var def = station.StationDefinition;
            if (def == null) return MakeFail("STATION_NO_DEFINITION", ship.NetworkObjectId);

            // T-DOCKPAD02 (P1-13): maxConcurrentLandings проверялся только в NPC-пути —
            // игрок мог получить назначений больше лимита станции.
            if (def.MaxConcurrentLandings > 0 && CountLandingsAtStation(def.StationId) >= def.MaxConcurrentLandings)
                return MakeFail("STATION_FULL", ship.NetworkObjectId);

            // T-DOCK-SRV-5 (refactored): pads ТОЛЬКО из DockingPadTriggerBox в сцене.
            // DockPadLayout SO больше не используется — только scene-placed trigger boxes.
            using var padLease = ListPool<DockingPadTriggerBox>.Get(out var triggerBoxes);
            station.GetComponentsInChildren(false, triggerBoxes);
            if (triggerBoxes.Count == 0)
                return MakeFail("NO_PADS_IN_SCENE", ship.NetworkObjectId);

            if (ProjectLog.Verbose)
                Debug.Log($"[DockingWorld] AssignPad: station={def.StationId} ship={ship.name} shipClass={shipClass} scenePads={triggerBoxes.Count}");
            foreach (var tb in triggerBoxes)
            {
                // Ship class compatibility
                if (tb.CompatibleShipClasses != null && tb.CompatibleShipClasses.Length > 0)
                {
                    if (!IsCompatible(tb.CompatibleShipClasses, shipClass)) continue;
                }

                string padKey = PadKey(def.StationId, tb.PadId);
                if (_occupiedPads.ContainsKey(padKey)) continue;   // уже занят (SOT check)
                if (IsPending(def.StationId, tb.PadId)) continue; // ждёт подтверждения

                // T-DOCK-SRV-3: физическая проверка — есть ли корабль внутри trigger зоны пада.
                Vector3 worldPadPos = tb.transform.position;
                Quaternion worldPadRot = tb.transform.rotation;
                Vector3 boxSize = Vector3.one * 5f;
                var boxCol = tb.GetComponent<BoxCollider>();
                if (boxCol != null) boxSize = boxCol.size;
                else
                {
                    // Fallback: оцениваем размер из scale
                    boxSize = tb.transform.lossyScale;
                }

                Collider[] hits = Physics.OverlapBox(worldPadPos, boxSize * 0.5f, worldPadRot, ~0, QueryTriggerInteraction.Collide);
                bool physicallyOccupied = false;
                for (int i = 0; i < hits.Length; i++)
                {
                    var foundShip = hits[i].GetComponentInParent<ShipController>();
                    if (foundShip != null)
                    {
                        physicallyOccupied = true;
                        // PAD-OCCUPANCY-AUTO-REGISTER: если корабль физически в триггере,
                        // регистрируем его в _occupiedPads — чтобы следующие вызовы не делали Physics.OverlapBox
                        ulong shipNetId = foundShip.NetworkObject != null ? foundShip.NetworkObject.NetworkObjectId : 0;
                        if (!_occupiedPads.ContainsKey(padKey))
                        {
                            // T-DOCKPAD02: авто-регистрация — ShipPhysical (см. PadOccupant).
                            _occupiedPads[padKey] = new PadOccupant(shipNetId, PadOccupantKind.ShipPhysical);
                            if (Debug.isDebugBuild && ProjectLog.Verbose)
                                Debug.Log($"[DockingWorld] Pad {tb.PadId} auto-registered: ship={foundShip.name} netId={shipNetId} (was missing from _occupiedPads)");
                        }
                        break;
                    }
                }
                if (physicallyOccupied) continue;

                // OK — назначаем (но не регистрируем)
                return new DockingAssignmentDto
                {
                    stationId = def.StationId,
                    padId = tb.PadId,
                    approachPoint = worldPadPos,
                    approachAltitude = WorldAltitude.FromRuntimeY(station.transform.position.y) + 30f,
                    approachHeading = tb.transform.eulerAngles.y,
                    landingWindowSeconds = def.LandingWindowSeconds,
                    // T-DOCKPAD02: UI раньше ставил дедлайн подтверждения = landingWindow (300с)
                    // при серверных 30с — теперь TTL едет в DTO.
                    pendingConfirmSeconds = PendingConfirmSeconds,
                    voiceLine = def.VoiceLines != null
                        ? def.VoiceLines.GetRandomLine("Assigning")
                        : "",
                    shipNetworkObjectId = ship.NetworkObjectId,
                    success = true
                };
            }
            return MakeFail("NO_SUITABLE_PAD", ship.NetworkObjectId);
        }

        /// <summary>
        /// Q7: после RequestDockingRpc клиент получает assignment, шлёт
        /// RequestConfirmAssignmentRpc(accept=true) → ConfirmAssignment.
        /// </summary>
        public void RegisterPendingAssignment(ulong clientId, ulong shipNetId, DockingAssignmentDto assignment)
        {
            if (!assignment.success) return;

            // T-DOCKPAD02 (P0-3): повторный запрос (Repark, двойной клик) раньше перезаписывал
            // словари и оставлял орфан-pending/занятость старого пада. Чистим предыдущее явно.
            if (_pendingByClient.TryGetValue(clientId, out var prevPending))
            {
                SyncPadMarker(prevPending.stationId, prevPending.padId, isPending: false);
                _pendingByClient.Remove(clientId);
                _pendingByShip.Remove(prevPending.shipNetId);
            }
            if (_assignmentsByClient.TryGetValue(clientId, out var prevAssigned))
            {
                ReleaseAssignment(clientId, prevAssigned.shipNetId);
            }

            var a = new ActiveAssignment
            {
                stationId = assignment.stationId,
                padId = assignment.padId,
                shipNetId = shipNetId,
                clientId = clientId,
                assignedAt = Time.time,
                landingWindowSec = assignment.landingWindowSeconds,
                used = false
            };
            _pendingByClient[clientId] = a;
            _pendingByShip[shipNetId] = a;
            // Pending assignment не занимает pad — другой игрок может запросить этот же
            // pad, если pending истечёт. После Confirm — pad блокируется.

            // T-DOCK-14b: синхронизация визуального маркера
            // T-DOCKPAD03: assignedTo — чтобы табличка отличала «pending мне» от «pending чужой».
            SyncPadMarker(a.stationId, a.padId, isPending: true, assignedTo: clientId);
        }

        // T-DOCKPAD02: возвращает false, если confirm отклонён (expired/гонка) — раньше
        // вызывавший (AssignPadForNpc) не мог узнать, что резервирование не состоялось.
        public bool ConfirmAssignment(ulong clientId, ulong shipNetId)
        {
            if (!_pendingByClient.TryGetValue(clientId, out var a)) return false;
            if (a.shipNetId != shipNetId) return false;
            string padKey = PadKey(a.stationId, a.padId);

            // T-DOCKPAD02 (P1-8): ревалидация — pending мог истечь (30с), пока клиент думал.
            // Раньше Confirm без проверки занимал pad и окно истекало задним числом.
            if (Time.time - a.assignedAt > PendingConfirmSeconds)
            {
                CancelPendingAssignment(clientId, shipNetId);
                if (ProjectLog.Verbose) Debug.Log($"[DockingWorld] Confirm rejected: pending expired client={clientId} pad={a.padId}");
                return false;
            }

            // T-DOCKPAD02: пад уже занят ДРУГИМ игроком (гонка подтверждений) — не воруем.
            // ShipPhysical (кто-то просто стоит в зоне) не блокирует: борт-нарушитель без
            // assignment всё равно получит Idle на touchdown; NPC — displacement ниже.
            if (_occupiedPads.TryGetValue(padKey, out var prevOccupant)
                && prevOccupant.kind == PadOccupantKind.PlayerClient
                && prevOccupant.id != clientId)
            {
                CancelPendingAssignment(clientId, shipNetId);
                if (ProjectLog.Verbose) Debug.Log($"[DockingWorld] Confirm rejected: pad {a.padId} taken by player {prevOccupant.id}");
                return false;
            }

            // T-NS08: если pad занят NPC — уведомить NpcShipWorld (player displacement)
            if (_occupiedPads.TryGetValue(padKey, out var prevOcc) && prevOcc.kind == PadOccupantKind.NpcInstance)
            {
                // Очищаем old assignment (но не снимаем kinematic — NPC FSM сделает сам;
                // stale-guard в Berthing увидит отсутствие assignment и перезапросит pad)
                _assignmentsByClient.Remove(prevOcc.id);
                foreach (var kv in _assignmentsByShip)
                {
                    if (PadKey(kv.Value.stationId, kv.Value.padId) == padKey)
                    {
                        _assignmentsByShip.Remove(kv.Key);
                        break;
                    }
                }
            }

            // T-DOCKPAD02: окно посадки стартует с ПОДТВЕРЖДЕНИЯ, не с pending-регистрации.
            a.assignedAt = Time.time;

            // Q3: занимаем pad (SOT) — типизированный occupant (хост clientId=0 валиден).
            var kind = IsNpcInstanceId(clientId) ? PadOccupantKind.NpcInstance : PadOccupantKind.PlayerClient;
            _occupiedPads[padKey] = new PadOccupant(clientId, kind);
            _assignmentsByClient[clientId] = a;
            _assignmentsByShip[shipNetId] = a;
            // Удаляем из pending
            _pendingByClient.Remove(clientId);
            _pendingByShip.Remove(shipNetId);

            // T-DOCK-14b: синхронизация визуального маркера
            SyncPadMarker(a.stationId, a.padId, isAssigned: true, assignedTo: clientId, isPending: false);
            return true;
        }

        public void CancelPendingAssignment(ulong clientId, ulong shipNetId)
        {
            // T-DOCKPAD02: чистим ОБА словаря по факту найденного pending (shipNetId вызывающего
            // мог быть 0 на disconnect-пути — иначе _pendingByShip оставлял вечный IsPending).
            // T-DOCK-14b: снять pending с маркера
            if (_pendingByClient.TryGetValue(clientId, out var pa))
            {
                SyncPadMarker(pa.stationId, pa.padId, isPending: false);
                _pendingByShip.Remove(pa.shipNetId);
            }
            _pendingByClient.Remove(clientId);
            if (shipNetId != 0) _pendingByShip.Remove(shipNetId);
        }

        public ActiveAssignment? GetAssignment(ulong clientId, ulong shipNetId)
        {
            if (_assignmentsByClient.TryGetValue(clientId, out var a)) return a;
            return null;
        }

        public DockingStatusDto ConfirmTouchdown(ulong clientId, ulong shipNetId, string padId, string stationId)
        {
            // T-DOCK-SRV-1: если у этого корабля нет confirmed assignment — игрок
            // коснулся pad'а БЕЗ предварительного запроса (подлетел, не делал T).
            // Это НЕ WrongPad (на диздоку WrongPad = assignment есть, но коснулся
            // другого pad'а). Здесь — "вы ещё не запросили стыковку".
            // Возвращаем Idle чтобы UI не показывал toast "перепаркуйтесь".
            if (!_assignmentsByShip.TryGetValue(shipNetId, out var a) || a.clientId != clientId)
            {
                // T-DOCK-SRV-1: нет assignment → игрок ещё не делал RequestDocking.
                // Возвращаем Idle (НЕ WrongPad) — см. AUDIT_AND_REFACTOR.md §1.6.
                return MakeStatus(DockingStatus.Idle, stationId, padId);
            }
            // Есть assignment, но коснулся чужого pad'а (другой станции — тоже WrongPad:
            // T-DOCKPAD02, раньше сверялся только padId, а `Pad_01` есть на каждой станции).
            if (a.padId != padId || (!string.IsNullOrEmpty(stationId) && a.stationId != stationId))
            {
                return MakeStatus(DockingStatus.WrongPad, stationId, padId);
            }

            // T-DOCKPAD02 (P0-5): класс корабля должен быть совместим с падом физически —
            // раньше ConfirmTouchdown класс не проверял вообще (генераторы ставили «все 4 класса»).
            if (!IsShipClassCompatibleWithPad(a.stationId, padId, shipNetId))
            {
                if (ProjectLog.Verbose) Debug.Log($"[DockingWorld] Touchdown rejected: ship class incompatible with pad {padId} station={a.stationId}");
                return MakeStatus(DockingStatus.Idle, stationId, padId);
            }

            a.used = true;
            _assignmentsByShip[shipNetId] = a;
            _assignmentsByClient[clientId] = a;

            // T-DOCKPAD03: снап борта в точную позу пада (решение пользователя), затем
            // платформа выезжает к днищу. Кинематик ставит вызывающий (DockingServer/NPC)
            // сразу после этого статуса — борт не дрейфует, пока платформа едет.
            SnapShipToPad(shipNetId, stationId, padId);
            StartPlatformPhase(a.stationId, padId, clientId, shipNetId,
                DockPadPlatformPhase.Approaching, DockPadPlatformPhase.Docked);

            // T-DOCK-14b: синхронизация визуального маркера — пад занят
            // T-DOCKPAD02: NPC-флаг едет явным полем, а не сентинл-битом в ulong.
            SyncPadMarker(stationId, padId, isOccupied: true, occupiedBy: clientId, occupiedIsNpc: IsNpcInstanceId(clientId));

            return MakeStatus(DockingStatus.Docked, stationId, padId);
        }

        public void ReleaseAssignment(ulong clientId, ulong shipNetId)
        {
            string releasedStationId = null;
            string releasedPadId = null;

            if (_assignmentsByClient.TryGetValue(clientId, out var a))
            {
                releasedStationId = a.stationId;
                releasedPadId = a.padId;
                string padKey = PadKey(a.stationId, a.padId);

                // T-DOCKPAD03: платформа уезжает визуально (SOT освобождается сразу — этот путь
                // для NPC/abort/recall; игроковая отстыковка идёт через RequestUndock с отложенным релизом).
                if (a.used && _platformPhases.TryGetValue(padKey, out var ph)
                    && (ph == (byte)DockPadPlatformPhase.Docked || ph == (byte)DockPadPlatformPhase.Approaching))
                {
                    StartPlatformPhase(a.stationId, a.padId, clientId, a.shipNetId,
                        DockPadPlatformPhase.Departing, DockPadPlatformPhase.Parked);
                }
                _occupiedPads.Remove(padKey);  // Q3: освобождаем pad
                _assignmentsByClient.Remove(clientId);
                _assignmentsByShip.Remove(shipNetId);
            }
            else if (shipNetId != 0)
            {
                // T-DOCK-SRV-6: если assignment нет (корабль был зарегистрирован через
                // ScanExistingOccupants, а не через формальное Assign+Confirm), ищем
                // занятый pad по ship сетевому идентификатору.
                // T-DOCKPAD02: ТОЛЬКО ShipPhysical-записи — числовое совпадение с чужим
                // player-clientId больше не освобождает чужой пад.
                foreach (var kv in _occupiedPads)
                {
                    if (kv.Value.kind == PadOccupantKind.ShipPhysical && kv.Value.id == shipNetId)
                    {
                        // Извлекаем stationId/padId из ключа "stationId/padId"
                        string pk = kv.Key;
                        int slashIndex = pk.LastIndexOf('/');
                        if (slashIndex > 0)
                        {
                            releasedStationId = pk.Substring(0, slashIndex);
                            releasedPadId = pk.Substring(slashIndex + 1);
                        }
                        _occupiedPads.Remove(kv.Key);
                        break;
                    }
                }
            }
            // Также чистим pending (если был) — через CancelPending, чтобы не оставить
            // висячую запись в _pendingByShip при shipNetId=0 (disconnect-путь).
            CancelPendingAssignment(clientId, shipNetId);

            // T-DOCK-14b: синхронизация визуального маркера
            if (releasedStationId != null && releasedPadId != null)
            {
                SyncPadMarker(releasedStationId, releasedPadId,
                    isAssigned: false, isOccupied: false, isPending: false);
            }
        }

        public bool IsPadOccupied(string stationId, string padId)
        {
            return _occupiedPads.ContainsKey(PadKey(stationId, padId));
        }

        public bool IsPending(string stationId, string padId)
        {
            string padKey = PadKey(stationId, padId);
            foreach (var kv in _pendingByClient)
            {
                if (PadKey(kv.Value.stationId, kv.Value.padId) == padKey) return true;
            }
            return false;
        }

        // === Helpers ===

        /// <summary>
        /// T-DOCK-14b: обновить PadStateSync для визуального маркера.
        /// Находит станцию через DockingZoneRegistry → PadStateSync → UpdatePadState.
        /// </summary>
        private static void SyncPadMarker(
            string stationId, string padId,
            bool? isAssigned = null,
            ulong? assignedTo = null,
            bool? isOccupied = null,
            ulong? occupiedBy = null,
            bool? isPending = null,
            bool? occupiedIsNpc = null,
            byte? platformPhase = null,
            float? platformPhaseStart = null)
        {
            var station = DockingZoneRegistry.GetStation(stationId);
            if (station == null) return;
            var sync = station.GetComponent<PadStateSync>();
            if (sync == null) return;
            sync.UpdatePadState(padId, isOccupied, isPending, isAssigned, occupiedBy, assignedTo, occupiedIsNpc, platformPhase, platformPhaseStart);
        }

        // T-DOCKPAD02: совместимость класса корабля с конкретным падом сцены (touchdown-гейт).
        // Пад не найден / корабль не найден — не блокируем (совместимость уже отсеялась в AssignPad).
        private static bool IsShipClassCompatibleWithPad(string stationId, string padId, ulong shipNetId)
        {
            var station = DockingZoneRegistry.GetStation(stationId);
            if (station == null) return true;
            var ship = FindShipByNetId(shipNetId);
            if (ship == null) return true;
            var boxes = station.GetComponentsInChildren<DockingPadTriggerBox>();
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i].PadId != padId) continue;
                var allowed = boxes[i].CompatibleShipClasses;
                if (allowed == null || allowed.Length == 0) return true;
                for (int j = 0; j < allowed.Length; j++)
                    if (allowed[j] == ship.ShipFlightClass) return true;
                return false;
            }
            return true;
        }

        private static ShipController FindShipByNetId(ulong shipNetId)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null) return null;
            return nm.SpawnManager.SpawnedObjects.TryGetValue(shipNetId, out var no)
                ? no.GetComponent<ShipController>()
                : null;
        }

        // === T-DOCKPAD03: платформа, снап, фазы ===

        private static DockingPadTriggerBox FindPadTriggerBox(string stationId, string padId)
        {
            var station = DockingZoneRegistry.GetStation(stationId);
            if (station == null) return null;
            var boxes = station.GetComponentsInChildren<DockingPadTriggerBox>();
            for (int i = 0; i < boxes.Length; i++)
                if (boxes[i].PadId == padId) return boxes[i];
            return null;
        }

        // Замерено по игрокским префабам 2026-12-12 (LoadPrefabContents, overall bounds):
        // Light minRelY=-2.11, Medium=-3.71, HeavyII=-9.07; Heavy — интерполяция по размеру.
        // Центр геометрии смещён от корня (Medium +5.42/-3.93) — снап целится центром корпуса.
        private static float HullBottomRelY(ShipFlightClass shipClass)
        {
            return shipClass switch
            {
                ShipFlightClass.Light => -2.11f,
                ShipFlightClass.Medium => -3.71f,
                ShipFlightClass.Heavy => -5.50f,
                ShipFlightClass.HeavyII => -9.07f,
                _ => -3.71f
            };
        }

        private static Vector3 HullCenterRelXZ(ShipFlightClass shipClass)
        {
            return shipClass switch
            {
                ShipFlightClass.Light => new Vector3(-1.26f, 0f, -0.13f),
                ShipFlightClass.Medium => new Vector3(5.42f, 0f, -3.93f),
                ShipFlightClass.Heavy => new Vector3(6.00f, 0f, -2.00f),
                ShipFlightClass.HeavyII => new Vector3(7.12f, 0f, -0.81f),
                _ => Vector3.zero
            };
        }

        /// <summary>
        /// T-DOCKPAD03: серверный снап борта в staging-позу пада. Центр корпуса — в точку
        /// зависания, днище — на плоскость контакта платформы. Скорости обнуляются;
        /// кинематик ставит вызывающий EnterDocked сразу после статуса Docked.
        /// </summary>
        private static void SnapShipToPad(ulong shipNetId, string stationId, string padId)
        {
            var ship = FindShipByNetId(shipNetId);
            if (ship == null) return;
            var tb = FindPadTriggerBox(stationId, padId);
            if (tb == null) return;

            var padTransform = tb.transform;
            var targetRot = padTransform.rotation * Quaternion.Euler(0f, tb.SnapYawOffsetDegrees, 0f);

            Vector3 targetPos = padTransform.position + padTransform.rotation * tb.SnapLocalOffset;
            targetPos.y = padTransform.position.y + tb.ContactHeightAbovePad - HullBottomRelY(ship.ShipFlightClass);
            // Центр корпуса (не корень) — в точку зависания:
            targetPos -= targetRot * HullCenterRelXZ(ship.ShipFlightClass);

            var rb = ship.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.position = targetPos;
                rb.rotation = targetRot;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            else
            {
                ship.transform.SetPositionAndRotation(targetPos, targetRot);
            }
        }

        private void StartPlatformPhase(string stationId, string padId, ulong clientId, ulong shipNetId,
            DockPadPlatformPhase phase, DockPadPlatformPhase target)
        {
            string padKey = PadKey(stationId, padId);
            var tb = FindPadTriggerBox(stationId, padId);
            float duration = phase == DockPadPlatformPhase.Approaching
                ? (tb != null ? tb.PlatformApproachSeconds : 4f)
                : (tb != null ? tb.PlatformDepartSeconds : 4f);

            _platformPhases[padKey] = (byte)phase;
            _platformTransitions[padKey] = new PlatformTransition
            {
                clientId = clientId,
                shipNetId = shipNetId,
                targetPhase = (byte)target,
                endsAt = Time.time + Mathf.Max(0.05f, duration)
            };
            SyncPadMarker(stationId, padId, platformPhase: (byte)phase, platformPhaseStart: Time.time);
        }

        /// <summary>
        /// T-DOCKPAD03: игрок запросил отстыковку. Если борт реально пристыкован (used) —
        /// запускаем увод платформы и возвращаем true: SOT и ExitDocked произойдут
        /// по событию OnPlatformParked (сначала платформа уезжает, потом борт свободен).
        /// Если борт ещё не касался пада — false, вызывающий освобождает сразу.
        /// </summary>
        public bool RequestUndock(ulong clientId, ulong shipNetId)
        {
            if (!_assignmentsByShip.TryGetValue(shipNetId, out var a) || a.clientId != clientId) return false;
            if (!a.used) return false;
            if (_platformPhases.TryGetValue(PadKey(a.stationId, a.padId), out var phase)
                && phase == (byte)DockPadPlatformPhase.Departing)
                return true; // уже уезжает — повторный запрос игнорируем, но не освобождаем раньше времени
            StartPlatformPhase(a.stationId, a.padId, clientId, shipNetId,
                DockPadPlatformPhase.Departing, DockPadPlatformPhase.Parked);
            return true;
        }

        private bool IsCompatible(ShipFlightClass[] allowed, ShipFlightClass shipClass)
        {
            if (allowed == null || allowed.Length == 0) return true;  // пустой = для всех
            foreach (var s in allowed) if (s == shipClass) return true;
            return false;
        }

        private static string PadKey(string stationId, string padId) => $"{stationId}/{padId}";

        private static DockingAssignmentDto MakeFail(string reason, ulong shipNetId) =>
            new DockingAssignmentDto
            {
                success = false,
                failReason = reason,
                shipNetworkObjectId = shipNetId
            };

        private static DockingStatusDto MakeStatus(DockingStatus status, string stationId, string padId) =>
            new DockingStatusDto
            {
                status = status,
                stationId = stationId,
                padId = padId,
                timestamp = Time.time
            };

        // === Update: expiration check ===

        private void Update()
        {
            // NetworkingUtils lives in ProjectC.Trade.Network — fully qualified.
            if (!ProjectC.Trade.Network.NetworkingUtils.IsServerSafe()) return;

            // Истечение pending assignment (клиент не подтвердил за PendingConfirmSeconds)
            using var expiredLease = ListPool<ulong>.Get(out var expired);
            float now = Time.time;
            foreach (var kv in _pendingByClient)
            {
                if (now - kv.Value.assignedAt > PendingConfirmSeconds)
                {
                    expired.Add(kv.Key);
                }
            }
            foreach (var cId in expired)
            {
                if (_pendingByClient.TryGetValue(cId, out var a))
                {
                    string expStation = a.stationId, expPad = a.padId;
                    CancelPendingAssignment(cId, a.shipNetId);
                    // T-DOCKPAD02 (P1-7): клиент раньше не узнавал об истечении и висел
                    // в «ждём подтверждения» до 5 минут. DockingServer шлёт Cancelled.
                    OnAssignmentExpired?.Invoke(cId, expStation, expPad);
                    if (ProjectLog.Verbose) Debug.Log($"[DockingWorld] pending expired for client {cId}");
                }
            }

            // Истечение окна посадки (confirmed, но не приземлился)
            expired.Clear();
            foreach (var kv in _assignmentsByClient)
            {
                if (now - kv.Value.assignedAt > kv.Value.landingWindowSec && !kv.Value.used)
                {
                    expired.Add(kv.Key);
                }
            }
            foreach (var cId in expired)
            {
                if (_assignmentsByClient.TryGetValue(cId, out var a))
                {
                    string expStation = a.stationId, expPad = a.padId;
                    ReleaseAssignment(cId, a.shipNetId);
                    // T-DOCKPAD02: окно истекло без посадки — клиент должен узнать (Cancelled),
                    // иначе UI показывал активный прогресс-бар при мёртвом назначении.
                    OnAssignmentExpired?.Invoke(cId, expStation, expPad);
                    if (ProjectLog.Verbose) Debug.Log($"[DockingWorld] assigned window expired for client {cId}");
                }
            }

            // T-DOCKPAD03: завершение переходов платформ (Approaching→Docked, Departing→Parked).
            if (_platformTransitions.Count > 0)
            {
                using var doneLease = ListPool<string>.Get(out var doneKeys);
                foreach (var kv in _platformTransitions)
                {
                    if (now >= kv.Value.endsAt) doneKeys.Add(kv.Key);
                }
                foreach (var padKey in doneKeys)
                {
                    if (!_platformTransitions.TryGetValue(padKey, out var tr)) continue;
                    _platformTransitions.Remove(padKey);
                    _platformPhases[padKey] = tr.targetPhase;

                    int slash = padKey.LastIndexOf('/');
                    string stId = slash > 0 ? padKey.Substring(0, slash) : "";
                    string pdId = slash > 0 ? padKey.Substring(slash + 1) : padKey;
                    SyncPadMarker(stId, pdId, platformPhase: tr.targetPhase, platformPhaseStart: now);

                    // Платформа уехала в парк — DockingServer завершает отложенную отстыковку игрока.
                    if (tr.targetPhase == (byte)DockPadPlatformPhase.Parked)
                        OnPlatformParked?.Invoke(tr.clientId, stId, pdId, tr.shipNetId);
                }
            }
        }

        // === Q3: Pad occupancy snapshot (для клиента при необходимости) ===

        public struct PadStatusInfo
        {
            public string padId;
            public bool isOccupied;
            public bool isPending;
        }

        public List<PadStatusInfo> GetPadStatusSnapshot(
            string stationId,
            DockStationController station)
        {
            var result = new List<PadStatusInfo>();
            if (station == null) return result;
            var triggerBoxes = station.GetComponentsInChildren<DockingPadTriggerBox>();
            if (triggerBoxes == null) return result;
            foreach (var tb in triggerBoxes)
            {
                result.Add(new PadStatusInfo
                {
                    padId = tb.PadId,
                    isOccupied = IsPadOccupied(stationId, tb.PadId),
                    isPending = IsPending(stationId, tb.PadId)
                });
            }
            return result;
        }

        // === T-NS05: NPC ship integration ===
        // Полная реализация AssignPadForNpc + ReleaseNpcAssignment.

        /// <summary>
        /// T-NS05: Проверить, является ли ulong id NPC-идентификатором (sentinel bit = 1).
        /// Q3: NpcInstanceId = NetworkObjectId | 0x8000_0000_0000_0000UL.
        /// </summary>
        private static bool IsNpcInstanceId(ulong id)
        {
            return id > 0x7FFF_FFFF_FFFF_FFFFUL;
        }

        /// <summary>
        /// T-NS05: Подсчитать количество текущих посадок (pending + confirmed) на станции.
        /// Используется для проверки maxConcurrentLandings (Q6).
        /// </summary>
        private int CountLandingsAtStation(string stationId)
        {
            int count = 0;
            foreach (var kv in _assignmentsByClient)
            {
                if (kv.Value.stationId == stationId) count++;
            }
            foreach (var kv in _pendingByClient)
            {
                if (kv.Value.stationId == stationId) count++;
            }
            return count;
        }

        /// <summary>
        /// T-NS05: server-internal путь для NPC-кораблей.
        /// Обходит RPC, валидирует maxConcurrentLandings (Q6), назначает pad + подтверждает в один шаг.
        /// Возвращает true если pad назначен и корабль застыкован.
        /// </summary>
        public string AssignPadForNpc(
            DockStationController station,
            ShipController ship,
            ShipFlightClass shipClass,
            ulong npcInstanceId)
        {
            if (!ProjectC.Trade.Network.NetworkingUtils.IsServerSafe()) return null;
            if (station == null || ship == null || npcInstanceId == 0) return null;

            var stationDef = station.StationDefinition;

            // Q6: проверка maxConcurrentLandings (только количество назначенных, не застыкованных)
            if (stationDef != null)
            {
                int currentLandings = CountLandingsAtStation(stationDef.StationId);
                if (currentLandings >= stationDef.MaxConcurrentLandings)
                    return null;
            }

            // Уже есть assignment?
            if (_assignmentsByClient.ContainsKey(npcInstanceId))
                return null;

            var assignment = AssignPad(station, ship, shipClass);
            if (!assignment.success) return null;

            // RegisterPending + Confirm — резервируем пад, НО не вызываем EnterDocked.
            // NPC сам войдёт в Docked когда физически долетит до пада.
            RegisterPendingAssignment(npcInstanceId, ship.NetworkObjectId, assignment);
            // T-DOCKPAD02: confirm мог отклониться (гонка) — тогда padId НЕ возвращаем,
            // иначе NPC летит на пад, который ему не принадлежит.
            if (!ConfirmAssignment(npcInstanceId, ship.NetworkObjectId))
                return null;

            return assignment.padId; // возвращаем padId, а не bool
        }

        /// <summary>
        /// T-NS05: освободить assignment NPC (Release + ExitDocked).
        /// </summary>
        public void ReleaseNpcAssignment(ulong npcInstanceId, ulong shipNetId)
        {
            if (!ProjectC.Trade.Network.NetworkingUtils.IsServerSafe()) return;
            ReleaseAssignment(npcInstanceId, shipNetId);
            if (NetworkManager.Singleton == null) return;
            if (NetworkManager.Singleton.SpawnManager == null) return;
            if (!NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(shipNetId, out var no)) return;
            var ship = no.GetComponent<ShipController>();
            if (ship != null && ship.IsServer) ship.ExitDocked();
        }

        /// <summary>
        /// T-NS-PADS1: продлить окно посадки NPC, пока он реально сближается с падом.
        /// Обновляет assignedAt только если assignment жив и ещё не used.
        /// Без этого медленные корабли (ApproachSpeed 2-3 м/с) не укладываются в
        /// landingWindowSec, пад освобождается mid-flight и его забирает другой NPC.
        /// </summary>
        public void RefreshNpcAssignment(ulong npcInstanceId, ulong shipNetId)
        {
            if (!ProjectC.Trade.Network.NetworkingUtils.IsServerSafe()) return;
            if (!_assignmentsByClient.TryGetValue(npcInstanceId, out var a)) return;
            if (a.shipNetId != shipNetId || a.used) return;
            a.assignedAt = Time.time;
            _assignmentsByClient[npcInstanceId] = a;
            _assignmentsByShip[shipNetId] = a;
        }
    }
}
