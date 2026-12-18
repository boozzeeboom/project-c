using System;
using System.Collections.Generic;

namespace ProjectC.World.VoxelMine
{
    // Устойчивость и обвалы (частичная физика разрушений, план v2 §4.1, T-VOX01).
    // Детерминированная серверная пере-оценка после каждой правки, НЕ PhysX:
    // источники опоры (bedrock / стоит на поддерживаемом / балка с креплением /
    // граница объёма) держат потолочные блоки в радиусе MaxUnsupportedSpan
    // через связанный твёрдый ряд. Неустойчивые обрушиваются в Air (дельты).
    public static class VoxelCollapse
    {
        public const int DefaultMaxUnsupportedSpan = 4;

        // Переоценить ВЕСЬ мир до стабильности; возвращает число обрушенных клеток.
        // Для объёма 64×40×64 (163k) — аллокации на вызов, вызывать после правок,
        // не на кадр. Unrevealed-камень считается твёрдым (потенциал не нужен).
        public static int Evaluate(VoxelWorldData data, int maxUnsupportedSpan, List<VoxelDelta> collapsed)
        {
            if (data == null)
            {
                return 0;
            }

            int total = 0;
            while (true)
            {
                List<VoxelCell> unstable = FindUnstable(data, maxUnsupportedSpan);
                if (unstable.Count == 0)
                {
                    break;
                }

                for (int i = 0; i < unstable.Count; i++)
                {
                    VoxelCell c = unstable[i];
                    data.SetBlock(c.X, c.Y, c.Z, VoxelBlockId.Air, collapsed);
                    total++;
                }

                // Цепная реакция: снятие нижнего ряда может уронить верхние этажи.
                if (total > data.Spec.SizeX * data.Spec.SizeY * data.Spec.SizeZ)
                {
                    break; // страховка: мир не должен зациклиться
                }
            }

            return total;
        }

        private struct VoxelCell
        {
            public int X;
            public int Y;
            public int Z;
        }

        private static List<VoxelCell> FindUnstable(VoxelWorldData data, int maxUnsupportedSpan)
        {
            VoxelWorldSpec spec = data.Spec;
            bool[] supported = ComputeSupported(data, maxUnsupportedSpan);

            List<VoxelCell> unstable = new List<VoxelCell>();
            for (int y = spec.FrameThickness; y <= spec.PlayableMaxY; y++)
            {
                for (int z = spec.FrameThickness; z < spec.SizeZ - spec.FrameThickness; z++)
                {
                    for (int x = spec.FrameThickness; x < spec.SizeX - spec.FrameThickness; x++)
                    {
                        if (!data.IsSolidForPhysics(x, y, z) || supported[spec.Index(x, y, z)])
                        {
                            continue;
                        }

                        // Блок реально опирается на нижнюю грань только если его форма доходит
                        // до низа клетки (TouchesBottom), а нижняя — до верха (SupportsAbove).
                        // Горизонтальная балка по центру/плита этого не дают (T-VOX36).
                        if (VoxelShapeRules.TouchesBottom(data.GetRenderShape(x, y, z))
                            && data.IsSolidForPhysics(x, y - 1, z)
                            && VoxelShapeRules.SupportsAbove(data.GetRenderShape(x, y - 1, z)))
                        {
                            continue;
                        }

                        if (!HasSupportWithinSpan(data, supported, x, y, z, maxUnsupportedSpan))
                        {
                            unstable.Add(new VoxelCell { X = x, Y = y, Z = z });
                        }
                    }
                }
            }

            return unstable;
        }

