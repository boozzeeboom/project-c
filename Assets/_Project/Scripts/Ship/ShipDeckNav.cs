using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Unity.Netcode;

namespace ProjectC.Ship
{
    /// <summary>
    /// T-CREW-02 — фундамент навигации по палубе движущегося корабля.
    ///
    /// NavMeshAgent привязан к статичному мировому NavMesh, а NavMeshDataInstance нельзя
    /// перемещать (только Remove + повторный AddNavMeshData → рвёт пути). Поэтому навмеш
    /// палубы регистрируется в фиксированной «нав-песочнице» (уникальный per-ship slot),
    /// а вся навигация идёт в ЛОКАЛЬНЫХ координатах палубы через прокси-агента
    /// (см. docs/Character/Skills/real-time-combat/npc-enemy/01_CREW_ON_MOVING_SHIP.md §4).
    ///
    /// T-CREW-05/fix: для ДВИЖУЩЕГОСЯ корабля slot-based origin (slot*separation) не работает,
    /// потому что deck-local координаты отсчитываются от ShipRoot, который едет, а навмеш
    /// должен лежать "под" кораблём. Решение:
    ///   1) В Register() ставим navFrameOrigin = позиция ShipRoot в момент спавна.
    ///   2) В LateUpdate() следим за сдвигом ShipRoot относительно navFrameOrigin; при
    ///      превышении _navFrameSeparation/2 — пере-регистрируем навмеш (Remove + Add).
    ///      На медленном корабле и большом slot (5000м) это раз в несколько минут; пути
    ///      агентов внутри слота не рвутся.
    ///
    /// PERF (2026-07-26): раунд-робин очередь регистрации.
    ///   NavMesh.AddNavMeshData дорог (6-50ms) + внутри unity вызывает NotifyNavMeshAdded →
    ///   LogStringToConsole → Editor-консоль. Раньше использовался random stagger 0-10s —
    ///   при 20+ кораблях это волна спайков на 10 секунд. Теперь статическая очередь:
    ///   регистрируем строго ≤1 корабль за кадр, гарантированно без кластеризации.
    ///
    /// Компонент вешается на ShipRoot и держит запечённый NavMeshData (bake делается редактором
    /// через NavMeshSurface при корабле в origin/identity — см. §5 доки). Рантайм использует
    /// только UnityEngine.AI (без зависимости на ассембли Unity.AI.Navigation).
    /// </summary>
    public readonly struct ShipDeckNavFloatingOriginSnapshot
    {
        public string TransactionId { get; }
        public bool WasRegistered { get; }
        public Vector3 NavFrameOrigin { get; }
        public Vector3 LastRegisteredShipPosition { get; }
        public bool RegistrationFailed { get; }
        public ulong RegistrationGeneration { get; }

        public ShipDeckNavFloatingOriginSnapshot(
            string transactionId,
            bool wasRegistered,
            Vector3 navFrameOrigin,
            Vector3 lastRegisteredShipPosition,
            bool registrationFailed,
            ulong registrationGeneration)
        {
            TransactionId = transactionId;
            WasRegistered = wasRegistered;
            NavFrameOrigin = navFrameOrigin;
            LastRegisteredShipPosition = lastRegisteredShipPosition;
            RegistrationFailed = registrationFailed;
            RegistrationGeneration = registrationGeneration;
        }
    }

    public class ShipDeckNav : NetworkBehaviour
    {
        [Header("NavMesh палубы")]
        [Tooltip("Запечённый NavMeshData палубы (bake через NavMeshSurface при ShipRoot в origin/identity). " +
                 "См. инструкцию §5 в 01_CREW_ON_MOVING_SHIP.md.")]
        [SerializeField] private NavMeshData _deckNavMeshData;

        [Tooltip("Регистрировать навмеш только на сервере (NPC-навигация серверная). Клиенту навмеш не нужен.")]
        [SerializeField] private bool _registerServerOnly = true;

        [Tooltip("Размер nav-слота (м). Навмеш статичен в пределах слота; при выходе ShipRoot за " +
                 "границу слота — пере-регистрация. Должен быть заведомо больше габарита палубы. " +
                 "5000м — для дальних перемещений; 1м — фактически отключает пере-регистрацию.")]
        [Min(100f)] [SerializeField] private float _navFrameSeparation = 5000f;

        [Tooltip("Если true — навмеш регистрируется сразу под ShipRoot (в его мировой позиции в момент " +
                 "Register). Это правильно для движущегося корабля: deck-local = InverseTransformPoint(world), " +
                 "а navFrameOrigin = ShipRoot.position ⇒ navPos = точка на палубе в мире = позиция на навмеше. " +
                 "Если false — старый slot-based режим (navFrameOrigin = slot * separation), подходит только " +
                 "для кораблей, остающихся в origin.")]
        [SerializeField] private bool _registerUnderShip = true;

