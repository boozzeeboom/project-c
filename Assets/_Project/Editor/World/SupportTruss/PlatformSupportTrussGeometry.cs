using System;
using System.Collections.Generic;
using ProjectC.World.Generation;
using UnityEngine;

namespace ProjectC.EditorTools
{
    public static partial class PlatformSupportTrussBuilder
    {
        private const float UvScale = 0.22f;

        private static Mesh BuildTowerMesh(PlatformSupportTruss target, TowerPlan tower, out int vertices)
        {
            var mesh = new TrussMeshBuilder();
            Transform root = target.transform;

            Vector3 originWorld = new Vector3(tower.center.x, tower.footingBottom, tower.center.z);
            Vector3 originLocal = root.InverseTransformPoint(originWorld);
            Vector3 L(Vector3 world) => root.InverseTransformPoint(world) - originLocal;

            float shaftHeight = tower.shaftTop - tower.shaftBottom;
            int levels = tower.levels;
            float topHalf = tower.topHalf;
            float baseHalf = tower.baseHalf;

            // --- Фундамент -------------------------------------------------------
            float footingBottom = tower.footingBottom;
            float footingTop = tower.footingTop;
            float footingSize = baseHalf * 2f * target.FootingOversize;
            float footingHeight = footingTop - footingBottom;

            mesh.AddBox(L(new Vector3(tower.center.x, (footingBottom + footingTop) * 0.5f, tower.center.z)),
                        Quaternion.identity,
                        new Vector3(footingSize, footingHeight, footingSize),
                        TrussMeshBuilder.SubFooting, UvScale);

            mesh.AddBox(L(new Vector3(tower.center.x, footingTop - 2.5f, tower.center.z)),
                        Quaternion.identity,
                        new Vector3(footingSize * 1.08f, 5f, footingSize * 1.08f),
                        TrussMeshBuilder.SubFooting, UvScale);

            // Анкерные тумбы по углам фундамента.
            for (int i = 0; i < 4; i++)
            {
                Vector3 c = CornerWorld(tower, i, baseHalf * target.FootingOversize * 0.82f, footingTop + 1.8f);
                mesh.AddBox(L(c), Quaternion.identity, new Vector3(3.6f, 4.2f, 3.6f),
                            TrussMeshBuilder.SubStructure, UvScale);
            }

            // --- Ярусы фермы -----------------------------------------------------
            for (int level = 0; level < levels; level++)
            {
                float u0 = level / (float)levels;
                float u1 = (level + 1) / (float)levels;
                float y0 = tower.shaftBottom + shaftHeight * u0;
                float y1 = tower.shaftBottom + shaftHeight * u1;
                float half0 = Mathf.Lerp(baseHalf, topHalf, u0);
                float half1 = Mathf.Lerp(baseHalf, topHalf, u1);

                // Пояса: 4 наклонные стойки на ярус.
                for (int i = 0; i < 4; i++)
                {
                    Vector3 a = CornerWorld(tower, i, half0, y0);
                    Vector3 b = CornerWorld(tower, i, half1, y1);
                    mesh.AddBeam(L(a), L(b), target.ChordSize, target.ChordSize,
                                 TrussMeshBuilder.SubStructure, UvScale);
                }

                // Опорный пояс яруса.
                for (int i = 0; i < 4; i++)
                {
                    Vector3 a = CornerWorld(tower, i, half1, y1);
                    Vector3 b = CornerWorld(tower, (i + 1) % 4, half1, y1);
                    mesh.AddBeam(L(a), L(b), target.BeltSize, target.BeltSize,
                                 TrussMeshBuilder.SubStructure, UvScale);
                }

                // Раскосы X по четырём граням.
                for (int i = 0; i < 4; i++)
                {
                    int j = (i + 1) % 4;
                    Vector3 a0 = CornerWorld(tower, i, half0, y0);
                    Vector3 b0 = CornerWorld(tower, j, half0, y0);
                    Vector3 a1 = CornerWorld(tower, i, half1, y1);
                    Vector3 b1 = CornerWorld(tower, j, half1, y1);
                    mesh.AddBeam(L(a0), L(b1), target.BraceSize, target.BraceSize,
                                 TrussMeshBuilder.SubBrace, UvScale);
                    mesh.AddBeam(L(b0), L(a1), target.BraceSize, target.BraceSize,
                                 TrussMeshBuilder.SubBrace, UvScale);
                }

                // Промежуточные стойки на широких гранях — через ярус.
                if (topHalf * 2f >= 22f && (level & 1) == 0)
                {
                    float mid = (half0 + half1) * 0.5f;
                    for (int i = 0; i < 4; i++)
                    {
                        int j = (i + 1) % 4;
                        Vector3 a = CornerWorld(tower, i, mid, y0) + (CornerWorld(tower, j, mid, y0) - CornerWorld(tower, i, mid, y0)) * 0.5f;
                        Vector3 b = CornerWorld(tower, i, mid, y1) + (CornerWorld(tower, j, mid, y1) - CornerWorld(tower, i, mid, y1)) * 0.5f;
                        mesh.AddBeam(L(a), L(b), target.BraceSize * 0.85f, target.BraceSize * 0.85f,
                                     TrussMeshBuilder.SubBrace, UvScale);
                    }
                }
            }

            // Нижний и верхний обвязочные пояса.
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = CornerWorld(tower, i, baseHalf, tower.shaftBottom + 1.2f);
                Vector3 b = CornerWorld(tower, (i + 1) % 4, baseHalf, tower.shaftBottom + 1.2f);
                mesh.AddBeam(L(a), L(b), target.BeltSize * 1.15f, target.BeltSize * 1.15f,
                             TrussMeshBuilder.SubStructure, UvScale);
            }