        // Источники опоры: bedrock/рамка; твёрдый на поддержанном снизу;
        // SupportBeam — по форме (T-VOX36): стойка держится снизу/сверху, горизонтальная
        // балка — за конец по своей оси, плита — снизу или за бок, уголок — по своим плечам.
        // Фиксированная точка: цепочки балок и блоки над ними сходятся независимо от порядка обхода.
        private static bool[] ComputeSupported(VoxelWorldData data, int maxUnsupportedSpan)
        {
            VoxelWorldSpec spec = data.Spec;
            bool[] supported = new bool[spec.SizeX * spec.SizeY * spec.SizeZ];

            for (int y = 0; y < spec.SizeY; y++)
            {
                for (int z = 0; z < spec.SizeZ; z++)
                {
                    for (int x = 0; x < spec.SizeX; x++)
                    {
                        int idx = spec.Index(x, y, z);
                        if (spec.IsFrame(x, y, z))
                        {
                            supported[idx] = true;
                            continue;
                        }

                        VoxelBlockId block;
                        VoxelShape shape;
                        if (data.TryGetRevealedState(x, y, z, out block, out shape) && block == VoxelBlockId.Bedrock)
                        {
                            supported[idx] = true;
                        }
                    }
                }
            }

            int maxPasses = spec.SizeX + spec.SizeY + spec.SizeZ + 2;
            bool changed = true;
            for (int pass = 0; pass < maxPasses && changed; pass++)
            {
                changed = false;
                for (int y = 0; y < spec.SizeY; y++)
                {
                    for (int z = 0; z < spec.SizeZ; z++)
                    {
                        for (int x = 0; x < spec.SizeX; x++)
                        {
                            int idx = spec.Index(x, y, z);
                            if (supported[idx] || !data.IsSolidForPhysics(x, y, z))
                            {
                                continue;
                            }

                            VoxelBlockId block;
                            VoxelShape shape;
                            bool revealed = data.TryGetRevealedState(x, y, z, out block, out shape);

                            bool grounded;
                            if (revealed && block == VoxelBlockId.SupportBeam)
                            {
                                grounded = IsSupportBeamAttached(data, supported, x, y, z, shape, maxUnsupportedSpan);
                            }
                            else
                            {
                                grounded = HasSupportedBelow(data, supported, x, y, z);
                            }

                            if (grounded)
                            {
                                supported[idx] = true;
                                changed = true;
                            }
                        }
                    }
                }
            }

            return supported;
        }

        private static bool HasSupportedBelow(VoxelWorldData data, bool[] supported, int x, int y, int z)
        {
            if (y <= 0)
            {
                return false;
            }

            int by = y - 1;
            if (!data.IsSolidForPhysics(x, by, z) || !supported[data.Spec.Index(x, by, z)])
            {
                return false;
            }

            return VoxelShapeRules.SupportsAbove(data.GetRenderShape(x, by, z));
        }

        private static bool HasSupportedAbove(
            VoxelWorldData data, bool[] supported, int x, int y, int z, int maxUnsupportedSpan)
        {
            int ay = y + 1;
            if (ay >= data.Spec.SizeY)
            {
                return false;
            }

            if (!data.IsSolidForPhysics(x, ay, z))
            {
                return false;
            }

            if (!VoxelShapeRules.TouchesBottom(data.GetRenderShape(x, ay, z)))
            {
                return false;
            }

            // Верх может держаться вертикально (уже в supported) или боковым пролётом.
            // Проверка независима от самой стойки — иначе пара «стойка + блок над ней»
            // в воздухе поддерживала бы себя по кругу.
            if (supported[data.Spec.Index(x, ay, z)])
            {
                return true;
            }

            return HasSupportWithinSpan(data, supported, x, ay, z, maxUnsupportedSpan);
        }

        private static bool IsSupportBeamAttached(
            VoxelWorldData data, bool[] supported, int x, int y, int z, VoxelShape shape, int maxUnsupportedSpan)
        {
            switch (shape)
            {
                case VoxelShape.BeamX:
                    return IsSupportedShapeNeighbor(data, supported, x - 1, y, z, VoxelShape.BeamX)
                        || IsSupportedShapeNeighbor(data, supported, x + 1, y, z, VoxelShape.BeamX);
                case VoxelShape.BeamZ:
                    return IsSupportedShapeNeighbor(data, supported, x, y, z - 1, VoxelShape.BeamZ)
                        || IsSupportedShapeNeighbor(data, supported, x, y, z + 1, VoxelShape.BeamZ);
                case VoxelShape.BeamY:
                    return HasSupportedBelow(data, supported, x, y, z)
                        || HasSupportedAbove(data, supported, x, y, z, maxUnsupportedSpan);
                case VoxelShape.Slab:
                    return HasSupportedBelow(data, supported, x, y, z)
                        || IsSupportedShapeNeighbor(data, supported, x - 1, y, z, VoxelShape.Slab)
                        || IsSupportedShapeNeighbor(data, supported, x + 1, y, z, VoxelShape.Slab)
                        || IsSupportedShapeNeighbor(data, supported, x, y, z - 1, VoxelShape.Slab)
                        || IsSupportedShapeNeighbor(data, supported, x, y, z + 1, VoxelShape.Slab);
                case VoxelShape.Corner:
                    return HasSupportedBelow(data, supported, x, y, z)
                        || HasSupportedAbove(data, supported, x, y, z, maxUnsupportedSpan)
                        || IsSupportedShapeNeighbor(data, supported, x - 1, y, z, VoxelShape.Corner, VoxelShape.BeamX)
                        || IsSupportedShapeNeighbor(data, supported, x + 1, y, z, VoxelShape.Corner, VoxelShape.BeamX);
                default:
                    return HasSupportedBelow(data, supported, x, y, z)
                        || IsSupportedSolidNeighbor(data, supported, x + 1, y, z)
                        || IsSupportedSolidNeighbor(data, supported, x - 1, y, z)
                        || IsSupportedSolidNeighbor(data, supported, x, y, z + 1)
                        || IsSupportedSolidNeighbor(data, supported, x, y, z - 1);
            }
        }