        // runtime
        private NavMeshDataInstance _instance;
        private Vector3 _navFrameOrigin;
        private bool _registered;
        private bool _registrationFailed;
        private float _nextReregistrationTime;
        private Vector3 _lastRegisteredShipPos;
        private ulong _registrationGeneration;

        // Static slot counter — для старого slot-based режима (не используется при _registerUnderShip=true).
        private static int _nextSlot;

        // === Round-robin очередь регистрации ===
        // PERF: гарантирует ≤1 AddNavMeshData за кадр (вместо random stagger'а, который кластеризуется).
        // T-PERF02: счётчики Add по причинам (диагностика лавины 636 Add/сессия, лог 19-54).
        // Только счёт, без логов. Читать через DumpStats() (консоль/MCP по запросу).
        private static readonly Queue<ShipDeckNav> s_pendingRegistrations = new Queue<ShipDeckNav>();
        private static long s_addSpawn, s_addDrift, s_addFoRebuild, s_addFoRestore;
        private static long s_rebaseNotifies; // T-PERF02: сколько раз сбрасывали кулдауны.
        private string _pendingReason = "spawn";
        public static string DumpStats() =>
            $"[ShipDeckNav] AddNavMeshData: spawn={s_addSpawn} drift={s_addDrift} " +
            $"fo-rebuild={s_addFoRebuild} fo-restore={s_addFoRestore} rebase-resets={s_rebaseNotifies}";
        /// <summary>
        /// T-PERF02: сброс счётчиков на старт host-сессии (при выключенном Domain Reload
        /// статики живут между сессиями — без сброса DumpStats врёт накоплением).
        /// Вызывает ShipPositionServer.PrepareForServerStart.
        /// </summary>
        public static void ResetStats()
        {
            s_addSpawn = s_addDrift = s_addFoRebuild = s_addFoRestore = s_rebaseNotifies = 0;
        }
        // T-PERF02: ожидание конца restore перед первой регистрацией (см. 04_SPAWN_VS_RESTORE_ORDER.md).
        private bool _awaitRestore;
        private float _spawnTime;
        private const float RESTORE_WAIT_TIMEOUT = 60f;
        // T-PERF02: restore ещё не оттелепортировал корабли — регистрироваться рано
        // (следом прилетит drift-Add). Ждём RestoreCompleted, с таймаутом-страховкой.
        private static bool RestoreDone()
        {
            var srv = ProjectC.Core.ShipPosition.ShipPositionServer.Instance;
            return srv == null || srv.RestoreCompleted;
        }
        private static int s_registrationsThisFrame;
        // T-PERF03: номер кадра, которому принадлежит счётчик выше. Без него сброс выполнялся
        // на каждый вызов ProcessPendingRegistrations (т.е. на каждый корабль), и лимит
        // держался только внутри одного экземпляра.
        private static int s_registrationsFrame = -1;
        private const int MAX_REGISTRATIONS_PER_FRAME = 1;

        // PERF: отключаем ExtractStackTrace для обычных логов в Editor.
        // NavMeshManager.NotifyNavMeshAdded спамит LogStringToConsole на каждый AddNavMeshData,
        // а Editor для каждого лога дёргает StackTraceUtility.ExtractStackTrace.
        // RuntimeInitializeOnLoadMethod — безопасно вызывает SetStackTraceLogType ДО загрузки сцен.
#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ConfigureEditorLogging()
        {
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
        }
#endif

        /// <summary>true, если навмеш палубы зарегистрирован и валиден.</summary>
        public bool IsReady => _registered && _instance.valid;

        /// <summary>Read-only runtime evidence: registration lifecycle reached Register().</summary>
        public bool IsRegistered => _registered;

        /// <summary>Read-only runtime evidence for the native NavMeshDataInstance.</summary>
        public bool IsNavMeshInstanceValid => _instance.valid;

        /// <summary>Stable human-readable identity of the baked deck NavMeshData.</summary>
        public string NavMeshDataName => _deckNavMeshData != null ? _deckNavMeshData.name : string.Empty;

        /// <summary>Точка нав-песочницы этого корабля.</summary>
        public Vector3 NavFrameOrigin => _navFrameOrigin;

        /// <summary>Generation increments after each successful native NavMesh registration.</summary>
        public ulong RegistrationGeneration => _registrationGeneration;

        public bool TryCaptureFloatingOriginSnapshot(
            string transactionId,
            out ShipDeckNavFloatingOriginSnapshot snapshot,
            out string error)
        {
            snapshot = default;
            if (string.IsNullOrWhiteSpace(transactionId) || transactionId.Trim() != transactionId)
                return Reject("transaction_id_required", out error);
            if (!IsServer)
                return Reject("ship_deck_nav_server_authority_required", out error);
            if (!IsReady)
                return Reject("ship_deck_nav_not_ready", out error);

            snapshot = new ShipDeckNavFloatingOriginSnapshot(
                transactionId,
                _registered,
                _navFrameOrigin,
                _lastRegisteredShipPos,
                _registrationFailed,
                _registrationGeneration);
            error = null;
            return true;
        }