            // --- Ремонты и «вековые» усиления ------------------------------------
            var rng = new System.Random(tower.seed);
            int patchCount = Mathf.Min(5, 2 + rng.Next(0, 3));
            for (int p = 0; p < patchCount; p++)
            {
                int level = rng.Next(1, Mathf.Max(2, levels - 1));
                float u = (level + 0.72f) / levels;
                float y = tower.shaftBottom + shaftHeight * u - 2.2f;
                float half = Mathf.Lerp(baseHalf, topHalf, u);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 a = CornerWorld(tower, i, half + 0.6f, y);
                    Vector3 b = CornerWorld(tower, (i + 1) % 4, half + 0.6f, y);
                    mesh.AddBeam(L(a), L(b), target.BeltSize * 0.8f, target.BeltSize * 0.8f,
                                 TrussMeshBuilder.SubBrace, UvScale);
                }
            }

            int repairCount = Mathf.Min(6, 2 + rng.Next(0, 4));
            for (int p = 0; p < repairCount; p++)
            {
                int level = rng.Next(1, Mathf.Max(2, levels - 1));
                int face = rng.Next(0, 4);
                float u0 = (level + 0.15f) / levels;
                float u1 = (level + 0.55f) / levels;
                float y0 = tower.shaftBottom + shaftHeight * u0;
                float y1 = tower.shaftBottom + shaftHeight * u1;
                Vector3 a = CornerWorld(tower, face, Mathf.Lerp(baseHalf, topHalf, u0), y0);
                Vector3 b = CornerWorld(tower, (face + 1) % 4, Mathf.Lerp(baseHalf, topHalf, u1), y1);
                mesh.AddBeam(L(a), L(b), target.BraceSize * 0.8f, target.BraceSize * 0.8f,
                             TrussMeshBuilder.SubBrace, UvScale);
            }

