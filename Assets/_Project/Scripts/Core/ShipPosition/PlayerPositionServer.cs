// =====================================================================================
// PlayerPositionServer.cs — persistence позиций игроков (T-PLAYER-PERSIST)
// =====================================================================================
// Документация:
//   • docs/Character/respawn/04_PLAYER_SHIP_PERSISTENCE_FINAL.md
//
// Server-only singleton. DontDestroyOnLoad.
// Save: вызывается из ShipPositionServer (единый write с ships).
// Restore: вызывается из NetworkPlayer.RestorePlayerPositionCoroutine.
// =====================================================================================

using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using ProjectC.Admin;
using ProjectC.Network;
using ProjectC.Player;

namespace ProjectC.Core.ShipPosition
{
    /// <summary>
    /// T-PLAYER-PERSIST: Server-only persistence позиций игроков.
    /// Save: каждые 5s, данные через ShipPositionServer (единый write).
    /// Restore: при OnNetworkSpawn игрока (5s delay).
    /// </summary>
    public class PlayerPositionServer : MonoBehaviour
    {
        public static PlayerPositionServer Instance { get; private set; }

        [SerializeField] private bool _debugMode = true;

        // ── pending data (забирается ShipPositionServer для единого write) ──
        private List<PlayerPositionSaveData> _pendingPlayers = new();
        private readonly object _pendingLock = new();

        // ── saved data (загружается из ShipPositionServer.RestoreCoroutine) ──
        private List<PlayerPositionSaveData> _savedPlayers = new();
        private bool _dataLoaded;

        // T-FO-SAVE-GUARD: последние валидные позиции (анти-отравление сейва).
        // Мир без граунда (платформы/палубы на 1000–2500): соскользнувший игрок
        // падает километры до deathY, а автосейв каждые 5с пишет точку в падении
        // поверх хорошей — следующий заход спавнит в пустоту. Держим последнюю
        // хорошую точку, пока игрок активно падает.
        private readonly Dictionary<ulong, Vector3> _lastGoodPositions = new();
        // T-CONSOLE01: клиенты, уже получившие варнинг о падении в этом эпизоде —
        // без этого LogWarning стрелял на КАЖДЫЙ тик сбора (~45 шт. за сессию).
        private readonly HashSet<ulong> _fallingWarned = new HashSet<ulong>();
        // Падение глубже этого за один тик сбора (~5с) считается невалидным.
        // Пешком: прыжки/ступеньки дают метры; 60м/тик = ~12м/с sustained = падение.
        // На корабле (inShip) гард не применяется — вертикальная скорость кораблей
        // законна, позиция вships всё равно резолвится через exit живого корабля.
        private const float MaxFallPerCollectTick = 60f;

