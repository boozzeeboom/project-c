using System.Collections;
using System.Collections.Generic;
using ProjectC.Core;
using ProjectC.Quests;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectC.World.NpcPrimum
{
    /// <summary>
    /// Директор пилотной толпы PRIMUM.
    ///
    ///  • живёт в сцене на объекте PRIMUM_NPC_CROWD (ребёнок WorldRoot_0_0);
    ///  • город (T-CROWD-PERF, 10.12.2026): дома — только плотность и идентичность (ростер),
    ///    НЕ слоты. Районы (chunkId HouseMarker) получают квоту ∝ числу домов, точка спавна —
    ///    навмеш улицы вокруг случайного дома района с минимальной дистанцией между NPC;
    ///    «дом» NPC = его же точка спавна (wander-якорь), houseId/chunkId — метаданные;
    ///  • фермы (T-FARM-NPC01): якоря-точки на навмешах пяти ферм, ёмкость 1, свой контейнер на ферму;
    ///  • T-HIMALAYA01 (этап 3.1): если у зоны задан residentDefinitions — житель зоны получает
    ///    определение только своей зоны (привязка для квестов/поиска по ферме); без набора — общий пул;
    ///  • спавнит NPC батчами по бюджету времени и тикает их по фазовому расписанию с кадровым бюджетом;
    ///  • следит за сдвигом WorldRoot_0_0 (Floating Origin) и пере-выдаёт агентам цели.
    ///
    /// Стресс-тест: поле tier переключает размер толпы (100 / 300 / 1000 / 5000 / 10000) прямо в Play Mode —
    /// толпа пере-спавнится. Жёсткой ёмкости домов больше нет: число NPC района масштабируется с N,
    /// при N=10000 спавн упирается в бюджет времени (≈1 мс/NPC, замер 06-21-04), а не в слоты домов.
    ///
    /// Никаких NetworkObject/Rigidbody/CharacterController у NPC нет.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(500)]
    public sealed class PrimumNpcCrowdDirector : MonoBehaviour
    {
        /// <summary>Размер толпы для стресс-теста. Config = взять targetCount из конфига.</summary>
        public enum CrowdTier
        {
            Config = 0,
            T100 = 100,
            T300 = 300,
            T1000 = 1000,
            T5000 = 5000,
            T10000 = 10000
        }

        /// <summary>Источник якорей толпы: дома города (HouseMarker) или навмеши пяти ферм.</summary>
        public enum CrowdZoneKind
        {
            City = 0,
            Farm = 1
        }

        /// <summary>T-FARM-NPC01: одна ферма — корень (для границ) и сколько жителей на ней держать.</summary>
        [System.Serializable]
        public sealed class FarmCrowdZone
        {
            [Tooltip("ID зоны: farm_0_0 … farm_0_4 (логи, имена контейнеров, npcId определений).")]
            public string zoneId = "farm_0_0";

            [Tooltip("Корень фермы — ребёнок Primum_farms. По его рендерерам снимаются границы якорей.")]
            public Transform farmRoot;

            [Min(1)] public int targetCount = 12;

            [Tooltip("T-HIMALAYA01 (этап 3.1): определения жителей именно этой зоны. Если заданы — " +
                     "раздача идёт только внутри зоны (житель фермы носит своё определение этой фермы); " +
                     "пусто — общий пул конфига (город, ручные фермы, встроенные директоры префабов).")]
            public NpcDefinition[] residentDefinitions;
        }

        [Header("Конфиг")]
        [SerializeField] private PrimumCrowdConfig config;

        [Header("Зона")]
        [Tooltip("City — дома города; Farm — якоря на навмешах пяти ферм (farmZones).")]
        [SerializeField] private CrowdZoneKind zoneKind = CrowdZoneKind.City;

        [Tooltip("Работает только при zoneKind = Farm.")]
        [SerializeField] private FarmCrowdZone[] farmZones = System.Array.Empty<FarmCrowdZone>();

        [Header("Стресс-тест")]
        [Tooltip("Размер толпы. Config = targetCount из конфига. Переключение в Play Mode пере-спавнит толпу.")]
        [SerializeField] private CrowdTier tier = CrowdTier.Config;

        [Tooltip("Ручное переопределение, если tier = Config. 0 = взять targetCount из конфига.")]
        [SerializeField] private int overrideTargetCount = 0;

        [Tooltip("Бюджет времени на спавн, мс на кадр. Больше — быстрее спавн, но просадки кадра.")]
        [SerializeField] private float spawnBudgetMs = 4f;

        [Tooltip("Бюджет времени на тики поведения, мс на кадр.")]
        [SerializeField] private float tickBudgetMs = 2f;

        [SerializeField] private bool spawnOnStart = true;
        // T-CONSOLE01: дефолт false — периодическая стата раз в секунду это
        // отладочный инструмент, не штатный лог. Конфиг-активы могут включить явно.
        [SerializeField] private bool logStats = false;

        private const string WorldRootName = "WorldRoot_0_0";
        private const string ContainerName = "Residents";

        /// <summary>ID единственной зоны городской толпы (контейнер называется просто Residents).</summary>
        private const string DefaultZoneId = "city";

        /// <summary>Радиус рассева «уличной толпы» вокруг дома, м.</summary>
        private const float StreetScatterRadius = 22f;

        /// <summary>Радиус рассева вторых-четвёртых резидентов одного дома, м (иначе стоят стопкой в одной точке).</summary>
        private const float ResidentScatterRadius = 6f;

        /// <summary>Целевое число тиков поведения в секунду: от него считается растяжка интервала решений.</summary>
        private const float TicksPerSecondTarget = 800f;

        /// <summary>Как часто писать сводку стресс-теста, сек.</summary>
        private const float StatsInterval = 5f;

        private struct HouseAggregate
        {
            public string houseId;
            public string chunkId;
            public string zoneId;
            public Vector3 center;
            public int markers;
            public int residents;
            public int capacity;
        }

        /// <summary>
        /// T-CROWD-PERF: район города (chunkId HouseMarker). Квота спавнов района ∝ числу его домов —
        /// площадь/плотность застройки, а не жёсткие слоты «резидент на дом». Центр — средний по домам
        /// (локальные координаты WorldRoot_0_0), нужен для логов/будущего AOI-пула, не для спавна.
        /// </summary>
        private sealed class DistrictAggregate
        {
            public string chunkId = string.Empty;
            public readonly List<string> houseIds = new List<string>();
            public Vector3 centerLocal;
        }

        /// <summary>Ячейка пространственного хэша точек спавна (только сам спавн, локал. координаты корня).</summary>
        private const float SpawnCellSize = 5f;

        /// <summary>Мин. дистанция между точками спавна: агент Ø1 м + зазор; гасит «кучу в одной точке» при плотных тирах.</summary>
        private const float SpawnMinSpacing = 2.2f;

        private readonly List<PrimumCrowdNpc> _npcs = new List<PrimumCrowdNpc>();
        private readonly List<float> _tickIntervals = new List<float>();
        private readonly Dictionary<string, HouseAggregate> _houses = new Dictionary<string, HouseAggregate>();
        private readonly Dictionary<string, int> _residentsByHouse = new Dictionary<string, int>();
        private readonly List<DistrictAggregate> _districts = new List<DistrictAggregate>();
        private readonly List<float> _districtCumulative = new List<float>();
        private float _districtTotalWeight;
        private readonly Dictionary<long, List<Vector3>> _spawnCells = new Dictionary<long, List<Vector3>>();

        // T-CROWD-DET01: сидированный PRNG ТОЛЬКО раскладки спавна (районы/дома/точки).
        // Все клиенты получают одинаковые точки спавна и порядок тел; поведение/wander дальше —
        // локальный UnityEngine.Random (визуальное расхождение тел допустимо, серверная правда — хост).
        private System.Random _spawnRandom;

        /// <summary>База синтетических targetId толпы (proxy): город +spawned; фермы — диапазон зоны от zoneId (T-FARMGEN02).</summary>
        private const ulong HitTargetBase = 1UL << 60;

        private readonly System.Diagnostics.Stopwatch _tickClock = new System.Diagnostics.Stopwatch();

        private Transform _worldRoot;
        private Transform _cameraTransform;
        private readonly Dictionary<string, Transform> _containers = new Dictionary<string, Transform>();
        private SpringArmCamera _cameraRig;
        private string _cameraLodSource = string.Empty;
        private Transform _container;
        private Vector3 _lastWorldRootPosition;
        private float _cameraRefreshTime;
        private bool _spawning;
        // T-PERF58: ротация стартовых слотов спавна между директорами толпы (см. SpawnRoutine).
        private static int _spawnSlotCounter;
        private int _spawnFailed;
        private int _housesUsed;
        private int _tickCursor;

        // T-CROWD-HIT01: нужен свип регистрации CrowdHitProxy в CombatServer (хост может стартовать позже спавна).
        private bool _hitRegistrationSweepNeeded;

        // T-CROWD-PERF03: бюджет аниматоров толпы. Радиус анимирует всех попавших (на T10000
        // 62 активных ≈ 9 мс/кадр, замер 06-21-04) — теперь анимируются только N ближайших
        // к камере тел; остальные стоят в замороженной позе (LOD и так их гасит по радиусу дальше).
        private const int MaxAnimatedCrowd = 36;
        private const float AnimatorGrantRefreshSeconds = 1f;
        private readonly HashSet<PrimumCrowdNpc> _animatorGranted = new HashSet<PrimumCrowdNpc>();
        private readonly List<(PrimumCrowdNpc npc, float distSqr)> _animatorCandidates = new List<(PrimumCrowdNpc, float)>();
        private float _nextAnimatorGrantAt;

        /// <summary>Разрешён ли этому телу аниматор по бюджету (пустой грант = ещё не считался → разрешено всем).</summary>
        public bool AnimatorGranted(PrimumCrowdNpc npc)
            => _animatorGranted.Count == 0 || _animatorGranted.Contains(npc);

        private void RefreshAnimatorGrants()
        {
            float now = Time.unscaledTime;
            if (now < _nextAnimatorGrantAt) return;
            _nextAnimatorGrantAt = now + AnimatorGrantRefreshSeconds;

            _animatorGranted.Clear();
            if (!CameraLodValid || _cameraTransform == null || _npcs.Count == 0) return;

            Vector3 cameraPosition = _cameraTransform.position;
            float radius = AnimatorRadius * 1.15f;
            float radiusSqr = radius * radius;
            _animatorCandidates.Clear();
            for (int i = 0; i < _npcs.Count; i++)
            {
                var npc = _npcs[i];
                if (npc == null) continue;
                float sqr = (npc.transform.position - cameraPosition).sqrMagnitude;
                if (sqr <= radiusSqr) _animatorCandidates.Add((npc, sqr));
            }

            if (_animatorCandidates.Count > MaxAnimatedCrowd)
                _animatorCandidates.Sort((a, b) => a.distSqr.CompareTo(b.distSqr));

            int grantCount = Mathf.Min(_animatorCandidates.Count, MaxAnimatedCrowd);
            for (int i = 0; i < grantCount; i++)
                _animatorGranted.Add(_animatorCandidates[i].npc);
        }

        private CrowdTier _appliedTier;
        private bool _tierDirty;

        private float _statsTime;
        private int _statsTicks;
        private int _statsFrames;
        private float _statsTickMs;

        public Transform WorldRoot => _worldRoot;
        public Transform CameraTransform => _cameraTransform;

        /// <summary>
        /// T-PERF25: годится ли найденная камера как источник LOD. false — валидной камеры нет
        /// (риг SpringArmCamera ещё не заспавнен, Camera.main недостижима); в этом состоянии LOD обязан
        /// пропустить всех NPC: гасить визуал по мусорной позиции значит стереть толпу целиком.
        /// </summary>
        public bool CameraLodValid { get; private set; }
        public int AliveCount => _npcs.Count;
        /// <summary>T-SOUND03: живые NPC толпы для позиционных голосов (read-only).</summary>
        public IReadOnlyList<PrimumCrowdNpc> Npcs => _npcs;
        public int SpawnFailed => _spawnFailed;
        public int HousesUsed => _housesUsed;
        public PrimumCrowdConfig Config => config;
        public CrowdTier Tier => tier;
        public CrowdZoneKind Zone => zoneKind;

        /// <summary>T-HIMALAYA01: зоны фермерского директора (для редакторского аудита/билдеров).</summary>
        public FarmCrowdZone[] FarmZones => farmZones;

        /// <summary>T-FARM-NPC01: все живые директора толпы (город + фермы) — для аудио и отладки.</summary>
        public static readonly List<PrimumNpcCrowdDirector> Instances = new List<PrimumNpcCrowdDirector>();

        /// <summary>Городской директор (zoneKind = City) или null. Аудио города обязано брать его,
        /// иначе FindAnyObjectByType после появления ферм может вернуть фермерского директора.</summary>
        public static PrimumNpcCrowdDirector CityCrowd
        {
            get
            {
                for (int i = 0; i < Instances.Count; i++)
                {
                    var director = Instances[i];
                    if (director != null && director.zoneKind == CrowdZoneKind.City) return director;
                }
                return null;
            }
        }

        /// <summary>Целевое число NPC: tier → ручное переопределение → конфиг.</summary>
        public int TargetCount
        {
            get
            {
                // Фермы не используют стресс-тиры: цель — сумма целей пяти зон.
                if (zoneKind == CrowdZoneKind.Farm)
                {
                    int sum = 0;
                    if (farmZones != null)
                        for (int i = 0; i < farmZones.Length; i++)
                            if (farmZones[i] != null) sum += Mathf.Max(0, farmZones[i].targetCount);
                    if (sum > 0) return sum;
                }

                if (tier != CrowdTier.Config) return (int)tier;
                if (overrideTargetCount > 0) return overrideTargetCount;
                return config != null ? config.targetCount : 0;
            }
        }

        /// <summary>Радиус аниматора: на больших тирах сужается, иначе анимация съедает кадр.</summary>
        public float AnimatorRadius
        {
            get
            {
                if (config == null) return 120f;
                switch (tier)
                {
                    case CrowdTier.T10000: return 60f;
                    case CrowdTier.T5000: return 80f;
                    case CrowdTier.T1000: return 100f;
                    default: return config.animatorRadius;
                }
            }
        }

        /// <summary>Avoidance отключается с 300+ NPC: иначе агенты душат друг друга и CPU.</summary>
        public bool AvoidanceDisabled => (config != null && config.disableAvoidance) || TargetCount >= 300;

        private void Awake()
        {
            _worldRoot = ResolveWorldRoot();
            // У ферм контейнеры создаются по зонам (Residents_<zoneId>); пустой городской
            // Residents в корне фермерской толпы не нужен.
            if (zoneKind == CrowdZoneKind.City) _container = EnsureContainer(DefaultZoneId);
            if (_worldRoot != null) _lastWorldRootPosition = _worldRoot.position;
            _appliedTier = tier;
        }

        private void OnEnable()
        {
            if (!Instances.Contains(this)) Instances.Add(this);
        }

        private void OnDisable()
        {
            Instances.Remove(this);
        }

        private void Start()
        {
            if (spawnOnStart) SpawnNow();
        }

        private void OnValidate()
        {
            // Переключатель тира в Play Mode пере-спавнит толпу (без рекомпиляции и рестарта).
            if (Application.isPlaying && _appliedTier != tier) _tierDirty = true;
        }

        private Transform ResolveWorldRoot()
        {
            if (transform.parent != null && transform.parent.name == WorldRootName) return transform.parent;
            var found = GameObject.Find(WorldRootName);
            if (found != null) return found.transform;
            Debug.LogError("[PrimumCrowd] WorldRoot_0_0 не найден: NPC не поедут вместе с миром при Floating Origin.");
            return transform.parent;
        }

        /// <summary>Публичный запуск (из инспектора, тестов, будущих тиров).</summary>
        public void SpawnNow()
        {
            if (_spawning) return;
            if (config == null) { Debug.LogError("[PrimumCrowd] config не назначен."); return; }
            if (config.npcTemplate == null) { Debug.LogError("[PrimumCrowd] npcTemplate не назначен."); return; }
            if (_worldRoot == null) return;
            StartCoroutine(SpawnRoutine());
        }

        public void ClearCrowd()
        {
            StopAllCoroutines();
            _spawning = false;
            ClearNpcs();
        }

        private void ClearNpcs()
        {
            for (int i = 0; i < _npcs.Count; i++)
                if (_npcs[i] != null) Destroy(_npcs[i].gameObject);
            _npcs.Clear();
            for (int i = 0; i < _corpses.Count; i++)
                if (_corpses[i].npc != null) Destroy(_corpses[i].npc.gameObject);
            _corpses.Clear();
            _tickIntervals.Clear();
            _residentsByHouse.Clear();
            _spawnFailed = 0;
            _housesUsed = 0;
            _tickCursor = 0;
            _hitRegistrationSweepNeeded = false;
            _statsTime = 0f;
            _statsTicks = 0;
            _statsFrames = 0;
            _statsTickMs = 0f;
        }

        /// <summary>
        /// T-CROWD-HIT01: регистрация прокси толпы в серверном CombatServer. Тела спавнятся
        /// ДО старта хоста, поэтому одного раза в Initialize мало: свип в LateUpdate, пока
        /// хост не поднялся (флаг ставит каждый спавн; на чистом клиенте свип — no-op по IsServer).
        /// </summary>
        private void SweepHitRegistrations()
        {
            if (!_hitRegistrationSweepNeeded) return;
            bool anyPending = false;
            for (int i = 0; i < _npcs.Count; i++)
            {
                var npc = _npcs[i];
                if (npc == null) continue;
                var proxy = npc.HitProxy;
                if (proxy != null && !proxy.Registered && !proxy.TryRegister()) anyPending = true;
            }
            if (!anyPending) _hitRegistrationSweepNeeded = false;
        }

        private struct CorpseEntry
        {
            public PrimumCrowdNpc npc;
            public float destroyAt;
        }

        private readonly List<CorpseEntry> _corpses = new List<CorpseEntry>();

        /// <summary>Сколько секунд труп лежит до деспавна (Death-анимация успевает отыграть).</summary>
        private const float CorpseLingerSeconds = 2.5f;

        /// <summary>
        /// T-CROWD-HIT01: тело убито (HP прокси = 0 на хосте) — снять из тиков сразу;
        /// GameObject деспавнится с задержкой трупа (или мгновенно без Death-анимации в контроллере).
        /// </summary>
        public void OnCrowdNpcKilled(PrimumCrowdNpc npc, bool corpseDelay)
        {
            if (npc == null) return;
            int index = _npcs.IndexOf(npc);
            if (index >= 0)
            {
                _npcs.RemoveAt(index);
                if (index < _tickIntervals.Count) _tickIntervals.RemoveAt(index);
                if (_tickCursor > index) _tickCursor--;
            }

            if (corpseDelay)
                _corpses.Add(new CorpseEntry { npc = npc, destroyAt = Time.time + CorpseLingerSeconds });
            else
                Destroy(npc.gameObject);
        }

        private void ProcessCorpses()
        {
            if (_corpses.Count == 0) return;
            float now = Time.time;
            for (int i = _corpses.Count - 1; i >= 0; i--)
            {
                if (now < _corpses[i].destroyAt) continue;
                var npc = _corpses[i].npc;
                _corpses.RemoveAt(i);
                if (npc != null) Destroy(npc.gameObject);
            }
        }

        /// <summary>Кап одновременных бойцов толпы на директора (BrainPool MVP, crowd_brains/02).</summary>
        private const int MaxPromotedCrowdFighters = 8;

        /// <summary>
        /// T-CROWD-HIT01+03: реакция на живой удар. Жертва и два ближайших соседа (15 м)
        /// промоутятся в бойцов в пределах бюджета; сверх бюджета и без атакующего — бегство
        /// (прежняя паника H0). Событийное, не тик — O(N) на удар допустим.
        /// </summary>
        public void HandleCrowdHit(PrimumCrowdNpc victim, Vector3 threatWorldPos, ulong attackerId)
        {
            if (victim == null) return;
            int promoted = CountPromotedFighters();

            promoted = ReactOrPromote(victim, threatWorldPos, attackerId, promoted);

            Vector3 victimPos = victim.transform.position;
            const float panicRadiusSqr = 15f * 15f;
            PrimumCrowdNpc nearest = null;
            float nearestSqr = panicRadiusSqr;
            PrimumCrowdNpc second = null;
            float secondSqr = panicRadiusSqr;

            for (int i = 0; i < _npcs.Count; i++)
            {
                var npc = _npcs[i];
                if (npc == null || npc == victim) continue;
                if (npc.IsAggroActive) continue;
                float sqr = (npc.transform.position - victimPos).sqrMagnitude;
                if (sqr >= panicRadiusSqr) continue;
                if (sqr < nearestSqr)
                {
                    second = nearest; secondSqr = nearestSqr;
                    nearest = npc; nearestSqr = sqr;
                }
                else if (sqr < secondSqr)
                {
                    second = npc; secondSqr = sqr;
                }
            }

            if (nearest != null) promoted = ReactOrPromote(nearest, threatWorldPos, attackerId, promoted);
            if (second != null) promoted = ReactOrPromote(second, threatWorldPos, attackerId, promoted);
        }

        private int CountPromotedFighters()
        {
            int count = 0;
            for (int i = 0; i < _npcs.Count; i++)
                if (_npcs[i] != null && _npcs[i].IsAggroActive) count++;
            return count;
        }

        /// <summary>
        /// Промоут в пределах бюджета (повторный удар по уже агро-телу бюджет не ест), иначе бегство.
        /// Гейт — разрешённая позиция угрозы, а НЕ attackerId != 0: на хосте локальный игрок имеет id 0
        /// (T-CROWD-HIT04: из-за гейта по id хостовые тела никогда не промоутились и только убегали).
        /// </summary>
        private int ReactOrPromote(PrimumCrowdNpc npc, Vector3 threatWorldPos, ulong attackerId, int promoted)
        {
            if (threatWorldPos != Vector3.zero && (npc.IsAggroActive || promoted < MaxPromotedCrowdFighters))
            {
                bool wasActive = npc.IsAggroActive;
                npc.PromoteToFight(attackerId, threatWorldPos);
                return wasActive ? promoted : promoted + 1;
            }

            npc.ReactToHit(threatWorldPos);
            return promoted;
        }

        [ContextMenu("Primum Crowd / Respawn")]
        private void RespawnFromContextMenu()
        {
            ClearCrowd();
            SpawnNow();
        }

        private IEnumerator SpawnRoutine()
        {
            // T-PERF58: директора толпы (город 1000 + Himalaya 826 + фермы 196) стартуют
            // одновременно одним кадром; слот размазывает начала спавнов на 6/12 кадров.
            int spawnSlot = _spawnSlotCounter++ % 3;
            for (int frame = 0; frame < spawnSlot * 6; frame++) yield return null;

            _spawning = true;
            _appliedTier = tier;
            ClearNpcs();
            BuildHouseIndex();
            _spawnCells.Clear();
            _spawnRandom = new System.Random(SpawnSeed());

            // T-JITTER-NPC (29.11): контейнер толпы ставим пивотом к домам ДО спавна. Иначе NPC
            // получают localPosition ~40 км (Floating Origin двигает только корень сцены), и
            // humanoid-скиннинг дрожит: замер 5.7 мм рывков вершин за кадр против 1.45 мм при
            // маленьких локальных координатах. Мировые позиции NPC при этом не меняются.
            PlaceContainers();

            int target = TargetCount;
            if (target <= 0) { _spawning = false; yield break; }

            var houseOrder = BuildHouseOrder();
            int houseCursor = 0;
            int spawned = 0;
            int consecutiveFails = 0;
            int failLimit = Mathf.Max(500, target * 2);
            int logStep = Mathf.Max(100, target / 10);
            int nextLog = logStep;

            var catalog = config.modelCatalog;
            var defs = config.residentDefinitions;

            // T-NAME01: определения делим по полу модели. Иначе при target > defs.Length
            // (город: 10000 NPC на 100 определений, модели чередуются каждые 6) мужское имя
            // попадало на женскую модель и наоборот.
            var maleDefs = new List<NpcDefinition>();
            var femaleDefs = new List<NpcDefinition>();
            var neutralDefs = new List<NpcDefinition>();
            BuildDefinitionGenderBuckets(defs, catalog, maleDefs, femaleDefs, neutralDefs);
            int maleDefCursor = 0, femaleDefCursor = 0, neutralDefCursor = 0;

            // T-HIMALAYA01 (этап 3.1): зоны со своим набором определений раздаются локально —
            // житель фермы получает определение своей зоны, а не из глобального пула конфига.
            // Зоны без набора (город, ручные фермы, встроенные директоры префабов) в словарь
            // не попадают и идут прежним глобальным путём ниже.
            var zoneBindings = BuildZoneBindings(catalog);

            // T-CROWD-ID: уникальный рантайм-id на тело. Базовых определений 100, тел — до 10000:
            // без уникальности реестр NpcController перезаписывает тела (E-диалог лишь у ~100 из 300).
            var usedCrowdIds = new HashSet<string>();

            // На больших тирах решения принимаем реже: 800 тиков/с суммарно — уже предел кадра.
            float intervalScale = Mathf.Clamp(target / TicksPerSecondTarget, 1f, 4f);
            // T-PERF58: кап 2 мс — сериализованные 4 мс у трёх директоров суммировались в одном
            // кадре, а шаг корутины в профайлере выходил ~10 мс (Instantiate шаблона тела с
            // TMP-неймплейтом дороже проверки бюджета между телами). Спавн дольше, спайк меньше.
            float spawnBudget = Mathf.Clamp(spawnBudgetMs, 0.5f, 2f);
            var budget = new System.Diagnostics.Stopwatch();

            if (logStats)
                Debug.Log($"[PrimumCrowd] spawn start: target={target} zone={zoneKind} tier={tier} " +
                          $"anchors={_houses.Count} districts={_districts.Count} cap={TotalCapacity()} " +
                          $"boundZones={zoneBindings.Count} intervalScale={intervalScale:F2}");

            while (spawned < target)
            {
                budget.Reset();
                budget.Start();
                int inBatch = 0;

                while (spawned < target && inBatch < 4096 && budget.Elapsed.TotalMilliseconds < spawnBudget)
                {
                    inBatch++;

                    if (!TryPlace(ref houseCursor, houseOrder, out var houseId, out var chunkId, out var zoneId,
                                  out var homeCenter, out var finalSpawn))
                    {
                        _spawnFailed++;
                        if (++consecutiveFails >= failLimit)
                        {
                            Debug.LogError($"[PrimumCrowd] спавн прерван: {consecutiveFails} промахов подряд " +
                                           $"(spawned={spawned}/{target}). Проверь навмеш WorldRoot_0_0.");
                            _spawning = false;
                            yield break;
                        }
                        continue;
                    }
                    consecutiveFails = 0;

                    GameObject model;
                    NpcDefinition definition;
                    if (zoneId != null && zoneBindings.TryGetValue(zoneId, out var binding))
                    {
                        // Локальная раздача зоны: модель — по локальному счётчику зоны,
                        // определение — из набора этой зоны того же пола.
                        model = binding.NextModel(catalog);
                        definition = binding.PickDefinition(model);
                    }
                    else
                    {
                        model = (catalog != null && catalog.Length > 0) ? catalog[spawned % catalog.Length] : null;
                        definition = PickDefinitionForModel(model, defs, spawned,
                            maleDefs, femaleDefs, neutralDefs,
                            ref maleDefCursor, ref femaleDefCursor, ref neutralDefCursor);
                    }
                    var controller = ResolveController(model);

                    var go = Instantiate(config.npcTemplate, EnsureContainer(zoneId), false);
                    // T-FARMGEN02 (Task E): в Farm-режиме crowdId префиксуется zoneId — генеративные
                    // фермы (своя namespaceId-зона) не сталкиваются с ручными farm_0_* и городом.
                    string crowdId = ResolveUniqueCrowdId(definition, spawned, usedCrowdIds,
                        zoneKind == CrowdZoneKind.Farm ? zoneId : null);
                    go.name = crowdId;

                    var npc = go.GetComponent<PrimumCrowdNpc>();
                    if (npc == null)
                    {
                        Debug.LogError("[PrimumCrowd] В шаблоне нет PrimumCrowdNpc.");
                        Destroy(go);
                        _spawning = false;
                        yield break;
                    }

                    Vector3 homeLocal = _worldRoot.InverseTransformPoint(homeCenter);
                    float phase = (spawned * 0.137f) % 1f;
                    // T-CROWD-DET01: детерминированный targetId (зона + индекс спавна) вместо глобального счётчика.
                    // T-FARMGEN02 (Task E): в Farm-режиме диапазон зоны выводится из zoneId —
                    // (StableHash(zoneId)%90000 + 1)*100000 + spawned; бакет +1, чтобы зона с хэшем 0
                    // не легла на городской диапазон Base+spawned. Для farm_0_0..farm_0_4 хэши различны
                    // (50346..50350 после +1 — проверено), поведение ручных ферм не меняется, id уникальны на зону.
                    ulong hitTargetId = HitTargetBase
                        + (zoneKind == CrowdZoneKind.Farm
                            ? (ulong)(StableHash(zoneId ?? string.Empty) % 90000 + 1) * 100000UL + (ulong)spawned
                            : (ulong)spawned);
                    npc.Initialize(this, config, definition, crowdId, hitTargetId, houseId, chunkId, homeLocal, finalSpawn, model, controller, phase);
                    _hitRegistrationSweepNeeded = true;

                    _npcs.Add(npc);
                    _tickIntervals.Add(Random.Range(config.decisionIntervalMin, config.decisionIntervalMax) * intervalScale);
                    spawned++;

                    if (logStats && spawned >= nextLog)
                    {
                        Debug.Log($"[PrimumCrowd] spawn {spawned}/{target} (housesUsed={_housesUsed}, failed={_spawnFailed})");
                        nextLog += logStep;
                    }
                }

                budget.Stop();
                yield return null;
            }

            _lastWorldRootPosition = _worldRoot.position;
            _spawning = false;
            if (logStats) LogStats();
            else
                Debug.Log($"[PrimumCrowd] спавн завершён: n={_npcs.Count}/{target} housesUsed={_housesUsed} " +
                          $"failed={_spawnFailed} lodCamera={(CameraLodValid ? _cameraLodSource : "нет")}");
        }

        /// <summary>
        /// Город: распределение по КВОТАМ РАЙОНОВ, а не по слотам домов (T-CROWD-PERF).
        /// Район выбирается взвешенно по числу домов, дом внутри района — равномерно,
        /// точка — навмеш улицы вокруг дома с минимальной дистанцией до уже заспавненных.
        /// Дом остаётся только метаданной (identity/ростер): «дома» NPC — его точка спавна.
        /// Фермы идут прежним путём ниже (якоря ёмкости 1 + уличный добор вокруг них).
        /// </summary>
        private bool TryPlaceCity(out string houseId, out string chunkId,
                                  out string zoneId, out Vector3 homeCenter, out Vector3 spawnPos)
        {
            houseId = string.Empty;
            chunkId = string.Empty;
            zoneId = DefaultZoneId;
            homeCenter = Vector3.zero;
            spawnPos = Vector3.zero;
            if (_districts.Count == 0 || _districtTotalWeight <= 0f) return false;

            for (int attempt = 0; attempt < 12; attempt++)
            {
                var district = PickDistrictWeighted();
                if (district == null || district.houseIds.Count == 0) continue;
                string candidateId = district.houseIds[EnsureSpawnRandom().Next(district.houseIds.Count)];
                if (!_houses.TryGetValue(candidateId, out var aggregate)) continue;

                Vector3 centerWorld = HouseCenterWorld(aggregate.center);
                if (!TrySampleNear(centerWorld, StreetScatterRadius, out var pos)) continue;
                if (!IsSpawnPointFree(pos))
                {
                    // Тесно у этого дома: ещё пара проб вокруг него, прежде чем перевыбирать район.
                    bool freed = false;
                    for (int retry = 0; retry < 3 && !freed; retry++)
                    {
                        if (!TrySampleNear(centerWorld, StreetScatterRadius, out var retryPos)) break;
                        if (IsSpawnPointFree(retryPos)) { pos = retryPos; freed = true; }
                    }
                    if (!freed) continue;
                }

                RegisterSpawnPoint(pos);
                aggregate.residents++;
                _houses[candidateId] = aggregate;
                _residentsByHouse[candidateId] = aggregate.residents;
                if (aggregate.residents == 1) _housesUsed++;

                houseId = candidateId;
                chunkId = aggregate.chunkId;
                // «Дом» NPC — фактически точка, где он стоит: wander крутится вокруг улицы,
                // а не вокруг центра дома (часто внутри застройки/двора).
                homeCenter = pos;
                spawnPos = pos;
                return true;
            }

            return false;
        }

        private int SpawnSeed()
        {
            // T-FARMGEN02 (Task E): Farm-режим XOR-ит хэши zoneId всех зон директора (у генеративной
            // фермы зона одна — её namespaceId; у ручного директора — пять farm_0_*). Город — без изменений.
            if (zoneKind != CrowdZoneKind.Farm)
                return StableHash("primum_city_crowd_v1") ^ 0x5F356495;
            int seed = StableHash("primum_farm_crowd_v1") ^ 0x5F356495;
            if (farmZones != null)
            {
                for (int i = 0; i < farmZones.Length; i++)
                {
                    var zone = farmZones[i];
                    if (zone == null) continue;
                    string zoneId = !string.IsNullOrEmpty(zone.zoneId)
                        ? zone.zoneId
                        : (zone.farmRoot != null ? zone.farmRoot.name : string.Empty);
                    seed ^= StableHash(zoneId);
                }
            }
            return seed;
        }

        private System.Random EnsureSpawnRandom()
        {
            if (_spawnRandom == null) _spawnRandom = new System.Random(SpawnSeed());
            return _spawnRandom;
        }

        private DistrictAggregate PickDistrictWeighted()
        {
            float roll = (float)EnsureSpawnRandom().NextDouble() * _districtTotalWeight;
            for (int i = 0; i < _districtCumulative.Count; i++)
                if (roll <= _districtCumulative[i]) return _districts[i];
            return _districts[_districts.Count - 1];
        }

        private static long SpawnCellKey(int cellX, int cellZ)
            => ((long)(cellX + 4096) << 32) | (uint)(cellZ + 4096);

        /// <summary>Точка свободна, если в соседних ячейках хэша нет спавнов ближе SpawnMinSpacing (координаты корня сцены).</summary>
        private bool IsSpawnPointFree(Vector3 worldPos)
        {
            if (_spawnCells.Count == 0) return true;
            Vector3 local = ToWorldRootLocal(worldPos);
            int cellX = Mathf.FloorToInt(local.x / SpawnCellSize);
            int cellZ = Mathf.FloorToInt(local.z / SpawnCellSize);
            float minSqr = SpawnMinSpacing * SpawnMinSpacing;
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (!_spawnCells.TryGetValue(SpawnCellKey(cellX + dx, cellZ + dz), out var points)) continue;
                for (int i = 0; i < points.Count; i++)
                    if ((points[i] - local).sqrMagnitude < minSqr) return false;
            }
            return true;
        }

        private void RegisterSpawnPoint(Vector3 worldPos)
        {
            Vector3 local = ToWorldRootLocal(worldPos);
            long key = SpawnCellKey(
                Mathf.FloorToInt(local.x / SpawnCellSize),
                Mathf.FloorToInt(local.z / SpawnCellSize));
            if (!_spawnCells.TryGetValue(key, out var points))
            {
                points = new List<Vector3>();
                _spawnCells[key] = points;
            }
            points.Add(local);
        }

        /// <summary>
        /// Выбор точки спавна (фермы): сначала якоря со свободной ёмкостью, затем уличная толпа —
        /// рассев вокруг случайного якоря (иначе все лишние встают в один центр навмеша).
        /// Город сюда больше не попадает — см. TryPlaceCity.
        /// </summary>
        private bool TryPlace(ref int houseCursor, List<string> houseOrder, out string houseId, out string chunkId,
                              out string zoneId, out Vector3 homeCenter, out Vector3 spawnPos)
        {
            if (zoneKind == CrowdZoneKind.City)
                return TryPlaceCity(out houseId, out chunkId, out zoneId, out homeCenter, out spawnPos);

            houseId = string.Empty;
            chunkId = string.Empty;
            zoneId = DefaultZoneId;
            homeCenter = Vector3.zero;
            spawnPos = Vector3.zero;
            if (houseOrder == null || houseOrder.Count == 0) return false;

            int count = houseOrder.Count;
            for (int probe = 0; probe < count; probe++)
            {
                if (houseCursor >= count) houseCursor = 0;
                string candidateId = houseOrder[houseCursor++];
                var aggregate = _houses[candidateId];
                int capacity = CapacityOf(aggregate);
                if (aggregate.residents >= capacity) continue;

                // Первый резидент встаёт у самого дома, следующие — в радиусе ResidentScatterRadius:
                // без этого 2–4 жителя одного дома спавнятся в одну точку навмеша и стоят стопкой.
                Vector3 centerWorld = HouseCenterWorld(aggregate.center);
                bool sampled;
                Vector3 pos;
                if (aggregate.residents == 0) sampled = TrySampleHouse(centerWorld, out pos);
                else sampled = TrySampleNear(centerWorld, ResidentScatterRadius, out pos);

                if (!sampled)
                {
                    // Дом не стоит на навмеше: закрываем его ёмкость и идём дальше.
                    aggregate.residents = capacity;
                    _houses[candidateId] = aggregate;
                    continue;
                }

                aggregate.residents++;
                _houses[candidateId] = aggregate;
                _residentsByHouse[candidateId] = aggregate.residents;
                if (aggregate.residents == 1) _housesUsed++;

                houseId = candidateId;
                chunkId = aggregate.chunkId;
                zoneId = string.IsNullOrEmpty(aggregate.zoneId) ? DefaultZoneId : aggregate.zoneId;
                homeCenter = centerWorld;
                spawnPos = pos;
                return true;
            }

            // Домовых мест не осталось: уличная толпа, рассеянная вокруг случайного дома.
            for (int attempt = 0; attempt < 8; attempt++)
            {
                var key = houseOrder[Random.Range(0, count)];
                var aggregate = _houses[key];
                Vector3 centerWorld = HouseCenterWorld(aggregate.center);
                if (!TrySampleNear(centerWorld, StreetScatterRadius, out var pos)) continue;

                houseId = key;
                chunkId = aggregate.chunkId;
                zoneId = string.IsNullOrEmpty(aggregate.zoneId) ? DefaultZoneId : aggregate.zoneId;
                homeCenter = centerWorld;
                spawnPos = pos;
                return true;
            }

            return false;
        }

        private int CapacityOf(HouseAggregate aggregate)
            => aggregate.capacity > 0 ? aggregate.capacity : Mathf.Max(1, config.maxResidentsPerHouse);

        private RuntimeAnimatorController ResolveController(GameObject model)
        {
            if (model == null) return config.animatorControllerFemale;
            string n = model.name;
            bool female = n.Contains("Female") || n.Contains("_Girl") || n.Contains("_Boy");
            // Boy/Girl — детские модели: женский набор клипов ближе по росту.
            return female || !n.Contains("Male")
                ? (config.animatorControllerFemale != null ? config.animatorControllerFemale : config.animatorControllerMale)
                : (config.animatorControllerMale != null ? config.animatorControllerMale : config.animatorControllerFemale);
        }

        /// <summary>
        /// T-HIMALAYA01 (этап 3.1): локальная раздача одной зоны фермы. Определение с локальным
        /// индексом i внутри зоны сгенерировано под модель catalog[(ModelOffset + i) % Length] —
        /// билдер (GeneratedFarmCrowdBuilder.CreateDefinitions) считает это смещение тем же
        /// FarmZoneModelOffset, поэтому пол имени совпадает с полом модели, а каждое тело зоны
        /// получает своё определение зоны без глобального пула. Пара NextModel + PickDefinition
        /// вызывается строго последовательно на одно тело.
        /// </summary>
        public sealed class FarmZoneDefinitionBinding
        {
            private readonly NpcDefinition[] _definitions;
            private readonly List<NpcDefinition> _male = new List<NpcDefinition>();
            private readonly List<NpcDefinition> _female = new List<NpcDefinition>();
            private readonly List<NpcDefinition> _neutral = new List<NpcDefinition>();
            private int _maleCursor;
            private int _femaleCursor;
            private int _neutralCursor;
            private int _fallbackCursor;
            private int _spawnedInZone;

            internal FarmZoneDefinitionBinding(NpcDefinition[] definitions, GameObject[] catalog, string zoneId)
            {
                _definitions = definitions;
                ZoneId = zoneId ?? string.Empty;
                ModelOffset = FarmZoneModelOffset(ZoneId, catalog != null ? catalog.Length : 0);

                if (definitions == null) return;
                for (int i = 0; i < definitions.Length; i++)
                {
                    var def = definitions[i];
                    if (def == null) continue;
                    var model = catalog != null && catalog.Length > 0
                        ? catalog[(ModelOffset + i) % catalog.Length]
                        : null;
                    switch (PrimumNpcModelGenderUtil.Resolve(model))
                    {
                        case PrimumNpcModelGender.Male: _male.Add(def); break;
                        case PrimumNpcModelGender.Female: _female.Add(def); break;
                        default: _neutral.Add(def); break;
                    }
                }
            }

            public string ZoneId { get; }
            public int ModelOffset { get; }
            public int DefinitionCount => _definitions != null ? _definitions.Length : 0;
            public int SpawnedInZone => _spawnedInZone;
            public int MaleCount => _male.Count;
            public int FemaleCount => _female.Count;
            public int NeutralCount => _neutral.Count;

            /// <summary>Модель следующего тела зоны (локальный круг каталога со смещением зоны).</summary>
            public GameObject NextModel(GameObject[] catalog)
            {
                if (catalog == null || catalog.Length == 0) return null;
                return catalog[(ModelOffset + _spawnedInZone) % catalog.Length];
            }

            /// <summary>Определение того же пола, что и модель; курсоры идут по набору зоны по кругу.</summary>
            public NpcDefinition PickDefinition(GameObject model)
            {
                NpcDefinition picked = null;
                switch (PrimumNpcModelGenderUtil.Resolve(model))
                {
                    case PrimumNpcModelGender.Male: picked = PickFromBucket(_male, ref _maleCursor); break;
                    case PrimumNpcModelGender.Female: picked = PickFromBucket(_female, ref _femaleCursor); break;
                    default: picked = PickFromBucket(_neutral, ref _neutralCursor); break;
                }

                if (picked == null && _definitions != null && _definitions.Length > 0)
                    picked = _definitions[_fallbackCursor++ % _definitions.Length];

                _spawnedInZone++;
                return picked;
            }
        }

        /// <summary>
        /// T-HIMALAYA01 (этап 3.1): стартовое смещение круга моделей зоны — общее для билдера
        /// определений и рантайма, чтобы полы сходились внутри каждой зоны при любом порядке
        /// зон в сцене и у каждого клиента одинаково.
        /// </summary>
        public static int FarmZoneModelOffset(string zoneId, int catalogLength)
            => catalogLength <= 0 ? 0 : StableHash(zoneId ?? string.Empty) % catalogLength;

        /// <summary>Биндинг зоны по её набору определений; null — набора нет (глобальный пул).</summary>
        public static FarmZoneDefinitionBinding BuildFarmZoneBinding(
            NpcDefinition[] definitions, GameObject[] catalog, string zoneId)
            => definitions != null && definitions.Length > 0
                ? new FarmZoneDefinitionBinding(definitions, catalog, zoneId)
                : null;

        /// <summary>Зоны со своим набором определений (режим Farm); ключ — zoneId агрегатов якорей.</summary>
        private Dictionary<string, FarmZoneDefinitionBinding> BuildZoneBindings(GameObject[] catalog)
        {
            var result = new Dictionary<string, FarmZoneDefinitionBinding>();
            if (zoneKind != CrowdZoneKind.Farm || farmZones == null) return result;

            for (int i = 0; i < farmZones.Length; i++)
            {
                var zone = farmZones[i];
                if (zone == null || zone.residentDefinitions == null || zone.residentDefinitions.Length == 0)
                    continue;

                // Тот же фолбэк, что в BuildFarmAnchorIndex: aggregate.zoneId, по которому
                // TryPlace возвращает зону спавна.
                string zoneId = !string.IsNullOrEmpty(zone.zoneId)
                    ? zone.zoneId
                    : (zone.farmRoot != null ? zone.farmRoot.name : string.Empty);
                if (result.ContainsKey(zoneId))
                {
                    Debug.LogWarning($"[PrimumCrowd] зона '{zoneId}': дублирующийся набор определений — оставлен первый.");
                    continue;
                }
                result[zoneId] = BuildFarmZoneBinding(zone.residentDefinitions, catalog, zoneId);
            }
            return result;
        }

        /// <summary>
        /// T-NAME01: раскладывает определения по полу модели, под которую они генерировались
        /// (инвариант генератора: defs[i] ↔ catalog[i % catalog.Length]).
        /// </summary>
        private static void BuildDefinitionGenderBuckets(
            NpcDefinition[] defs, GameObject[] catalog,
            List<NpcDefinition> male, List<NpcDefinition> female, List<NpcDefinition> neutral)
        {
            if (defs == null) return;
            for (int i = 0; i < defs.Length; i++)
            {
                var def = defs[i];
                if (def == null) continue;

                var model = catalog != null && catalog.Length > 0 ? catalog[i % catalog.Length] : null;
                switch (PrimumNpcModelGenderUtil.Resolve(model))
                {
                    case PrimumNpcModelGender.Male:
                        male.Add(def);
                        break;
                    case PrimumNpcModelGender.Female:
                        female.Add(def);
                        break;
                    default:
                        neutral.Add(def);
                        break;
                }
            }
        }

        /// <summary>
        /// T-NAME01: выдаёт определение того же пола, что и модель. Курсоры на пол циклически
        /// проходят весь пул, поэтому имя не залипает на первых определениях.
        /// </summary>
        private static NpcDefinition PickDefinitionForModel(
            GameObject model, NpcDefinition[] defs, int spawned,
            List<NpcDefinition> male, List<NpcDefinition> female, List<NpcDefinition> neutral,
            ref int maleCursor, ref int femaleCursor, ref int neutralCursor)
        {
            NpcDefinition definition = null;
            switch (PrimumNpcModelGenderUtil.Resolve(model))
            {
                case PrimumNpcModelGender.Male:
                    definition = PickFromBucket(male, ref maleCursor);
                    break;
                case PrimumNpcModelGender.Female:
                    definition = PickFromBucket(female, ref femaleCursor);
                    break;
                default:
                    definition = PickFromBucket(neutral, ref neutralCursor);
                    break;
            }

            // Фолбэк только для конфига без каталога/разбивки — иначе пол уже гарантирован.
            if (definition == null && defs != null && defs.Length > 0)
                definition = defs[spawned % defs.Length];
            return definition;
        }

        private static NpcDefinition PickFromBucket(List<NpcDefinition> bucket, ref int cursor)
        {
            if (bucket == null || bucket.Count == 0) return null;
            if (cursor >= bucket.Count) cursor = 0;
            return bucket[cursor++];
        }

        /// <summary>
        /// T-CROWD-ID: уникальный id тела. Первый проход по базовому npcId как есть;
        /// повторы (тел больше определений / бакеты разного размера) получают суффикс порядкового номера.
        /// </summary>
        private static string ResolveUniqueCrowdId(NpcDefinition definition, int spawned, HashSet<string> used, string zonePrefix = null)
        {
            // T-FARMGEN02 (Task E): Farm-режим префиксует id зоной (null в городе — поведение без изменений).
            string baseId = definition != null && !string.IsNullOrEmpty(definition.npcId)
                ? definition.npcId
                : "primum_crowd";
            if (!string.IsNullOrEmpty(zonePrefix)) baseId = zonePrefix + "_" + baseId;
            string candidate = used.Add(baseId) ? baseId : baseId + "_" + spawned.ToString("D5");
            used.Add(candidate);
            return candidate;
        }

        private bool TrySampleHouse(Vector3 worldCenter, out Vector3 position)
        {
            if (NavMesh.SamplePosition(worldCenter, out var hit, config.houseSampleRadius, NavMesh.AllAreas))
            {
                position = hit.position;
                return true;
            }
            if (NavMesh.SamplePosition(worldCenter, out hit, config.houseSampleFallbackRadius, NavMesh.AllAreas))
            {
                position = hit.position;
                return true;
            }
            position = default;
            return false;
        }

        /// <summary>
        /// Рассев вокруг точки: сидированная точка в диске radius (равномерно по площади),
        /// ближайшая к навмешу. Сид — T-CROWD-DET01: раскладка одинакова у всех клиентов.
        /// </summary>
        private bool TrySampleNear(Vector3 worldCenter, float radius, out Vector3 position)
        {
            var rng = EnsureSpawnRandom();
            for (int i = 0; i < 6; i++)
            {
                double angle = rng.NextDouble() * System.Math.PI * 2.0;
                double discR = radius * System.Math.Sqrt(rng.NextDouble());
                Vector3 candidate = worldCenter + new Vector3((float)(System.Math.Cos(angle) * discR), 0f, (float)(System.Math.Sin(angle) * discR));
                if (NavMesh.SamplePosition(candidate, out var hit, 6f, NavMesh.AllAreas))
                {
                    position = hit.position;
                    return true;
                }
            }
            return TrySampleHouse(worldCenter, out position);
        }

        // T-CROWD-PERF03: индекс домов/якорей строится один раз на сцену (дома статичны,
        // локальные координаты корня не меняются от FO). Раньше пере-спавн платил глобальный
        // FindObjectsByType<HouseMarker> (~0.9 с в первом кадре спавна, замер 06-37-39).
        private bool _houseIndexBuilt;

        private void ResetHouseResidents()
        {
            _residentsByHouse.Clear();
            _housesUsed = 0;
            var keys = new List<string>(_houses.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                var a = _houses[keys[i]];
                a.residents = 0;
                _houses[keys[i]] = a;
            }
        }

        /// <summary>Центр дома хранится В ЛОКАЛЬНЫХ координатах WorldRoot_0_0, не в мировых.</summary>
        private void BuildHouseIndex()
        {
            if (zoneKind == CrowdZoneKind.Farm)
            {
                BuildFarmAnchorIndex();
                return;
            }

            if (_houseIndexBuilt && _houses.Count > 0)
            {
                ResetHouseResidents();
                return;
            }

            _houses.Clear();
            _residentsByHouse.Clear();
            _housesUsed = 0;

            var markers = FindObjectsByType<HouseMarker>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < markers.Length; i++)
            {
                var m = markers[i];
                if (m == null || string.IsNullOrEmpty(m.houseId)) continue;
                Vector3 markerLocal = ToWorldRootLocal(m.MapPosition);
                if (_houses.TryGetValue(m.houseId, out var aggregate))
                {
                    aggregate.center += markerLocal;
                    aggregate.markers++;
                    _houses[m.houseId] = aggregate;
                }
                else
                {
                    _houses[m.houseId] = new HouseAggregate
                    {
                        houseId = m.houseId,
                        chunkId = m.chunkId,
                        zoneId = DefaultZoneId,
                        center = markerLocal,
                        markers = 1,
                        residents = 0,
                        capacity = Mathf.Max(1, config.maxResidentsPerHouse)
                    };
                }
            }

            var keys = new List<string>(_houses.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                var a = _houses[keys[i]];
                if (a.markers > 1) a.center /= a.markers;
                _houses[keys[i]] = a;
            }

            BuildDistricts();
            _houseIndexBuilt = _houses.Count > 0;

            if (logStats)
                Debug.Log($"[PrimumCrowd] house markers={markers.Length}, уникальных домов={_houses.Count}, районов={_districts.Count}.");
        }

        /// <summary>
        /// T-CROWD-PERF: группировка домов города по chunkId в районы с весами = число домов.
        /// Порядок детерминирован (ordinal по chunkId) — кумулятивная сумма для взвешенного выбора.
        /// </summary>
        private void BuildDistricts()
        {
            _districts.Clear();
            _districtCumulative.Clear();
            _districtTotalWeight = 0f;

            var byChunk = new Dictionary<string, DistrictAggregate>();
            foreach (var house in _houses.Values)
            {
                string chunk = string.IsNullOrEmpty(house.chunkId) ? DefaultZoneId : house.chunkId;
                if (!byChunk.TryGetValue(chunk, out var district))
                {
                    district = new DistrictAggregate { chunkId = chunk };
                    byChunk[chunk] = district;
                }
                district.houseIds.Add(house.houseId);
                district.centerLocal += house.center;
            }

            _districts.AddRange(byChunk.Values);
            _districts.Sort((a, b) => string.CompareOrdinal(a.chunkId, b.chunkId));
            for (int i = 0; i < _districts.Count; i++)
            {
                var district = _districts[i];
                if (district.houseIds.Count > 0) district.centerLocal /= district.houseIds.Count;
                _districtTotalWeight += district.houseIds.Count;
                _districtCumulative.Add(_districtTotalWeight);
            }
        }

        /// <summary>
        /// T-FARM-NPC01: якоря ферм — детерминированные точки на навмеше в границах каждой фермы.
        /// Ёмкость якоря 1, поэтому NPC расходятся по площади и не встают стопкой, как было бы
        /// при нескольких резидентах на одну точку.
        /// </summary>
        private void BuildFarmAnchorIndex()
        {
            // T-CROWD-PERF03: якоря ферм тоже кэшируем (сидированы, навмеш статичен);
            // смена farmZones в инспекторе применится со следующего входа в сцену.
            if (_houseIndexBuilt && _houses.Count > 0)
            {
                ResetHouseResidents();
                return;
            }

            _houses.Clear();
            _residentsByHouse.Clear();
            _housesUsed = 0;
            _districts.Clear();
            _districtCumulative.Clear();
            _districtTotalWeight = 0f;

            if (farmZones == null || farmZones.Length == 0)
            {
                Debug.LogError("[PrimumCrowd] zoneKind=Farm, но farmZones пуст — спавнить негде.");
                return;
            }

            var anchors = new List<Vector3>();
            int total = 0;

            for (int z = 0; z < farmZones.Length; z++)
            {
                var zone = farmZones[z];
                if (zone == null || zone.farmRoot == null)
                {
                    Debug.LogWarning($"[PrimumCrowd] ферма #{z}: zoneId='{(zone != null ? zone.zoneId : "null")}' без farmRoot — пропущена.");
                    continue;
                }

                string zoneId = string.IsNullOrEmpty(zone.zoneId) ? zone.farmRoot.name : zone.zoneId;
                int target = Mathf.Max(1, zone.targetCount);
                int seed = StableHash(zoneId) ^ 0x5F356495;
                int found = PrimumCrowdAnchorSampler.SampleFarmAnchors(zone.farmRoot, target, seed, anchors);

                for (int i = 0; i < anchors.Count; i++)
                {
                    string anchorId = $"{zoneId}_a{i:D3}";
                    _houses[anchorId] = new HouseAggregate
                    {
                        houseId = anchorId,
                        chunkId = zoneId,
                        zoneId = zoneId,
                        center = ToWorldRootLocal(anchors[i]),
                        markers = 1,
                        residents = 0,
                        capacity = 1
                    };
                }

                total += anchors.Count;
                if (found < target)
                    Debug.LogWarning($"[PrimumCrowd] {zoneId}: якорей {found}/{target} — навмеш фермы не даёт разнести больше.");
            }

            _houseIndexBuilt = _houses.Count > 0;

            if (logStats)
                Debug.Log($"[PrimumCrowd] farm anchors: zones={farmZones.Length} anchors={total} target={TargetCount}.");
        }

        /// <summary>
        /// Мировая точка центра дома на текущий момент. Кэшировать её нельзя: Floating Origin сдвигает
        /// WorldRoot_0_0 (~40 км на первом кадре игры) вместе с запечённым навмешем, поэтому мировые
        /// координаты, снятые на старте спавна, через кадр указывают в пустоту и NavMesh.SamplePosition
        /// промахивается на каждом доме — спавн умирал на «500 промахов подряд».
        /// </summary>
        private Vector3 HouseCenterWorld(Vector3 localCenter)
            => _worldRoot != null ? _worldRoot.TransformPoint(localCenter) : localCenter;

        /// <summary>
        /// T-JITTER-NPC (29.11): контейнеры толпы выносятся в корень сцены мира и ставятся пивотом
        /// в центр своих якорей. Корень сцены Floating Origin сдвигает как и остальные корни, поэтому
        /// NPC остаются в мире, но их localPosition маленькие и после сдвига. Без этого они ~40 км,
        /// и humanoid-скиннинг дрожит (замер в NpcRenderLocalizer).
        /// T-FARM-NPC01: у каждой фермы свой контейнер — иначе пивот пяти ферм был бы в километрах
        /// от NPC и вернул бы то же дрожание.
        /// </summary>
        private void PlaceContainers()
        {
            if (_houses.Count == 0) return;

            var sums = new Dictionary<string, Vector3>();
            var counts = new Dictionary<string, int>();
            foreach (var house in _houses.Values)
            {
                string zone = string.IsNullOrEmpty(house.zoneId) ? DefaultZoneId : house.zoneId;
                sums.TryGetValue(zone, out var sum);
                counts.TryGetValue(zone, out var count);
                sums[zone] = sum + HouseCenterWorld(house.center);
                counts[zone] = count + 1;
            }

            foreach (var kv in sums)
            {
                var container = EnsureContainer(kv.Key);
                ParentContainerToSceneRoot(container);
                container.position = kv.Value / Mathf.Max(1, counts[kv.Key]);
            }
        }

        /// <summary>Контейнер зоны: город — `Residents`, ферма — `Residents_&lt;zoneId&gt;`.</summary>
        private Transform EnsureContainer(string zoneId)
        {
            string key = string.IsNullOrEmpty(zoneId) || zoneId == DefaultZoneId
                ? ContainerName
                : ContainerName + "_" + zoneId;

            if (_containers.TryGetValue(key, out var existing) && existing != null) return existing;

            existing = transform.Find(key);
            if (existing == null)
            {
                var go = new GameObject(key);
                go.transform.SetParent(transform, false);
                existing = go.transform;
            }

            _containers[key] = existing;
            if (_container == null) _container = existing;
            return existing;
        }

        private void ParentContainerToSceneRoot(Transform container)
        {
            var worldScene = _worldRoot != null ? _worldRoot.gameObject.scene : gameObject.scene;
            if (container.parent != null) container.SetParent(null, true);
            if (worldScene.IsValid() && container.gameObject.scene != worldScene)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(container.gameObject, worldScene);
        }

        private Vector3 ToWorldRootLocal(Vector3 worldPosition)
            => _worldRoot != null ? _worldRoot.InverseTransformPoint(worldPosition) : worldPosition;

        private List<string> BuildHouseOrder()
        {
            var order = new List<string>(_houses.Keys);
            order.Sort((a, b) =>
            {
                // T-FARM-NPC01: сначала зона — в логах спавна видно, что фермы идут блоками.
                _houses.TryGetValue(a, out var aa);
                _houses.TryGetValue(b, out var bb);
                int zone = string.CompareOrdinal(aa.zoneId ?? string.Empty, bb.zoneId ?? string.Empty);
                if (zone != 0) return zone;

                int ha = StableHash(a), hb = StableHash(b);
                if (ha != hb) return ha.CompareTo(hb);
                return string.CompareOrdinal(a, b);
            });
            return order;
        }

        private static int StableHash(string value)
        {
            unchecked
            {
                int hash = 17;
                for (int i = 0; i < value.Length; i++) hash = hash * 31 + value[i];
                return hash & 0x7FFFFFFF;
            }
        }

        private void LateUpdate()
        {
            // Переключение тира применяем сразу, даже посреди спавна: ClearCrowd останавливает корутину.
            // Раньше стоял гейт !_spawning, и переключение во время спавна 10000 откладывалось на минуты —
            // в статах было видно n=1681 при target=1000.
            if (_tierDirty)
            {
                _tierDirty = false;
                if (logStats) Debug.Log($"[PrimumCrowd] tier → {tier} (target={TargetCount}), пере-спавн.");
                ClearCrowd();
                SpawnNow();
            }

            RefreshCamera();
            SweepHitRegistrations();
            ProcessCorpses();
            RefreshAnimatorGrants();

            if (_worldRoot != null)
            {
                Vector3 rootPosition = _worldRoot.position;
                if ((rootPosition - _lastWorldRootPosition).sqrMagnitude > 1e-6f)
                {
                    _lastWorldRootPosition = rootPosition;
                    for (int i = 0; i < _npcs.Count; i++)
                        if (_npcs[i] != null) _npcs[i].ApplyWorldRebase();
                    if (logStats)
                        Debug.Log($"[PrimumCrowd] rebase: корень сдвинулся на {rootPosition}, NPC пере-выдали цели.");
                }
            }

            if (_npcs.Count == 0) return;

            float now = Time.time;
            Vector3 cameraPosition = _cameraTransform != null ? _cameraTransform.position : Vector3.zero;

            // Тики по кадровому бюджету с курсором: на 5000–10000 нельзя тикать всех в одном кадре.
            int count = _npcs.Count;
            int visited = 0;
            int ticks = 0;
            _tickClock.Reset();
            _tickClock.Start();

            while (visited < count)
            {
                if (_tickCursor >= count) _tickCursor = 0;
                int i = _tickCursor++;
                visited++;

                var npc = _npcs[i];
                if (npc == null || !npc.ReadyForTick(now)) continue;

                npc.Tick(now, cameraPosition);
                // T-PERF64 (A2 фаза A): дистанционные множители интервала — дальние тела
                // принимают решения в разы реже (парковка агента — в PrimumCrowdNpc.Tick).
                float intervalFactor = 1f;
                if (!npc.IsAggroActive && CameraLodValid && _cameraTransform != null)
                {
                    float dSqr = (npc.transform.position - cameraPosition).sqrMagnitude;
                    float animR = AnimatorRadius;
                    float visR = config != null ? config.visualRadius : 400f;
                    if (dSqr > visR * visR) intervalFactor = 8f;
                    else if (dSqr > animR * animR) intervalFactor = 2f;
                }
                npc.SetNextTick(now + _tickIntervals[i] * intervalFactor);
                ticks++;

                if (_tickClock.Elapsed.TotalMilliseconds >= tickBudgetMs) break;
            }

            _tickClock.Stop();

            if (!logStats) return;
            _statsTime += Time.unscaledDeltaTime;
            _statsTicks += ticks;
            _statsFrames++;
            _statsTickMs += (float)_tickClock.Elapsed.TotalMilliseconds;
            if (_statsTime >= StatsInterval)
            {
                float fps = 1f / Mathf.Max(0.0001f, Time.smoothDeltaTime);
                // tickLoop — именно мс на кадр: делим на число кадров окна, а не на его длительность
                // (иначе значение было в разах fps меньше и врало в пользу бюджета).
                // T-CONSOLE01: событийные логи под logStats остаются, а секундная
                // периодика — только в Verbose (иначе это сотни строк за сессию).
                if (ProjectC.Core.ProjectLog.Verbose)
                    Debug.Log($"[PrimumCrowd] n={count} target={TargetCount} tier={tier} " +
                              $"ticks/s={_statsTicks / _statsTime:F0} tickLoop={_statsTickMs / Mathf.Max(1, _statsFrames):F2} мс/кадр " +
                              $"fps={fps:F0}");
                _statsTime = 0f;
                _statsTicks = 0;
                _statsTickMs = 0f;
                _statsFrames = 0;
            }
        }

        private void RefreshCamera()
        {
            float now = Time.unscaledTime;
            if (now - _cameraRefreshTime < 1f) return;
            _cameraRefreshTime = now;

            // Камера игрока — риг SpringArmCamera (его спавнит NetworkPlayer уже после Bootstrap).
            // Camera.main здесь не годится: в этот момент он отдаёт статичную MainCamera BootstrapScene,
            // которая висит в сотнях километров от города, и LOD толпы гасит визуал/аниматор/нейм-плейт
            // у всех NPC (visualRadius 400 / animatorRadius 120 / nameplateRadius 28).
            // Та же конвенция, что в GazeAutofocus / FarFocusController / ShipShadowBudget.
            if (_cameraRig == null) _cameraRig = FindAnyObjectByType<SpringArmCamera>();

            var rigCamera = _cameraRig != null ? _cameraRig.CameraComponent : null;
            if (rigCamera != null && rigCamera.isActiveAndEnabled)
            {
                _cameraTransform = rigCamera.transform;
                SetCameraLodState(true, "rig:" + rigCamera.name);
                return;
            }

            // T-PERF25: запасной Camera.main принимаем ТОЛЬКО если он реально достаёт до толпы —
            // та же проверка достижимости, что в PrimumLightPool. Иначе позиция «камеры» врёт на
            // сотни километров, и LOD гасит визуал/аниматор/нейм-плейт у всех NPC сразу.
            var main = Camera.main;
            if (main != null && IsCameraReachableForLod(main))
            {
                _cameraTransform = main.transform;
                SetCameraLodState(true, "main:" + main.name);
                return;
            }

            // Валидной камеры нет: последнюю заведомо рабочую позицию не затираем мусором,
            // а LOD переводим в fail-open (см. PrimumCrowdNpc.ApplyVisualLod).
            SetCameraLodState(false, main != null ? "unreachable:" + main.name : "none");
        }

        /// <summary>
        /// Достаёт ли камера до толпы. Проверка по ближайшему живому NPC, а пока спавна не было —
        /// по контейнеру жителей: этого достаточно, чтобы отличить городскую камеру от статичной
        /// MainCamera BootstrapScene (она висит в сотнях километров от города).
        /// </summary>
        private bool IsCameraReachableForLod(Camera cam)
        {
            Vector3 cameraPosition = cam.transform.position;
            float reach = cam.farClipPlane > 0f ? cam.farClipPlane : 1000f;
            float reachSqr = reach * reach;

            for (int i = 0; i < _npcs.Count; i++)
            {
                var npc = _npcs[i];
                if (npc == null) continue;
                return (cameraPosition - npc.transform.position).sqrMagnitude <= reachSqr;
            }

            Vector3 anchor = _container != null ? _container.position : transform.position;
            return (cameraPosition - anchor).sqrMagnitude <= reachSqr;
        }

        /// <summary>Одна строка на смену источника LOD-камеры: по ней в логе видно, почему толпа видима.</summary>
        private void SetCameraLodState(bool valid, string source)
        {
            if (CameraLodValid == valid && string.Equals(_cameraLodSource, source, System.StringComparison.Ordinal)) return;
            CameraLodValid = valid;
            _cameraLodSource = source;
            Debug.Log($"[PrimumCrowd] LOD-камера: {source} " +
                      (valid ? "(валидна)" : "(недостижима — LOD не гасит толпу по неверной позиции)") +
                      $", NPC={_npcs.Count}");
        }

        private void LogStats()
        {
            int maxPerHouse = 0;
            string maxHouse = string.Empty;
            foreach (var kv in _residentsByHouse)
            {
                if (kv.Value <= maxPerHouse) continue;
                maxPerHouse = kv.Value;
                maxHouse = kv.Key;
            }

            Debug.Log($"[PrimumCrowd] spawned={_npcs.Count} target={TargetCount} tier={tier} houses={_houses.Count} " +
                      $"housesUsed={_housesUsed} samplesFailed={_spawnFailed} maxPerHouse={maxPerHouse} (house='{maxHouse}') " +
                      $"cap={TotalCapacity()}");
        }

        /// <summary>Суммарная ёмкость якорей (дом × maxResidentsPerHouse, ферма × 1).</summary>
        private int TotalCapacity()
        {
            int capacity = 0;
            foreach (var house in _houses.Values) capacity += CapacityOf(house);
            return capacity;
        }
    }
}
