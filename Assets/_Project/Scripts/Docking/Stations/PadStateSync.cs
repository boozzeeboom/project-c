// T-DOCK-14a: PadStateSync — NetworkBehaviour синхронизации состояния падов.
// Размещается на корне DockStation (рядом с DockStationController).
// Сервер обновляет состояние → ClientRpc рассылает снапшот всем клиентам.
//
// Клиентские DockPadVisualMarker (на pad-детях) читают состояние через
// GetComponentInParent<PadStateSync>() → GetState(padId).
//
// Причина ClientRpc вместо NetworkList: NGO 2.13 NetworkList<T> требует
// T : unmanaged, IEquatable<T> — INetworkSerializable struct не подходит.

using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using ProjectC.Docking.Network;   // DockStationController
using ProjectC.Docking.Zones;     // OuterCommZone

namespace ProjectC.Docking.Stations
{
    /// <summary>
    /// T-DOCKPAD03: фаза платформы пада. Инициирует сервер (DockingWorld),
    /// клиенты анимируют локально (DockPadPlatformMover).
    /// </summary>
    public enum DockPadPlatformPhase : byte
    {
        Parked = 0,      // платформа в парке за забором
        Approaching = 1, // выезжает к днищу зависшего борта
        Docked = 2,      // пристыкована к днищу
        Departing = 3,   // уезжает в парк (борт ещё заблокирован — решение пользователя)
    }