            // --- Капитель ---------------------------------------------------------
            float capHalf = topHalf + target.CapitalSpread;
            float capThickness = 1.8f;
            mesh.AddBox(new Vector3(0f, tower.deckBottom - capThickness * 0.5f - originWorld.y, 0f),
                        Quaternion.identity,
                        new Vector3(capHalf * 2f, capThickness, capHalf * 2f),
                        TrussMeshBuilder.SubStructure, UvScale);

            float capitalBaseY = tower.shaftTop;
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = CornerWorld(tower, i, topHalf, capitalBaseY);
                Vector3 b = CornerWorld(tower, i, capHalf - 0.5f, tower.deckBottom - 2.6f);
                mesh.AddBeam(L(a), L(b), target.ChordSize * 0.75f, target.ChordSize * 0.75f,
                             TrussMeshBuilder.SubBrace, UvScale);
            }

            // Рамка капители под плитой.
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = CornerWorld(tower, i, capHalf - 0.9f, tower.deckBottom - 4.2f);
                Vector3 b = CornerWorld(tower, (i + 1) % 4, capHalf - 0.9f, tower.deckBottom - 4.2f);
                mesh.AddBeam(L(a), L(b), target.BeltSize * 1.2f, target.BeltSize * 1.2f,
                             TrussMeshBuilder.SubStructure, UvScale);
            }

            // --- Контрфорсы у фундамента -------------------------------------------
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = CornerWorld(tower, i, baseHalf, tower.shaftBottom + shaftHeight * 0.16f);
                Vector3 b = CornerWorld(tower, i, baseHalf * target.FootingOversize * 0.75f, footingTop + 3.2f);
                mesh.AddBeam(L(a), L(b), target.BraceSize, target.BraceSize,
                             TrussMeshBuilder.SubBrace, UvScale);
            }

            vertices = mesh.VertexCount;
            return mesh.BuildMesh("Tower");
        }

        private static Mesh BuildTiesMesh(PlatformSupportTruss target, List<TiePlan> ties, out int vertices)
        {
            var mesh = new TrussMeshBuilder();
            Transform root = target.transform;
            Vector3 L(Vector3 world) => root.InverseTransformPoint(world);

            for (int i = 0; i < ties.Count; i++)
            {
                TiePlan tie = ties[i];
                float span = Vector3.Distance(tie.aPoint, tie.bPoint);
                float depth = Mathf.Clamp(span * 0.16f, 7f, 13f);
                float halfDepth = depth * 0.5f;

                Vector3 aTop = tie.aPoint + Vector3.up * halfDepth;
                Vector3 aBottom = tie.aPoint - Vector3.up * halfDepth;
                Vector3 bTop = tie.bPoint + Vector3.up * halfDepth;
                Vector3 bBottom = tie.bPoint - Vector3.up * halfDepth;

                const float chord = 1.5f;
                mesh.AddBeam(L(aTop), L(bTop), chord, chord, TrussMeshBuilder.SubStructure, UvScale);
                mesh.AddBeam(L(aBottom), L(bBottom), chord, chord, TrussMeshBuilder.SubStructure, UvScale);

                int posts = Mathf.Max(1, Mathf.CeilToInt(span / 12f));
                for (int k = 0; k <= posts; k++)
                {
                    float t = k / (float)posts;
                    Vector3 top = Vector3.Lerp(aTop, bTop, t);
                    Vector3 bottom = Vector3.Lerp(aBottom, bBottom, t);
                    mesh.AddBeam(L(top), L(bottom), 0.9f, 0.9f, TrussMeshBuilder.SubStructure, UvScale);
                }

                for (int k = 0; k < posts; k++)
                {
                    float t0 = k / (float)posts;
                    float t1 = (k + 1) / (float)posts;
                    Vector3 bottom0 = Vector3.Lerp(aBottom, bBottom, t0);
                    Vector3 top1 = Vector3.Lerp(aTop, bTop, t1);
                    Vector3 top0 = Vector3.Lerp(aTop, bTop, t0);
                    Vector3 bottom1 = Vector3.Lerp(aBottom, bBottom, t1);
                    mesh.AddBeam(L(bottom0), L(top1), 0.7f, 0.7f, TrussMeshBuilder.SubBrace, UvScale);
                    mesh.AddBeam(L(top0), L(bottom1), 0.7f, 0.7f, TrussMeshBuilder.SubBrace, UvScale);
                }
            }

            vertices = mesh.VertexCount;
            return mesh.BuildMesh("Ties");
        }

        private static Mesh BuildArchesMesh(PlatformSupportTruss target, List<ArchPlan> arches, out int vertices)
        {
            var mesh = new TrussMeshBuilder();
            Transform root = target.transform;
            Vector3 L(Vector3 world) => root.InverseTransformPoint(world);

            for (int i = 0; i < arches.Count; i++)
            {
                ArchPlan arch = arches[i];
                Vector3 a = arch.aPoint;
                Vector3 b = arch.bPoint;
                float rise = arch.rise;

                mesh.AddBeam(L(a), L(b), 1.7f, 1.7f, TrussMeshBuilder.SubStructure, UvScale);

                int segments = Mathf.Clamp(Mathf.CeilToInt(arch.span / 8f), 8, 22);
                Vector3 previous = a;
                for (int k = 1; k <= segments; k++)
                {
                    float t = k / (float)segments;
                    Vector3 point = Vector3.Lerp(a, b, t) - Vector3.up * (4f * rise * t * (1f - t));
                    mesh.AddBeam(L(previous), L(point), 1.6f, 1.6f, TrussMeshBuilder.SubStructure, UvScale);
                    previous = point;
                }

                for (int k = 2; k < segments; k += 2)
                {
                    float t = k / (float)segments;
                    Vector3 top = Vector3.Lerp(a, b, t);
                    Vector3 curve = top - Vector3.up * (4f * rise * t * (1f - t));
                    mesh.AddBeam(L(curve), L(top), 0.65f, 0.65f, TrussMeshBuilder.SubBrace, UvScale);
                }

                Vector3 keystone = Vector3.Lerp(a, b, 0.5f) - Vector3.up * rise;
                mesh.AddBox(L(keystone), Quaternion.identity, new Vector3(3.4f, 2.6f, 3.4f),
                            TrussMeshBuilder.SubStructure, UvScale);
            }

            vertices = mesh.VertexCount;
            return mesh.BuildMesh("Arches");
        }

        private static Mesh BuildDiagonalsMesh(PlatformSupportTruss target, List<DiagonalPlan> diagonals,
                                               out int vertices)
        {
            var mesh = new TrussMeshBuilder();
            Transform root = target.transform;
            Vector3 L(Vector3 world) => root.InverseTransformPoint(world);

            for (int i = 0; i < diagonals.Count; i++)
            {
                DiagonalPlan diagonal = diagonals[i];
                mesh.AddBeam(L(diagonal.aLow), L(diagonal.bHigh), 2.2f, 2.2f,
                             TrussMeshBuilder.SubStructure, UvScale);
                mesh.AddBeam(L(diagonal.bLow), L(diagonal.aHigh), 2.2f, 2.2f,
                             TrussMeshBuilder.SubStructure, UvScale);

                Vector3 node = (diagonal.aLow + diagonal.bHigh + diagonal.bLow + diagonal.aHigh) * 0.25f;
                mesh.AddBox(L(node), Quaternion.identity, new Vector3(3.6f, 3.6f, 3.6f),
                            TrussMeshBuilder.SubStructure, UvScale);
            }

            vertices = mesh.VertexCount;
            return mesh.BuildMesh("Diagonals");
        }

        private static Vector3 CornerWorld(TowerPlan tower, int index, float half, float y)
        {
            float sx = (index == 0 || index == 3) ? 1f : -1f;
            float sz = (index <= 1) ? 1f : -1f;
            return new Vector3(tower.center.x + sx * half, y, tower.center.z + sz * half);
        }
    }
}
