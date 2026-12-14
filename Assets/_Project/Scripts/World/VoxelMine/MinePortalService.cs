using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectC.Combat;
using ProjectC.Player;
using ProjectC.World.FloatingOrigin;
using ProjectC.World.FloatingOrigin.Network;

namespace ProjectC.World.VoxelMine
{
    // Действие серверной команды портала владельцу (прецедент GatherResultCode : byte).
    public enum MinePortalAction : byte
    {
        EnterMine = 0,  // грузи MineScene, перевяжись на фрейм mine, доложи Arrived(true)
        ExitMine = 1,   // перевяжись на фрейм 1 (поверхность), доложи Arrived(false)
        Denied = 2,     // отказ валидации, причина в reason
        Interrupted = 3, // сервер прервал переход (таймаут/откат)
    }

    // Портальный сервис отдельной сцены шахты (T-VOX10b, план v2 §9).
    // Логика выверена аудитом FO: серверный StopServer -> загрузка сцены ->
    // RegisterFrame(2) -> ожидание inactive -> Unbind -> MoveGameObjectToScene ->
    // Bind(2) -> Arrived -> серверный StartWorldStream(явный global dest, Owner).
    // RPC живут на существующем NetworkPlayer (новый NO = fail-closed гейт B на старте).
    // Один компонент на peer (DontDestroyOnLoad), создаётся интеракторами якорей.
    public sealed class MinePortalService : MonoBehaviour
    {
        public const int MineFrameId = 2;
        public const float PortalInteractRange = 5f;
        private const float MineFrameExtent = 1000000f;
        private const float TransferTimeoutSeconds = 20f;
        private const float WatchIntervalSeconds = 0.5f;

        private static MinePortalService _instance;
        public static MinePortalService Instance
        {
            get { return _instance; }
        }

        public static PortalPairRegistry Registry { get; private set; }
        public static VoxelMineConfig Config { get; private set; }

        public static MinePortalService Ensure(PortalPairRegistry registry, VoxelMineConfig config)
        {
            if (registry != null)
            {
                Registry = registry;
            }

            if (config != null)
            {
                Config = config;
            }

            if (_instance != null)
            {
                return _instance;
            }

            GameObject go = new GameObject("MinePortalService");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<MinePortalService>();
            return _instance;
        }

        private enum ServerPhase
        {
            Overworld,
            PendingEnter,
            InMine,
            PendingExit,
        }

        private sealed class ServerContext
        {
            public string PairId = "";
            public ServerPhase Phase = ServerPhase.Overworld;
            public float PendingSince;
            public bool ArrivedProcessed;
        }

        private readonly Dictionary<ulong, ServerContext> _serverContexts = new Dictionary<ulong, ServerContext>();
        private readonly List<MinePortalAnchor> _anchors = new List<MinePortalAnchor>();
        private readonly HashSet<string> _visualLoadStarted = new HashSet<string>();

        private bool _localInMine;
        private string _localPairId = "";
        private bool _localTransition;
        private float _watchAccumulator;
        private bool _serverOccupied;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }

