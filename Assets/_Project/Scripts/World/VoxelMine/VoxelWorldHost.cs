using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ProjectC.World.VoxelMine
{
    // Серверный хозяин воксельного мира (T-VOX20, план v2 §8/§2): единственный
    // NetworkObject шахты. Сервер владеет истиной (Data + журнал дельт с seq),
    // валидирует копку/балки, выдаёт дропы, рассылает дельты всем пирам.
    // Клиентский вид (VoxelMineWorldView.Data) — зеркало: применяет дельты хоста.
    // Спавнится исполнителем каталога пилота (managed scene NO, сцена предзагружена).
    public sealed class VoxelWorldHost : NetworkBehaviour
    {
        [SerializeField] private VoxelMineConfig _config;
        [SerializeField] private VoxelBlockCatalog _catalog;

        // Локальный peer (хост) применяет свои дельты сразу; клиенты — из RPC.
        public event Action<List<VoxelDelta>> DeltasApplied;
        // T-VOX21: дельты снапшота late-join идут отдельным потоком — вид применяет их
        // сразу, а живые DeltasApplied копит до SnapshotCompleted.
        public event Action<List<VoxelDelta>> SnapshotDeltasApplied;
        public event Action<VoxelWorldSpec> SnapshotBegin;
        public event Action SnapshotCompleted;

        public VoxelWorldData Data { get; private set; }
        public uint SeqHead { get; private set; }
        public bool SnapshotInProgress { get { return _snapshotInProgress; } }

        private readonly List<VoxelDelta> _journal = new List<VoxelDelta>();
        private readonly Dictionary<ulong, float> _lastMineTime = new Dictionary<ulong, float>();
        private uint _lastAppliedSeq;
        private bool _snapshotInProgress;

        // T-VOX22: персистенс мира — компактная карта финальных изменённых клеток и
        // отложенная запись в VoxelMine.json (дебаунс, чтобы не писать на каждую копку).
        private const float PersistDebounceSeconds = 4f;
        private readonly Dictionary<int, VoxelDelta> _persistDeltas = new Dictionary<int, VoxelDelta>();
        private bool _persistDirty;
        private float _nextPersistSaveTime;
        private bool _isServerWorld;
        private bool _persistShutdownSaved;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (!IsServer)
            {
                return;
            }

            _isServerWorld = true;
            _persistShutdownSaved = false;
            _persistDeltas.Clear();
            _persistDirty = false;

            VoxelWorldSpec spec = _config != null ? _config.ToSpec() : new VoxelWorldSpec();
            Data = new VoxelWorldData(spec, VeinTable.CreateDefaultV1());
            if (_config != null)
            {
                Data.InitializeEntrance(_config.EntranceCenterX, _config.EntranceFloorY, _config.EntranceCenterZ, null);
            }

            LoadPersistedWorld();
            Debug.Log("[VoxelMine] Host-мир создан (сервер): " + spec.SizeX + "x" + spec.SizeY + "x" + spec.SizeZ, this);
        }

        private void LoadPersistedWorld()
        {
            if (Data == null)
            {
                return;
            }

            VoxelMineSaveData save = VoxelMineSaveStore.Load(
                VoxelMineSaveStore.DefaultPath, Data.Spec, Data.Table.Version);
            if (save == null)
            {
                Debug.Log("[VoxelMine] T-VOX22: сохранённого мира нет/несовместим — свежий воксельный мир.", this);
                return;
            }

            List<VoxelDelta> applied = new List<VoxelDelta>(save.deltas.Count);
            List<VoxelDelta> scratch = new List<VoxelDelta>(1);
            int invalid = 0;
            for (int i = 0; i < save.deltas.Count; i++)
            {
                VoxelMineSaveDelta d = save.deltas[i];
                if (d == null || !Data.IsInside(d.x, d.y, d.z) || d.block > (byte)VoxelBlockId.SupportBeam)
                {
                    invalid++;
                    continue;
                }

                VoxelShape shape = VoxelShapeRules.IsValid(d.shape) ? (VoxelShape)d.shape : VoxelShape.Full;
                scratch.Clear();
                if (Data.SetBlock(d.x, d.y, d.z, (VoxelBlockId)d.block, shape, scratch))
                {
                    applied.AddRange(scratch);
                    int idx = Data.Spec.Index(d.x, d.y, d.z);
                    _persistDeltas[idx] = scratch[scratch.Count - 1];
                }
                else
                {
                    invalid++;
                }
            }

            if (applied.Count > 0)
            {
                // Загруженные правки попадают в журнал: late-join снапшот строится
                // поверх детерминированного базиса и должен включать прошлые сессии.
                _journal.AddRange(applied);
                SeqHead += (uint)applied.Count;
            }

            Debug.Log("[VoxelMine] T-VOX22: мир восстановлен из сейва: дельт=" + applied.Count
                + "/" + save.deltas.Count + ", отброшено=" + invalid + ", seqHead=" + SeqHead, this);
        }

        private void MarkPersisted(VoxelDelta d)
        {
            if (Data == null || !Data.IsInside(d.X, d.Y, d.Z))
            {
                return;
            }

            _persistDeltas[Data.Spec.Index(d.X, d.Y, d.Z)] = d;
            if (!_persistDirty)
            {
                _persistDirty = true;
                _nextPersistSaveTime = Time.time + PersistDebounceSeconds;
            }
        }

        private void SavePersistedWorld()
        {
            if (!_isServerWorld || Data == null || !_persistDirty)
            {
                return;
            }

            List<VoxelDelta> list = new List<VoxelDelta>(_persistDeltas.Count);
            foreach (KeyValuePair<int, VoxelDelta> kv in _persistDeltas)
            {
                list.Add(kv.Value);
            }

            int ex = _config != null ? _config.EntranceCenterX : 32;
            int ey = _config != null ? _config.EntranceFloorY : 10;
            int ez = _config != null ? _config.EntranceCenterZ : 32;
            if (VoxelMineSaveStore.Save(
                    VoxelMineSaveStore.DefaultPath, Data.Spec, Data.Table.Version, ex, ey, ez, list))
            {
                _persistDirty = false;
            }
        }

        private void Update()
        {
            if (!_isServerWorld || !_persistDirty || Time.time < _nextPersistSaveTime)
            {
                return;
            }

            SavePersistedWorld();
        }

        private void OnApplicationQuit()
        {
            if (_isServerWorld && !_persistShutdownSaved)
            {
                _persistShutdownSaved = true;
                SavePersistedWorld();
            }
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            if (_isServerWorld && !_persistShutdownSaved)
            {
                _persistShutdownSaved = true;
                SavePersistedWorld();
            }
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            if (_isServerWorld && !_persistShutdownSaved)
            {
                _persistShutdownSaved = true;
                SavePersistedWorld();
            }
        }

        // ---------- клиент -> сервер: копка ----------

        [Rpc(SendTo.Server)]
        public void RequestMineRpc(int x, int y, int z, byte expectedBlock, RpcParams rpcParams = default)
        {
            ulong cid = rpcParams.Receive.SenderClientId;
            NetworkClient client;
            if (!NetworkManager.ConnectedClients.TryGetValue(cid, out client) || client.PlayerObject == null)
            {
                return;
            }

            Transform playerPos = client.PlayerObject.transform;
            if (!ValidateActorInMine(cid, playerPos))
            {
                return;
            }

            if (Data == null || !Data.IsInside(x, y, z))
            {
                return;
            }

            // Reveal целевой клетки на сервере (детерминированно = клиентский reveal-on-acquire).
            List<VoxelDelta> preDeltas = new List<VoxelDelta>();
            Data.RevealCell(x, y, z, preDeltas);

            VoxelBlockId revealed;
            if (!Data.TryGetRevealedBlock(x, y, z, out revealed) || (byte)revealed != expectedBlock)
            {
                if (preDeltas.Count > 0)
                {
                    PublishDeltas(preDeltas);
                }

                Deny(cid, "блок изменился (ожидался " + (VoxelBlockId)expectedBlock + ")");
                return;
            }

            if (VoxelBlockRules.IsIndestructible(revealed) || revealed == VoxelBlockId.Air)
            {
                PublishDeltas(preDeltas);
                Deny(cid, "блок неразрушим или уже пуст");
                return;
            }

            // Дистанция от игрока (серверная реплика) до центра клетки.
            Vector3 centerWorld = transform.TransformPoint(x + 0.5f, y + 0.5f, z + 0.5f);
            float reach = _config != null ? _config.ReachMeters : 4.5f;
            if (Vector3.Distance(playerPos.position, centerWorld) > reach + 1.5f)
            {
                PublishDeltas(preDeltas);
                Deny(cid, "далеко от блока");
                return;
            }

            VoxelBlockEntry entry = _catalog != null ? _catalog.Find(revealed) : null;
            int toolId = entry != null ? _catalog.ResolveRequiredToolItemId(entry) : 0;
            if (toolId > 0 && (ProjectC.Items.InventoryWorld.Instance == null
                || ProjectC.Items.InventoryWorld.Instance.CountOf(cid, toolId) <= 0))
            {
                PublishDeltas(preDeltas);
                Deny(cid, "нужен инструмент id=" + toolId);
                return;
            }

            // Темп: не чаще половины каталожного времени (антиспам, не античит).
            float seconds = entry != null ? Mathf.Max(0.1f, entry.SecondsToMine) : 1.2f;
            float now = Time.time;
            float last;
            if (_lastMineTime.TryGetValue(cid, out last) && now - last < Mathf.Max(0.2f, seconds * 0.5f))
            {
                PublishDeltas(preDeltas);
                return;
            }

            _lastMineTime[cid] = now;

            List<VoxelDelta> deltas = new List<VoxelDelta>(preDeltas);
            VoxelBlockId mined;
            if (!Data.TryMine(x, y, z, out mined, deltas))
            {
                PublishDeltas(preDeltas);
                Deny(cid, "ядро отклонило копку");
                return;
            }

            VoxelCollapse.Evaluate(Data, _config != null ? _config.CollapseMaxUnsupportedSpan : VoxelCollapse.DefaultMaxUnsupportedSpan, deltas);

            if (entry != null)
            {
                int dropId = _catalog.ResolveDropItemId(entry);
                if (dropId > 0)
                {
                    GrantDrop(cid, dropId, entry.DropQuantity);
                }
            }

            PublishDeltas(deltas);
        }

        // ---------- клиент -> сервер: балка ----------

        [Rpc(SendTo.Server)]
        public void RequestPlaceBeamRpc(int x, int y, int z, byte shape, RpcParams rpcParams = default)
        {
            ulong cid = rpcParams.Receive.SenderClientId;
            NetworkClient client;
            if (!NetworkManager.ConnectedClients.TryGetValue(cid, out client) || client.PlayerObject == null)
            {
                return;
            }

            Transform playerPos = client.PlayerObject.transform;
            if (!ValidateActorInMine(cid, playerPos) || Data == null || !Data.IsInside(x, y, z))
            {
                return;
            }

            if (!VoxelShapeRules.IsValid(shape))
            {
                Deny(cid, "неизвестная форма блока (shape=" + shape + ")");
                return;
            }

            VoxelBlockId existing;
            if (!Data.TryGetRevealedBlock(x, y, z, out existing) || existing != VoxelBlockId.Air)
            {
                Deny(cid, "клетка балки должна быть revealed-воздухом");
                return;
            }

            Vector3 centerWorld = transform.TransformPoint(x + 0.5f, y + 0.5f, z + 0.5f);
            float reach = _config != null ? _config.ReachMeters : 4.5f;
            if (Vector3.Distance(playerPos.position, centerWorld) > reach + 1.5f)
            {
                Deny(cid, "далеко от места балки");
                return;
            }

            int beamItemId = _config != null ? _config.BeamItemIdHint : 1087;
            ProjectC.Items.InventoryWorld inv = ProjectC.Items.InventoryWorld.Instance;
            if (inv == null || inv.CountOf(cid, beamItemId) < 1)
            {
                Deny(cid, "нет предмета балки (Teak Beam)");
                return;
            }

            List<VoxelDelta> deltas = new List<VoxelDelta>();
            if (!Data.TryPlaceBeam(x, y, z, (VoxelShape)shape, deltas))
            {
                Deny(cid, "ядро отклонило балку");
                return;
            }

            ProjectC.Items.Dto.InventoryResultDto removed = inv.RemoveItems(
                cid, beamItemId, ProjectC.Items.ItemType.Resources, 1);
            if (!removed.IsSuccess)
            {
                List<VoxelDelta> rollback = new List<VoxelDelta>();
                Data.SetBlock(x, y, z, VoxelBlockId.Air, rollback);
                // T-VOX21: откат тоже уходит клиентам и в журнал, иначе зеркало расходится с сервером.
                PublishDeltas(rollback);
                Deny(cid, "списание балки отказало (" + removed.message + ")");
                return;
            }

            ProjectC.Items.Network.InventoryServer.Instance?.PushSnapshot(cid);
            PublishDeltas(deltas);
        }

        // ---------- снапшот для позднего входа ----------

        [Rpc(SendTo.Server)]
        public void RequestSnapshotRpc(RpcParams rpcParams = default)
        {
            ulong cid = rpcParams.Receive.SenderClientId;
            if (Data == null)
            {
                // T-VOX21: хост ещё не поднял Data — отвечаем пустым снапшотом, чтобы клиент не залип
                // в _snapshotComplete=false навсегда (вид применит свой детерминированный базис).
                VoxelWorldSpec fallbackSpec = _config != null ? _config.ToSpec() : new VoxelWorldSpec();
                var emptyParams = new RpcParams
                {
                    Send = new RpcSendParams { Target = NetworkManager.RpcTarget.Single(cid, RpcTargetUse.Temp) },
                };
                SnapshotBeginRpc(0, fallbackSpec.Seed, fallbackSpec.SizeX, fallbackSpec.SizeY, fallbackSpec.SizeZ, emptyParams);
                SnapshotEndRpc(emptyParams);
                return;
            }

            StartCoroutine(SendSnapshotRoutine(cid));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void SnapshotBeginRpc(uint seqHead, ulong seed, int sizeX, int sizeY, int sizeZ, RpcParams rpcParams = default)
        {
            if (IsServer)
            {
                return;
            }

            _snapshotInProgress = true;
            _lastAppliedSeq = 0;
            VoxelWorldSpec spec = new VoxelWorldSpec { Seed = seed, SizeX = sizeX, SizeY = sizeY, SizeZ = sizeZ };
            if (SnapshotBegin != null)
            {
                SnapshotBegin(spec);
            }
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void SnapshotChunkRpc(int[] cells, byte[] blocks, byte[] shapes, uint seqStart, RpcParams rpcParams = default)
        {
            if (IsServer)
            {
                return;
            }

            ApplyPackedDeltas(cells, blocks, shapes, seqStart, true);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void SnapshotEndRpc(RpcParams rpcParams = default)
        {
            if (IsServer)
            {
                return;
            }

            _snapshotInProgress = false;
            if (SnapshotCompleted != null)
            {
                SnapshotCompleted();
            }
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void MineDenyRpc(string reason, RpcParams rpcParams = default)
        {
            Debug.LogWarning("[VoxelMine] Сервер отклонил действие: " + reason, this);
            // T-VOX32: звуковой отказ у клиента-запросившего (тот же клип, что у жил).
            Vector3 sfxPos = transform.position;
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null && nm.LocalClient != null && nm.LocalClient.PlayerObject != null)
            {
                sfxPos = nm.LocalClient.PlayerObject.transform.position;
            }

            VoxelMineSfx.PlayDenied(sfxPos);
        }

        // ---------- broadcast ----------

        [Rpc(SendTo.Everyone)]
        public void DeltasRpc(int[] cells, byte[] blocks, byte[] shapes, uint seqStart, RpcParams rpcParams = default)
        {
            if (IsServer)
            {
                return; // хост применил локально в PublishDeltas
            }

            ApplyPackedDeltas(cells, blocks, shapes, seqStart, false);
        }

        private IEnumerator SendSnapshotRoutine(ulong cid)
        {
            VoxelWorldSpec spec = Data.Spec;
            uint seqHead = SeqHead;
            int total = _journal.Count;
            var sendParams = new RpcParams
            {
                Send = new RpcSendParams { Target = NetworkManager.RpcTarget.Single(cid, RpcTargetUse.Temp) },
            };

            SnapshotBeginRpc(seqHead, spec.Seed, spec.SizeX, spec.SizeY, spec.SizeZ, sendParams);

            const int chunkSize = 512;
            for (int start = 0; start < total; start += chunkSize)
            {
                int count = Mathf.Min(chunkSize, total - start);
                int[] cells = new int[count];
                byte[] blocks = new byte[count];
                byte[] shapes = new byte[count];
                for (int i = 0; i < count; i++)
                {
                    VoxelDelta d = _journal[start + i];
                    cells[i] = spec.Index(d.X, d.Y, d.Z);
                    blocks[i] = (byte)d.Block;
                    shapes[i] = (byte)d.Shape;
                }

                SnapshotChunkRpc(cells, blocks, shapes, (uint)(start + 1), sendParams);
                yield return null;
            }

            // Клиент должен был начать с базового мира: журнал содержит только дельты,
            // база детерминирована из seed — клиент применяет их поверх своей базы.
            SnapshotEndRpc(sendParams);
            Debug.Log("[VoxelMine] Снапшот отправлен клиенту " + cid + ": дельт=" + total + " seqHead=" + seqHead, this);
        }

        private bool ValidateActorInMine(ulong cid, Transform playerTransform)
        {
            MinePortalService svc = MinePortalService.Instance;
            if (svc == null || playerTransform == null
                || !svc.IsPositionInAnyMineVolume(playerTransform.position, 2f))
            {
                Deny(cid, "игрок не в шахте");
                return false;
            }

            return true;
        }

        private void Deny(ulong cid, string reason)
        {
            var rpcParams = new RpcParams
            {
                Send = new RpcSendParams { Target = NetworkManager.RpcTarget.Single(cid, RpcTargetUse.Temp) },
            };
            MineDenyRpc(reason ?? "", rpcParams);
        }

        private void GrantDrop(ulong cid, int itemId, int quantity)
        {
            ProjectC.Items.InventoryWorld inv = ProjectC.Items.InventoryWorld.Instance;
            if (inv == null || itemId <= 0 || quantity <= 0)
            {
                return;
            }

            ProjectC.Items.ItemType type = _catalog != null
                ? _catalog.ResolveDropItemType(itemId)
                : ProjectC.Items.ItemType.Resources;
            int granted = 0;
            for (int i = 0; i < quantity; i++)
            {
                ProjectC.Items.Dto.InventoryResultDto result = inv.AddItemDirect(cid, itemId, type);
                if (!result.IsSuccess)
                {
                    Debug.LogWarning("[VoxelMine] GrantDrop fail: itemId=" + itemId + " code=" + result.code
                        + " msg=" + result.message + " granted=" + granted + "/" + quantity, this);
                    break;
                }

                granted++;
            }

            if (granted > 0)
            {
                ProjectC.Items.Network.InventoryServer.Instance?.PushSnapshot(cid);
            }
        }

        private void PublishDeltas(List<VoxelDelta> deltas)
        {
            if (deltas == null || deltas.Count == 0)
            {
                return;
            }

            VoxelWorldSpec spec = Data.Spec;
            int[] cells = new int[deltas.Count];
            byte[] blocks = new byte[deltas.Count];
            byte[] shapes = new byte[deltas.Count];
            uint seqStart = SeqHead + 1;
            for (int i = 0; i < deltas.Count; i++)
            {
                VoxelDelta d = deltas[i];
                cells[i] = spec.Index(d.X, d.Y, d.Z);
                blocks[i] = (byte)d.Block;
                shapes[i] = (byte)d.Shape;
                MarkPersisted(d);
                _journal.Add(d);
                SeqHead++;
            }

            // Хост-применитель (свой вид) — до broadcast, клиенты получат RPC.
            if (DeltasApplied != null)
            {
                DeltasApplied(new List<VoxelDelta>(deltas));
            }

            _lastAppliedSeq = SeqHead;
            DeltasRpc(cells, blocks, shapes, seqStart);
        }

        private void ApplyPackedDeltas(int[] cells, byte[] blocks, byte[] shapes, uint seqStart, bool isSnapshot)
        {
            if (cells == null || blocks == null || cells.Length != blocks.Length || cells.Length == 0)
            {
                return;
            }

            // Дельты снапшота идут seq подряд с 1; живые — после seqHead снапшота.
            // Дедуп по seq: уже применённое не применяем повторно.
            uint lastSeqOfBatch = seqStart + (uint)cells.Length - 1;
            if (!isSnapshot && !_snapshotInProgress && lastSeqOfBatch <= _lastAppliedSeq)
            {
                return;
            }

            List<VoxelDelta> deltas = new List<VoxelDelta>(cells.Length);
            VoxelWorldSpec spec = Data != null ? Data.Spec : _config.ToSpec();
            for (int i = 0; i < cells.Length; i++)
            {
                int idx = cells[i];
                int x = idx % spec.SizeX;
                int z = (idx / spec.SizeX) % spec.SizeZ;
                int y = idx / (spec.SizeX * spec.SizeZ);
                byte rawShape = shapes != null && i < shapes.Length ? shapes[i] : (byte)VoxelShape.Full;
                VoxelShape shape = VoxelShapeRules.IsValid(rawShape) ? (VoxelShape)rawShape : VoxelShape.Full;
                deltas.Add(new VoxelDelta(x, y, z, (VoxelBlockId)blocks[i], shape));
            }

            if (isSnapshot)
            {
                if (SnapshotDeltasApplied != null)
                {
                    SnapshotDeltasApplied(deltas);
                }
            }
            else if (DeltasApplied != null)
            {
                DeltasApplied(deltas);
            }

            if (lastSeqOfBatch > _lastAppliedSeq)
            {
                _lastAppliedSeq = lastSeqOfBatch;
            }
        }

        // T-VOX21: снимок журнала для собственного вида хоста (BindHost на сервере не
        // запрашивает RPC-снапшот; вид получает загруженные/накопленные дельты локально).
        public List<VoxelDelta> GetJournalCopy()
        {
            return new List<VoxelDelta>(_journal);
        }
    }
}