    /// <summary>
    /// Запись состояния одного пада в снапшоте.
    /// </summary>
    public struct PadStateEntry : INetworkSerializable
    {
        public FixedString32Bytes padId;
        public bool isOccupied;
        public bool isPending;
        public bool isAssigned;
        public ulong occupiedByClientId;   // 0 = никто (для NPC здесь npcInstanceId)
        public ulong assignedToClientId;   // 0 = никто (хост тоже 0 — отличает только isAssigned)
        // T-DOCKPAD02: явный флаг NPC-занятости вместо сентинл-бита в ulong
        // (игрок vs NPC перестал угадываться по `> 0x7FFF…`).
        public bool occupiedIsNpc;
        // T-DOCKPAD03: фаза платформы (DockPadPlatformPhase) + серверный старт фазы.
        public byte platformPhase;
        public float platformPhaseStart;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref padId);
            s.SerializeValue(ref isOccupied);
            s.SerializeValue(ref isPending);
            s.SerializeValue(ref isAssigned);
            s.SerializeValue(ref occupiedByClientId);
            s.SerializeValue(ref assignedToClientId);
            s.SerializeValue(ref occupiedIsNpc);
            s.SerializeValue(ref platformPhase);
            s.SerializeValue(ref platformPhaseStart);
        }
    }

    /// <summary>
    /// Снапшот всех падов станции — передаётся через ClientRpc.
    /// </summary>
    public struct PadStateSnapshot : INetworkSerializable
    {
        // T-CONSOLE01: был FixedString32Bytes (29 байт) — реальные id станций
        // (DockStation_Primium_farm_mega_1 = 31 байт) обрезались с Error в консоль.
        public FixedString64Bytes stationId;
        public int padCount;
        // Сериализуем как массив фиксированной длины (макс 32 пада)
        public PadStateEntry pad0, pad1, pad2, pad3, pad4, pad5, pad6, pad7;
        public PadStateEntry pad8, pad9, pad10, pad11, pad12, pad13, pad14, pad15;
        public PadStateEntry pad16, pad17, pad18, pad19, pad20, pad21, pad22, pad23;
        public PadStateEntry pad24, pad25, pad26, pad27, pad28, pad29, pad30, pad31;

        public PadStateEntry GetPad(int index)
        {
            return index switch
            {
                0 => pad0, 1 => pad1, 2 => pad2, 3 => pad3,
                4 => pad4, 5 => pad5, 6 => pad6, 7 => pad7,
                8 => pad8, 9 => pad9, 10 => pad10, 11 => pad11,
                12 => pad12, 13 => pad13, 14 => pad14, 15 => pad15,
                16 => pad16, 17 => pad17, 18 => pad18, 19 => pad19,
                20 => pad20, 21 => pad21, 22 => pad22, 23 => pad23,
                24 => pad24, 25 => pad25, 26 => pad26, 27 => pad27,
                28 => pad28, 29 => pad29, 30 => pad30, 31 => pad31,
                _ => default
            };
        }

        public void SetPad(int index, PadStateEntry entry)
        {
            switch (index)
            {
                case 0: pad0 = entry; break; case 1: pad1 = entry; break;
                case 2: pad2 = entry; break; case 3: pad3 = entry; break;
                case 4: pad4 = entry; break; case 5: pad5 = entry; break;
                case 6: pad6 = entry; break; case 7: pad7 = entry; break;
                case 8: pad8 = entry; break; case 9: pad9 = entry; break;
                case 10: pad10 = entry; break; case 11: pad11 = entry; break;
                case 12: pad12 = entry; break; case 13: pad13 = entry; break;
                case 14: pad14 = entry; break; case 15: pad15 = entry; break;
                case 16: pad16 = entry; break; case 17: pad17 = entry; break;
                case 18: pad18 = entry; break; case 19: pad19 = entry; break;
                case 20: pad20 = entry; break; case 21: pad21 = entry; break;
                case 22: pad22 = entry; break; case 23: pad23 = entry; break;
                case 24: pad24 = entry; break; case 25: pad25 = entry; break;
                case 26: pad26 = entry; break; case 27: pad27 = entry; break;
                case 28: pad28 = entry; break; case 29: pad29 = entry; break;
                case 30: pad30 = entry; break; case 31: pad31 = entry; break;
            }
        }

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref stationId);
            s.SerializeValue(ref padCount);
            s.SerializeValue(ref pad0); s.SerializeValue(ref pad1);
            s.SerializeValue(ref pad2); s.SerializeValue(ref pad3);
            s.SerializeValue(ref pad4); s.SerializeValue(ref pad5);
            s.SerializeValue(ref pad6); s.SerializeValue(ref pad7);
            s.SerializeValue(ref pad8); s.SerializeValue(ref pad9);
            s.SerializeValue(ref pad10); s.SerializeValue(ref pad11);
            s.SerializeValue(ref pad12); s.SerializeValue(ref pad13);
            s.SerializeValue(ref pad14); s.SerializeValue(ref pad15);
            s.SerializeValue(ref pad16); s.SerializeValue(ref pad17);
            s.SerializeValue(ref pad18); s.SerializeValue(ref pad19);
            s.SerializeValue(ref pad20); s.SerializeValue(ref pad21);
            s.SerializeValue(ref pad22); s.SerializeValue(ref pad23);
            s.SerializeValue(ref pad24); s.SerializeValue(ref pad25);
            s.SerializeValue(ref pad26); s.SerializeValue(ref pad27);
            s.SerializeValue(ref pad28); s.SerializeValue(ref pad29);
            s.SerializeValue(ref pad30); s.SerializeValue(ref pad31);
        }
    }

    /// <summary>
    /// Синхронизирует состояние всех падов станции между сервером и клиентами.
    /// Требует NetworkObject на том же GameObject (корень DockStation).
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class PadStateSync : NetworkBehaviour
    {
        [Header("Identity")]
        [Tooltip("Короткий id станции для снапшота (≤61 байт UTF-8). Пусто — берётся " +
                 "DockStationController.StationId, затем OuterCommZone.StationId, затем имя объекта.")]
        [SerializeField] private string stationIdOverride = "";

        [Header("Debug")]
        [SerializeField] private bool debugMode = true;

        // T-DOCK-14b: кеш id станции для снапшота.
        private FixedString64Bytes _stationIdFixed;
        private bool _stationIdResolved;

        /// <summary>Серверный кеш состояний падов.</summary>
        private readonly Dictionary<string, PadStateEntry> _serverState = new Dictionary<string, PadStateEntry>();

        /// <summary>Клиентский кеш (обновляется из ClientRpc).</summary>
        private readonly Dictionary<string, PadStateEntry> _clientState = new Dictionary<string, PadStateEntry>();

        /// <summary>Порядок падов (padId → индекс для снапшота).</summary>
        private string[] _padOrder;

        private DockingPadTriggerBox[] _triggerBoxes;
        private bool _initialized;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (IsServer)
            {
                InitializeFromScene();
            }
            else
            {
                // T-DOCKPAD02 (P1-11): серверный broadcast уходит только при серверном
                // спавне станции — поздний клиент/стриминг сцены навсегда видел всех «Free».
                // Клиент сам запрашивает снапшот (с ретраями, пока сервер не инициализировался).
                StartCoroutine(RequestSnapshotRetry());
            }
        }

        private System.Collections.IEnumerator RequestSnapshotRetry()
        {
            for (int i = 0; i < 10 && !_initialized; i++)
            {
                if (!IsSpawned) yield break;
                RequestSnapshotRpc();
                yield return new WaitForSeconds(1f);
            }
        }

        /// <summary>T-DOCKPAD02: клиент просит актуальный снапшот (поздний джоин/стриминг).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestSnapshotRpc(RpcParams rpcParams = default)
        {
            if (!IsServer || !_initialized) return;
            ulong targetClient = rpcParams.Receive.SenderClientId;
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            var targetParams = new RpcParams
            {
                Send = new RpcSendParams { Target = nm.RpcTarget.Single(targetClient, RpcTargetUse.Temp) }
            };
            SendSnapshotClientRpc(BuildSnapshot(), targetParams);
        }

        // ============================================================
        // INIT
        // ============================================================

        private void InitializeFromScene()
        {
            _triggerBoxes = GetComponentsInChildren<DockingPadTriggerBox>();
            if (_triggerBoxes == null || _triggerBoxes.Length == 0)
            {
                if (debugMode)
                    Debug.LogWarning($"[PadStateSync:{name}] No DockingPadTriggerBox in children");
                return;
            }

            if (_triggerBoxes.Length > 32)
            {
                Debug.LogError($"[PadStateSync:{name}] Too many pads ({_triggerBoxes.Length}), max 32 supported");
                return;
            }

            _padOrder = new string[_triggerBoxes.Length];
            _serverState.Clear();

            for (int i = 0; i < _triggerBoxes.Length; i++)
            {
                string pid = _triggerBoxes[i].PadId;
                _padOrder[i] = pid;
                _serverState[pid] = new PadStateEntry
                {
                    padId = pid,
                    isOccupied = false,
                    isPending = false,
                    isAssigned = false,
                    occupiedByClientId = 0,
                    assignedToClientId = 0
                };
            }

            _initialized = true;

            if (debugMode && ProjectC.Core.ProjectLog.Verbose)
                Debug.Log($"[PadStateSync:{name}] Initialized {_triggerBoxes.Length} pads");

            // Первичная рассылка клиентам
            BroadcastState();
        }

        // ============================================================
        // SERVER API
        // ============================================================

        /// <summary>
        /// Обновить состояние конкретного пада. Только сервер.
        /// После обновления автоматически рассылает снапшот клиентам.
        /// </summary>
        public void UpdatePadState(
            string padId,
            bool? isOccupied = null,
            bool? isPending = null,
            bool? isAssigned = null,
            ulong? occupiedByClientId = null,
            ulong? assignedToClientId = null,
            bool? occupiedIsNpc = null,
            byte? platformPhase = null,
            float? platformPhaseStart = null)
        {
            if (!IsServer)
            {
                Debug.LogError("[PadStateSync] UpdatePadState called on client — ignored");
                return;
            }
            if (!_serverState.TryGetValue(padId, out var entry))
            {
                if (debugMode && Debug.isDebugBuild)
                    Debug.Log($"[PadStateSync:{name}] Pad '{padId}' not found");
                return;
            }

            if (isOccupied.HasValue) entry.isOccupied = isOccupied.Value;
            if (isPending.HasValue) entry.isPending = isPending.Value;
            if (isAssigned.HasValue) entry.isAssigned = isAssigned.Value;
            if (occupiedByClientId.HasValue) entry.occupiedByClientId = occupiedByClientId.Value;
            if (assignedToClientId.HasValue) entry.assignedToClientId = assignedToClientId.Value;
            if (occupiedIsNpc.HasValue) entry.occupiedIsNpc = occupiedIsNpc.Value;
            if (platformPhase.HasValue) entry.platformPhase = platformPhase.Value;
            if (platformPhaseStart.HasValue) entry.platformPhaseStart = platformPhaseStart.Value;
            _serverState[padId] = entry;

            BroadcastState();
        }

        /// <summary>
        /// Сбросить все пады станции. Сервер.
        /// </summary>
        public void ClearAll()
        {
            if (!IsServer) return;
            foreach (var key in _serverState.Keys)
            {
                var entry = _serverState[key];
                entry.isOccupied = false;
                entry.isPending = false;
                entry.isAssigned = false;
                entry.occupiedByClientId = 0;
                entry.assignedToClientId = 0;
                entry.occupiedIsNpc = false;
                entry.platformPhase = (byte)DockPadPlatformPhase.Parked;
                entry.platformPhaseStart = 0f;
                _serverState[key] = entry;
            }
            BroadcastState();
        }

        /// <summary>
        /// Разослать текущий снапшот всем клиентам.
        /// </summary>
        private void BroadcastState()
        {
            if (!IsServer || !_initialized) return;
            SyncStateClientRpc(BuildSnapshot());
        }

        /// <summary>T-DOCKPAD02: собрать снапшот из серверного состояния (broadcast + точечная пересылка).</summary>
        private PadStateSnapshot BuildSnapshot()
        {
            var snapshot = new PadStateSnapshot
            {
                stationId = ResolveStationId(),
                padCount = _padOrder != null ? _padOrder.Length : 0
            };

            if (_padOrder != null)
            {
                for (int i = 0; i < _padOrder.Length; i++)
                {
                    if (_serverState.TryGetValue(_padOrder[i], out var entry))
                        snapshot.SetPad(i, entry);
                }
            }

            return snapshot;
        }

        /// <summary>
        /// Id станции для снапшота. Раньше брался из имени GameObject, но имена ферм
        /// после структуризации ("02_Ферма Примума 0_2" — 32 байта UTF-8) не влезают
        /// в FixedString32Bytes (29 байт) и роняли BroadcastState с ArgumentException.
        /// T-CONSOLE01: реальные stationId ассетов длиннее 29 байт — поле расширено
        /// до FixedString64Bytes (61 байт), обрезка осталась только страховкой.
        /// </summary>
        private FixedString64Bytes ResolveStationId()
        {
            if (_stationIdResolved) return _stationIdFixed;
            _stationIdResolved = true;

            string id = stationIdOverride;
            if (string.IsNullOrEmpty(id))
            {
                var station = GetComponent<DockStationController>();
                if (station == null) station = GetComponentInParent<DockStationController>();
                if (station != null) id = station.StationId;
            }
            if (string.IsNullOrEmpty(id))
            {
                var zone = GetComponent<OuterCommZone>();
                if (zone != null) id = zone.StationId;
            }
            if (string.IsNullOrEmpty(id)) id = name;

            _stationIdFixed = ToFixedString64(id);

            if (debugMode && ProjectC.Core.ProjectLog.Verbose)
                Debug.Log($"[PadStateSync:{name}] stationId='{_stationIdFixed}'");

            return _stationIdFixed;
        }

        /// <summary>
        /// Безопасная конвертация в FixedString64Bytes: длинное значение обрезается
        /// по границе UTF-8 символа, а не бросает ArgumentException.
        /// </summary>
        private static FixedString64Bytes ToFixedString64(string value)
        {
            if (string.IsNullOrEmpty(value)) return default;

            int max = FixedString64Bytes.UTF8MaxLengthInBytes;
            if (Encoding.UTF8.GetByteCount(value) <= max)
                return new FixedString64Bytes(value);

            int bytes = 0;
            int i = 0;
            while (i < value.Length)
            {
                char c = value[i];
                int charBytes;
                int charLength = 1;
                if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    charBytes = 4;
                    charLength = 2;
                }
                else
                {
                    charBytes = c < 0x80 ? 1 : c < 0x800 ? 2 : 3;
                }

                if (bytes + charBytes > max) break;
                bytes += charBytes;
                i += charLength;
            }

            string trimmed = value.Substring(0, i);
            // T-CONSOLE01: была LogError на каждом новом типе станций; обрезка —
            // штатная страховка, не ошибка состояния сети.
            Debug.LogWarning($"[PadStateSync] station id '{value}' exceeds {max} UTF-8 bytes; truncated to '{trimmed}'");
            return new FixedString64Bytes(trimmed);
        }

        // ============================================================
        // CLIENT RPC
        // ============================================================

        [Rpc(SendTo.NotServer)]
        private void SyncStateClientRpc(PadStateSnapshot snapshot)
        {
            ApplySnapshot(snapshot);
        }

        /// <summary>T-DOCKPAD02: точечная пересылка снапшота по запросу клиента (RequestSnapshotRpc).</summary>
        [Rpc(SendTo.SpecifiedInParams)]
        private void SendSnapshotClientRpc(PadStateSnapshot snapshot, RpcParams rpcParams = default)
        {
            ApplySnapshot(snapshot);
        }

        private void ApplySnapshot(PadStateSnapshot snapshot)
        {
            _clientState.Clear();
            for (int i = 0; i < snapshot.padCount; i++)
            {
                var entry = snapshot.GetPad(i);
                _clientState[entry.padId.ToString()] = entry;
            }
            _initialized = true;
        }

        // ============================================================
        // CLIENT + SERVER API
        // ============================================================

        /// <summary>
        /// Получить состояние пада по padId. На клиенте — из снапшота,
        /// на сервере — из server-state.
        /// </summary>
        public PadStateEntry? GetState(string padId)
        {
            if (!_initialized) return null;

            if (IsServer)
            {
                if (_serverState.TryGetValue(padId, out var entry))
                    return entry;
            }
            else
            {
                if (_clientState.TryGetValue(padId, out var entry))
                    return entry;
            }
            return null;
        }

        /// <summary>
        /// Для отладки: получить все padId в порядке индекса.
        /// </summary>
        public string[] GetPadIds()
        {
            if (_padOrder != null) return _padOrder;
            if (!_initialized) return System.Array.Empty<string>();
            // Клиент: извлекаем из clientState
            var ids = new string[_clientState.Count];
            int idx = 0;
            foreach (var kv in _clientState)
                ids[idx++] = kv.Key;
            return ids;
        }
    }
}