        public bool TryRebuildFloatingOriginSnapshot(
            string transactionId,
            Vector3 navFrameOrigin,
            out string error)
        {
            if (string.IsNullOrWhiteSpace(transactionId) || transactionId.Trim() != transactionId)
                return Reject("transaction_id_required", out error);
            if (!IsServer)
                return Reject("ship_deck_nav_server_authority_required", out error);
            if (!IsReady)
                return Reject("ship_deck_nav_not_ready", out error);

            Unregister();
            _registrationFailed = false;
            _pendingReason = "fo-rebuild"; // T-PERF02: учёт причины Add.
            if (!RegisterAt(navFrameOrigin))
                return Reject("ship_deck_nav_synchronous_rebuild_failed", out error);

            error = null;
            return true;
        }

        public bool TryRestoreFloatingOriginSnapshot(
            ShipDeckNavFloatingOriginSnapshot snapshot,
            out string error)
        {
            if (string.IsNullOrWhiteSpace(snapshot.TransactionId) || snapshot.TransactionId.Trim() != snapshot.TransactionId)
                return Reject("transaction_id_required", out error);
            if (!IsServer)
                return Reject("ship_deck_nav_server_authority_required", out error);

            Unregister();
            _pendingReason = "fo-restore"; // T-PERF02: учёт причины Add.
            _registrationFailed = snapshot.RegistrationFailed;
            if (!snapshot.WasRegistered)
            {
                error = null;
                return true;
            }

            if (!RegisterAt(snapshot.NavFrameOrigin))
                return Reject("ship_deck_nav_synchronous_restore_failed", out error);

            _lastRegisteredShipPos = snapshot.LastRegisteredShipPosition;
            error = null;
            return true;
        }

        // === Конвертации координат ===
        public Vector3 WorldToDeckLocal(Vector3 world) => transform.InverseTransformPoint(world);
        public Vector3 DeckLocalToWorld(Vector3 deckLocal) => transform.TransformPoint(deckLocal);
        public Vector3 DeckLocalToNav(Vector3 deckLocal) => _navFrameOrigin + deckLocal;
        public Vector3 NavToDeckLocal(Vector3 navPos) => navPos - _navFrameOrigin;

        public bool SampleOnDeck(Vector3 world, out Vector3 worldHit, float maxDistance)
        {
            worldHit = world;
            if (!IsReady) return false;
            Vector3 navPos = DeckLocalToNav(WorldToDeckLocal(world));
            if (NavMesh.SamplePosition(navPos, out NavMeshHit hit, maxDistance, NavMesh.AllAreas))
            {
                worldHit = DeckLocalToWorld(NavToDeckLocal(hit.position));
                return true;
            }
            return false;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (_registerServerOnly && !IsServer) return;
            _pendingReason = "spawn"; // T-PERF02: учёт причины Add.
            _spawnTime = Time.time;
            // T-PERF02: персистенция телепортирует корабли через ~3.5 с — регистрация
            // сейчас даст парный drift-Add. Ждём RestoreCompleted (см. LateUpdate).
            if (RestoreDone()) s_pendingRegistrations.Enqueue(this);
            else _awaitRestore = true;
        }

        public override void OnNetworkDespawn()
        {
            Unregister();
            base.OnNetworkDespawn();
        }

        private void OnDisable() => Unregister();

        private void LateUpdate()
        {
            if (!IsServer) return;
            // T-PERF02: отложенная первая регистрация — restore завершён или таймаут.
            if (_awaitRestore && !_registered)
            {
                if (RestoreDone() || Time.time - _spawnTime > RESTORE_WAIT_TIMEOUT)
                {
                    _awaitRestore = false;
                    s_pendingRegistrations.Enqueue(this);
                }
            }
            ProcessPendingRegistrations();
            if (!_registered || !_registerUnderShip) return;

            Vector3 shipPos = transform.position;
            Vector3 delta = shipPos - _lastRegisteredShipPos;
            delta.y = 0f;
            if (delta.sqrMagnitude > (_navFrameSeparation * 0.5f) * (_navFrameSeparation * 0.5f))
            {
                if (Time.time < _nextReregistrationTime)
                    return;

                Unregister();
                _pendingReason = "drift"; // T-PERF02: учёт причины Add.
                s_pendingRegistrations.Enqueue(this);
                _nextReregistrationTime = Time.time + 30f;
            }
        }