        private void Awake()
        {
            if (Instance != null) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        /// <summary>
        /// Вызывается из ShipPositionServer.Update (каждые 5s) для сбора данных.
        /// </summary>
        public void CollectPlayers()
        {
            if (!IsServerSafe()) return;

            // T-PERF41: берем подключённых игроков через ConnectedClientsList вместо
            // FindObjectsByType<NetworkPlayer>() по 150k объектам сцены каждые 5 с.
            var nm = NetworkManager.Singleton;
            var clients = nm != null ? nm.ConnectedClientsList : null;
            int clientCount = clients != null ? clients.Count : 0;
            var collected = new List<PlayerPositionSaveData>(Mathf.Max(1, clientCount));

            for (int i = 0; i < clientCount; i++)
            {
                var playerObj = clients[i]?.PlayerObject;
                if (playerObj == null || !playerObj.TryGetComponent(out NetworkPlayer np) || !np.IsSpawned) continue;
                if (np.TryGetComponent<NetworkPlayerSpawner>(out _)) continue; // scene-placed ghost

                bool inShip = np.IsInShip;
                string shipId = "";
                if (inShip && np.CurrentShip != null)
                    shipId = np.CurrentShip.ShipPersistentId;

                Vector3 pos = np.GetEffectivePosition();

                // T-VOX22: контекст локации игрока. Внутри шахты пишем LocationContext=Mine,
                // pairId и локальную позу относительно mine-якоря (FO-safe, как shipLocalPose);
                // px/py/pz остаются поверхностным якорем-фолбэком (не void при отказе restore).
                int locationContext = 0;
                string minePairId = "";
                bool hasMineLocalPose = false;
                Vector3 mineLocalPos = Vector3.zero;
                Quaternion mineLocalRot = Quaternion.identity;
                bool inMine = ProjectC.World.VoxelMine.MinePortalService.TryGetMineSavePose(
                    np, out string savePairId, out Vector3 saveLocalPos, out Quaternion saveLocalRot,
                    out Vector3 mineSurfacePos);
                if (inMine)
                {
                    pos = mineSurfacePos;
                    locationContext = 1;
                    minePairId = savePairId;
                    hasMineLocalPose = true;
                    mineLocalPos = saveLocalPos;
                    mineLocalRot = saveLocalRot;
                }

                // T-PAROM-21: стоял на кабинке парома — ссылка на ветку.
                // Carry owner-side, сервер опору remote-клиентов не знает:
                // определяем сами probe-ом (дешево, раз в 5 с).
                string routeId = "";
                if (!inShip && !inMine)
                    ProjectC.World.Parom.ParomRoute.TryResolveRouteId(pos, out routeId);

                // T-SHIPDECK-01: стоял пешком на палубе корабля (вышел по F в полёте).
                // inShip=false — без этой записи рестарт ставит игрока в пустоту точки
                // палубы, а корабль ресторится позже (6с) и уже не под ним.
                string deckShipId = "";
                ShipController deckShip = null;
                if (!inShip && !inMine)
                {
                    ShipController.TryResolveDeckShip(pos, out deckShip);
                    if (deckShip != null) deckShipId = deckShip.ShipPersistentId;
                }

                // T-SHIPDECK-03: сохраняем позу в локальных координатах корабля.
                // Мировая точка после ребейса/полёта бесполезна как «место на палубе»,
                // а локальная переживает и FO, и движение судна.
                ShipController poseShip = inShip ? np.CurrentShip : deckShip;
                Vector3 shipLocalPos = Vector3.zero;
                Quaternion shipLocalRot = Quaternion.identity;
                bool hasShipLocalPose = poseShip != null && poseShip.TryGetLocalPose(
                    np.transform.position, np.transform.rotation,
                    out shipLocalPos, out shipLocalRot);

                // T-FO-SAVE-GUARD: пеший игрок в активном падении — пишем последнюю
                // хорошую точку вместо точки в пустоте, хорошую обновляем только
                // валидными сэмплами. Приземлился/телепортировался на твёрдое —
                // падение прекратилось, сейв возобновляется сам.
                // T-FO-SAVE-GUARD-FIX: опора под ногами — валидный сэмпл по определению.
                // Без этой ветки отравленная точка (спавн в воздухе) блокировала
                // обновление навсегда: curY всегда ниже goodY-60, сейв вечно писал
                // воздух, и каждый следующий старт снова падал в пустоту.
                ulong cid = np.OwnerClientId;
                var controller = np.GetComponent<CharacterController>();
                // T-CONSOLE01: в ноклипе CharacterController выключен (AdminMoveCheats),
                // grounded всегда false, и штатный спуск выглядел как падение.
                // Активный ноклип = позиция под намеренным контролем игрока —
                // валидный сэмпл наравне с опорой. На чистом сервере компонента
                // у удалённого клиента нет (ноклип — локальный чит хоста).
                bool noclip = np.TryGetComponent<AdminMoveCheats>(out var moveCheats) && moveCheats.Noclip;
                bool grounded = noclip || (controller != null && controller.enabled && controller.isGrounded);
                if (!inShip && !grounded && _lastGoodPositions.TryGetValue(cid, out Vector3 good))
                {
                    if (pos.y < good.y - MaxFallPerCollectTick)
                    {
                        if (_fallingWarned.Add(cid))
                            Debug.LogWarning($"[PlayerPositionServer] T-FO-SAVE-GUARD falling, keep last good: client={cid} curY={pos.y:F1} goodY={good.y:F1}");
                        pos = good;
                    }
                    else
                    {
                        _lastGoodPositions[cid] = pos;
                        _fallingWarned.Remove(cid);
                    }
                }
                else
                {
                    _lastGoodPositions[cid] = pos;
                    _fallingWarned.Remove(cid);
                }

                collected.Add(new PlayerPositionSaveData
                {
                    clientId = np.OwnerClientId,
                    px = pos.x, py = pos.y, pz = pos.z,
                    inShip = inShip,
                    shipPersistentId = shipId,
                    platformRouteId = routeId,
                    platformShipId = deckShipId,
                    hasShipLocalPose = hasShipLocalPose,
                    shipLocalX = shipLocalPos.x, shipLocalY = shipLocalPos.y, shipLocalZ = shipLocalPos.z,
                    shipLocalQx = shipLocalRot.x, shipLocalQy = shipLocalRot.y,
                    shipLocalQz = shipLocalRot.z, shipLocalQw = shipLocalRot.w,
                    locationContext = locationContext,
                    minePairId = minePairId,
                    hasMineLocalPose = hasMineLocalPose,
                    mineLocalX = mineLocalPos.x, mineLocalY = mineLocalPos.y, mineLocalZ = mineLocalPos.z,
                    mineLocalQx = mineLocalRot.x, mineLocalQy = mineLocalRot.y,
                    mineLocalQz = mineLocalRot.z, mineLocalQw = mineLocalRot.w,
                    savedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                });
            }

            lock (_pendingLock)
            {
                _pendingPlayers = collected;
            }

            if (_debugMode && ProjectC.Core.ProjectLog.Verbose)
                Debug.Log($"[PlayerPositionServer] Collected {collected.Count} players for save");
        }

        /// <summary>
        /// Вызывается из ShipPositionServer для получения pending players.
        /// </summary>
        public List<PlayerPositionSaveData> GetPendingPlayers()
        {
            lock (_pendingLock)
            {
                return new List<PlayerPositionSaveData>(_pendingPlayers);
            }
        }

        /// <summary>
        /// T-FO-SAVE-GUARD-FIX: сдвиг кэша «последней хорошей» точки вместе с миром.
        /// Кэш хранит локальные координаты между кадрами; после ребейса (вертикальный
        /// сдвиг достигает 768–2560 м) сравнение в CollectPlayers видит ложное падение
        /// и пишет в ShipPositions.json ДОсдвиговую точку вместе с НОВЫМ rbx — следующий
        /// старт спавнит игрока в воздухе над городом, падение самоподдерживается через
        /// сессии, а no_rebase_plan в логе — лишь симптом «фокус уже у нуля».
        /// Вызывается из GlobalMotionControlledRebaseSlice на обоих путях (+T и -T).
        /// Кэш pending сдвигать не нужно: CollectPlayers и запись файла — один синхронный вызов.
        /// </summary>
        public int ApplyRebaseTranslation(Vector3 translation)
        {
            if (_lastGoodPositions.Count == 0) return 0;
            int shifted = 0;
            var keys = new List<ulong>(_lastGoodPositions.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                if (!_lastGoodPositions.TryGetValue(keys[i], out Vector3 point)) continue;
                _lastGoodPositions[keys[i]] = point + translation;
                shifted++;
            }
            return shifted;
        }

        public void BeginRestore()
        {
            _dataLoaded = false;
            _savedPlayers = new List<PlayerPositionSaveData>();
            lock (_pendingLock)
            {
                _pendingPlayers = new List<PlayerPositionSaveData>();
            }
            _lastGoodPositions.Clear();
            _fallingWarned.Clear();
        }


        /// <summary>
        /// T-PLAYER-PERSIST (D12): загрузить players из ShipPositionServer.RestoreCoroutine.
        /// Вызывается один раз при старте сервера после загрузки ShipPositions.json.
        /// </summary>
        public void LoadSavedPlayers(List<PlayerPositionSaveData> players)
        {
            _savedPlayers = players ?? new List<PlayerPositionSaveData>();
            _dataLoaded = true;
            if (_debugMode)
                Debug.Log($"[PlayerPositionServer] Loaded {_savedPlayers.Count} saved players from ShipPositions.json");
        }

        /// <summary>
        /// Сигнал: ShipPositionServer.RestoreCoroutine завершил загрузку данных.
        /// NetworkPlayer.RestorePlayerPositionCoroutine ждёт этого флага.
        /// </summary>
        public bool DataLoaded => _dataLoaded;

        /// <summary>
        /// Возвращает true, если для clientId загружена сохранённая позиция.
        /// Используется ClientSceneLoader, чтобы не перезаписать restore дефолтным spawn.
        /// </summary>
        public bool HasSavedPlayer(ulong clientId)
        {
            return _dataLoaded && _savedPlayers.Exists(p => p.clientId == clientId);
        }

        /// <summary>
        /// Restore позиции игрока при connect.
        /// </summary>
        /// <returns>true если restore выполнен (teleport).</returns>
        public bool RestorePlayer(NetworkPlayer np)
        {
            if (!IsServerSafe()) return false;

            ulong clientId = np.OwnerClientId;

            // Ищем по clientId среди _savedPlayers
            var match = _savedPlayers.Find(p => p.clientId == clientId);
            if (match == null)
            {
                if (_debugMode)
                    Debug.Log($"[PlayerPositionServer] No save for client={clientId} — standard spawn");
                return false;
            }

            Vector3 targetPos;

            // T-VOX22: игрок был в шахте — восстановление в шахте по pairId и локальной
            // позе относительно mine-якоря; при отказе (сцена/мир/поза недоступны) —
            // обычный fallback на px/py/pz (поверхностный якорь), никогда не void.
            if (match.locationContext == 1 && !string.IsNullOrEmpty(match.minePairId))
            {
                bool hasMinePose = match.hasMineLocalPose
                    && float.IsFinite(match.mineLocalX) && float.IsFinite(match.mineLocalY)
                    && float.IsFinite(match.mineLocalZ) && float.IsFinite(match.mineLocalQx)
                    && float.IsFinite(match.mineLocalQy) && float.IsFinite(match.mineLocalQz)
                    && float.IsFinite(match.mineLocalQw);
                Vector3 minePos = hasMinePose
                    ? new Vector3(match.mineLocalX, match.mineLocalY, match.mineLocalZ)
                    : Vector3.zero;
                Quaternion mineRot = hasMinePose
                    ? new Quaternion(match.mineLocalQx, match.mineLocalQy, match.mineLocalQz, match.mineLocalQw)
                    : Quaternion.identity;
                if (ProjectC.World.VoxelMine.MinePortalService.TryRestoreLegacyPlayer(
                        np, match.minePairId, hasMinePose, minePos, mineRot))
                {
                    if (_debugMode)
                        Debug.Log($"[PlayerPositionServer] T-VOX22 Player {clientId} restored to mine '{match.minePairId}'");
                    return true;
                }

                if (_debugMode)
                    Debug.LogWarning($"[PlayerPositionServer] T-VOX22 mine restore '{match.minePairId}' failed for client={clientId} — fallback to surface anchor");
            }

            if (match.inShip && !string.IsNullOrEmpty(match.shipPersistentId))
            {
                // Игрок был на корабле — ищем корабль
                var allShips = FindObjectsByType<ShipController>();
                var ship = Array.Find(allShips, s => s.IsSpawned && s.ShipPersistentId == match.shipPersistentId);

                if (ship != null)
                {
                    targetPos = PlaceOnShip(np, ship, match);
                    if (_debugMode)
                        Debug.Log($"[PlayerPositionServer] Player {clientId} restored to ship '{match.shipPersistentId}' at {targetPos}");
                    return true;
                }

                if (_debugMode)
                    Debug.Log($"[PlayerPositionServer] Player {clientId} was in ship '{match.shipPersistentId}' but ship not found — fallback to saved pos");
            }

            // T-PAROM-21: стоял на кабинке — на ЖИВУЮ позицию (s уже восстановлен
            // T-PAROM-20; при живом сервере сейв вообще не читается). Кэш carry
            // переинициализируем — иначе догоняющий рывок. Нет ветки — фолбэк ниже.
            if (!string.IsNullOrEmpty(match.platformRouteId))
            {
                var allRoutes = FindObjectsByType<ProjectC.World.Parom.ParomRoute>();
                var route = Array.Find(allRoutes, r => r.IsSpawned && r.RouteId == match.platformRouteId);
                if (route != null && route.TrolleyTransform != null)
                {
                    Vector3 boardPos = route.GetBoardingPoint();
                    TeleportPlayer(np, boardPos);
                    np.BindRiddenPlatform(route.TrolleyTransform);
                    if (_debugMode)
                        Debug.Log($"[PlayerPositionServer] Player {clientId} restored to parom '{match.platformRouteId}' at {boardPos}");
                    return true;
                }

                if (_debugMode)
                    Debug.Log($"[PlayerPositionServer] Player {clientId} was on parom '{match.platformRouteId}' but route not found — fallback to saved pos");
            }

            // T-SHIPDECK-01: стоял пешком на палубе корабля — на ЖИВУЮ палубу.
            // Этот путь ждёт DataLoaded/RestoreCompleted, т.е. корабль уже в точке сейва.
            if (!match.inShip && !string.IsNullOrEmpty(match.platformShipId))
            {
                var deckShips = FindObjectsByType<ShipController>();
                var deckShip = Array.Find(deckShips, s => s.IsSpawned && s.ShipPersistentId == match.platformShipId);
                if (deckShip != null)
                {
                    Vector3 deckPos = PlaceOnShip(np, deckShip, match);
                    if (_debugMode)
                        Debug.Log($"[PlayerPositionServer] Player {clientId} restored to deck of ship '{match.platformShipId}' at {deckPos}");
                    return true;
                }

                if (_debugMode)
                    Debug.Log($"[PlayerPositionServer] Player {clientId} was on deck of '{match.platformShipId}' but ship not found — fallback to saved pos");
            }

            // Fallback: сохранённая позиция
            targetPos = new Vector3(match.px, match.py, match.pz);
            TeleportPlayer(np, targetPos);
            if (_debugMode)
                Debug.Log($"[PlayerPositionServer] Player {clientId} restored to position {targetPos}");
            return true;
        }

        /// <summary>T-ADM-03: сеттер для AdminLogBus (мастер-mute). Поле и if'ы не трогаем.</summary>
        public void SetDebugMode(bool v) => _debugMode = v;

        /// <summary>
        /// T-ADM-05: админ-телепорт игрока по clientId (только сервер).
        /// Возвращает false вне сервера или если игрок не найден.
        /// </summary>
        public bool AdminTeleportPlayer(ulong clientId, Vector3 position)
        {
            if (!IsServerSafe()) return false;
            var all = FindObjectsByType<NetworkPlayer>();
            for (int i = 0; i < all.Length; i++)
            {
                var np = all[i];
                if (np != null && np.IsSpawned && np.OwnerClientId == clientId)
                {
                    TeleportPlayer(np, position);
                    if (_debugMode)
                        Debug.Log($"[PlayerPositionServer] Admin teleport client={clientId} to {position}");
                    return true;
                }
            }
            if (_debugMode)
                Debug.LogWarning($"[PlayerPositionServer] Admin teleport: client={clientId} not found");
            return false;
        }

        private void TeleportPlayer(NetworkPlayer np, Vector3 position)
            => TeleportPlayer(np, position, np.transform.rotation);

        private void TeleportPlayer(NetworkPlayer np, Vector3 position, Quaternion rotation)
        {
            var controller = np.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            np.transform.SetPositionAndRotation(position, rotation);
            if (controller != null) controller.enabled = true;
            Physics.SyncTransforms();
        }

        /// <summary>
        /// T-SHIPDECK-03: поставить игрока на ЖИВОЙ корабль в сохранённую локальную
        /// позу (туда, где он стоял). Старый сейв без позы — прежний GetExitPosition.
        /// Возвращает фактическую мировую точку.
        /// </summary>
        private static Vector3 PlaceOnShip(NetworkPlayer np, ShipController ship, PlayerPositionSaveData match)
        {
            Transform root = ship.ShipRoot;
            Vector3 target = ship.GetExitPosition();
            Quaternion rotation = np.transform.rotation;

            if (match.hasShipLocalPose && float.IsFinite(match.shipLocalX) &&
                float.IsFinite(match.shipLocalY) && float.IsFinite(match.shipLocalZ) &&
                float.IsFinite(match.shipLocalQx) && float.IsFinite(match.shipLocalQy) &&
                float.IsFinite(match.shipLocalQz) && float.IsFinite(match.shipLocalQw))
            {
                var localPos = new Vector3(match.shipLocalX, match.shipLocalY, match.shipLocalZ);
                var localRot = new Quaternion(match.shipLocalQx, match.shipLocalQy,
                    match.shipLocalQz, match.shipLocalQw);
                if (localRot.x * localRot.x + localRot.y * localRot.y +
                    localRot.z * localRot.z + localRot.w * localRot.w > 0.25f)
                {
                    Vector3 candidate = root.TransformPoint(localPos);
                    if (float.IsFinite(candidate.x) && float.IsFinite(candidate.y) &&
                        float.IsFinite(candidate.z) &&
                        (candidate - root.position).sqrMagnitude < 1000000f)
                    {
                        target = candidate;
                        rotation = (root.rotation * localRot).normalized;
                    }
                }
            }

            var controller = np.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            np.transform.SetPositionAndRotation(target, rotation);
            if (controller != null) controller.enabled = true;
            Physics.SyncTransforms();
            np.BindRiddenPlatform(root);
            return target;
        }

        private static bool IsServerSafe()
        {
            var nm = NetworkManager.Singleton;
            return nm != null && nm.IsServer;
        }
    }
}
