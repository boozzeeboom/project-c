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
    // T-VOX10g: перепривязка фрейма отменена по факту общей PhysicsScene аддитивных сцен
    // (второй фрейм запрещён как дубль физики). Игрок всегда на фрейме 1: локальная
    // готовность = сцена+воксели готовы -> Arrived -> серверный StartWorldStream(dest, Owner).
    // RPC живут на существующем NetworkPlayer (новый NO = fail-closed гейт B на старте).
    // Один компонент на peer (DontDestroyOnLoad), создаётся интеракторами якорей.
    public sealed class MinePortalService : MonoBehaviour
    {
        public const float PortalInteractRange = 5f;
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
        private float _localMineSyncHoldUntil;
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

        // T-VOX20: позиционная проверка «игрок в объёме любой пары» для серверной валидации копки/балок.
        public bool IsPositionInAnyMineVolume(Vector3 position, float margin)
        {
            if (Registry == null)
            {
                return false;
            }

            foreach (PortalPair pair in Registry.Pairs)
            {
                if (IsPositionInMineVolume(pair, position, margin))
                {
                    return true;
                }
            }

            return false;
        }

        // T-VOX32: позиционный запрос для UI-подсказок (локальный игрок в объёме шахты).
        public bool IsLocalPlayerInMine(float margin)
        {
            if (Registry == null)
            {
                return false;
            }

            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsClient || nm.LocalClient == null || nm.LocalClient.PlayerObject == null)
            {
                return false;
            }

            return IsPositionInAnyMineVolume(nm.LocalClient.PlayerObject.transform.position, margin);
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

        private static bool IsFinite(Vector3 v)
        {
            return float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
        }

        private static bool IsFinite(Quaternion q)
        {
            return float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w)
                && q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > 0.25f;
        }

        // T-VOX22: поза игрока в шахте для сейва (LocationContext=Mine): pairId +
        // локальная поза относительно mine-якоря (FO-safe, как shipLocalPose) +
        // поверхностный fallback-якорь, если при ресторе сцена/мир шахты недоступны.
        public static bool TryGetMineSavePose(NetworkPlayer player, out string pairId, out Vector3 localPosition,
            out Quaternion localRotation, out Vector3 surfaceFallbackPosition)
        {
            pairId = "";
            localPosition = Vector3.zero;
            localRotation = Quaternion.identity;
            surfaceFallbackPosition = Vector3.zero;
            MinePortalService svc = _instance;
            if (svc == null || player == null || Registry == null)
            {
                return false;
            }

            foreach (PortalPair pair in Registry.Pairs)
            {
                if (pair == null || !svc.IsPositionInMineVolume(pair, player.transform.position, 1f))
                {
                    continue;
                }

                MinePortalAnchor mine = svc.FindAnchor(pair.PairId, pair.MineAnchorId);
                MinePortalAnchor surface = svc.FindAnchor(pair.PairId, pair.SurfaceAnchorId);
                if (mine == null || surface == null)
                {
                    return false;
                }

                Vector3 local = mine.transform.InverseTransformPoint(player.transform.position);
                Quaternion rot = Quaternion.Inverse(mine.transform.rotation) * player.transform.rotation;
                if (!IsFinite(local) || !IsFinite(rot)
                    || Mathf.Abs(local.x) > 512f || Mathf.Abs(local.y) > 512f || Mathf.Abs(local.z) > 512f)
                {
                    return false;
                }

                pairId = pair.PairId;
                localPosition = local;
                localRotation = rot.normalized;
                surfaceFallbackPosition = surface.transform.position;
                return true;
            }

            return false;
        }

        // T-VOX22: точка респавна после смерти в шахте — mine-якорь пары
        // (LandingOffsetLocal), не поверхность. Приоритет — серверный контекст,
        // затем позиционная проверка (реконнект/хост до первого watch).
        public static bool TryGetMineRespawnPoint(NetworkPlayer player, out Vector3 worldPosition)
        {
            worldPosition = Vector3.zero;
            MinePortalService svc = _instance;
            if (svc == null || player == null || Registry == null)
            {
                return false;
            }

            PortalPair pair = null;
            ServerContext ctx;
            if (svc._serverContexts.TryGetValue(player.OwnerClientId, out ctx)
                && ctx.Phase == ServerPhase.InMine && !string.IsNullOrEmpty(ctx.PairId))
            {
                pair = Registry.FindById(ctx.PairId);
            }

            if (pair == null)
            {
                foreach (PortalPair candidate in Registry.Pairs)
                {
                    if (candidate != null && svc.IsPositionInMineVolume(candidate, player.transform.position, 2f))
                    {
                        pair = candidate;
                        break;
                    }
                }
            }

            if (pair == null)
            {
                return false;
            }

            MinePortalAnchor mine = svc.FindAnchor(pair.PairId, pair.MineAnchorId);
            if (mine == null)
            {
                return false;
            }

            Vector3 point = mine.transform.TransformPoint(pair.LandingOffsetLocal);
            if (!IsFinite(point))
            {
                return false;
            }

            worldPosition = point;
            return true;
        }

        private void MarkServerInMine(ulong cid, string pairId)
        {
            ServerContext ctx;
            if (!_serverContexts.TryGetValue(cid, out ctx))
            {
                ctx = new ServerContext();
                _serverContexts[cid] = ctx;
            }

            ctx.PairId = pairId ?? "";
            ctx.Phase = ServerPhase.InMine;
            ctx.PendingSince = Time.time;
            ctx.ArrivedProcessed = true;
            UpdateGuardFlag();
        }

        private static VoxelWorldHost FindHostInMineScene(PortalPair pair)
        {
            if (pair == null)
            {
                return null;
            }

            UnityEngine.SceneManagement.Scene sc = SceneManager.GetSceneByPath(pair.MineScenePath);
            if (!sc.IsValid() || !sc.isLoaded)
            {
                return null;
            }

            foreach (GameObject root in sc.GetRootGameObjects())
            {
                VoxelWorldHost host = root.GetComponentInChildren<VoxelWorldHost>(true);
                if (host != null)
                {
                    return host;
                }
            }

            return null;
        }

        private static bool IsSolidAtWorldPosition(VoxelWorldHost host, Vector3 worldPos)
        {
            if (host == null || host.Data == null)
            {
                return false; // мир ещё не готов — проверку сделает физика после спавна
            }

            Vector3 local = host.transform.InverseTransformPoint(worldPos);
            int x = Mathf.FloorToInt(local.x);
            int y = Mathf.FloorToInt(local.y);
            int z = Mathf.FloorToInt(local.z);
            if (!host.Data.IsInside(x, y, z))
            {
                return true;
            }

            VoxelBlockId block;
            if (!host.Data.TryGetRevealedBlock(x, y, z, out block))
            {
                return true; // unrevealed — потенциал, считаем твёрдым
            }

            return block != VoxelBlockId.Air;
        }

        // T-VOX22: восстановление игрока в шахте после рестарта (global-путь пилота).
        // Сервер: ждёт/грузит MineScene, проверяет сохранённую локальную позу (не в
        // твёрдом блоке), публикует baseline через StartWorldStream и ставит контекст
        // InMine. При любой невозможности — остаёмся на поверхности (пилот уже
        // поставил игрока в поверхностный anchor из px/py/pz).
        public IEnumerator RestorePlayerIntoMine(NetworkPlayer player, string pairId,
            bool hasLocalPose, Vector3 localPosition, Quaternion localRotation)
        {
            if (player == null || string.IsNullOrEmpty(pairId) || Registry == null)
            {
                Debug.LogWarning("[MinePortal] T-VOX22: restore в шахту пропущен (нет player/pairId/Registry) — остаёмся на поверхности.", this);
                yield break;
            }

            PortalPair pair = Registry.FindById(pairId);
            if (pair == null)
            {
                Debug.LogWarning("[MinePortal] T-VOX22: pair '" + pairId + "' не найден в реестре — остаёмся на поверхности.", this);
                yield break;
            }

            yield return EnsureMineSceneLoaded(pair);

            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || player == null)
            {
                yield break;
            }

            MinePortalAnchor mine = FindAnchor(pair.PairId, pair.MineAnchorId);
            if (mine == null)
            {
                Debug.LogWarning("[MinePortal] T-VOX22: mine-якорь '" + pair.MineAnchorId + "' не найден — остаёмся на поверхности.", this);
                yield break;
            }

            VoxelWorldHost host = FindHostInMineScene(pair);
            float wait = 0f;
            while ((host == null || host.Data == null) && wait < 5f)
            {
                yield return new WaitForSeconds(0.1f);
                wait += 0.1f;
                host = FindHostInMineScene(pair);
            }

            Vector3 landing = mine.transform.TransformPoint(pair.LandingOffsetLocal);
            Vector3 destRuntime = landing;
            Quaternion destRotation = mine.transform.rotation;
            bool usedSavedPose = false;
            if (hasLocalPose && IsFinite(localPosition) && IsFinite(localRotation))
            {
                Vector3 candidate = mine.transform.TransformPoint(localPosition);
                if (IsFinite(candidate)
                    && !IsSolidAtWorldPosition(host, candidate + Vector3.up * 0.25f)
                    && !IsSolidAtWorldPosition(host, candidate + Vector3.up * 1.2f))
                {
                    destRuntime = candidate;
                    destRotation = (mine.transform.rotation * localRotation).normalized;
                    usedSavedPose = true;
                }
            }

            if (!usedSavedPose && host != null && host.Data != null
                && IsSolidAtWorldPosition(host, landing + Vector3.up * 0.25f))
            {
                Debug.LogWarning("[MinePortal] T-VOX22: точка высадки шахты занята блоком — остаёмся на поверхности.", this);
                yield break;
            }

            if (!IsFinite(destRuntime) || !IsFinite(destRotation) || !IsPositionInMineVolume(pair, destRuntime, 2f))
            {
                Debug.LogWarning("[MinePortal] T-VOX22: dest вне объёма шахты — остаёмся на поверхности. dest=" + destRuntime, this);
                yield break;
            }

            GlobalMotionPoseAdapter adapter = player.GetComponent<GlobalMotionPoseAdapter>();
            GlobalMotionWorld world = adapter != null ? adapter.World : null;
            if (adapter == null || world == null || !adapter.Frame.Coordinates.ContainsLocal(destRuntime))
            {
                Debug.LogWarning("[MinePortal] T-VOX22: нет adapter/world или dest вне фрейма — остаёмся на поверхности.", this);
                yield break;
            }

            PlayerRespawnTracker tracker = player.GetComponent<PlayerRespawnTracker>();
            if (tracker != null)
            {
                tracker.EnsureDeathBelow(destRuntime.y);
                tracker.ResetFallTimer();
            }

            GlobalPosition destGlobal = adapter.Frame.Coordinates.ToGlobal(destRuntime);
            bool ok = world.StartWorldStream(adapter, GlobalMotionAuthority.Owner, destGlobal, destRotation, Vector3.one, _ => true);
            if (!ok)
            {
                Debug.LogWarning("[MinePortal] T-VOX22: StartWorldStream отказал при restore в шахту — остаёмся на поверхности.", this);
                yield break;
            }

            MarkServerInMine(player.OwnerClientId, pair.PairId);
            BroadcastPreloadOthers(player, pair.PairId);
            UpdateGuardFlag();
            Debug.Log("[MinePortal] T-VOX22: игрок восстановлен в шахте: client=" + player.OwnerClientId
                + " pair=" + pair.PairId + " dest=" + destRuntime + " savedPose=" + usedSavedPose, this);
        }

        // T-VOX22: restore в шахту для legacy-пути PlayerPositionServer (без global-координат).
        // Сцена шахты должна быть уже загружена; иначе false → fallback на поверхностный anchor.
        public static bool TryRestoreLegacyPlayer(NetworkPlayer player, string pairId, bool hasLocalPose,
            Vector3 localPosition, Quaternion localRotation)
        {
            if (player == null || string.IsNullOrEmpty(pairId) || Registry == null)
            {
                return false;
            }

            PortalPair pair = Registry.FindById(pairId);
            if (pair == null)
            {
                return false;
            }

            UnityEngine.SceneManagement.Scene sc = SceneManager.GetSceneByPath(pair.MineScenePath);
            if (!sc.IsValid() || !sc.isLoaded)
            {
                return false;
            }

            MinePortalService svc = Ensure(null, null);
            if (svc == null)
            {
                return false;
            }

            svc.RefreshAnchorsInScene(sc);
            svc.TryBuildMineWorld(pair);
            MinePortalAnchor mine = svc.FindAnchor(pair.PairId, pair.MineAnchorId);
            if (mine == null)
            {
                return false;
            }

            VoxelWorldHost host = FindHostInMineScene(pair);
            Vector3 dest = mine.transform.TransformPoint(pair.LandingOffsetLocal);
            Quaternion rot = mine.transform.rotation;
            bool usedSaved = false;
            if (hasLocalPose && IsFinite(localPosition) && IsFinite(localRotation))
            {
                Vector3 candidate = mine.transform.TransformPoint(localPosition);
                if (IsFinite(candidate)
                    && !IsSolidAtWorldPosition(host, candidate + Vector3.up * 0.25f)
                    && !IsSolidAtWorldPosition(host, candidate + Vector3.up * 1.2f))
                {
                    dest = candidate;
                    rot = (mine.transform.rotation * localRotation).normalized;
                    usedSaved = true;
                }
            }

            if (!usedSaved && host != null && host.Data != null
                && IsSolidAtWorldPosition(host, dest + Vector3.up * 0.25f))
            {
                return false;
            }

            if (!IsFinite(dest) || !IsFinite(rot) || !svc.IsPositionInMineVolume(pair, dest, 2f))
            {
                return false;
            }

            CharacterController controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            player.transform.SetPositionAndRotation(dest, rot);
            if (controller != null) controller.enabled = true;
            Physics.SyncTransforms();
            svc.MarkServerInMine(player.OwnerClientId, pair.PairId);
            Debug.Log("[MinePortal] T-VOX22: legacy-restore игрока в шахте: client=" + player.OwnerClientId
                + " pair=" + pair.PairId + " dest=" + dest + " savedPose=" + usedSaved, svc);
            return true;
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
                player.ReceiveMinePortalCommandTargetRpc(pairId, (byte)MinePortalAction.EnterMine, "");
            }
        }

        private static void Deny(NetworkPlayer player, string pairId, string reason)
        {
            player.ReceiveMinePortalCommandTargetRpc(pairId ?? "", (byte)MinePortalAction.Denied, reason ?? "");
        }

        // T-VOX10g: FreezeStream удалён — без перепривязки фрейма гонки старого baseline нет,
        // игрок остаётся на фрейме 1, физика сцен общая.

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

            // T-VOX10i: forced-exit после респавна: игрок уже далеко от якоря шахты,
            // относительное смещение дало бы dest в небе над точкой респавна (лог: Y=4876).
            // Дальше радиуса портала назначение — сам якорь назначения.
            bool farFromAnchor = Vector3.Distance(player.transform.position, fromAnchor.position) > PortalInteractRange + 2f;
            Vector3 destRuntime;
            Quaternion destRotation;
            if (farFromAnchor)
            {
                destRuntime = toAnchor.TransformPoint(pair.LandingOffsetLocal);
                destRotation = toAnchor.rotation;
            }
            else
            {
                destRuntime = PortalCoordinateMapping.ComputeDestination(
                    player.transform.position, fromAnchor, toAnchor, pair.MirrorMode, pair.LandingOffsetLocal);
                destRotation = PortalCoordinateMapping.ComputeDestinationRotation(
                    player.transform.rotation, fromAnchor, toAnchor, pair.MirrorMode);
            }

            // T-VOX10g: PhysicsScene у аддитивных сцен ОБЩИЙ (проверено в редакторе: handles равны),
            // поэтому второго фрейма не существует и не нужно: игрок всегда на фрейме 1,
            // а mine-коллайдеры взаимодействуют с ним напрямую. Dest в обоих направлениях
            // конвертится фреймом серверной реплики.
            if (!adapter.Frame.Coordinates.ContainsLocal(destRuntime))
            {
                Debug.LogError("[MinePortal] Dest вне фрейма 1: " + destRuntime + " entering=" + entering, this);
                RollbackReactivate(player);
                ctx.Phase = entering ? ServerPhase.Overworld : ServerPhase.InMine;
                return false;
            }

            GlobalPosition destGlobal = adapter.Frame.Coordinates.ToGlobal(destRuntime);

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
            StartCoroutine(LoadBuildAndArrive(player, pairId, action == MinePortalAction.EnterMine));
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

        // T-VOX10g: PhysicsScene у аддитивных сцен общий (проверено: handles равны) —
        // перепривязка фрейма и перенос GO не нужны. Локальная готовность = сцена загружена
        // (предзагрузка пилота) + воксели построены; телепорт делает серверный baseline.
        private IEnumerator LoadBuildAndArrive(NetworkPlayer player, string pairId, bool entering)
        {
            PortalPair pair = Registry != null ? Registry.FindById(pairId) : null;
            if (pair == null)
            {
                FailLocal(player, pairId, !entering, "пара не найдена локально");
                yield break;
            }

            yield return EnsureMineSceneLoaded(pair);

            MinePortalAnchor surf = FindAnchor(pairId, pair.SurfaceAnchorId);
            MinePortalAnchor mine = FindAnchor(pairId, pair.MineAnchorId);
            UnityEngine.SceneManagement.Scene mineScene = SceneManager.GetSceneByPath(pair.MineScenePath);
            if (surf == null || mine == null || !mineScene.IsValid() || !mineScene.isLoaded)
            {
                FailLocal(player, pairId, !entering, "mine-сцена/якоря не готовы");
                yield break;
            }

            Transform fromAnchor = entering ? surf.transform : mine.transform;
            Transform toAnchor = entering ? mine.transform : surf.transform;
            Vector3 destRuntime = PortalCoordinateMapping.ComputeDestination(
                player.transform.position, fromAnchor, toAnchor, pair.MirrorMode, pair.LandingOffsetLocal);

            player.ResetVelocity();

            PlayerRespawnTracker tracker = player.GetComponent<PlayerRespawnTracker>();
            if (tracker != null)
            {
                // Локальный инстанс (серверный зовётся ещё в ServerFinishPublish).
                tracker.EnsureDeathBelow(destRuntime.y);
            }

            _localInMine = entering;
            _localPairId = entering ? pairId : "";
            _localMineSyncHoldUntil = Time.time + 2.5f;
            player.ArrivedMinePortalRpc(pairId, entering);
            _localTransition = false;
            Debug.Log("[MinePortal] Локально готов, ждём baseline: entering=" + entering + " dest=" + destRuntime, this);
        }

        // T-VOX10g: RebindSequence/WaitBaselineAndEnableCc удалены — общая PhysicsScene
        // означает, что GO игрока сцену не меняет, адаптер остаётся на фрейме 1,
        // CC baseline пишет сам (WritePose), отдельным включением он не нуждается.

        private void FailLocal(NetworkPlayer player, string pairId, bool reportEnteredMine, string reason)
        {
            _localTransition = false;
            _localMineSyncHoldUntil = Time.time + 2.5f;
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

            // T-VOX20c: хост — корневой объект сцены (parent="" в каталоге пилота), ищем по всей сцене.
            VoxelWorldHost host = null;
            foreach (GameObject root in sc.GetRootGameObjects())
            {
                host = root.GetComponentInChildren<VoxelWorldHost>(true);
                if (host != null)
                {
                    break;
                }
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

                    // T-VOX20: привязать вид к сетевому хозяину (снапшот/journal — внутри BindHost).
                    if (host != null)
                    {
                        view.BindHost(host);
                    }

                    return;
                }
            }
        }

        // T-VOX10g: EnsureMineFrame удалён — RegisterFrame(2) всегда отклонялся как дубль
        // физики фрейма 1 (аддитивные сцены делят PhysicsScene), второй фрейм не нужен.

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

        // T-VOX22: локальный контекст «в шахте» по фактической позиции игрока
        // (рестор/телепорт/реконнект мимо портального перехода) — питает
        // MineOccupiedProbe co-shift. На время перехода удерживаем значение,
        // выставленное LoadBuildAndArrive/FailLocal, чтобы не мигать по старой позиции.
        private void SyncLocalMineContext()
        {
            if (Registry == null || _localTransition || Time.time < _localMineSyncHoldUntil)
            {
                return;
            }

            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsClient)
            {
                return;
            }

            NetworkPlayer player = ResolveLocalPlayer();
            if (player == null)
            {
                return;
            }

            bool inside = false;
            string pairId = "";
            Vector3 pos = player.transform.position;
            foreach (PortalPair pair in Registry.Pairs)
            {
                if (pair != null && IsPositionInMineVolume(pair, pos, 1f))
                {
                    inside = true;
                    pairId = pair.PairId;
                    break;
                }
            }

            if (inside)
            {
                _localInMine = true;
                _localPairId = pairId;
            }
            else if (_localInMine)
            {
                _localInMine = false;
                _localPairId = "";
            }
        }

        private void Update()
        {
            SyncLocalMineContext();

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
                bool outside = pair != null && !IsPositionInMineVolume(pair, player.transform.position, 15f);
                // T-VOX22: смерть больше не выкидывает из шахты — респавн идёт на mine-якорь
                // (PlayerRespawnTracker), и контекст InMine остаётся; выход только при
                // потере пары/выходе из объёма (ручное спасение/телепорт).
                if (pair == null || outside)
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

                    Debug.LogWarning("[MinePortal] Принудительный выход (вне объёма/нет пары): client=" + cid, this);
                    ctx.Phase = ServerPhase.PendingExit;
                    ctx.PendingSince = Time.time;
                    ctx.ArrivedProcessed = false;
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