        private static void ProcessPendingRegistrations()
        {
            // T-PERF03: сброс счётчика — один раз на кадр, а не на каждый LateUpdate корабля.
            // В захвате 2026-11-22 (20 кораблей) это давало до 20 регистраций в одном кадре:
            // два ShipDeckNav.LateUpdate по 87.05 и 62.28 ms, из них NotifyNavMeshAdded 85.73 ms
            // (LogStringToConsole 34.68 ms + GC.Collect 22.09 ms). Теперь волна из 20 кораблей
            // растягивается на 20 кадров — по одной native-регистрации на кадр.
            int frame = Time.frameCount;
            if (s_registrationsFrame != frame)
            {
                s_registrationsFrame = frame;
                s_registrationsThisFrame = 0;
            }
            while (s_pendingRegistrations.Count > 0 && s_registrationsThisFrame < MAX_REGISTRATIONS_PER_FRAME)
            {
                var ship = s_pendingRegistrations.Dequeue();
                if (ship == null || !ship.IsSpawned || ship._registered || ship._registrationFailed)
                    continue;

                if (ship._deckNavMeshData == null)
                {
                    ship._registrationFailed = true;
                    continue;
                }

                ship.Register();
                s_registrationsThisFrame++;
            }
        }

        private void Register()
        {
            if (_registered) return;

            Vector3 origin = _registerUnderShip
                ? transform.position
                : new Vector3(_nextSlot++ * _navFrameSeparation, 0f, 0f);
            RegisterAt(origin);
        }

        private bool RegisterAt(Vector3 origin)
        {
            if (_registered) return true;

            _navFrameOrigin = origin;
            _lastRegisteredShipPos = transform.position;

            // T-PERF02: счётчик Add по причине (без логов).
            switch (_pendingReason)
            {
                case "drift": s_addDrift++; break;
                case "fo-rebuild": s_addFoRebuild++; break;
                case "fo-restore": s_addFoRestore++; break;
                default: s_addSpawn++; break;
            }
            var prevFilter = Debug.unityLogger.filterLogType;
            Debug.unityLogger.filterLogType = LogType.Exception;
            try
            {
                _instance = NavMesh.AddNavMeshData(_deckNavMeshData, _navFrameOrigin, Quaternion.identity);
            }
            finally
            {
                Debug.unityLogger.filterLogType = prevFilter;
            }
            if (!_instance.valid)
            {
#if UNITY_EDITOR
                Debug.LogWarning($"[ShipDeckNav:{name}] NavMesh registration failed at {_navFrameOrigin}. " +
                                 $"Ship too far from origin — deck navigation disabled.", this);
#endif
                _registrationFailed = true;
                return false;
            }
            _registered = true;
            _registrationFailed = false;
            _registrationGeneration++;
            // T-PERF02: кулдаун от момента регистрации — давит парный drift-Add после
            // спавна/телепорта (счётчики: spawn=20 + drift=20 за сессию, второй — мусор).
            // Легитимный дрейф не страдает: 2500 м на крейсерской — дольше 40 с.
            // FO-сдвиги по-прежнему сбрасывают кулдаун явно (T-FO06DF).
            _nextReregistrationTime = Time.time + 30f;
#if UNITY_EDITOR
            if (ProjectC.Core.ProjectLog.Verbose)
                Debug.Log($"[ShipDeckNav:{name}] Registered at {_navFrameOrigin}", this);
#endif
            return true;
        }

        private void Unregister()
        {
            if (!_registered) return;
            if (_instance.valid) _instance.Remove();
            _registered = false;
        }

        /// <summary>
        /// T-FO06DF: уведомление о мировом сдвиге (controlled rebase).
        /// Дрейф-детектор в LateUpdate сам снимет и перерегистрирует палубы,
        /// но 30-секундный кулдаун после прошлой пере-регистрации проглотил бы
        /// повторный сдвиг — палубы остались бы на stale-навмеше молча.
        /// Сбрасываем кулдаун всем живым серверным инстансам; сами инстансы
        /// не трогаем (Unregister + очередь — штатным путём в LateUpdate).
        /// Возвращает число затронутых палуб. Вызывать только на сервере.
        /// </summary>
        public static int NotifyWorldRebased()
        {
            s_rebaseNotifies++; // T-PERF02: учёт сбросов кулдаунов.
            int notified = 0;
            ShipDeckNav[] decks = FindObjectsByType<ShipDeckNav>(FindObjectsSortMode.None);
            for (int i = 0; i < decks.Length; i++)
            {
                ShipDeckNav deck = decks[i];
                if (deck == null || !deck.isActiveAndEnabled || !deck.IsSpawned) continue;
                deck._nextReregistrationTime = 0f;
                notified++;
            }
            return notified;
        }

        private static bool Reject(string reason, out string error)
        {
            error = reason;
            return false;
        }
    }
}
