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

        private static readonly Vector2[] QuadUvs =
        {
            new Vector2(0f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f),
            new Vector2(1f, 0f),
        };

        private const float BoundaryEpsilon = 0.0001f;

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
            VoxelBox[] boxes = new VoxelBox[VoxelShapeRules.MaxBoxes];

            int x0 = chunkX * ChunkSize;
            int y0 = chunkY * ChunkSize;
            int z0 = chunkZ * ChunkSize;

            for (int y = y0; y < y0 + ChunkSize; y++)
            {
                for (int z = z0; z < z0 + ChunkSize; z++)
                {
                    for (int x = x0; x < x0 + ChunkSize; x++)
                    {
                        if (!data.IsInside(x, y, z) || !data.IsSolidForPhysics(x, y, z))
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

                        VoxelShape shape = data.GetRenderShape(x, y, z);
                        int boxCount = VoxelShapeRules.GetBoxes(shape, boxes);
                        for (int b = 0; b < boxCount; b++)
                        {
                            VoxelBox box = boxes[b];
                            for (int f = 0; f < 6; f++)
                            {
                                int nx = x + DirX[f];
                                int ny = y + DirY[f];
                                int nz = z + DirZ[f];
                                // T-VOX36: грань тонкой формы куллится только если она лежит
                                // на границе клетки и сосед — полный куб (иначе видна её геометрия).
                                if (IsBoxFaceOnBoundary(box, f) && data.IsFullCube(nx, ny, nz))
                                {
                                    continue;
                                }

                                Vector3 origin = new Vector3(x - x0, y - y0, z - z0);
                                Vector3 normal = new Vector3(DirX[f], DirY[f], DirZ[f]);
                                int baseIndex = group.Vertices.Count;
                                for (int c = 0; c < 4; c++)
                                {
                                    group.Vertices.Add(origin + BoxCorner(box, FaceCorners[f, c]));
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

        // T-VOX36: локальный меш одной формы (центр клетки = 0) для ghost-превью,
        // оверлея копки и VFX-куба; с UV граней 0..1 (контур в BreakOverlay).
        public static Mesh BuildShapeMesh(VoxelShape shape, float inflate = 0f)
        {
            VoxelBox[] boxes = new VoxelBox[VoxelShapeRules.MaxBoxes];
            int boxCount = VoxelShapeRules.GetBoxes(shape, boxes);
            List<Vector3> vertices = new List<Vector3>(boxCount * 24);
            List<Vector3> normals = new List<Vector3>(boxCount * 24);
            List<Vector2> uvs = new List<Vector2>(boxCount * 24);
            List<int> triangles = new List<int>(boxCount * 36);

            for (int b = 0; b < boxCount; b++)
            {
                VoxelBox box = boxes[b];
                float minX = box.MinX - inflate - 0.5f;
                float minY = box.MinY - inflate - 0.5f;
                float minZ = box.MinZ - inflate - 0.5f;
                float maxX = box.MaxX + inflate - 0.5f;
                float maxY = box.MaxY + inflate - 0.5f;
                float maxZ = box.MaxZ + inflate - 0.5f;

                for (int f = 0; f < 6; f++)
                {
                    Vector3 normal = new Vector3(DirX[f], DirY[f], DirZ[f]);
                    int baseIndex = vertices.Count;
                    for (int c = 0; c < 4; c++)
                    {
                        Vector3 fc = FaceCorners[f, c];
                        vertices.Add(new Vector3(
                            fc.x > 0.5f ? maxX : minX,
                            fc.y > 0.5f ? maxY : minY,
                            fc.z > 0.5f ? maxZ : minZ));
                        normals.Add(normal);
                        uvs.Add(QuadUvs[c]);
                    }

                    triangles.Add(baseIndex);
                    triangles.Add(baseIndex + 1);
                    triangles.Add(baseIndex + 2);
                    triangles.Add(baseIndex);
                    triangles.Add(baseIndex + 2);
                    triangles.Add(baseIndex + 3);
                }
            }

            Mesh mesh = new Mesh();
            mesh.name = "VoxelShape_" + shape;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 BoxCorner(VoxelBox box, Vector3 corner01)
        {
            return new Vector3(
                corner01.x > 0.5f ? box.MaxX : box.MinX,
                corner01.y > 0.5f ? box.MaxY : box.MinY,
                corner01.z > 0.5f ? box.MaxZ : box.MinZ);
        }

        private static bool IsBoxFaceOnBoundary(VoxelBox box, int face)
        {
            switch (face)
            {
                case 0: return box.MaxX >= 1f - BoundaryEpsilon;
                case 1: return box.MinX <= BoundaryEpsilon;
                case 2: return box.MaxY >= 1f - BoundaryEpsilon;
                case 3: return box.MinY <= BoundaryEpsilon;
                case 4: return box.MaxZ >= 1f - BoundaryEpsilon;
                default: return box.MinZ <= BoundaryEpsilon;
            }
        }
    }
}
