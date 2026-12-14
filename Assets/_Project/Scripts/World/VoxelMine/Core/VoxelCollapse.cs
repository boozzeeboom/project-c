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
            bool[] supported = ComputeSupported(data);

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

                        // Потолочный блок: под ним воздух (иначе он "стоит" — уже supported).
                        if (data.IsSolidForPhysics(x, y - 1, z))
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

        // Источники опоры снизу вверх: bedrock/рамка; твёрдый на поддержанном;
        // балка с креплением (твёрдый под ней поддержан ИЛИ твёрдый сосед по боку).
        private static bool[] ComputeSupported(VoxelWorldData data)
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

                        if (!data.IsSolidForPhysics(x, y, z))
                        {
                            continue;
                        }

                        VoxelBlockId block;
                        bool revealed = data.TryGetRevealedBlock(x, y, z, out block);

                        if (revealed && block == VoxelBlockId.Bedrock)
                        {
                            supported[idx] = true;
                            continue;
                        }

                        bool belowSupported = y > 0 && data.IsSolidForPhysics(x, y - 1, z)
                            && supported[spec.Index(x, y - 1, z)];

                        if (revealed && block == VoxelBlockId.SupportBeam)
                        {
                            bool attached = belowSupported
                                || IsSupportedSolidNeighbor(data, supported, x + 1, y, z)
                                || IsSupportedSolidNeighbor(data, supported, x - 1, y, z)
                                || IsSupportedSolidNeighbor(data, supported, x, y, z + 1)
                                || IsSupportedSolidNeighbor(data, supported, x, y, z - 1);
                            supported[idx] = attached;
                            continue;
                        }

                        if (belowSupported)
                        {
                            supported[idx] = true;
                        }
                    }
                }
            }

            return supported;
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

                TryEnqueue(data, supported, cx + 1, cz, y, maxSpan, x, z, qx, qz, dist, seen, stride, ref tail, d + 1);
                TryEnqueue(data, supported, cx - 1, cz, y, maxSpan, x, z, qx, qz, dist, seen, stride, ref tail, d + 1);
                TryEnqueue(data, supported, cx, cz + 1, y, maxSpan, x, z, qx, qz, dist, seen, stride, ref tail, d + 1);
                TryEnqueue(data, supported, cx, cz - 1, y, maxSpan, x, z, qx, qz, dist, seen, stride, ref tail, d + 1);
            }

            return false;
        }

        private static void TryEnqueue(
            VoxelWorldData data, bool[] supported, int x, int z, int y, int maxSpan,
            int originX, int originZ, int[] qx, int[] qz, int[] dist, bool[] seen, int stride,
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

            seen[slot] = true;
            qx[tail] = x;
            qz[tail] = z;
            dist[tail] = d;
            tail++;
        }
    }
}