        private static bool IsSupportedShapeNeighbor(
            VoxelWorldData data, bool[] supported, int x, int y, int z,
            VoxelShape match1, VoxelShape match2 = VoxelShape.Full)
        {
            if (!data.Spec.IsInside(x, y, z) || !data.IsSolidForPhysics(x, y, z))
            {
                return false;
            }

            if (!supported[data.Spec.Index(x, y, z)])
            {
                return false;
            }

            VoxelShape neighborShape = data.GetRenderShape(x, y, z);
            return neighborShape == VoxelShape.Full || neighborShape == match1 || neighborShape == match2;
        }

        private static bool IsSupportedSolidNeighbor(VoxelWorldData data, bool[] supported, int x, int y, int z)
        {
            return data.IsSolidForPhysics(x, y, z)
                && data.Spec.IsInside(x, y, z)
                && supported[data.Spec.Index(x, y, z)];
        }

        // BFS по твёрдому слою того же Y от клетки: достижим ли источник опоры
        // не дальше maxSpan шагов (через связанные твёрдые клетки).
        private static bool HasSupportWithinSpan(
            VoxelWorldData data, bool[] supported, int x, int y, int z, int maxSpan)
        {
            if (maxSpan <= 0)
            {
                return false;
            }

            VoxelWorldSpec spec = data.Spec;
            // Маленькая очередь по кольцу; объём ограничен span² — без аллокаций на клетку.
            int[] qx = new int[(maxSpan * 2 + 1) * (maxSpan * 2 + 1)];
            int[] qz = new int[qx.Length];
            bool[] seen = new bool[(maxSpan * 2 + 1) * (maxSpan * 2 + 1)];
            int stride = maxSpan * 2 + 1;
            int head = 0;
            int tail = 0;
            int[] dist = new int[qx.Length];

            qx[tail] = x;
            qz[tail] = z;
            seen[maxSpan * stride + maxSpan] = true; // центр (самая клетка)
            dist[tail] = 0;
            tail++;

            while (head < tail)
            {
                int cx = qx[head];
                int cz = qz[head];
                int d = dist[head];
                head++;

                if (d > 0 && supported[spec.Index(cx, y, cz)])
                {
                    return true;
                }

                if (d >= maxSpan)
                {
                    continue;
                }

                VoxelShape fromShape = data.GetRenderShape(cx, y, cz);
                TryEnqueue(data, supported, cx + 1, cz, y, maxSpan, x, z, fromShape, 1, 0, qx, qz, dist, seen, stride, ref tail, d + 1);
                TryEnqueue(data, supported, cx - 1, cz, y, maxSpan, x, z, fromShape, -1, 0, qx, qz, dist, seen, stride, ref tail, d + 1);
                TryEnqueue(data, supported, cx, cz + 1, y, maxSpan, x, z, fromShape, 0, 1, qx, qz, dist, seen, stride, ref tail, d + 1);
                TryEnqueue(data, supported, cx, cz - 1, y, maxSpan, x, z, fromShape, 0, -1, qx, qz, dist, seen, stride, ref tail, d + 1);
            }

            return false;
        }

        private static void TryEnqueue(
            VoxelWorldData data, bool[] supported, int x, int z, int y, int maxSpan,
            int originX, int originZ, VoxelShape fromShape, int stepDx, int stepDz,
            int[] qx, int[] qz, int[] dist, bool[] seen, int stride,
            ref int tail, int d)
        {
            int lx = x - originX + maxSpan;
            int lz = z - originZ + maxSpan;
            if (lx < 0 || lz < 0 || lx >= stride || lz >= stride)
            {
                return;
            }

            int slot = lz * stride + lx;
            if (seen[slot] || tail >= qx.Length)
            {
                return;
            }

            if (!data.IsSolidForPhysics(x, y, z))
            {
                return;
            }

            // T-VOX36: по тонким формам опора идёт только вдоль их оси (плита — по X/Z).
            if (!VoxelShapeRules.CanCarryHorizontally(fromShape, stepDx, stepDz)
                || !VoxelShapeRules.CanCarryHorizontally(data.GetRenderShape(x, y, z), stepDx, stepDz))
            {
                return;
            }

            seen[slot] = true;
            qx[tail] = x;
            qz[tail] = z;
            dist[tail] = d;
            tail++;
        }
    }
}
