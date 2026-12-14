using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.VoxelMine
{
    // Naive surface meshing чанка (T-VOX03, план v2 §5): грань рисуется только
    // к воздуху/вне объёма. Один Mesh на чанк, подмеши по типам блоков
    // (материалы ставит VoxelMineWorldView). Атлас текстур и AO — позже (T-VOX30):
    // v1 различает блоки цветом + emissive у редких руд.
    // Координаты вершин — локальные чанка (0..16), GO чанка стоит в начале чанка.
    public static class VoxelMesher
    {
        public const int ChunkSize = 16;

        // Направления граней: (nx,ny,nz).
        private static readonly int[] DirX = { 1, -1, 0, 0, 0, 0 };
        private static readonly int[] DirY = { 0, 0, 1, -1, 0, 0 };
        private static readonly int[] DirZ = { 0, 0, 0, 0, 1, -1 };

        // Углы граней (4 вершины, обход против часовой снаружи; проверено крестом).
        private static readonly Vector3[,] FaceCorners =
        {
            // +X
            { new Vector3(1,0,0), new Vector3(1,1,0), new Vector3(1,1,1), new Vector3(1,0,1) },
            // -X
            { new Vector3(0,0,1), new Vector3(0,1,1), new Vector3(0,1,0), new Vector3(0,0,0) },
            // +Y
            { new Vector3(0,1,0), new Vector3(0,1,1), new Vector3(1,1,1), new Vector3(1,1,0) },
            // -Y
            { new Vector3(0,0,1), new Vector3(0,0,0), new Vector3(1,0,0), new Vector3(1,0,1) },
            // +Z
            { new Vector3(0,0,1), new Vector3(1,0,1), new Vector3(1,1,1), new Vector3(0,1,1) },
            // -Z
            { new Vector3(1,0,0), new Vector3(0,0,0), new Vector3(0,1,0), new Vector3(1,1,0) },
        };

        private sealed class FaceGroup
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<int> Triangles = new List<int>();
        }

        // Строит меш чанка; blockTypesOut получает порядок подмешей (для материалов).
        public static Mesh BuildChunkMesh(VoxelWorldData data, int chunkX, int chunkY, int chunkZ, out VoxelBlockId[] blockTypesOut)
        {
            Dictionary<VoxelBlockId, FaceGroup> groups = new Dictionary<VoxelBlockId, FaceGroup>();
            List<VoxelBlockId> order = new List<VoxelBlockId>();

            int x0 = chunkX * ChunkSize;
            int y0 = chunkY * ChunkSize;
            int z0 = chunkZ * ChunkSize;

            for (int y = y0; y < y0 + ChunkSize; y++)
            {
                for (int z = z0; z < z0 + ChunkSize; z++)
                {
                    for (int x = x0; x < x0 + ChunkSize; x++)
                    {
                        if (!data.IsSolidForPhysics(x, y, z))
                        {
                            continue;
                        }

                        VoxelBlockId block = data.GetRenderBlock(x, y, z);
                        if (block == VoxelBlockId.Air)
                        {
                            continue;
                        }

                        FaceGroup group;
                        if (!groups.TryGetValue(block, out group))
                        {
                            group = new FaceGroup();
                            groups[block] = group;
                            order.Add(block);
                        }

                        for (int f = 0; f < 6; f++)
                        {
                            int nx = x + DirX[f];
                            int ny = y + DirY[f];
                            int nz = z + DirZ[f];
                            if (data.IsSolidForPhysics(nx, ny, nz))
                            {
                                continue;
                            }

                            Vector3 origin = new Vector3(x - x0, y - y0, z - z0);
                            Vector3 normal = new Vector3(DirX[f], DirY[f], DirZ[f]);
                            int baseIndex = group.Vertices.Count;
                            for (int c = 0; c < 4; c++)
                            {
                                group.Vertices.Add(origin + FaceCorners[f, c]);
                                group.Normals.Add(normal);
                            }

                            group.Triangles.Add(baseIndex);
                            group.Triangles.Add(baseIndex + 1);
                            group.Triangles.Add(baseIndex + 2);
                            group.Triangles.Add(baseIndex);
                            group.Triangles.Add(baseIndex + 2);
                            group.Triangles.Add(baseIndex + 3);
                        }
                    }
                }
            }

            Mesh mesh = new Mesh();
            mesh.name = "VoxelChunk_" + chunkX + "_" + chunkY + "_" + chunkZ;
            blockTypesOut = order.ToArray();
            if (order.Count == 0)
            {
                return mesh;
            }

            mesh.subMeshCount = order.Count;

            // Подмеши делят общий вершинный буфер: индексы каждой группы сдвигаем
            // на суммарное число вершин предыдущих групп.
            List<Vector3> allVertices = new List<Vector3>();
            List<Vector3> allNormals = new List<Vector3>();
            List<List<int>> allTriangles = new List<List<int>>();
            for (int i = 0; i < order.Count; i++)
            {
                FaceGroup group = groups[order[i]];
                int offset = allVertices.Count;
                allVertices.AddRange(group.Vertices);
                allNormals.AddRange(group.Normals);

                List<int> shifted = new List<int>(group.Triangles.Count);
                for (int t = 0; t < group.Triangles.Count; t++)
                {
                    shifted.Add(group.Triangles[t] + offset);
                }

                allTriangles.Add(shifted);
            }

            mesh.SetVertices(allVertices);
            mesh.SetNormals(allNormals);
            for (int i = 0; i < allTriangles.Count; i++)
            {
                mesh.SetTriangles(allTriangles[i], i);
            }

            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
