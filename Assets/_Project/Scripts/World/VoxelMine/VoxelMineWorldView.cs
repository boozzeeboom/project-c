using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace ProjectC.World.VoxelMine
{
    // Локальный вид мира шахты (T-VOX03 + интеграция T-VOX10d): строит чанки, ведёт
    // локальную копку (hold-ЛКМ), reveal/обвалы и балки по B внутри отдельной
    // MineScene. Копка/балки активны только когда локальный игрок внутри объёма;
    // дропы и списание балок — хост-путь (IsServer), серверный авторитет правок — T-VOX20.
    //
    // Предусловия: этот GO стоит в начале воксель-мира (local = world - position),
    // rotation identity, scale 1 (оси вокселей совпадают с мировыми осями).
    // Dormant: без конфига или с enabled=false ничего не строится.
    public sealed class VoxelMineWorldView : MonoBehaviour
    {
        [Header("Конфиги")]
        [SerializeField] private VoxelMineConfig _config;
        [SerializeField] private VoxelBlockCatalog _catalog;

        [Header("Локальный тест (не сервер! пути T-VOX20)")]
        [Tooltip("Локальная копка/балки мышью в тестовой сцене. В проде выключено.")]
        [SerializeField] private bool _localInteractionEnabled;
        [Tooltip("Тестовая сцена: считать, что нужный инструмент есть (иначе копка руд запрещена).")]
        [SerializeField] private bool _debugGrantRequiredTool;

        [Tooltip("T-VOX10e: в MineScene выставлено false — сцена предзагружается пилотом на старте сессии, а воксели строятся лениво при первом входе (MinePortalService).")]
        [SerializeField] private bool _buildOnStart = true;

        [Tooltip("Секунды без правок в чанке до перестройки меша/коллайдера (дебаунс).")]
        [SerializeField] private float _rebuildDebounceSeconds = 0.12f;

        // Событие локальной копки для будущих хуков хоста: (блок, x, y, z).
        public event Action<VoxelBlockId, int, int, int> BlockMined;

        public VoxelWorldData Data { get; private set; }
        public bool IsBuilt { get; private set; }
        public bool BuildMode { get; private set; }
        // T-VOX31: карта света мира (null до BuildWorld); Version растёт после каждого пересчёта.
        public VoxelLightMap LightMap { get { return _lightMap; } }
        public int LightVersion { get { return _lightMap != null ? _lightMap.Version : 0; } }

        private readonly Dictionary<VoxelBlockId, Material> _materials = new Dictionary<VoxelBlockId, Material>();
        private readonly List<Material> _runtimeMaterials = new List<Material>();
        private readonly Dictionary<long, VoxelChunkView> _chunks = new Dictionary<long, VoxelChunkView>();
        private readonly HashSet<long> _dirtyChunks = new HashSet<long>();
        private readonly Dictionary<long, float> _dirtySince = new Dictionary<long, float>();

        private GameObject _highlight;
        private Mesh _highlightMesh;
        private VoxelShape _highlightShape;
        private Material _highlightMaterial;
        private static readonly Color GhostNormalColor = new Color(1f, 0.25f, 0.15f, 0.30f);
        private static readonly Color GhostSnapColor = new Color(0.30f, 0.95f, 0.60f, 0.34f);
        private GameObject _breakOverlay;
        private Mesh _breakOverlayMesh;
        private VoxelShape _breakOverlayShape;
        private Material _breakOverlayMaterial;
        // T-VOX36: выбранная форма постройки (R в режиме B): 0=авто по нормали, далее явные формы.
        private int _buildShapeMode;
        private const int BuildShapeModeCount = 7;
        // T-VOX37: mesh-модули (G в режиме стройки — цикл модулей, R — поворот на 90°).
        private VoxelMineModuleCatalog _moduleCatalog;
        private GameObject _modulesRoot;
        private int _buildModuleMode = -1;
        private byte _buildRotation;
        private int _aimModuleId;
        private readonly Dictionary<int, GameObject> _moduleObjects = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, VoxelModulePlacement> _modulePlacements = new Dictionary<int, VoxelModulePlacement>();
        private readonly Dictionary<int, Vector3> _moduleBoundsCenter = new Dictionary<int, Vector3>();
        private readonly Dictionary<int, float> _moduleBoundsMinY = new Dictionary<int, float>();
        private static readonly int BreakOverlayProgressId = Shader.PropertyToID("_Progress");
        private static readonly int BreakOverlayBlockedId = Shader.PropertyToID("_Blocked");
        private static readonly int BreakOverlayHitLocalId = Shader.PropertyToID("_HitLocal");
        private static readonly int BreakOverlayFillRadialId = Shader.PropertyToID("_FillRadial");
        private Vector3 _aimCell = new Vector3(int.MinValue, 0, 0);
        private Vector3 _aimNormal = Vector3.up;
        private Vector3 _aimHitPointWorld;
        private Vector3 _aimHitNormalWorld = Vector3.up;
        private Vector3 _aimHitLocal = new Vector3(0.5f, 0.5f, 0.5f);
        private bool _hasAim;
        private float _mineProgress;
        private int _mineChipStage;
        private float _mineGraceUntil;
        private Vector3 _mineTarget = new Vector3(int.MinValue, 0, 0);
        private VoxelMineLighting _lighting;
        private VoxelMineBlockFx _blockFx;
        private VoxelLightMap _lightMap;
        private bool _lightDirty;
        private VoxelWorldSpec _spec;
        private bool _mineCameraInside;
        private ProjectC.Core.SpringArmCamera _mineCamera;

        // T-VOX20: сетевой хост мира (null = локальный fallback без сети).
        private VoxelWorldHost _host;
        private bool _snapshotComplete = true;
        // T-VOX21: запрос снапшота отправлен один раз, даже если хост заспавнился позже BindHost.
        private bool _snapshotRequested;
        private readonly List<VoxelDelta> _pendingDeltas = new List<VoxelDelta>();
        private float _hostSearchTimer;

        private void Start()
        {
            if (_config == null)
            {
                Debug.LogWarning("[VoxelMine] WorldView без VoxelMineConfig: dormant, ничего не строится.", this);
                return;
            }

            if (!_config.Enabled)
            {
                Debug.Log("[VoxelMine] Конфиг enabled=false: dormant (основная игра не затронута).", this);
                return;
            }

            if (!_buildOnStart)
            {
                Debug.Log("[VoxelMine] Отложенная сборка: сцена предзагружена, воксели построятся при первом входе в шахту.", this);
                return;
            }

            BuildWorld();
        }

        private void OnDestroy()
        {
            // T-VOX10j: страховка восстановления камеры при выгрузке сцены шахты.
            if (_mineCamera != null)
            {
                _mineCamera.SetMineMode(false);
            }

            _moduleObjects.Clear();
            _modulePlacements.Clear();

            foreach (Material mat in _runtimeMaterials)
            {
                if (mat != null)
                {
                    Destroy(mat);
                }
            }

            _runtimeMaterials.Clear();
            _materials.Clear();

            if (_breakOverlayMaterial != null)
            {
                Destroy(_breakOverlayMaterial);
            }

            if (_breakOverlayMesh != null)
            {
                Destroy(_breakOverlayMesh);
            }

            if (_highlightMesh != null)
            {
                Destroy(_highlightMesh);
            }

            if (_highlightMaterial != null)
            {
                Destroy(_highlightMaterial);
            }
        }

        // Полная сборка из конфига (вызывается из Start; спайку можно дёргать вручную).
        public void BuildWorld()
        {
            if (IsBuilt)
            {
                return;
            }

            VoxelWorldSpec spec = _config.ToSpec();
            _spec = spec;
            if (_moduleCatalog == null)
            {
                _moduleCatalog = VoxelMineModuleCatalog.Load();
            }
            Data = new VoxelWorldData(spec, VeinTable.CreateDefault());
            Data.InitializeEntrance(_config.EntranceCenterX, _config.EntranceFloorY, _config.EntranceCenterZ, null);

            int chunksX = Mathf.CeilToInt(spec.SizeX / (float)VoxelMesher.ChunkSize);
            int chunksY = Mathf.CeilToInt(spec.SizeY / (float)VoxelMesher.ChunkSize);
            int chunksZ = Mathf.CeilToInt(spec.SizeZ / (float)VoxelMesher.ChunkSize);
            for (int cy = 0; cy < chunksY; cy++)
            {
                for (int cz = 0; cz < chunksZ; cz++)
                {
                    for (int cx = 0; cx < chunksX; cx++)
                    {
                        GameObject go = new GameObject();
                        go.transform.SetParent(transform, false);
                        go.transform.localPosition = new Vector3(cx * VoxelMesher.ChunkSize, cy * VoxelMesher.ChunkSize, cz * VoxelMesher.ChunkSize);
                        VoxelChunkView view = go.AddComponent<VoxelChunkView>();
                        view.Init(cx, cy, cz);
                        view.Rebuild(Data, MaterialFor);
                        _chunks[ChunkKey(cx, cy, cz)] = view;
                    }
                }
            }

            IsBuilt = true;
            EnsureBlockFx();
            EnsureLighting();
            RebuildLightMap();
            Debug.Log("[VoxelMine] Мир построен: " + spec.SizeX + "x" + spec.SizeY + "x" + spec.SizeZ
                + ", чанков=" + _chunks.Count + ", revealed=" + Data.CountRevealed(), this);
        }

        private void EnsureBlockFx()
        {
            if (_blockFx != null)
            {
                return;
            }

            GameObject go = new GameObject("VoxelMineBlockFx");
            go.transform.SetParent(transform, false);
            _blockFx = go.AddComponent<VoxelMineBlockFx>();
            _blockFx.Init(MaterialFor, BlockVisualColor);
        }

        // T-VOX38: тёмная шахта + SSAO + карманный/шлемный/поясной свет (дочерний GO под корнем вида,
        // поэтому FO co-shift его двигает вместе с шахтой; свет выключен, пока игрок вне объёма).
        private void EnsureLighting()
        {
            if (_lighting != null)
            {
                return;
            }

            GameObject go = new GameObject("VoxelMineLighting");
            go.transform.SetParent(transform, false);
            _lighting = go.AddComponent<VoxelMineLighting>();
            _lighting.Init(this);
        }

        // Локальная копка клетки (тестовый путь от прицела; серверный появится в T-VOX20).
        public bool TryMineCellFromAim()
        {
            if (!IsBuilt || !_hasAim)
            {
                return false;
            }

            int x = Mathf.FloorToInt(_aimCell.x);
            int y = Mathf.FloorToInt(_aimCell.y);
            int z = Mathf.FloorToInt(_aimCell.z);

            VoxelBlockEntry entry = _catalog != null ? _catalog.Find(Data.GetRenderBlock(x, y, z)) : null;
            int toolId = entry != null ? _catalog.ResolveRequiredToolItemId(entry) : 0;
            if (toolId > 0 && !_debugGrantRequiredTool && !HasItemInInventory(toolId))
            {
                Debug.Log("[VoxelMine] Отказ копки " + Data.GetRenderBlock(x, y, z) + ": нужен инструмент id=" + toolId + " в инвентаре.", this);
                return false;
            }

            // T-VOX20: сетевой путь — сервер валидирует и рассылает дельты; локально не копаем.
            if (_host != null && _host.IsSpawned)
            {
                _host.RequestMineRpc(x, y, z, (byte)Data.GetRenderBlock(x, y, z));
                return true;
            }

            List<VoxelDelta> deltas = new List<VoxelDelta>();
            VoxelShape minedShape = VoxelShape.Full;
            Data.TryGetRevealedState(x, y, z, out _, out minedShape);
            VoxelBlockId mined;
            if (!Data.TryMine(x, y, z, out mined, deltas))
            {
                // T-VOX10i: диагностика отказов копки (следующий лог должен показать причину).
                VoxelBlockId revealedBlock;
                bool revealed = Data.TryGetRevealedBlock(x, y, z, out revealedBlock);
                Debug.LogWarning("[VoxelMine] Копка отклонена ядром: cell=(" + x + "," + y + "," + z + ")"
                    + " render=" + Data.GetRenderBlock(x, y, z)
                    + " revealed=" + revealed + (revealed ? " block=" + revealedBlock : ""), this);
                return false;
            }

            // Обвал после копки: серверная пере-оценка в будущем, здесь локально.
            VoxelCollapse.Evaluate(Data, _config.CollapseMaxUnsupportedSpan, deltas);
            ApplyDeltas(deltas);
            PlayLocalBreakFx(deltas, x, y, z, mined, minedShape);

            if (entry != null)
            {
                int dropId = _catalog.ResolveDropItemId(entry);
                if (dropId <= 0)
                {
                    // T-VOX10k: камень/балка без дропа по каталогу (Q3/Q13) — не маскируем под «только на хосте».
                    Debug.Log("[VoxelMine] Добыто: " + mined + " (без дропа по каталогу)", this);
                }
                else
                {
                    bool granted = GiveDropOnServer(dropId, entry.DropQuantity);
                    Debug.Log("[VoxelMine] Добыто: " + mined + " -> itemId=" + dropId
                        + (granted ? " (выдан сервером)" : " (НЕ выдан — см. GiveDrop warning выше)"), this);
                }
            }

            if (BlockMined != null)
            {
                BlockMined(mined, x, y, z);
            }

            return true;
        }

        // Балка по B в воздушную клетку перед прицелом (T-VOX03 слайс).
        public bool TryPlaceBeamFromAim()
        {
            if (!IsBuilt || !_hasAim)
            {
                return false;
            }

            int x;
            int y;
            int z;
            VoxelShape shape;
            bool snapped;
            ResolveBuildPlacement(out x, out y, out z, out shape, out snapped);

            // T-VOX20: сетевой путь — сервер проверяет предмет и ставит балку.
            if (_host != null && _host.IsSpawned)
            {
                _host.RequestPlaceBeamRpc(x, y, z, (byte)shape);
                return true;
            }

            List<VoxelDelta> deltas = new List<VoxelDelta>();
            if (!Data.TryPlaceBeam(x, y, z, shape, deltas))
            {
                Debug.Log("[VoxelMine] Балка не встала в (" + x + "," + y + "," + z + "): нужна revealed-воздух клетка.", this);
                VoxelMineSfx.PlayDenied(_aimHitPointWorld);
                return false;
            }

            if (!TryConsumeBeamOnServer())
            {
                // Нет предмета на сервере — откатываем только что поставленную балку.
                List<VoxelDelta> rollback = new List<VoxelDelta>();
                Data.SetBlock(x, y, z, VoxelBlockId.Air, rollback);
                ApplyDeltas(rollback);
                Debug.Log("[VoxelMine] Балка отклонена: нет предмета балки в инвентаре (Teak Beam).", this);
                VoxelMineSfx.PlayDenied(_aimHitPointWorld);
                return false;
            }

            ApplyDeltas(deltas);
            VoxelMineSfx.PlayHit(transform.TransformPoint(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f)), VoxelBlockId.SupportBeam);
            Debug.Log("[VoxelMine] Балка (" + VoxelShapeRules.DisplayName(shape)
                + (snapped ? ", снап к торцу" : "") + ") в (" + x + "," + y + "," + z + ").", this);
            return true;
        }

        // T-VOX20: привязка к сетевому хозяину мира. Клиент запрашивает снапшот журнала;
        // хост-пир получает свои дельты локальным событием хоста.
        public void BindHost(VoxelWorldHost host)
        {
            if (_host == host)
            {
                return;
            }

            if (_host != null)
            {
                _host.DeltasApplied -= OnHostDeltas;
                _host.SnapshotDeltasApplied -= OnSnapshotDeltasApplied;
                _host.SnapshotBegin -= OnSnapshotBegin;
                _host.SnapshotCompleted -= OnSnapshotCompleted;
                _host.ModulePlaced -= OnHostModulePlaced;
                _host.ModuleRemoved -= OnHostModuleRemoved;
                _host.ModulesReset -= OnHostModulesReset;
            }

            _host = host;
            if (_host == null)
            {
                return;
            }

            _host.DeltasApplied += OnHostDeltas;
            _host.SnapshotDeltasApplied += OnSnapshotDeltasApplied;
            _host.SnapshotBegin += OnSnapshotBegin;
            _host.SnapshotCompleted += OnSnapshotCompleted;
            _host.ModulePlaced += OnHostModulePlaced;
            _host.ModuleRemoved += OnHostModuleRemoved;
            _host.ModulesReset += OnHostModulesReset;

            NetworkManager nm = NetworkManager.Singleton;
            bool isServerPeer = nm != null && nm.IsServer;
            if (isServerPeer)
            {
                // T-VOX21: вид хоста синхронизируется локально журналом хоста (включая
                // восстановленные из сейва дельты) — RPC-снапшот нужен только клиентам.
                if (_host.IsSpawned)
                    SyncHostJournal();
                else
                    ResetSnapshotStateForServer();
            }
            else
            {
                _snapshotComplete = false;
                _snapshotRequested = false;
                _pendingDeltas.Clear();
                TryRequestSnapshot();
            }
        }

        private void ResetSnapshotStateForServer()
        {
            _snapshotComplete = false;
            _snapshotRequested = false;
            _pendingDeltas.Clear();
        }

        // T-VOX21/22: сервер/хост получает журнал хоста локально (включая дельты,
        // восстановленные из VoxelMine.json). Повторное применение идемпотентно.
        private void SyncHostJournal()
        {
            if (_host == null)
            {
                return;
            }

            _snapshotComplete = true;
            _snapshotRequested = true;
            _pendingDeltas.Clear();
            List<VoxelDelta> journal = _host.GetJournalCopy();
            if (journal != null && journal.Count > 0)
            {
                ApplyRemoteDeltas(journal, false);
            }

            ApplyModulesReset(_host.GetModulesCopy(), false);
        }

        private void TryRequestSnapshot()
        {
            if (_host == null || _snapshotRequested || !_host.IsSpawned)
            {
                return;
            }

            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.IsServer)
            {
                return;
            }

            _snapshotRequested = true;
            _snapshotComplete = false;
            _pendingDeltas.Clear();
            _host.RequestSnapshotRpc();
        }

        private void TryBindHostFromScene()
        {
            // T-VOX20c: хост — корневой объект сцены шахты (parent="" в каталоге пилота:
            // managed-ребёнок Unmanaged-родителя MineRoot падал в ledger parent_not_registered).
            // Ищем по всем корням сцены, а не только в своём поддереве.
            UnityEngine.SceneManagement.Scene sc = gameObject.scene;
            foreach (GameObject root in sc.GetRootGameObjects())
            {
                VoxelWorldHost found = root.GetComponentInChildren<VoxelWorldHost>(true);
                if (found != null)
                {
                    BindHost(found);
                    return;
                }
            }
        }

        private void OnHostDeltas(List<VoxelDelta> deltas)
        {
            NetworkManager nm = NetworkManager.Singleton;
            bool isServerPeer = nm != null && nm.IsServer;
            if (!_snapshotComplete && !isServerPeer)
            {
                _pendingDeltas.AddRange(deltas);
                return;
            }

            ApplyRemoteDeltas(deltas);
        }

        private void OnSnapshotDeltasApplied(List<VoxelDelta> deltas)
        {
            // T-VOX21: исторические дельты снапшота применяются сразу, без VFX обвалов/копки.
            ApplyRemoteDeltas(deltas, false);
        }

        private void OnSnapshotBegin(VoxelWorldSpec serverSpec)
        {
            _snapshotRequested = true;
            _snapshotComplete = false;
            _pendingDeltas.Clear();
            ClearModules();
            if (_spec != null && (serverSpec.Seed != _spec.Seed || serverSpec.SizeX != _spec.SizeX
                || serverSpec.SizeY != _spec.SizeY || serverSpec.SizeZ != _spec.SizeZ))
            {
                Debug.LogWarning("[VoxelMine] Снапшот: параметры мира сервера отличаются — пересобираю локальное зеркало.", this);
                VoxelWorldSpec spec = _config.ToSpec();
                spec.Seed = serverSpec.Seed;
                spec.SizeX = serverSpec.SizeX;
                spec.SizeY = serverSpec.SizeY;
                spec.SizeZ = serverSpec.SizeZ;
                _spec = spec;
                Data = new VoxelWorldData(spec, VeinTable.CreateDefault());
                Data.InitializeEntrance(_config.EntranceCenterX, _config.EntranceFloorY, _config.EntranceCenterZ, null);
                foreach (VoxelChunkView chunk in _chunks.Values)
                {
                    chunk.Rebuild(Data, MaterialFor);
                }

                RebuildLightMap();
            }
        }

        private void OnSnapshotCompleted()
        {
            _snapshotComplete = true;
            _snapshotRequested = false;
            if (_pendingDeltas.Count > 0)
            {
                List<VoxelDelta> flush = new List<VoxelDelta>(_pendingDeltas);
                _pendingDeltas.Clear();
                ApplyRemoteDeltas(flush, false);
            }

            Debug.Log("[VoxelMine] Снапшот мира применён, зеркало актуально.", this);
        }

        // ---------- T-VOX37: mesh-модули ----------

        private void OnHostModulePlaced(VoxelModulePlacement placement)
        {
            SpawnModule(placement, true);
        }

        private void OnHostModuleRemoved(int instanceId)
        {
            RemoveModuleObject(instanceId, true);
        }

        private void OnHostModulesReset(List<VoxelModulePlacement> placements)
        {
            ApplyModulesReset(placements, false);
        }

        private void ApplyModulesReset(List<VoxelModulePlacement> placements, bool playFx)
        {
            ClearModules();
            if (placements == null)
            {
                return;
            }

            for (int i = 0; i < placements.Count; i++)
            {
                SpawnModule(placements[i], playFx);
            }
        }

        private void ClearModules()
        {
            foreach (KeyValuePair<int, GameObject> kv in _moduleObjects)
            {
                if (kv.Value != null)
                {
                    Destroy(kv.Value);
                }
            }

            _moduleObjects.Clear();
            _modulePlacements.Clear();
        }

        private void EnsureModulesRoot()
        {
            if (_modulesRoot != null)
            {
                return;
            }

            _modulesRoot = new GameObject("VoxelModules_TMP");
            _modulesRoot.transform.SetParent(transform, false);
        }

        private void SpawnModule(VoxelModulePlacement placement, bool playFx)
        {
            if (_moduleCatalog == null)
            {
                _moduleCatalog = VoxelMineModuleCatalog.Load();
            }

            VoxelMineModuleEntry entry = _moduleCatalog != null ? _moduleCatalog.Get(placement.ModuleIndex) : null;
            if (entry == null || entry.Prefab == null)
            {
                Debug.LogWarning("[VoxelMine] T-VOX37: модуль index=" + placement.ModuleIndex
                    + " не найден в каталоге/префабе — пропуск.", this);
                return;
            }

            if (_moduleObjects.ContainsKey(placement.InstanceId))
            {
                RemoveModuleObject(placement.InstanceId, false);
            }

            EnsureModulesRoot();
            VoxelMineModuleCatalog.GetFootprintSize(entry, placement.Rotation, out int sx, out int sy, out int sz);

            GameObject go = Instantiate(entry.Prefab, _modulesRoot.transform);
            go.name = "VoxelModule_" + placement.InstanceId + "_" + entry.Id;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            // Визуальный центр/низ префаба кэшируем в локальных координатах корня шахты:
            // ставим модуль так, чтобы центр его рендера лёг в центр footprint, а низ — на пол клетки.
            if (!_moduleBoundsCenter.TryGetValue(placement.ModuleIndex, out Vector3 boundsCenter))
            {
                ComputePrefabLocalBounds(go, out boundsCenter, out float minY);
                _moduleBoundsCenter[placement.ModuleIndex] = boundsCenter;
                _moduleBoundsMinY[placement.ModuleIndex] = minY;
            }

            float minYValue = _moduleBoundsMinY[placement.ModuleIndex];
            byte rot = (byte)(placement.Rotation & 3);
            Quaternion rotation = Quaternion.Euler(0f, 90f * rot, 0f);
            Vector3 rotatedCenter = rotation * boundsCenter;
            Vector3 footprintCenter = new Vector3(placement.X + sx * 0.5f, placement.Y, placement.Z + sz * 0.5f);
            go.transform.localPosition = new Vector3(
                footprintCenter.x - rotatedCenter.x,
                placement.Y - minYValue,
                footprintCenter.z - rotatedCenter.z);
            go.transform.localRotation = rotation;

            VoxelMineModuleInstance marker = go.AddComponent<VoxelMineModuleInstance>();
            marker.InstanceId = placement.InstanceId;
            marker.ModuleIndex = placement.ModuleIndex;
            marker.Rotation = rot;

            _moduleObjects[placement.InstanceId] = go;
            _modulePlacements[placement.InstanceId] = placement;

            if (playFx)
            {
                VoxelMineSfx.PlayHit(transform.TransformPoint(footprintCenter), VoxelBlockId.SupportBeam);
            }
        }

        private void ComputePrefabLocalBounds(GameObject go, out Vector3 center, out float minY)
        {
            Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool hasBounds = false;
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }

            if (!hasBounds)
            {
                center = Vector3.zero;
                minY = 0f;
                return;
            }

            Transform root = _modulesRoot != null ? _modulesRoot.transform : transform;
            center = root.InverseTransformPoint(bounds.center);
            minY = root.InverseTransformPoint(bounds.min).y;
        }

        private void RemoveModuleObject(int instanceId, bool playFx)
        {
            if (!_moduleObjects.TryGetValue(instanceId, out GameObject go))
            {
                _modulePlacements.Remove(instanceId);
                return;
            }

            Vector3 worldCenter = go != null
                ? go.transform.position + Vector3.up * 0.5f
                : transform.position;
            _moduleObjects.Remove(instanceId);
            _modulePlacements.Remove(instanceId);
            if (go != null)
            {
                Destroy(go);
            }

            if (playFx)
            {
                VoxelMineSfx.PlayBreak(worldCenter, VoxelBlockId.SupportBeam);
            }
        }

        private bool IsCellOccupiedByModule(int x, int y, int z)
        {
            foreach (KeyValuePair<int, VoxelModulePlacement> kv in _modulePlacements)
            {
                VoxelModulePlacement m = kv.Value;
                VoxelMineModuleEntry e = _moduleCatalog != null ? _moduleCatalog.Get(m.ModuleIndex) : null;
                VoxelMineModuleCatalog.GetFootprintSize(e, m.Rotation, out int sx, out int sy, out int sz);
                if (VoxelMineModuleCatalog.FootprintsOverlap(x, y, z, 1, 1, 1, m.X, m.Y, m.Z, sx, sy, sz))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsModulePlacementValid(VoxelMineModuleEntry entry, int x, int y, int z, byte rotation)
        {
            if (entry == null || entry.Prefab == null || Data == null)
            {
                return false;
            }

            VoxelWorldSpec spec = Data.Spec;
            VoxelMineModuleCatalog.GetFootprintSize(entry, rotation, out int sx, out int sy, out int sz);
            if (x < 0 || y < 0 || z < 0 || x + sx > spec.SizeX || y + sy > spec.SizeY || z + sz > spec.SizeZ)
            {
                return false;
            }

            for (int dy = 0; dy < sy; dy++)
            {
                for (int dz = 0; dz < sz; dz++)
                {
                    for (int dx = 0; dx < sx; dx++)
                    {
                        VoxelBlockId block;
                        if (!Data.TryGetRevealedBlock(x + dx, y + dy, z + dz, out block) || block != VoxelBlockId.Air)
                        {
                            return false;
                        }

                        if (IsCellOccupiedByModule(x + dx, y + dy, z + dz))
                        {
                            return false;
                        }
                    }
                }
            }

            Transform player = ResolveLocalPlayerTransform();
            if (player != null && _config != null)
            {
                Vector3 center = transform.TransformPoint(new Vector3(x + sx * 0.5f, y + sy * 0.5f, z + sz * 0.5f));
                if (Vector3.Distance(player.position, center) > _config.ReachMeters + 1.5f + Mathf.Max(sx, sz) * 0.5f)
                {
                    return false;
                }
            }

            return true;
        }

        private bool TryPlaceModuleFromAim()
        {
            if (!IsBuilt || !_hasAim)
            {
                return false;
            }

            if (_moduleCatalog == null)
            {
                _moduleCatalog = VoxelMineModuleCatalog.Load();
            }

            VoxelMineModuleEntry entry = _moduleCatalog != null ? _moduleCatalog.Get(_buildModuleMode) : null;
            if (entry == null)
            {
                return false;
            }

            int x = Mathf.FloorToInt(_aimCell.x) + Mathf.RoundToInt(_aimNormal.x);
            int y = Mathf.FloorToInt(_aimCell.y) + Mathf.RoundToInt(_aimNormal.y);
            int z = Mathf.FloorToInt(_aimCell.z) + Mathf.RoundToInt(_aimNormal.z);
            if (!IsModulePlacementValid(entry, x, y, z, _buildRotation))
            {
                VoxelMineSfx.PlayDenied(_aimHitPointWorld);
                Debug.Log("[VoxelMine] T-VOX37: модуль '" + entry.Id + "' сюда не встаёт: клетка (" + x + "," + y + "," + z
                    + "), footprint " + entry.SizeX + "x" + entry.SizeY + "x" + entry.SizeZ + ", поворот " + (_buildRotation * 90) + "°", this);
                return false;
            }

            if (_host == null || !_host.IsSpawned)
            {
                VoxelMineSfx.PlayDenied(_aimHitPointWorld);
                return false;
            }

            _host.RequestPlaceModuleRpc(x, y, z, (byte)_buildModuleMode, _buildRotation);
            return true;
        }

        private void RequestRemoveAimedModule()
        {
            if (_aimModuleId == 0)
            {
                return;
            }

            if (_host != null && _host.IsSpawned)
            {
                _host.RequestRemoveModuleRpc(_aimModuleId);
            }
            else
            {
                VoxelMineSfx.PlayDenied(_aimHitPointWorld);
            }
        }

        private void CycleBuildModule()
        {
            if (_moduleCatalog == null)
            {
                _moduleCatalog = VoxelMineModuleCatalog.Load();
            }

            int count = _moduleCatalog != null ? _moduleCatalog.Count : 0;
            if (count == 0)
            {
                _buildModuleMode = -1;
                Debug.Log("[VoxelMine] T-VOX37: каталог модулей пуст/не найден (Resources/" + VoxelMineModuleCatalog.ResourceName + ").", this);
                VoxelMineSfx.PlayDenied(_aimHitPointWorld);
                return;
            }

            _buildModuleMode++;
            if (_buildModuleMode >= count)
            {
                _buildModuleMode = -1;
            }

            if (_buildModuleMode < 0)
            {
                Debug.Log("[VoxelMine] Модуль (G): ВЫКЛ — режим форм балок", this);
            }
            else
            {
                VoxelMineModuleEntry e = _moduleCatalog.Get(_buildModuleMode);
                Debug.Log("[VoxelMine] Модуль (G): " + (e != null ? e.DisplayName + " [" + e.SizeX + "×" + e.SizeY + "×" + e.SizeZ + "]" : "?")
                    + ", R — поворот", this);
            }
        }

        private void ApplyRemoteDeltas(List<VoxelDelta> deltas, bool playFx = true)
        {
            if (Data == null || deltas == null || deltas.Count == 0)
            {
                return;
            }

            List<VoxelDelta> applied = new List<VoxelDelta>();
            List<BreakEvent> breaks = null;
            List<Vector3> placedBeams = null;
            for (int i = 0; i < deltas.Count; i++)
            {
                VoxelDelta d = deltas[i];
                if (playFx && d.Block == VoxelBlockId.Air)
                {
                    VoxelBlockId oldBlock;
                    VoxelShape oldShape;
                    if (Data.TryGetRevealedState(d.X, d.Y, d.Z, out oldBlock, out oldShape) && oldBlock != VoxelBlockId.Air)
                    {
                        if (breaks == null)
                        {
                            breaks = new List<BreakEvent>();
                        }

                        breaks.Add(new BreakEvent { X = d.X, Y = d.Y, Z = d.Z, Block = oldBlock, Shape = oldShape });
                    }
                }
                else if (playFx && d.Block == VoxelBlockId.SupportBeam)
                {
                    if (placedBeams == null)
                    {
                        placedBeams = new List<Vector3>();
                    }

                    placedBeams.Add(transform.TransformPoint(new Vector3(d.X + 0.5f, d.Y + 0.5f, d.Z + 0.5f)));
                }

                Data.SetBlock(d.X, d.Y, d.Z, d.Block, d.Shape, applied);
            }

            ApplyDeltas(applied);
            if (playFx && breaks != null)
            {
                Transform attractor = ResolveLocalPlayerTransform();
                int soundBudget = Mathf.Min(breaks.Count, 4);
                for (int i = 0; i < breaks.Count; i++)
                {
                    BreakEvent e = breaks[i];
                    Vector3 center = transform.TransformPoint(new Vector3(e.X + 0.5f, e.Y + 0.5f, e.Z + 0.5f));
                    if (_blockFx != null)
                    {
                        _blockFx.PlayBreak(center, e.Block, attractor, e.Shape);
                    }

                    if (i < soundBudget)
                    {
                        VoxelMineSfx.PlayBreak(center, e.Block);
                    }
                }

                if (breaks.Count >= 3)
                {
                    BreakEvent first = breaks[0];
                    VoxelMineSfx.PlayCollapse(transform.TransformPoint(new Vector3(first.X + 0.5f, first.Y + 0.5f, first.Z + 0.5f)));
                }
            }

            if (playFx && placedBeams != null)
            {
                int budget = Mathf.Min(placedBeams.Count, 2);
                for (int i = 0; i < budget; i++)
                {
                    VoxelMineSfx.PlayHit(placedBeams[i], VoxelBlockId.SupportBeam);
                }
            }
        }

        private struct BreakEvent
        {
            public int X;
            public int Y;
            public int Z;
            public VoxelBlockId Block;
            public VoxelShape Shape;
        }

        private void PlayLocalBreakFx(List<VoxelDelta> deltas, int minedX, int minedY, int minedZ, VoxelBlockId mined, VoxelShape minedShape)
        {
            if (deltas == null)
            {
                return;
            }

            Transform attractor = ResolveLocalPlayerTransform();
            Vector3 firstAirCenter = Vector3.zero;
            int airCount = 0;
            for (int i = 0; i < deltas.Count; i++)
            {
                VoxelDelta d = deltas[i];
                if (d.Block != VoxelBlockId.Air)
                {
                    continue;
                }

                VoxelBlockId oldBlock = d.X == minedX && d.Y == minedY && d.Z == minedZ
                    ? mined
                    : VoxelBlockId.Stone;
                VoxelShape oldShape = d.X == minedX && d.Y == minedY && d.Z == minedZ
                    ? minedShape
                    : VoxelShape.Full;
                Vector3 center = transform.TransformPoint(new Vector3(d.X + 0.5f, d.Y + 0.5f, d.Z + 0.5f));
                if (_blockFx != null)
                {
                    _blockFx.PlayBreak(center, oldBlock, attractor, oldShape);
                }

                if (airCount == 0)
                {
                    firstAirCenter = center;
                }

                if (airCount < 4)
                {
                    VoxelMineSfx.PlayBreak(center, oldBlock);
                }

                airCount++;
            }

            if (airCount >= 3)
            {
                VoxelMineSfx.PlayCollapse(firstAirCenter);
            }
        }

        public void ApplyDeltas(List<VoxelDelta> deltas)
        {
            if (deltas == null)
            {
                return;
            }

            float now = Time.time;
            for (int i = 0; i < deltas.Count; i++)
            {
                MarkDirty(deltas[i].X, deltas[i].Y, deltas[i].Z, now);
            }

            if (deltas.Count > 0)
            {
                _lightDirty = true;
            }
        }

        // T-VOX31: пересчёт карты света по актуальному состоянию мира (вход, emissive-руды, воздух).
        private void RebuildLightMap()
        {
            _lightDirty = false;
            if (Data == null)
            {
                return;
            }

            if (_lightMap == null || !ReferenceEquals(_lightMap.Spec, Data.Spec))
            {
                _lightMap = new VoxelLightMap(Data.Spec);
            }

            _lightMap.Rebuild(Data);
        }

        // T-VOX31: яркость клетки по карте света (0..15; вне объёма/для сплошных клеток — 0).
        public byte GetLightAt(int x, int y, int z)
        {
            return _lightMap != null ? _lightMap.Get(x, y, z) : (byte)0;
        }

        private void Update()
        {
            if (!IsBuilt)
            {
                return;
            }

            ProcessDirty();
            if (_lightDirty)
            {
                RebuildLightMap();
            }
            SyncMineCameraMode();

            // T-VOX20: хост мог заспавниться после сборки вида (клиент) — досинк раз в секунду.
            if (_host == null)
            {
                _hostSearchTimer += Time.deltaTime;
                if (_hostSearchTimer >= 1f)
                {
                    _hostSearchTimer = 0f;
                    TryBindHostFromScene();
                }
            }
            else if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer && !_snapshotComplete)
            {
                // T-VOX21/22: хост заспавнился/поднял Data позже BindHost — догоняем журналом.
                if (_host.IsSpawned)
                    SyncHostJournal();
            }
            else if (!_snapshotRequested && !_snapshotComplete)
            {
                TryRequestSnapshot();
            }

            if (!_localInteractionEnabled)
            {
                SetHighlightVisible(false);
                SetBreakOverlayVisible(false);
                return;
            }

            // T-VOX10d: копка/балки — только внутри объёма шахты (на поверхности ЛКМ — скиллы).
            bool hasLocalPlayer;
            bool insideMine = IsLocalPlayerInsideMine(out hasLocalPlayer);
            if (hasLocalPlayer && !insideMine)
            {
                SetHighlightVisible(false);
                SetBreakOverlayVisible(false);
                _mineProgress = 0f;
                _mineChipStage = 0;
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.bKey.wasPressedThisFrame)
            {
                BuildMode = !BuildMode;
                if (!BuildMode)
                {
                    _buildModuleMode = -1;
                    _buildRotation = 0;
                }
                Debug.Log("[VoxelMine] Режим балок (B): "
                    + (BuildMode
                        ? "ON — ЛКМ ставит: " + (_buildModuleMode >= 0 ? "модуль" : BuildShapeModeName(_buildShapeMode))
                        : "OFF — ЛКМ копает"), this);
            }

            if (BuildMode && kb != null && kb.rKey.wasPressedThisFrame)
            {
                if (_buildModuleMode >= 0)
                {
                    _buildRotation = (byte)((_buildRotation + 1) & 3);
                    Debug.Log("[VoxelMine] Поворот модуля (R): " + (_buildRotation * 90) + "°", this);
                }
                else
                {
                    _buildShapeMode = (_buildShapeMode + 1) % BuildShapeModeCount;
                    Debug.Log("[VoxelMine] Форма балки (R): " + BuildShapeModeName(_buildShapeMode), this);
                }
            }

            if (BuildMode && kb != null && kb.gKey.wasPressedThisFrame)
            {
                CycleBuildModule();
            }

            UpdateAim();

            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                SetBreakOverlayVisible(false);
                _mineProgress = 0f;
                _mineChipStage = 0;
                return;
            }

            if (BuildMode)
            {
                _mineProgress = 0f;
                _mineChipStage = 0;
                SetBreakOverlayVisible(false);
                if (_hasAim && mouse.leftButton.wasPressedThisFrame)
                {
                    if (_buildModuleMode >= 0)
                    {
                        TryPlaceModuleFromAim();
                    }
                    else
                    {
                        TryPlaceBeamFromAim();
                    }
                }

                return;
            }

            // T-VOX37: ЛКМ по mesh-модулю (вне режима стройки) — снять его через хост.
            if (_aimModuleId != 0)
            {
                _mineProgress = 0f;
                _mineChipStage = 0;
                SetBreakOverlayVisible(false);
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    RequestRemoveAimedModule();
                }

                return;
            }

            if (!mouse.leftButton.isPressed)
            {
                _mineProgress = 0f;
                _mineChipStage = 0;
                _mineTarget = new Vector3(int.MinValue, 0, 0);
                RefreshBreakOverlay(0f);
                return;
            }

            // T-VOX10j: grace 0.25с на смену/потерю клетки — джиттер прицела не сбрасывает прогресс.
            if (!_hasAim)
            {
                SetBreakOverlayVisible(false);
                if (Time.unscaledTime > _mineGraceUntil)
                {
                    _mineProgress = 0f;
                    _mineChipStage = 0;
                    _mineTarget = new Vector3(int.MinValue, 0, 0);
                }

                return;
            }

            if (_aimCell != _mineTarget)
            {
                if (Time.unscaledTime > _mineGraceUntil)
                {
                    _mineProgress = 0f;
                    _mineChipStage = 0;
                }

                _mineTarget = _aimCell;
                _mineGraceUntil = Time.unscaledTime + 0.25f;

                // Reveal-on-acquire: видимая стена фронтира материализуется при захвате цели,
                // иначе unrevealed-камень виден и коллизится, но TryMine его отклоняет.
                int ax = Mathf.FloorToInt(_aimCell.x);
                int ay = Mathf.FloorToInt(_aimCell.y);
                int az = Mathf.FloorToInt(_aimCell.z);
                if (!Data.IsRevealed(ax, ay, az))
                {
                    List<VoxelDelta> reveal = new List<VoxelDelta>();
                    if (Data.RevealCell(ax, ay, az, reveal))
                    {
                        ApplyDeltas(reveal);
                    }
                }
            }

            VoxelBlockId aimed = Data.GetRenderBlock(
                Mathf.FloorToInt(_aimCell.x), Mathf.FloorToInt(_aimCell.y), Mathf.FloorToInt(_aimCell.z));
            if (aimed == VoxelBlockId.Air || VoxelBlockRules.IsIndestructible(aimed))
            {
                _mineProgress = 0f;
                _mineChipStage = 0;
                SetBreakOverlayVisible(false);
                return;
            }

            VoxelBlockEntry entry = _catalog != null ? _catalog.Find(aimed) : null;
            float seconds = entry != null ? Mathf.Max(0.1f, entry.SecondsToMine) : 1.2f;
            if (!HasRequiredToolFor(entry))
            {
                _mineProgress = 0f;
                _mineChipStage = 0;
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    VoxelMineSfx.PlayDenied(_aimHitPointWorld);
                }

                RefreshBreakOverlay(0f);
                return;
            }

            _mineProgress += Time.deltaTime;
            if (_mineProgress >= seconds)
            {
                _mineProgress = 0f;
                _mineChipStage = 0;
                TryMineCellFromAim();
                SetBreakOverlayVisible(false);
            }
            else
            {
                float ratio = _mineProgress / seconds;
                int chipStage = Mathf.Min(3, Mathf.FloorToInt(ratio * 4f));
                if (chipStage > _mineChipStage)
                {
                    _mineChipStage = chipStage;
                    if (_blockFx != null)
                    {
                        _blockFx.PlayMineHit(_aimHitPointWorld, _aimHitNormalWorld, aimed);
                    }

                    VoxelMineSfx.PlayHit(_aimHitPointWorld, aimed);
                }

                RefreshBreakOverlay(ratio);
            }
        }

        private void UpdateAim()
        {
            _hasAim = false;
            _aimModuleId = 0;
            Camera cam = ResolveAimCamera();
            if (cam == null)
            {
                SetHighlightVisible(false);
                return;
            }

            Ray ray = cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));

            // T-VOX10h: луч идёт от камеры (3-е лицо — позади игрока): самого игрока пропускаем,
            // иначе прицел = клетка под ногами и красный куб «ездит» за персонажем.
            Transform localPlayer = ResolveLocalPlayerTransform();
            float maxDist = _config.ReachMeters;
            if (localPlayer != null)
            {
                maxDist += Vector3.Distance(cam.transform.position, localPlayer.position) + 1f;
            }

            RaycastHit[] hits = Physics.RaycastAll(ray, maxDist);
            RaycastHit? picked = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit h = hits[i];
                if (_highlight != null && h.collider.gameObject == _highlight)
                {
                    continue;
                }

                if (localPlayer != null && (h.transform == localPlayer || h.transform.IsChildOf(localPlayer)))
                {
                    continue;
                }

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    picked = h;
                }
            }

            // T-VOX37: прицел в mesh-модуль — валидная цель (снятие), fallback-луч её не перетирает.
            VoxelMineModuleInstance pickedModule = picked != null && picked.Value.collider != null
                ? picked.Value.collider.GetComponentInParent<VoxelMineModuleInstance>()
                : null;

            // T-VOX10j: fallback-луч от груди игрока вдоль направления камеры —
            // закрывает случаи «камера в стене туннеля» и «нечанковый хит перед стеной».
            if ((picked == null || (picked.Value.collider.GetComponentInParent<VoxelChunkView>() == null && pickedModule == null))
                && localPlayer != null)
            {
                Vector3 origin = localPlayer.position + Vector3.up * 1.5f;
                RaycastHit[] hits2 = Physics.RaycastAll(new Ray(origin, ray.direction), _config.ReachMeters + 1.5f);
                float best2 = float.MaxValue;
                RaycastHit? picked2 = null;
                for (int i = 0; i < hits2.Length; i++)
                {
                    RaycastHit h = hits2[i];
                    if (_highlight != null && h.collider.gameObject == _highlight)
                    {
                        continue;
                    }

                    if (h.transform == localPlayer || h.transform.IsChildOf(localPlayer))
                    {
                        continue;
                    }

                    if (h.collider.GetComponentInParent<VoxelChunkView>() == null)
                    {
                        continue;
                    }

                    if (h.distance < best2)
                    {
                        best2 = h.distance;
                        picked2 = h;
                    }
                }

                if (picked2 != null)
                {
                    picked = picked2;
                }
            }

            if (picked == null)
            {
                SetHighlightVisible(false);
                return;
            }

            RaycastHit hit = picked.Value;
            VoxelMineModuleInstance hitModule = hit.collider != null ? hit.collider.GetComponentInParent<VoxelMineModuleInstance>() : null;
            _aimModuleId = hitModule != null ? hitModule.InstanceId : 0;

            Vector3 localPoint = transform.InverseTransformPoint(hit.point);
            Vector3 localNormal = transform.InverseTransformDirection(hit.normal);
            Vector3 snappedNormal = SnapToAxis(localNormal);
            Vector3 innerPoint = localPoint - snappedNormal * 0.01f;
            _aimCell = new Vector3(Mathf.FloorToInt(innerPoint.x), Mathf.FloorToInt(innerPoint.y), Mathf.FloorToInt(innerPoint.z));
            _aimNormal = snappedNormal;
            _aimHitPointWorld = hit.point;
            _aimHitNormalWorld = transform.TransformDirection(snappedNormal);
            Vector3 hitInCell = localPoint - _aimCell;
            _aimHitLocal = new Vector3(
                Mathf.Clamp01(hitInCell.x),
                Mathf.Clamp01(hitInCell.y),
                Mathf.Clamp01(hitInCell.z));
            _hasAim = Data.IsInside(Mathf.FloorToInt(_aimCell.x), Mathf.FloorToInt(_aimCell.y), Mathf.FloorToInt(_aimCell.z));

            // Reach меряется от игрока, не от камеры.
            if (_hasAim && localPlayer != null)
            {
                Vector3 centerWorld = transform.TransformPoint(_aimCell + Vector3.one * 0.5f);
                if (Vector3.Distance(localPlayer.position, centerWorld) > _config.ReachMeters + 1.5f)
                {
                    _hasAim = false;
                }
            }

            EnsureHighlight();
            bool showBuildGhost = _hasAim && BuildMode;
            _highlight.SetActive(showBuildGhost);
            if (showBuildGhost)
            {
                VoxelMineModuleEntry buildModule = (_buildModuleMode >= 0 && _moduleCatalog != null)
                    ? _moduleCatalog.Get(_buildModuleMode)
                    : null;
                if (buildModule != null)
                {
                    int tx = Mathf.FloorToInt(_aimCell.x) + Mathf.RoundToInt(_aimNormal.x);
                    int ty = Mathf.FloorToInt(_aimCell.y) + Mathf.RoundToInt(_aimNormal.y);
                    int tz = Mathf.FloorToInt(_aimCell.z) + Mathf.RoundToInt(_aimNormal.z);
                    VoxelMineModuleCatalog.GetFootprintSize(buildModule, _buildRotation, out int w, out int h, out int d);
                    bool valid = IsModulePlacementValid(buildModule, tx, ty, tz, _buildRotation);
                    SetHighlightShape(VoxelShape.Full);
                    _highlight.transform.localScale = new Vector3(w, h, d) * 1.004f;
                    ApplyHighlightColor(valid ? GhostSnapColor : GhostNormalColor);
                    _highlight.transform.position = transform.TransformPoint(
                        new Vector3(tx + w * 0.5f, ty + h * 0.5f, tz + d * 0.5f));
                    return;
                }

                int px;
                int py;
                int pz;
                VoxelShape pShape;
                bool snapped;
                ResolveBuildPlacement(out px, out py, out pz, out pShape, out snapped);
                _highlight.transform.localScale = Vector3.one * 1.004f;
                SetHighlightShape(pShape);
                ApplyHighlightColor(snapped ? GhostSnapColor : GhostNormalColor);
                _highlight.transform.position = transform.TransformPoint(new Vector3(px + 0.5f, py + 0.5f, pz + 0.5f));
            }
        }

        private static Vector3 SnapToAxis(Vector3 n)
        {
            float ax = Mathf.Abs(n.x);
            float ay = Mathf.Abs(n.y);
            float az = Mathf.Abs(n.z);
            if (ax >= ay && ax >= az)
            {
                return new Vector3(Mathf.Sign(n.x), 0f, 0f);
            }

            return ay >= az ? new Vector3(0f, Mathf.Sign(n.y), 0f) : new Vector3(0f, 0f, Mathf.Sign(n.z));
        }

        private void EnsureHighlight()
        {
            if (_highlight != null)
            {
                return;
            }

            _highlight = new GameObject("VoxelAimHighlight_TMP");
            _highlight.transform.SetParent(transform, false);
            _highlight.transform.localScale = Vector3.one * 1.004f;
            _highlight.AddComponent<MeshFilter>();
            MeshRenderer renderer = _highlight.AddComponent<MeshRenderer>();
            _highlightMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            ApplyHighlightColor(GhostNormalColor);
            _highlightMaterial.SetFloat("_Surface", 1f);
            _highlightMaterial.SetInt("_ZWrite", 0);
            renderer.sharedMaterial = _highlightMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            SetHighlightShape(VoxelShape.Full);
        }

        private void ApplyHighlightColor(Color color)
        {
            if (_highlightMaterial == null)
            {
                return;
            }

            _highlightMaterial.color = color;
            if (_highlightMaterial.HasProperty("_BaseColor"))
            {
                _highlightMaterial.SetColor("_BaseColor", color);
            }

            if (_highlightMaterial.HasProperty("_Color"))
            {
                _highlightMaterial.SetColor("_Color", color);
            }
        }

        private void SetHighlightShape(VoxelShape shape)
        {
            if (_highlight == null)
            {
                return;
            }

            if (_highlightMesh != null && _highlightShape == shape)
            {
                return;
            }

            MeshFilter filter = _highlight.GetComponent<MeshFilter>();
            if (filter == null)
            {
                filter = _highlight.AddComponent<MeshFilter>();
            }

            if (_highlightMesh != null)
            {
                Destroy(_highlightMesh);
            }

            _highlightMesh = VoxelMesher.BuildShapeMesh(shape);
            _highlightShape = shape;
            filter.sharedMesh = _highlightMesh;
        }

        // T-VOX36: режим формы в стройке (R циклически). 0 — авто-ориентация тонкой
        // балки по нормали грани: пол/потолок → стойка Y, стена X → балка X, стена Z → балка Z.
        private VoxelShape ResolvePlacementShape()
        {
            switch (_buildShapeMode)
            {
                case 1: return VoxelShape.Full;
                case 2: return VoxelShape.BeamX;
                case 3: return VoxelShape.BeamY;
                case 4: return VoxelShape.BeamZ;
                case 5: return VoxelShape.Slab;
                case 6: return VoxelShape.Corner;
                default: return AutoBeamShape(_aimNormal);
            }
        }

        // T-VOX36 (расширение): единый выбор клетки и формы для ghost и клика.
        // В авто-режиме (и при явной той же форме балки) прицел на тонкую балку
        // снапится к ближайшему свободному торцу её цепочки; у целевой клетки
        // форма может подобраться под уже подходящий торец соседней балки.
        private void ResolveBuildPlacement(out int x, out int y, out int z, out VoxelShape shape, out bool snapped)
        {
            int ax = Mathf.FloorToInt(_aimCell.x);
            int ay = Mathf.FloorToInt(_aimCell.y);
            int az = Mathf.FloorToInt(_aimCell.z);
            int nx = Mathf.RoundToInt(_aimNormal.x);
            int ny = Mathf.RoundToInt(_aimNormal.y);
            int nz = Mathf.RoundToInt(_aimNormal.z);
            x = ax + nx;
            y = ay + ny;
            z = az + nz;
            shape = ResolvePlacementShape();
            snapped = false;

            if (Data == null || !Data.IsInside(ax, ay, az))
            {
                return;
            }

            VoxelBlockId aimedBlock;
            VoxelShape aimedShape;
            if (Data.TryGetRevealedState(ax, ay, az, out aimedBlock, out aimedShape)
                && aimedBlock == VoxelBlockId.SupportBeam
                && VoxelBeamSnap.IsStraightBeam(aimedShape)
                && (_buildShapeMode == 0 || shape == aimedShape))
            {
                int bx;
                int by;
                int bz;
                if (VoxelBeamSnap.GetBeamAxis(aimedShape, out bx, out by, out bz))
                {
                    float localAxis = bx != 0 ? _aimHitLocal.x : (by != 0 ? _aimHitLocal.y : _aimHitLocal.z);
                    int dir = localAxis < 0.5f ? -1 : 1;
                    if (TrySnapBeamEnd(ax, ay, az, bx * dir, by * dir, bz * dir, aimedShape, out x, out y, out z)
                        || TrySnapBeamEnd(ax, ay, az, -bx * dir, -by * dir, -bz * dir, aimedShape, out x, out y, out z))
                    {
                        shape = aimedShape;
                        snapped = true;
                        return;
                    }
                }
            }

            // Если клетка ещё не у торца балки, но к ней подходит торец соседней —
            // в авто-режиме продолжаем ось этого торца (X → Y → Z при равенстве).
            if (_buildShapeMode == 0)
            {
                VoxelShape connected = VoxelBeamSnap.ConnectedBeamShape(Data, x, y, z, shape);
                if (connected != shape)
                {
                    shape = connected;
                    snapped = true;
                }
            }
        }

        private bool TrySnapBeamEnd(
            int cellX, int cellY, int cellZ, int dx, int dy, int dz, VoxelShape beamShape,
            out int x, out int y, out int z)
        {
            int ex;
            int ey;
            int ez;
            VoxelBeamSnap.FindChainEnd(Data, cellX, cellY, cellZ, dx, dy, dz, beamShape, out ex, out ey, out ez);
            if (!IsPlaceableAirCell(ex, ey, ez))
            {
                x = cellX;
                y = cellY;
                z = cellZ;
                return false;
            }

            x = ex;
            y = ey;
            z = ez;
            return true;
        }

        private bool IsPlaceableAirCell(int x, int y, int z)
        {
            if (Data == null || !Data.IsInside(x, y, z))
            {
                return false;
            }

            if (IsCellOccupiedByModule(x, y, z))
            {
                return false;
            }

            VoxelBlockId block;
            VoxelShape shape;
            if (!Data.TryGetRevealedState(x, y, z, out block, out shape) || block != VoxelBlockId.Air)
            {
                return false;
            }

            Transform player = ResolveLocalPlayerTransform();
            if (player != null && _config != null)
            {
                Vector3 center = transform.TransformPoint(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f));
                if (Vector3.Distance(player.position, center) > _config.ReachMeters + 1.5f)
                {
                    return false;
                }
            }

            return true;
        }

        private static VoxelShape AutoBeamShape(Vector3 normal)
        {
            float ax = Mathf.Abs(normal.x);
            float ay = Mathf.Abs(normal.y);
            float az = Mathf.Abs(normal.z);
            if (ay >= ax && ay >= az)
            {
                return VoxelShape.BeamY;
            }

            return ax >= az ? VoxelShape.BeamX : VoxelShape.BeamZ;
        }

        private static string BuildShapeModeName(int mode)
        {
            switch (mode)
            {
                case 1: return "полный блок";
                case 2: return "балка X (1/4)";
                case 3: return "стойка Y (1/4)";
                case 4: return "балка Z (1/4)";
                case 5: return "плита 1/2";
                case 6: return "уголок 1/4";
                default: return "авто (тонкая балка по нормали)";
            }
        }

        // T-VOX35: оверлей разрушаемого блока — контур + заливка по прогрессу копки.
        private void RefreshBreakOverlay(float progress)
        {
            if (!_hasAim || BuildMode || Data == null)
            {
                SetBreakOverlayVisible(false);
                return;
            }

            int x = Mathf.FloorToInt(_aimCell.x);
            int y = Mathf.FloorToInt(_aimCell.y);
            int z = Mathf.FloorToInt(_aimCell.z);
            if (!Data.IsInside(x, y, z))
            {
                SetBreakOverlayVisible(false);
                return;
            }

            VoxelBlockId aimed = Data.GetRenderBlock(x, y, z);
            if (aimed == VoxelBlockId.Air || VoxelBlockRules.IsIndestructible(aimed))
            {
                SetBreakOverlayVisible(false);
                return;
            }

            VoxelBlockEntry entry = _catalog != null ? _catalog.Find(aimed) : null;
            bool blocked = !HasRequiredToolFor(entry);
            VoxelShape shape = Data.GetRenderShape(x, y, z);

            EnsureBreakOverlay();
            if (_breakOverlay == null)
            {
                return;
            }

            SetBreakOverlayShape(shape);
            _breakOverlay.SetActive(true);
            _breakOverlay.transform.position = transform.TransformPoint(_aimCell + new Vector3(0.5f, 0.5f, 0.5f));
            if (_breakOverlayMaterial != null)
            {
                _breakOverlayMaterial.SetFloat(BreakOverlayProgressId, Mathf.Clamp01(progress));
                _breakOverlayMaterial.SetFloat(BreakOverlayBlockedId, blocked ? 1f : 0f);
                _breakOverlayMaterial.SetVector(BreakOverlayHitLocalId, _aimHitLocal);
                // T-VOX36: у тонких форм вертикальная заливка по полной клетке не читается —
                // радиальный фронт от точки удара на всех гранях; у полного куба — как в T-VOX35b.
                bool radial = shape != VoxelShape.Full || Mathf.Abs(_aimNormal.y) > 0.5f;
                _breakOverlayMaterial.SetFloat(BreakOverlayFillRadialId, radial ? 1f : 0f);
            }
        }

        private void EnsureBreakOverlay()
        {
            if (_breakOverlay != null)
            {
                return;
            }

            Shader shader = Shader.Find("ProjectC/VoxelMine/BreakOverlay");

            if (shader == null)
            {
                Debug.LogWarning("[VoxelMine] Шейдер ProjectC/VoxelMine/BreakOverlay не найден — оверлей прогресса копки отключён.", this);
                return;
            }

            _breakOverlay = new GameObject("VoxelBreakOverlay_TMP");
            _breakOverlay.transform.SetParent(transform, false);
            _breakOverlay.transform.localScale = Vector3.one * 1.008f;
            _breakOverlay.AddComponent<MeshFilter>();
            MeshRenderer overlayRenderer = _breakOverlay.AddComponent<MeshRenderer>();
            _breakOverlayMaterial = new Material(shader);
            overlayRenderer.sharedMaterial = _breakOverlayMaterial;
            overlayRenderer.shadowCastingMode = ShadowCastingMode.Off;
            overlayRenderer.receiveShadows = false;
            SetBreakOverlayShape(VoxelShape.Full);
            _breakOverlay.SetActive(false);
        }

        private void SetBreakOverlayShape(VoxelShape shape)
        {
            if (_breakOverlay == null)
            {
                return;
            }

            if (_breakOverlayMesh != null && _breakOverlayShape == shape)
            {
                return;
            }

            MeshFilter filter = _breakOverlay.GetComponent<MeshFilter>();
            if (filter == null)
            {
                filter = _breakOverlay.AddComponent<MeshFilter>();
            }

            if (_breakOverlayMesh != null)
            {
                Destroy(_breakOverlayMesh);
            }

            _breakOverlayMesh = VoxelMesher.BuildShapeMesh(shape);
            _breakOverlayShape = shape;
            filter.sharedMesh = _breakOverlayMesh;
        }

        private void SetBreakOverlayVisible(bool visible)
        {
            if (_breakOverlay != null)
            {
                _breakOverlay.SetActive(visible);
            }
        }

        private bool HasRequiredToolFor(VoxelBlockEntry entry)
        {
            if (entry == null || _catalog == null)
            {
                return true;
            }

            int toolId = _catalog.ResolveRequiredToolItemId(entry);
            if (toolId <= 0 || _debugGrantRequiredTool)
            {
                return true;
            }

            return HasItemInInventory(toolId);
        }

        private void SetHighlightVisible(bool visible)
        {
            if (_highlight != null)
            {
                _highlight.SetActive(visible);
            }
        }

        // T-VOX10j: камера именно игрока (тег MainCamera в проекте висит и на статичной
        // Bootstrap-камере — порядок выбора Camera.main между ними не гарантирован).
        private Camera ResolveAimCamera()
        {
            Transform player = ResolveLocalPlayerTransform();
            if (player != null)
            {
                ProjectC.Player.NetworkPlayer np = player.GetComponent<ProjectC.Player.NetworkPlayer>();
                if (np != null && np.DiagnosticCamera != null && np.DiagnosticCamera.CameraComponent != null)
                {
                    return np.DiagnosticCamera.CameraComponent;
                }
            }

            return Camera.main;
        }

        // Позиция в объёме вокселей (локально к этому GO; margin — запас в метрах).
        public bool IsWorldPositionInsideMine(Vector3 worldPosition, float margin)
        {
            if (_spec == null)
            {
                return false;
            }

            Vector3 local = transform.InverseTransformPoint(worldPosition);
            return local.x >= -margin && local.y >= -margin && local.z >= -margin
                && local.x <= _spec.SizeX + margin && local.y <= _spec.SizeY + margin && local.z <= _spec.SizeZ + margin;
        }

        // T-VOX31: центр входной камеры в мировых координатах (стационарный свет входа).
        public Vector3 EntranceWorldPosition
        {
            get
            {
                if (_config == null)
                {
                    return transform.position;
                }

                return transform.TransformPoint(new Vector3(
                    _config.EntranceCenterX + 0.5f,
                    _config.EntranceFloorY + 1.25f,
                    _config.EntranceCenterZ + 0.5f));
            }
        }

        private bool IsLocalPlayerInsideMine(out bool hasLocalPlayer)
        {
            Transform player = ResolveLocalPlayerTransform();
            hasLocalPlayer = player != null;
            return player != null && IsWorldPositionInsideMine(player.position, 2f);
        }

        private static Transform ResolveLocalPlayerTransform()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.LocalClient == null || nm.LocalClient.PlayerObject == null)
            {
                return null;
            }

            return nm.LocalClient.PlayerObject.transform;
        }

        // T-VOX10j: mine-режим SpringArm включается/выключается по нахождению игрока в объёме.
        private void SyncMineCameraMode()
        {
            bool hasPlayer;
            bool inside = IsLocalPlayerInsideMine(out hasPlayer);
            bool desired = hasPlayer && inside;
            ProjectC.Core.SpringArmCamera cam = ResolveMineCamera();
            bool mismatch = cam != null && cam.CameraInitialized && cam.IsMineMode != desired;
            if (cam != _mineCamera || inside != _mineCameraInside || mismatch)
            {
                _mineCamera = cam;
                _mineCameraInside = inside;
                if (cam != null && cam.CameraInitialized)
                {
                    cam.SetMineMode(desired);
                }
            }
        }

        private ProjectC.Core.SpringArmCamera ResolveMineCamera()
        {
            Transform player = ResolveLocalPlayerTransform();
            if (player == null)
            {
                return null;
            }

            ProjectC.Player.NetworkPlayer np = player.GetComponent<ProjectC.Player.NetworkPlayer>();
            return np != null ? np.DiagnosticCamera : null;
        }

        private bool HasItemInInventory(int itemId)
        {
            NetworkManager nm = NetworkManager.Singleton;
            ProjectC.Items.InventoryWorld inv = ProjectC.Items.InventoryWorld.Instance;
            if (nm == null || inv == null || itemId <= 0)
            {
                return false;
            }

            return inv.CountOf(nm.LocalClientId, itemId) > 0;
        }

        private static ProjectC.Items.ItemRegistry _itemRegistryCache;

        // T-VOX10k: тип предмета берём из ItemData в реестре (как ResultItemType у нодов),
        // а не хардкод Resources: Raw Antigrav (1053) иначе ложился в чужой слой.
        private static ProjectC.Items.ItemType ResolveDropItemType(int itemId)
        {
            if (_itemRegistryCache == null)
            {
                _itemRegistryCache = Resources.Load<ProjectC.Items.ItemRegistry>("Items/Data/ItemRegistry");
            }

            ProjectC.Items.ItemData data;
            if (_itemRegistryCache != null && _itemRegistryCache.TryGetItem(itemId, out data) && data != null)
            {
                return data.itemType;
            }

            return ProjectC.Items.ItemType.Resources;
        }

        // Хост-путь дропа (T-VOX10d): на чистом клиенте инвентарь выдаёт только сервер (T-VOX20).
        private bool GiveDropOnServer(int itemId, int quantity)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null)
            {
                Debug.LogWarning("[VoxelMine] GiveDrop: нет NetworkManager (itemId=" + itemId + ")", this);
                return false;
            }

            if (!nm.IsServer)
            {
                Debug.LogWarning("[VoxelMine] GiveDrop: не сервер, дроп id=" + itemId + " отложен до T-VOX20", this);
                return false;
            }

            ProjectC.Items.InventoryWorld inv = ProjectC.Items.InventoryWorld.Instance;
            if (inv == null)
            {
                Debug.LogWarning("[VoxelMine] GiveDrop: InventoryWorld.Instance == null", this);
                return false;
            }

            if (itemId <= 0 || quantity <= 0)
            {
                return false;
            }

            ProjectC.Items.ItemType dropType = ResolveDropItemType(itemId);
            int granted = 0;
            for (int i = 0; i < quantity; i++)
            {
                ProjectC.Items.Dto.InventoryResultDto result = inv.AddItemDirect(
                    nm.LocalClientId, itemId, dropType);
                if (!result.IsSuccess)
                {
                    Debug.LogWarning("[VoxelMine] GiveDrop fail: itemId=" + itemId + " тип=" + dropType
                        + " code=" + result.code + " msg=" + result.message + " granted=" + granted + "/" + quantity, this);
                    break;
                }

                granted++;
            }

            if (granted > 0)
            {
                ProjectC.Items.Network.InventoryServer.Instance?.PushSnapshot(nm.LocalClientId);
            }

            return granted > 0;
        }

        // Хост списывает 1 предмет балки; чистый клиент ставит локально без списания (спайк).
        private bool TryConsumeBeamOnServer()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer)
            {
                if (nm != null)
                {
                    Debug.LogWarning("[VoxelMine] Балка у чистого клиента — локально, без списания (серверный путь — T-VOX20).", this);
                }

                return true;
            }

            int beamItemId = _config.BeamItemIdHint;
            ProjectC.Items.InventoryWorld inv = ProjectC.Items.InventoryWorld.Instance;
            int beamCount = inv != null && beamItemId > 0 ? inv.CountOf(nm.LocalClientId, beamItemId) : 0;
            if (inv == null || beamItemId <= 0 || beamCount < 1)
            {
                Debug.LogWarning("[VoxelMine] Балка: нет предмета в инвентаре (itemId=" + beamItemId + ", count=" + beamCount + "). Срубите дерево топором у Миры.", this);
                return false;
            }

            ProjectC.Items.Dto.InventoryResultDto result = inv.RemoveItems(
                nm.LocalClientId, beamItemId, ProjectC.Items.ItemType.Resources, 1);
            if (!result.IsSuccess)
            {
                Debug.LogWarning("[VoxelMine] Балка: RemoveItems отказал (" + result.message + ").", this);
                return false;
            }

            ProjectC.Items.Network.InventoryServer.Instance?.PushSnapshot(nm.LocalClientId);
            return true;
        }

        private Material MaterialFor(VoxelBlockId block)
        {
            Material mat;
            if (_materials.TryGetValue(block, out mat))
            {
                return mat;
            }

            // T-VOX10n: основной камень шахт — собственный ассет материала (каменная кладка),
            // остальные блоки пока различаются цветом/emissive.
            if (block == VoxelBlockId.Stone)
            {
                mat = Resources.Load<Material>("World/VoxelMine/VoxelStone");
                if (mat != null)
                {
                    _materials[block] = mat;
                    return mat;
                }
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(shader);
            Color baseColor;
            Color emissive;
            Palette(block, out baseColor, out emissive);
            mat.color = baseColor;
            if (emissive != Color.black)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emissive);
            }

            _materials[block] = mat;
            _runtimeMaterials.Add(mat);
            return mat;
        }

        internal static Color BlockVisualColor(VoxelBlockId block)
        {
            Color baseColor;
            Color emissive;
            Palette(block, out baseColor, out emissive);
            return baseColor;
        }

        private static void Palette(VoxelBlockId block, out Color baseColor, out Color emissive)
        {
            emissive = Color.black;
            switch (block)
            {
                case VoxelBlockId.Bedrock: baseColor = new Color(0.16f, 0.16f, 0.18f); break;
                case VoxelBlockId.IronOre: baseColor = new Color(0.62f, 0.38f, 0.30f); break;
                case VoxelBlockId.CopperOre: baseColor = new Color(0.78f, 0.48f, 0.28f); break;
                case VoxelBlockId.TinOre: baseColor = new Color(0.73f, 0.75f, 0.78f); break;
                case VoxelBlockId.CoalOre: baseColor = new Color(0.22f, 0.22f, 0.24f); break;
                case VoxelBlockId.LeadOre: baseColor = new Color(0.49f, 0.52f, 0.58f); break;
                case VoxelBlockId.SilverOre: baseColor = new Color(0.85f, 0.87f, 0.89f); break;
                case VoxelBlockId.GoldOre:
                    baseColor = new Color(0.89f, 0.72f, 0.24f);
                    emissive = new Color(0.35f, 0.25f, 0.05f);
                    break;
                case VoxelBlockId.AntigravOre:
                    baseColor = new Color(0.45f, 0.85f, 1f);
                    emissive = new Color(0.2f, 0.7f, 0.9f);
                    break;
                case VoxelBlockId.CrystalOre:
                    baseColor = new Color(0.62f, 0.91f, 1f);
                    emissive = new Color(0.15f, 0.5f, 0.6f);
                    break;
                case VoxelBlockId.AluminiumOre: baseColor = new Color(0.81f, 0.83f, 0.84f); break;
                case VoxelBlockId.TungstenOre: baseColor = new Color(0.43f, 0.46f, 0.51f); break;
                case VoxelBlockId.SiliconOre: baseColor = new Color(0.37f, 0.50f, 0.65f); break;
                case VoxelBlockId.SupportBeam: baseColor = new Color(0.60f, 0.42f, 0.25f); break;
                default: baseColor = new Color(0.54f, 0.50f, 0.45f); break; // Stone
            }
        }

        private void MarkDirty(int x, int y, int z, float now)
        {
            int cx = Mathf.FloorToInt(x / (float)VoxelMesher.ChunkSize);
            int cy = Mathf.FloorToInt(y / (float)VoxelMesher.ChunkSize);
            int cz = Mathf.FloorToInt(z / (float)VoxelMesher.ChunkSize);
            MarkChunkDirty(cx, cy, cz, now);

            // Соседи на границах чанка: грань может измениться и там.
            int lx = x - cx * VoxelMesher.ChunkSize;
            int ly = y - cy * VoxelMesher.ChunkSize;
            int lz = z - cz * VoxelMesher.ChunkSize;
            int edge = VoxelMesher.ChunkSize - 1;
            if (lx == 0) MarkChunkDirty(cx - 1, cy, cz, now);
            if (lx == edge) MarkChunkDirty(cx + 1, cy, cz, now);
            if (ly == 0) MarkChunkDirty(cx, cy - 1, cz, now);
            if (ly == edge) MarkChunkDirty(cx, cy + 1, cz, now);
            if (lz == 0) MarkChunkDirty(cx, cy, cz - 1, now);
            if (lz == edge) MarkChunkDirty(cx, cy, cz + 1, now);
        }

        private void MarkChunkDirty(int cx, int cy, int cz, float now)
        {
            long key = ChunkKey(cx, cy, cz);
            if (!_chunks.ContainsKey(key))
            {
                return;
            }

            _dirtyChunks.Add(key);
            _dirtySince[key] = now;
        }

        private void ProcessDirty()
        {
            if (_dirtyChunks.Count == 0)
            {
                return;
            }

            float now = Time.time;
            int rebuilt = 0;
            List<long> done = null;
            foreach (long key in _dirtyChunks)
            {
                float since;
                if (!_dirtySince.TryGetValue(key, out since) || now - since < _rebuildDebounceSeconds)
                {
                    continue;
                }

                VoxelChunkView view;
                if (_chunks.TryGetValue(key, out view) && view != null)
                {
                    view.Rebuild(Data, MaterialFor);
                    rebuilt++;
                }

                if (done == null)
                {
                    done = new List<long>();
                }

                done.Add(key);
                if (rebuilt >= 2)
                {
                    break;
                }
            }

            if (done != null)
            {
                for (int i = 0; i < done.Count; i++)
                {
                    _dirtyChunks.Remove(done[i]);
                    _dirtySince.Remove(done[i]);
                }
            }
        }

        private static long ChunkKey(int cx, int cy, int cz)
        {
            return ((long)(cx + 64) << 42) ^ ((long)(cy + 64) << 21) ^ (cz + 64);
        }
    }
}