            _instance = this;
            SceneManager.sceneLoaded += OnSceneLoaded;
            // T-VOX11: провайдер занятости для fail-closed ветки co-shift в слайсе.
            GlobalMotionControlledRebaseSlice.MineOccupiedProbe = () =>
            {
                NetworkManager nm2 = NetworkManager.Singleton;
                return nm2 != null && nm2.IsServer ? _serverOccupied : _localInMine;
            };
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode)
        {
            RefreshAnchorsInScene(scene);
        }

        // ---------- якоря ----------

        public void RegisterAnchor(MinePortalAnchor anchor)
        {
            if (anchor != null && !_anchors.Contains(anchor))
            {
                _anchors.Add(anchor);
            }
        }

        public void UnregisterAnchor(MinePortalAnchor anchor)
        {
            if (anchor != null)
            {
                _anchors.Remove(anchor);
            }
        }

        private void RefreshAnchorsInScene(UnityEngine.SceneManagement.Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return;
            }

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (MinePortalAnchor anchor in root.GetComponentsInChildren<MinePortalAnchor>(true))
                {
                    RegisterAnchor(anchor);
                }
            }
        }

        public MinePortalAnchor FindAnchor(string pairId, string anchorId)
        {
            for (int i = _anchors.Count - 1; i >= 0; i--)
            {
                if (_anchors[i] == null)
                {
                    _anchors.RemoveAt(i);
                }
            }

            for (int i = 0; i < _anchors.Count; i++)
            {
                MinePortalAnchor a = _anchors[i];
                if (a.PairId == pairId && a.AnchorId == anchorId)
                {
                    return a;
                }
            }

            // Скан загруженных сцен (якорь мог появиться до подписки/в другой сцене).
            for (int s = 0; s < SceneManager.sceneCount; s++)
            {
                RefreshAnchorsInScene(SceneManager.GetSceneAt(s));
            }

            for (int i = 0; i < _anchors.Count; i++)
            {
                MinePortalAnchor a = _anchors[i];
                if (a.PairId == pairId && a.AnchorId == anchorId)
                {
                    return a;
                }
            }

            return null;
        }

        // Для F-цепочки NetworkPlayer: ближайший якорь любой пары в радиусе.
        public static bool TryGetNearestPortalPair(Vector3 position, float range, out string pairId)
        {
            pairId = "";
            MinePortalService svc = _instance;
            if (svc == null)
            {
                return false;
            }

            float best = range;
            MinePortalAnchor found = null;
            for (int i = 0; i < svc._anchors.Count; i++)
            {
                MinePortalAnchor a = svc._anchors[i];
                if (a == null)
                {
                    continue;
                }

                float d = Vector3.Distance(position, a.transform.position);
                if (d < best)
                {
                    best = d;
                    found = a;
                }
            }

            if (found == null)
            {
                return false;
            }

            pairId = found.PairId;
            return true;
        }

        public static bool IsNearMinePortal(Vector3 position, float range)
        {
            string ignored;
            return TryGetNearestPortalPair(position, range, out ignored);
        }

        // ---------- объём шахты (позиционный детект; не залипает при смерти/дисконнекте) ----------

        private void GetMineVolumeBounds(PortalPair pair, out Vector3 min, out Vector3 max)
        {
            min = Vector3.zero;
            max = Vector3.zero;
            MinePortalAnchor mineAnchor = FindAnchor(pair.PairId, pair.MineAnchorId);
            if (mineAnchor == null)
            {
                return;
            }

            int sizeX = 64, sizeY = 40, sizeZ = 64;
            int entranceX = 32, entranceFloorY = 10, entranceZ = 32;
            if (Config != null)
            {
                VoxelWorldSpec spec = Config.ToSpec();
                sizeX = spec.SizeX;
                sizeY = spec.SizeY;
                sizeZ = spec.SizeZ;
                entranceX = Config.EntranceCenterX;
                entranceFloorY = Config.EntranceFloorY;
                entranceZ = Config.EntranceCenterZ;
            }

            // Mine-якорь авторится на полу камеры входа (local ~(entranceX, floorY+0.3, entranceZ)).
            min = mineAnchor.transform.position - new Vector3(entranceX, entranceFloorY + 0.3f, entranceZ);
            max = min + new Vector3(sizeX, sizeY, sizeZ);
        }

        public bool IsPositionInMineVolume(PortalPair pair, Vector3 position, float margin)
        {
            Vector3 min, max;
            GetMineVolumeBounds(pair, out min, out max);
            if (max == Vector3.zero)
            {
                return false;
            }

            return position.x >= min.x - margin && position.x <= max.x + margin
                && position.y >= min.y - margin && position.y <= max.y + margin
                && position.z >= min.z - margin && position.z <= max.z + margin;
        }

        // Хук сейва (T-VOX10d): позиция внутри шахты подменяется живым якорем поверхности.
        public static bool TryGetSurfaceSavePosition(NetworkPlayer player, out Vector3 surfacePosition)
        {
            surfacePosition = Vector3.zero;
            MinePortalService svc = _instance;
            if (svc == null || player == null || Registry == null)
            {
                return false;
            }

            foreach (PortalPair pair in Registry.Pairs)
            {
                if (!svc.IsPositionInMineVolume(pair, player.transform.position, 0f))
                {
                    continue;
                }

                MinePortalAnchor surface = svc.FindAnchor(pair.PairId, pair.SurfaceAnchorId);
                if (surface == null)
                {
                    return false;
                }

                surfacePosition = surface.transform.position;
                return true;
            }

            return false;
        }

        // ---------- серверная часть (вызывается из NetworkPlayer RPC) ----------

        public static void HandleRequest(NetworkPlayer player, string pairId)
        {
            MinePortalService svc = Ensure(null, null);
            svc.ServerHandleRequest(player, pairId ?? "");
        }

        public static void HandleArrived(NetworkPlayer player, string pairId, bool enteredMine)
        {
            MinePortalService svc = Ensure(null, null);
            svc.ServerHandleArrived(player, pairId ?? "", enteredMine);
        }

        private void ServerHandleRequest(NetworkPlayer player, string pairId)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || player == null)
            {
                return;
            }

            PortalPair pair = Registry != null ? Registry.FindById(pairId) : null;
            if (pair == null)
            {
                Deny(player, pairId, "пара порталов не найдена");
                return;
            }

            if (player.IsInShip)
            {
                Deny(player, pairId, "в корабле портал недоступен");
                return;
            }

            if (!player.InputEnabled)
            {
                Deny(player, pairId, "ввод отключён");
                return;
            }

            PlayerTarget target = player.GetComponent<PlayerTarget>();
            if (target != null && !target.IsAlive())
            {
                Deny(player, pairId, "игрок мёртв");
                return;
            }

            ulong cid = player.OwnerClientId;
            ServerContext ctx;
            bool hasCtx = _serverContexts.TryGetValue(cid, out ctx);
            bool inMine = hasCtx && ctx.Phase == ServerPhase.InMine;
            if (hasCtx && (ctx.Phase == ServerPhase.PendingEnter || ctx.Phase == ServerPhase.PendingExit))
            {
                Deny(player, pairId, "переход уже идёт");
                return;
            }

            if (inMine)
            {
                MinePortalAnchor mineAnchor = FindAnchor(pairId, pair.MineAnchorId);
                if (mineAnchor == null
                    || Vector3.Distance(player.transform.position, mineAnchor.transform.position) > PortalInteractRange)
                {
                    Deny(player, pairId, "далеко от портала шахты");
                    return;
                }

                ctx.Phase = ServerPhase.PendingExit;
                ctx.PendingSince = Time.time;
                ctx.ArrivedProcessed = false;
                FreezeStream(player);
                player.ReceiveMinePortalCommandTargetRpc(pairId, (byte)MinePortalAction.ExitMine, "");
            }
            else
            {
                MinePortalAnchor surfAnchor = FindAnchor(pairId, pair.SurfaceAnchorId);
                if (surfAnchor == null
                    || Vector3.Distance(player.transform.position, surfAnchor.transform.position) > PortalInteractRange)
                {
                    Deny(player, pairId, "далеко от портала поверхности");
                    return;
                }

                if (!hasCtx)
                {
                    ctx = new ServerContext();
                    _serverContexts[cid] = ctx;
                }

                ctx.PairId = pairId;
                ctx.Phase = ServerPhase.PendingEnter;
                ctx.PendingSince = Time.time;
                ctx.ArrivedProcessed = false;
                FreezeStream(player);
                player.ReceiveMinePortalCommandTargetRpc(pairId, (byte)MinePortalAction.EnterMine, "");
            }
        }

        private static void Deny(NetworkPlayer player, string pairId, string reason)
        {
            player.ReceiveMinePortalCommandTargetRpc(pairId ?? "", (byte)MinePortalAction.Denied, reason ?? "");
        }

        // Заморозка старого стрима до перепривязки владельца (гонка P3 аудита).
        // На хосте не нужен: Unbind владельца сам вызовет StopServer.
        private static void FreezeStream(NetworkPlayer player)
        {
            if (player.IsServer)
            {
                return;
            }

            GlobalMotionPoseAdapter adapter = player.GetComponent<GlobalMotionPoseAdapter>();
            if (adapter != null && adapter.Transport != null)
            {
                adapter.Transport.StopServer();
            }
        }

        private void ServerHandleArrived(NetworkPlayer player, string pairId, bool enteredMine)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || player == null)
            {
                return;
            }

            ulong cid = player.OwnerClientId;
            ServerContext ctx;
            if (!_serverContexts.TryGetValue(cid, out ctx) || ctx.PairId != pairId)
            {
                Debug.LogWarning("[MinePortal] Arrived без pending-контекста: client=" + cid + " pair=" + pairId, this);
                return;
            }

            if (ctx.ArrivedProcessed)
            {
                return; // идемпотентность (P10)
            }

            ctx.ArrivedProcessed = true;

            if (ctx.Phase == ServerPhase.PendingEnter && enteredMine)
            {
                StartCoroutine(ServerPublishEnter(player, pairId));
            }
            else if (ctx.Phase == ServerPhase.PendingEnter && !enteredMine)
            {
                Debug.LogWarning("[MinePortal] Вход отменён владельцем, откат стрима: client=" + cid, this);
                RollbackReactivate(player);
                ctx.Phase = ServerPhase.Overworld;
            }
            else if (ctx.Phase == ServerPhase.PendingExit && !enteredMine)
            {
                StartCoroutine(ServerPublishExit(player, pairId));
            }
            else if (ctx.Phase == ServerPhase.PendingExit && enteredMine)
            {
                Debug.LogWarning("[MinePortal] Arrived(true) при pending-exit: client=" + cid, this);
                RollbackReactivate(player);
                ctx.Phase = ServerPhase.InMine;
            }

            UpdateGuardFlag();
        }

        private IEnumerator ServerPublishEnter(NetworkPlayer player, string pairId)
        {
            PortalPair pair = Registry.FindById(pairId);
            yield return EnsureMineSceneLoaded(pair);

            if (!ServerFinishPublish(player, pair, true))
            {
                yield break;
            }
        }

        private IEnumerator ServerPublishExit(NetworkPlayer player, string pairId)
        {
            PortalPair pair = Registry.FindById(pairId);
            // Mine-сцена на сервере уже загружена (игрок был внутри).
            bool ok = ServerFinishPublish(player, pair, false);
            yield return null;
        }

        // Публикация baseline входа/выхода через серверную реплику игрока (фрейм 1 у сервера).
        private bool ServerFinishPublish(NetworkPlayer player, PortalPair pair, bool entering)
        {
            ulong cid = player.OwnerClientId;
            ServerContext ctx;
            if (!_serverContexts.TryGetValue(cid, out ctx))
            {
                return false;
            }

            GlobalMotionPoseAdapter adapter = player.GetComponent<GlobalMotionPoseAdapter>();
            GlobalMotionWorld world = adapter != null ? adapter.World : null;
            MinePortalAnchor surf = FindAnchor(pair.PairId, pair.SurfaceAnchorId);
            MinePortalAnchor mine = FindAnchor(pair.PairId, pair.MineAnchorId);
            if (adapter == null || world == null || surf == null || mine == null)
            {
                Debug.LogError("[MinePortal] Публикация невозможна (adapter/world/anchors): client=" + cid, this);
                RollbackReactivate(player);
                ctx.Phase = entering ? ServerPhase.Overworld : ServerPhase.InMine;
                return false;
            }

            Transform fromAnchor = entering ? surf.transform : mine.transform;
            Transform toAnchor = entering ? mine.transform : surf.transform;
            Vector3 destRuntime = PortalCoordinateMapping.ComputeDestination(
                player.transform.position, fromAnchor, toAnchor, pair.MirrorMode, pair.LandingOffsetLocal);
            Quaternion destRotation = PortalCoordinateMapping.ComputeDestinationRotation(
                player.transform.rotation, fromAnchor, toAnchor, pair.MirrorMode);

            GlobalPosition destGlobal;
            if (entering)
            {
                // Сервер регистрирует фрейм 2 для своей загруженной mine-сцены (координаты тождественны фрейму 1).
                UnityEngine.SceneManagement.Scene mineScene = SceneManager.GetSceneByPath(pair.MineScenePath);
                if (!EnsureMineFrame(world, mineScene) || !world.TryGetFrame(MineFrameId, out GlobalMotionFrame f2))
                {
                    Debug.LogError("[MinePortal] Сервер не зарегистрировал фрейм шахты: client=" + cid, this);
                    RollbackReactivate(player);
                    ctx.Phase = ServerPhase.Overworld;
                    return false;
                }

                if (!f2.Coordinates.ContainsLocal(destRuntime))
                {
                    Debug.LogError("[MinePortal] Dest вне фрейма шахты: " + destRuntime, this);
                    RollbackReactivate(player);
                    ctx.Phase = ServerPhase.Overworld;
                    return false;
                }

                destGlobal = f2.Coordinates.ToGlobal(destRuntime);
            }
            else
            {
                if (!adapter.Frame.Coordinates.ContainsLocal(destRuntime))
                {
                    Debug.LogError("[MinePortal] Dest вне фрейма поверхности: " + destRuntime, this);
                    RollbackReactivate(player);
                    ctx.Phase = ServerPhase.InMine;
                    return false;
                }

                destGlobal = adapter.Frame.Coordinates.ToGlobal(destRuntime);
            }

            // Порог смерти — на серверном инстансе трекера (поле не реплицируется).
            PlayerRespawnTracker tracker = player.GetComponent<PlayerRespawnTracker>();
            if (tracker != null)
            {
                tracker.EnsureDeathBelow(destRuntime.y);
            }

            bool ok = world.StartWorldStream(adapter, GlobalMotionAuthority.Owner, destGlobal, destRotation, Vector3.one, _ => true);
            if (!ok)
            {
                Debug.LogError("[MinePortal] StartWorldStream отказал: client=" + cid + " entering=" + entering, this);
                RollbackReactivate(player);
                ctx.Phase = entering ? ServerPhase.Overworld : ServerPhase.InMine;
                return false;
            }

            ctx.Phase = entering ? ServerPhase.InMine : ServerPhase.Overworld;
            if (entering)
            {
                BroadcastPreloadOthers(player, pair.PairId);
            }

            UpdateGuardFlag();
            Debug.Log("[MinePortal] Baseline опубликован: client=" + cid + " entering=" + entering + " dest=" + destRuntime, this);
            return true;
        }

        private static void RollbackReactivate(NetworkPlayer player)
        {
            GlobalMotionPoseAdapter adapter = player != null ? player.GetComponent<GlobalMotionPoseAdapter>() : null;
            GlobalMotionWorld world = adapter != null ? adapter.World : null;
            if (adapter == null || world == null)
            {
                Debug.LogError("[MinePortal] Rollback невозможен: нет adapter/world у игрока " + (player != null ? player.OwnerClientId.ToString() : "?"));
                return;
            }

            bool ok = world.ReactivateFromCurrentPose(adapter, GlobalMotionAuthority.Owner, _ => true);
            Debug.LogWarning("[MinePortal] Rollback-reactivate: client=" + player.OwnerClientId + " ok=" + ok, adapter);
        }

        private void BroadcastPreloadOthers(NetworkPlayer enteringPlayer, string pairId)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer)
            {
                return;
            }

            foreach (NetworkClient other in nm.ConnectedClientsList)
            {
                if (other == null || other.ClientId == enteringPlayer.OwnerClientId || other.ClientId == nm.LocalClientId)
                {
                    continue;
                }

                NetworkPlayer otherPlayer = other.PlayerObject != null
                    ? other.PlayerObject.GetComponent<NetworkPlayer>()
                    : null;
                if (otherPlayer == null)
                {
                    continue;
                }

                var rpcParams = new RpcParams
                {
                    Send = new RpcSendParams { Target = nm.RpcTarget.Single(other.ClientId, RpcTargetUse.Temp) },
                };
                otherPlayer.ReceiveMinePortalPreloadTargetRpc(pairId, rpcParams);
            }
        }

        // ---------- клиентская часть (команды с сервера) ----------

        public void OnPortalCommand(string pairId, MinePortalAction action, string reason)
        {
            if (action == MinePortalAction.Denied || action == MinePortalAction.Interrupted)
            {
                _localTransition = false;
                Debug.LogWarning("[MinePortal] Команда " + action + " pair=" + pairId + " reason=" + reason, this);
                return;
            }

            if (_localTransition)
            {
                Debug.LogWarning("[MinePortal] Дубль команды проигнорирован: pair=" + pairId + " action=" + action, this);
                return;
            }

            NetworkPlayer player = ResolveLocalPlayer();
            if (player == null)
            {
                Debug.LogError("[MinePortal] Нет локального игрока для команды " + action, this);
                return;
            }

            _localTransition = true;
            StartCoroutine(action == MinePortalAction.EnterMine
                ? EnterSequence(player, pairId)
                : ExitSequence(player, pairId));
        }

        public void EnsureMineSceneLoadedVisual(string pairId)
        {
            PortalPair pair = Registry != null ? Registry.FindById(pairId) : null;
            if (pair == null || _visualLoadStarted.Contains(pairId))
            {
                return;
            }

            UnityEngine.SceneManagement.Scene sc = SceneManager.GetSceneByPath(pair.MineScenePath);
            if (sc.IsValid() && sc.isLoaded)
            {
                return;
            }

            _visualLoadStarted.Add(pairId);
            StartCoroutine(EnsureMineSceneLoaded(pair));
        }

        private IEnumerator EnterSequence(NetworkPlayer player, string pairId)
        {
            PortalPair pair = Registry != null ? Registry.FindById(pairId) : null;
            if (pair == null)
            {
                FailLocal(player, pairId, false, "пара не найдена локально");
                yield break;
            }

            yield return EnsureMineSceneLoaded(pair);

            MinePortalAnchor surf = FindAnchor(pairId, pair.SurfaceAnchorId);
            MinePortalAnchor mine = FindAnchor(pairId, pair.MineAnchorId);
            UnityEngine.SceneManagement.Scene mineScene = SceneManager.GetSceneByPath(pair.MineScenePath);
            if (surf == null || mine == null || !mineScene.IsValid() || !mineScene.isLoaded)
            {
                FailLocal(player, pairId, false, "mine-сцена/якоря не готовы");
                yield break;
            }

            yield return RebindSequence(player, pair, surf, mine, mineScene, MineFrameId, true);
        }

        private IEnumerator ExitSequence(NetworkPlayer player, string pairId)
        {
            PortalPair pair = Registry != null ? Registry.FindById(pairId) : null;
            if (pair == null)
            {
                FailLocal(player, pairId, true, "пара не найдена локально (exit)");
                yield break;
            }

            MinePortalAnchor surf = FindAnchor(pairId, pair.SurfaceAnchorId);
            MinePortalAnchor mine = FindAnchor(pairId, pair.MineAnchorId);
            if (surf == null || mine == null)
            {
                FailLocal(player, pairId, true, "якоря не найдены (exit)");
                yield break;
            }

            UnityEngine.SceneManagement.Scene surfaceScene = surf.gameObject.scene;
            yield return RebindSequence(player, pair, mine, surf, surfaceScene, 1, false);
        }

        // Общий хвост перепривязки. enteredMine=true — вход (фрейм 2), false — выход (фрейм 1).
        private IEnumerator RebindSequence(
            NetworkPlayer player, PortalPair pair,
            MinePortalAnchor fromAnchor, MinePortalAnchor toAnchor,
            UnityEngine.SceneManagement.Scene toScene, int toFrameId, bool enteredMine)
        {
            GlobalMotionPoseAdapter adapter = player.GetComponent<GlobalMotionPoseAdapter>();
            GlobalMotionWorld world = GetWorld();
            if (adapter == null || world == null)
            {
                FailLocal(player, pair.PairId, !enteredMine, "нет adapter/world");
                yield break;
            }

            if (toFrameId == MineFrameId && !EnsureMineFrame(world, toScene))
            {
                FailLocal(player, pair.PairId, !enteredMine, "RegisterFrame(2) отказал");
                yield break;
            }

            if (toFrameId == 1 && !world.TryGetFrame(1, out _))
            {
                FailLocal(player, pair.PairId, !enteredMine, "фрейм 1 не зарегистрирован");
                yield break;
            }

            // Чистый клиент: сервер уже сделал StopServer — ждём inactive (гонка P3).
            // Хост: StopServer случится сам на Unbind ниже.
            if (!player.IsServer)
            {
                float waited = 0f;
                while (adapter.Transport != null && adapter.Transport.Control.IsActive && waited < 5f)
                {
                    waited += Time.deltaTime;
                    yield return null;
                }

                if (adapter.Transport != null && adapter.Transport.Control.IsActive)
                {
                    FailLocal(player, pair.PairId, !enteredMine, "таймаут ожидания inactive control");
                    yield break;
                }
            }

            CharacterController cc = player.GetComponent<CharacterController>();
            if (cc != null)
            {
                cc.enabled = false;
            }

            player.ResetVelocity();

            Vector3 destRuntime = PortalCoordinateMapping.ComputeDestination(
                player.transform.position, fromAnchor.transform, toAnchor.transform,
                pair.MirrorMode, pair.LandingOffsetLocal);

            UnityEngine.SceneManagement.Scene fromScene = player.gameObject.scene;
            adapter.Unbind();
            SceneManager.MoveGameObjectToScene(player.gameObject, toScene);
            if (!adapter.Bind(world, toFrameId))
            {
                Debug.LogError("[MinePortal] Bind(" + toFrameId + ") отказал, откат в исходную сцену/фрейм", this);
                SceneManager.MoveGameObjectToScene(player.gameObject, fromScene);
                int backFrame = enteredMine ? 1 : MineFrameId;
                bool backOk = adapter.Bind(world, backFrame);
                if (cc != null && backOk)
                {
                    cc.enabled = true;
                }

                FailLocal(player, pair.PairId, !enteredMine, "Bind отказал");
                yield break;
            }

            PlayerRespawnTracker tracker = player.GetComponent<PlayerRespawnTracker>();
            if (tracker != null)
            {
                // Локальный инстанс (серверный зовётся ещё в ServerFinishPublish).
                tracker.EnsureDeathBelow(destRuntime.y);
            }

            _localInMine = enteredMine;
            _localPairId = enteredMine ? pair.PairId : "";
            player.ArrivedMinePortalRpc(pair.PairId, enteredMine);

            yield return WaitBaselineAndEnableCc(player, adapter, cc);
            _localTransition = false;
        }

        private IEnumerator WaitBaselineAndEnableCc(NetworkPlayer player, GlobalMotionPoseAdapter adapter, CharacterController cc)
        {
            float waited = 0f;
            while (waited < 15f)
            {
                if (player == null || adapter == null || adapter.IsBaselinePlaced)
                {
                    break;
                }

                waited += Time.deltaTime;
                yield return null;
            }

            bool placed = player != null && adapter != null && adapter.IsBaselinePlaced;
            if (cc != null && player != null && player.IsOwner && player.InputEnabled && !player.IsInShip)
            {
                // WritePose восстановил CC в выключенном состоянии (мы выключили его перед Move).
                cc.enabled = true;
            }

            Debug.Log("[MinePortal] Baseline после перепривязки: placed=" + placed
                + " waited=" + waited.ToString("F1") + "s", this);
        }

        private void FailLocal(NetworkPlayer player, string pairId, bool reportEnteredMine, string reason)
        {
            _localTransition = false;
            if (reportEnteredMine)
            {
                _localInMine = true;
                _localPairId = pairId;
            }
            else
            {
                _localInMine = false;
                _localPairId = "";
            }

            Debug.LogError("[MinePortal] Локальная последовательность провалена: " + reason + " pair=" + pairId, this);
            // T-VOX10e: после фолта пилота (например, shutdown) RPC уже некуда слать — без спама ошибкой.
            NetworkManager nm = NetworkManager.Singleton;
            if (player != null && nm != null && nm.IsListening)
            {
                player.ArrivedMinePortalRpc(pairId, reportEnteredMine);
            }
        }

        private IEnumerator EnsureMineSceneLoaded(PortalPair pair)
        {
            if (pair == null)
            {
                yield break;
            }

            UnityEngine.SceneManagement.Scene sc = SceneManager.GetSceneByPath(pair.MineScenePath);
            if (sc.IsValid() && sc.isLoaded)
            {
                // T-VOX10e: сцена предзагружена пилотом — handle тот самый подготовленный,
                // повторной загрузки нет; воксели строим лениво при первом обращении.
                RefreshAnchorsInScene(sc);
                TryBuildMineWorld(pair);
                yield break;
            }

            AsyncOperation op = SceneManager.LoadSceneAsync(pair.MineScenePath, LoadSceneMode.Additive);
            if (op == null)
            {
                Debug.LogError("[MinePortal] LoadSceneAsync не создан: " + pair.MineScenePath, this);
                yield break;
            }

            yield return op;
            RefreshAnchorsInScene(SceneManager.GetSceneByPath(pair.MineScenePath));
            TryBuildMineWorld(pair);
        }

        // T-VOX10e: ленивая сборка воксельного мира (сцена предзагружается пилотом пустой).
        private void TryBuildMineWorld(PortalPair pair)
        {
            if (pair == null)
            {
                return;
            }

            UnityEngine.SceneManagement.Scene sc = SceneManager.GetSceneByPath(pair.MineScenePath);
            if (!sc.IsValid() || !sc.isLoaded)
            {
                return;
            }

            foreach (GameObject root in sc.GetRootGameObjects())
            {
                VoxelMineWorldView view = root.GetComponentInChildren<VoxelMineWorldView>(true);
                if (view != null)
                {
                    if (!view.IsBuilt)
                    {
                        view.BuildWorld();
                    }

                    return;
                }
            }
        }

        private static bool EnsureMineFrame(GlobalMotionWorld world, UnityEngine.SceneManagement.Scene mineScene)
        {
            if (world == null || !mineScene.IsValid() || !mineScene.isLoaded)
            {
                return false;
            }

            PhysicsScene physics = mineScene.GetPhysicsScene();
            if (!physics.IsValid())
            {
                return false;
            }

            GlobalMotionFrame existing;
            if (world.TryGetFrame(MineFrameId, out existing))
            {
                return existing.Physics.Equals(physics);
            }

            return world.RegisterFrame(
                MineFrameId,
                new LocalCoordinateFrame(GlobalPosition.Zero, MineFrameExtent),
                physics);
        }

        private static GlobalMotionWorld GetWorld()
        {
            NetworkManager nm = NetworkManager.Singleton;
            return nm != null ? nm.GetComponent<GlobalMotionWorld>() : null;
        }

        private static NetworkPlayer ResolveLocalPlayer()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null && nm.LocalClient != null && nm.LocalClient.PlayerObject != null)
            {
                NetworkPlayer np = nm.LocalClient.PlayerObject.GetComponent<NetworkPlayer>();
                if (np != null)
                {
                    return np;
                }
            }

            NetworkPlayer[] all = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].IsOwner)
                {
                    return all[i];
                }
            }

            return null;
        }

        // ---------- вотчеры (сервер: таймауты/смерть/гард; клиент: визуальная загрузка) ----------

        private void Update()
        {
            _watchAccumulator += Time.deltaTime;
            if (_watchAccumulator < WatchIntervalSeconds)
            {
                return;
            }

            _watchAccumulator = 0f;
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || Registry == null)
            {
                return;
            }

            if (nm.IsServer)
            {
                ServerWatch();
            }

            // Клиент (и хост до первой публикации): визуально подгрузить mine, если там кто-то есть.
            EnsureVisualMineLoadedForOccupant(nm);
        }

        private void ServerWatch()
        {
            NetworkManager nm = NetworkManager.Singleton;

            // Таймауты pending-переходов (P4: молчаливый гэп стрима чиним откатом).
            List<ulong> timedOut = null;
            foreach (KeyValuePair<ulong, ServerContext> kv in _serverContexts)
            {
                ServerContext ctx = kv.Value;
                bool pending = ctx.Phase == ServerPhase.PendingEnter || ctx.Phase == ServerPhase.PendingExit;
                if (pending && Time.time - ctx.PendingSince > TransferTimeoutSeconds)
                {
                    if (timedOut == null)
                    {
                        timedOut = new List<ulong>();
                    }

                    timedOut.Add(kv.Key);
                }
            }

            if (timedOut != null)
            {
                foreach (ulong cid in timedOut)
                {
                    ServerContext ctx = _serverContexts[cid];
                    NetworkPlayer player = FindPlayer(cid);
                    Debug.LogError("[MinePortal] Таймаут перехода (" + ctx.Phase + "): client=" + cid, this);
                    if (player != null)
                    {
                        RollbackReactivate(player);
                        player.ReceiveMinePortalCommandTargetRpc(ctx.PairId, (byte)MinePortalAction.Interrupted, "таймаут перехода");
                    }

                    ctx.Phase = ctx.Phase == ServerPhase.PendingExit ? ServerPhase.InMine : ServerPhase.Overworld;
                    ctx.ArrivedProcessed = false;
                }
            }

            // Смерть/респавн/дисконнект внутри шахты: реплика мертва или вне объёма при контексте InMine.
            List<ulong> exits = null;
            foreach (KeyValuePair<ulong, ServerContext> kv in _serverContexts)
            {
                if (kv.Value.Phase != ServerPhase.InMine)
                {
                    continue;
                }

                NetworkPlayer player = FindPlayer(kv.Key);
                if (player == null)
                {
                    if (exits == null)
                    {
                        exits = new List<ulong>();
                    }

                    exits.Add(kv.Key);
                    continue;
                }

                PortalPair pair = Registry.FindById(kv.Value.PairId);
                PlayerTarget target = player.GetComponent<PlayerTarget>();
                bool dead = target != null && !target.IsAlive();
                bool outside = pair != null && !IsPositionInMineVolume(pair, player.transform.position, 15f);
                if (pair == null || dead || outside)
                {
                    if (exits == null)
                    {
                        exits = new List<ulong>();
                    }

                    exits.Add(kv.Key);
                }
            }

            if (exits != null)
            {
                foreach (ulong cid in exits)
                {
                    ServerContext ctx;
                    if (!_serverContexts.TryGetValue(cid, out ctx))
                    {
                        continue;
                    }

                    NetworkPlayer player = FindPlayer(cid);
                    if (player == null)
                    {
                        _serverContexts.Remove(cid);
                        continue;
                    }

                    Debug.LogWarning("[MinePortal] Принудительный выход (смерть/вне объёма): client=" + cid, this);
                    ctx.Phase = ServerPhase.PendingExit;
                    ctx.PendingSince = Time.time;
                    ctx.ArrivedProcessed = false;
                    FreezeStream(player);
                    player.ReceiveMinePortalCommandTargetRpc(ctx.PairId, (byte)MinePortalAction.ExitMine, "");
                }
            }

            UpdateGuardFlag();
        }

        private void EnsureVisualMineLoadedForOccupant(NetworkManager nm)
        {
            if (nm == null || !nm.IsClient)
            {
                return;
            }

            foreach (PortalPair pair in Registry.Pairs)
            {
                UnityEngine.SceneManagement.Scene sc = SceneManager.GetSceneByPath(pair.MineScenePath);
                if (sc.IsValid() && sc.isLoaded)
                {
                    continue;
                }

                if (_visualLoadStarted.Contains(pair.PairId))
                {
                    continue;
                }

                foreach (NetworkClient client in nm.ConnectedClientsList)
                {
                    if (client == null || client.PlayerObject == null)
                    {
                        continue;
                    }

                    if (IsPositionInMineVolume(pair, client.PlayerObject.transform.position, 0f))
                    {
                        _visualLoadStarted.Add(pair.PairId);
                        StartCoroutine(EnsureMineSceneLoaded(pair));
                        Debug.Log("[MinePortal] Визуальная загрузка mine для позднего наблюдателя: " + pair.PairId, this);
                        break;
                    }
                }
            }
        }

        private void UpdateGuardFlag()
        {
            bool occupied = false;
            foreach (KeyValuePair<ulong, ServerContext> kv in _serverContexts)
            {
                if (kv.Value.Phase != ServerPhase.Overworld)
                {
                    occupied = true;
                    break;
                }
            }

            if (!occupied)
            {
                NetworkManager nm = NetworkManager.Singleton;
                if (nm != null && Registry != null)
                {
                    foreach (NetworkClient client in nm.ConnectedClientsList)
                    {
                        if (client == null || client.PlayerObject == null)
                        {
                            continue;
                        }

                        foreach (PortalPair pair in Registry.Pairs)
                        {
                            if (IsPositionInMineVolume(pair, client.PlayerObject.transform.position, 0f))
                            {
                                occupied = true;
                                break;
                            }
                        }

                        if (occupied)
                        {
                            break;
                        }
                    }
                }
            }

            _serverOccupied = occupied;
        }

        private static NetworkPlayer FindPlayer(ulong clientId)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null)
            {
                return null;
            }

            NetworkClient client;
            if (!nm.ConnectedClients.TryGetValue(clientId, out client) || client == null || client.PlayerObject == null)
            {
                return null;
            }

            return client.PlayerObject.GetComponent<NetworkPlayer>();
        }
    }
}
