using UnityEngine;

namespace ProjectC.World.VoxelMine
{
    // Один чанк 16³: MeshFilter + MeshRenderer + MeshCollider (T-VOX03).
    // Collider строится из того же меша (convex=false): коллайдер = видимая геометрия.
    // Перестройка — только вместе с мешем; дебаунс держит VoxelMineWorldView.
    [RequireComponent(typeof(MeshFilter))]
    [RequireComponent(typeof(MeshRenderer))]
    [RequireComponent(typeof(MeshCollider))]
    public sealed class VoxelChunkView : MonoBehaviour
    {
        public int ChunkX { get; private set; }
        public int ChunkY { get; private set; }
        public int ChunkZ { get; private set; }

        private MeshFilter _filter;
        private MeshRenderer _renderer;
        private MeshCollider _collider;

        public void Init(int chunkX, int chunkY, int chunkZ)
        {
            ChunkX = chunkX;
            ChunkY = chunkY;
            ChunkZ = chunkZ;
            name = "Chunk_" + chunkX + "_" + chunkY + "_" + chunkZ;
        }

        public void Rebuild(VoxelWorldData data, System.Func<VoxelBlockId, Material> materialFor)
        {
            if (_filter == null)
            {
                _filter = GetComponent<MeshFilter>();
                _renderer = GetComponent<MeshRenderer>();
                _collider = GetComponent<MeshCollider>();
            }

            VoxelBlockId[] types;
            Mesh mesh = VoxelMesher.BuildChunkMesh(data, ChunkX, ChunkY, ChunkZ, out types);

            Mesh old = _filter.sharedMesh;
            _filter.sharedMesh = mesh;
            _collider.sharedMesh = mesh;
            _collider.convex = false;

            // Материалы в порядке подмешей из мешера.
            Material[] mats = new Material[types.Length];
            for (int i = 0; i < types.Length; i++)
            {
                mats[i] = materialFor(types[i]);
            }

            _renderer.sharedMaterials = mats;
            _renderer.enabled = types.Length > 0;

            if (old != null)
            {
                Destroy(old);
            }
        }
    }
}
