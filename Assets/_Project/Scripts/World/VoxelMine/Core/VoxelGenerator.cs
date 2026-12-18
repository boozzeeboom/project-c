using System;

namespace ProjectC.World.VoxelMine
{
    // Детерминированный потенциал блока (адаптивная генерация, план v2 §3, T-VOX01).
    // PotentialBlock — чистая функция от (spec.Seed, table.Version, x, y, z):
    // одинакова у всех пиров, не зависит от порядка загрузки и от того,
    // материализован ли блок. Материализация (reveal) — VoxelWorldData.
    public static class VoxelGenerator
    {
        public const int OriginCellSize = 16;
        public const int OriginStepCells = 2; // eligible-origin каждые 32 м (GT 48 м сжат под остров)

        // Ширины конуса bedrock-кармана GT по слоям над полом (y=frame+1..).
        private static readonly int[] PocketConeWidths = { 7, 12, 14, 16, 12, 7 };

        public static VoxelBlockId PotentialBlock(VoxelWorldSpec spec, VeinTable table, int x, int y, int z)
        {
            if (spec == null || !spec.IsInside(x, y, z))
            {
                return VoxelBlockId.Bedrock;
            }

            if (spec.IsFrame(x, y, z))
            {
                return VoxelBlockId.Bedrock;
            }

            // T-VOX30: камни-индикаторы жил (1–3 блока у потолка над жилой) ставятся
            // до пещер — должны быть видны даже там, где потолок «съеден» пещерой.
            if (table != null)
            {
                VoxelBlockId indicator;
                if (TryIndicatorBlock(spec, table, x, y, z, out indicator))
                {
                    return indicator;
                }
            }

            // Пещеры: нетронутая пещера остаётся камнем, пока игрок не копнёт рядом.
            if (IsCave(spec, x, y, z))
            {
                return VoxelBlockId.Air;
            }

            if (table != null)
            {
                VoxelBlockId ore;
                if (TryVeinBlock(spec, table, x, y, z, out ore))
                {
                    return ore;
                }

                if (TrySmallBlock(spec, table, x, y, z, out ore))
                {
                    return ore;
                }

                if (TryPocketBlock(spec, table, x, y, z, out ore))
                {
                    return ore;
                }
            }

            return VoxelBlockId.Stone;
        }

        // ---- Пещеры: 3D value-noise по хэш-решётке (трилинейно) ----

        public static bool IsCave(VoxelWorldSpec spec, int x, int y, int z)
        {
            int scale = Math.Max(1, spec.CaveScale);
            float n = ValueNoise3D(spec.Seed, x / (float)scale, y / (float)scale, z / (float)scale);
            return n < spec.CaveThreshold;
        }

        private static float ValueNoise3D(ulong seed, float x, float y, float z)
        {
            int x0 = FloorToInt(x);
            int y0 = FloorToInt(y);
            int z0 = FloorToInt(z);
            float fx = x - x0;
            float fy = y - y0;
            float fz = z - z0;
            float sx = Smooth(fx);
            float sy = Smooth(fy);
            float sz = Smooth(fz);
            ulong s = seed ^ 0xCAFE1234UL;

            float c000 = Lattice01(s, x0, y0, z0);
            float c100 = Lattice01(s, x0 + 1, y0, z0);
            float c010 = Lattice01(s, x0, y0 + 1, z0);
            float c110 = Lattice01(s, x0 + 1, y0 + 1, z0);
            float c001 = Lattice01(s, x0, y0, z0 + 1);
            float c101 = Lattice01(s, x0 + 1, y0, z0 + 1);
            float c011 = Lattice01(s, x0, y0 + 1, z0 + 1);
            float c111 = Lattice01(s, x0 + 1, y0 + 1, z0 + 1);

            return Trilinear(c000, c100, c010, c110, c001, c101, c011, c111, sx, sy, sz);
        }

        private static float Lattice01(ulong seed, int x, int y, int z)
        {
            return VoxelHash.Uniform01(VoxelHash.Mix(seed, x, y, z, 7919));
        }

        private static float Smooth(float t)
        {
            return t * t * (3f - 2f * t);
        }

        private static float Trilinear(
            float c000, float c100, float c010, float c110,
            float c001, float c101, float c011, float c111,
            float sx, float sy, float sz)
        {
            float x00 = c000 + (c100 - c000) * sx;
            float x10 = c010 + (c110 - c010) * sx;
            float x01 = c001 + (c101 - c001) * sx;
            float x11 = c011 + (c111 - c011) * sx;
            float y0 = x00 + (x10 - x00) * sy;
            float y1 = x01 + (x11 - x01) * sy;
            return y0 + (y1 - y0) * sz;
        }

        private static int FloorToInt(float v)
        {
            int i = (int)v;
            return v < i ? i - 1 : i;
        }

        // ---- GT-плиты: независимый ролл на определение, чистая функция ----

        private static bool TryVeinBlock(VoxelWorldSpec spec, VeinTable table, int x, int y, int z, out VoxelBlockId result)
        {
            result = VoxelBlockId.Stone;
            bool found = false;
            float bestProbability = float.MaxValue;
            int cellX = VoxelHash.FloorDiv(x, OriginCellSize);
            int cellZ = VoxelHash.FloorDiv(z, OriginCellSize);

            // Окно origin-ячеек вокруг: жила с соседнего eligible-origin может накрыть блок.
            for (int ci = cellX - OriginStepCells; ci <= cellX + OriginStepCells; ci++)
            {
                if (VoxelHash.Mod(ci, OriginStepCells) != 0)
                {
                    continue;
                }

                for (int cj = cellZ - OriginStepCells; cj <= cellZ + OriginStepCells; cj++)
                {
                    if (VoxelHash.Mod(cj, OriginStepCells) != 0)
                    {
                        continue;
                    }

                    for (int d = 0; d < table.Veins.Count; d++)
                    {
                        VeinDefinition def = table.Veins[d];
                        if (!def.Enabled)
                        {
                            continue;
                        }

                        VoxelBlockId block;
                        if (DefBlockAt(spec, table.Version, def, ci, cj, x, y, z, out block))
                        {
                            // T-VOX30: при перекрытии жил выигрывает более редкая
                            // (меньший pOrigin) — порядок определений не влияет на баланс.
                            if (!found || def.OriginProbability < bestProbability)
                            {
                                found = true;
                                bestProbability = def.OriginProbability;
                                result = block;
                            }
                        }
                    }
                }
            }

            return found;
        }

        // Параметры существующей жилы в origin-ячейке (T-VOX30: общий резолв для плиты
        // и камней-индикаторов, чтобы роллы не разъезжались).
        private struct VeinSite
        {
            public ulong OriginSeed;
            public int BaseY;
            public int Left;
            public int Top;
            public int Width;
            public int Depth;
        }

        // Один origin + одно определение: есть ли жила (ролл + baseY + footprint)?
        // Все роллы — хэши от (seed, tableVersion, defIdHash, originCell, ...).
        private static bool TryResolveVeinSite(
            VoxelWorldSpec spec, int tableVersion, VeinDefinition def,
            int originCellX, int originCellZ, out VeinSite site)
        {
            site = new VeinSite();
            ulong defHash = VoxelHash.HashString(def.DefId);
            ulong originSeed = VoxelHash.Mix(spec.Seed ^ (ulong)tableVersion, unchecked((long)defHash), originCellX, originCellZ, 0x1A2B);

            // Antigrav — Coltan-паттерн GT: ровно одна жила на мир в guaranteed-origin по хэшу сида.
            if (def.DefId == "antigrav")
            {
                ulong fh = VoxelHash.Mix(spec.Seed ^ (ulong)tableVersion, unchecked((long)VoxelHash.HashString("antigrav_unique")), 0, 0, 0);
                int cellsX = Math.Max(1, (spec.SizeX + OriginCellSize * OriginStepCells - 1) / (OriginCellSize * OriginStepCells));
                int cellsZ = Math.Max(1, (spec.SizeZ + OriginCellSize * OriginStepCells - 1) / (OriginCellSize * OriginStepCells));
                int forcedX = (int)(VoxelHash.Uniform01(fh) * cellsX) * OriginStepCells;
                int forcedZ = (int)(VoxelHash.Uniform01(VoxelHash.Mix(fh, 1, 0, 0, 0)) * cellsZ) * OriginStepCells;
                if (originCellX != forcedX || originCellZ != forcedZ)
                {
                    return false;
                }
            }
            else if (VoxelHash.Uniform01(originSeed) >= def.OriginProbability)
            {
                return false;
            }

            int minY = Clamp(def.MinY, spec.PlayableMinY, spec.PlayableMaxY);
            int maxY = Clamp(def.MaxY, minY, spec.PlayableMaxY);
            int range = Math.Max(1, maxY - minY);
            ulong yHash = VoxelHash.Mix(originSeed, 11, 22, 33, 44);
            int baseY = minY + (int)(VoxelHash.Uniform01(yHash) * range);
            baseY = Math.Min(baseY, spec.PlayableMaxY - 2);

            // Footprint: origin-ячейка + выход size по краям (GT size, рваные края хэшами углов).
            int ox = originCellX * OriginCellSize;
            int oz = originCellZ * OriginCellSize;
            ulong rectHash = VoxelHash.Mix(originSeed, 55, 66, 77, 88);
            int left = ox - (int)(VoxelHash.Uniform01(rectHash) * def.Size);
            int top = oz - (int)(VoxelHash.Uniform01(VoxelHash.Mix(rectHash, 1, 0, 0, 0)) * def.Size);
            int width = OriginCellSize + (int)(VoxelHash.Uniform01(VoxelHash.Mix(rectHash, 2, 0, 0, 0)) * def.Size);
            int depth = OriginCellSize + (int)(VoxelHash.Uniform01(VoxelHash.Mix(rectHash, 3, 0, 0, 0)) * def.Size);

            site.OriginSeed = originSeed;
            site.BaseY = baseY;
            site.Left = left;
            site.Top = top;
            site.Width = width;
            site.Depth = depth;
            return true;
        }

        // Один origin + одно определение: есть жила? Блок попал в плиту?
        public static bool DefBlockAt(
            VoxelWorldSpec spec, int tableVersion, VeinDefinition def,
            int originCellX, int originCellZ, int x, int y, int z,
            out VoxelBlockId result)
        {
            result = VoxelBlockId.Stone;
            VeinSite site;
            if (!TryResolveVeinSite(spec, tableVersion, def, originCellX, originCellZ, out site))
            {
                return false;
            }

            ulong originSeed = site.OriginSeed;
            int baseY = site.BaseY;
            int left = site.Left;
            int top = site.Top;
            int width = site.Width;
            int depth = site.Depth;
            if (x < left || x >= left + width || z < top || z >= top + depth)
            {
                return false;
            }

            // Слой: Bottom=baseY, Top=baseY+2, Between — случайный слой плиты (GT: +2..+3 из 7).
            int betweenLayer = (int)(VoxelHash.Uniform01(VoxelHash.Mix(originSeed, 99, 0, 0, 0)) * 3f);
            int spreadLayer = baseY - 1 + (int)(VoxelHash.Uniform01(VoxelHash.Mix(originSeed, 77, 0, 0, 0)) * 5f);

            VoxelBlockId layerBlock;
            float layerDensity;
            if (y == baseY + betweenLayer)
            {
                layerBlock = def.Between;
                layerDensity = def.Density;
            }
            else if (y == baseY)
            {
                layerBlock = def.Bottom;
                layerDensity = def.Density * 0.85f;
            }
            else if (y == baseY + 2)
            {
                layerBlock = def.Top;
                layerDensity = def.Density * 0.85f;
            }
            else if (y == spreadLayer && def.Spread != VoxelBlockId.Stone)
            {
                layerBlock = def.Spread;
                layerDensity = def.Density * def.SpreadFactor;
            }
            else
            {
                return false;
            }

            if (layerBlock == VoxelBlockId.Stone || layerBlock == VoxelBlockId.Air)
            {
                return false;
            }

            // Плотность по колонке: в центре плотнее, к краям реже (GT d = dist/density).
            float edgeDx = Math.Min(x - left, left + width - 1 - x);
            float edgeDz = Math.Min(z - top, top + depth - 1 - z);
            float edge = Math.Min(edgeDx, edgeDz);
            float edgeFactor = Clamp01(0.35f + edge * 0.12f);
            float chance = Clamp01(layerDensity * edgeFactor * 1.6f);

            ulong blockHash = VoxelHash.Mix(originSeed, x, y, z, 4242);
            if (VoxelHash.Uniform01(blockHash) >= chance)
            {
                return false;
            }

            result = layerBlock;
            return true;
        }

        // T-VOX30: камни-индикаторы над жилой — 1–3 блока целевой руды на верхнем
        // слое playable-объёма (у потолка) около центра footprint жилы. Чистая функция
        // от originSeed: игрок, докопавшийся до потолка над жилой, видит её «выход».
        // Несколько жил могут дать индикатор в одну клетку — выигрывает более редкая.
        private static bool TryIndicatorBlock(VoxelWorldSpec spec, VeinTable table, int x, int y, int z, out VoxelBlockId result)
        {
            result = VoxelBlockId.Stone;
            if (y != spec.PlayableMaxY)
            {
                return false;
            }

            int cellX = VoxelHash.FloorDiv(x, OriginCellSize);
            int cellZ = VoxelHash.FloorDiv(z, OriginCellSize);
            int minX = spec.FrameThickness;
            int maxX = spec.SizeX - spec.FrameThickness - 1;
            int minZ = spec.FrameThickness;
            int maxZ = spec.SizeZ - spec.FrameThickness - 1;

            bool found = false;
            float bestProbability = float.MaxValue;
            int[] cellXs = new int[3];
            int[] cellZs = new int[3];

            for (int ci = cellX - OriginStepCells; ci <= cellX + OriginStepCells; ci++)
            {
                if (VoxelHash.Mod(ci, OriginStepCells) != 0)
                {
                    continue;
                }

                for (int cj = cellZ - OriginStepCells; cj <= cellZ + OriginStepCells; cj++)
                {
                    if (VoxelHash.Mod(cj, OriginStepCells) != 0)
                    {
                        continue;
                    }

                    for (int d = 0; d < table.Veins.Count; d++)
                    {
                        VeinDefinition def = table.Veins[d];
                        if (!def.Enabled || def.Indicator == VoxelBlockId.Stone || def.Indicator == VoxelBlockId.Air)
                        {
                            continue;
                        }

                        VeinSite site;
                        if (!TryResolveVeinSite(spec, table.Version, def, ci, cj, out site))
                        {
                            continue;
                        }

                        // Жила с origin за пределами мира может вообще не попадать в playable-объём
                        // (её footprint целиком снаружи) — индикатор ставим только по пересечению
                        // footprint с миром, иначе он «прилипал» бы к краю над пустым местом.
                        int hitMinX = Math.Max(site.Left, minX);
                        int hitMaxX = Math.Min(site.Left + site.Width - 1, maxX);
                        int hitMinZ = Math.Max(site.Top, minZ);
                        int hitMaxZ = Math.Min(site.Top + site.Depth - 1, maxZ);
                        if (hitMinX > hitMaxX || hitMinZ > hitMaxZ)
                        {
                            continue;
                        }

                        int centerX = (hitMinX + hitMaxX) / 2;
                        int centerZ = (hitMinZ + hitMaxZ) / 2;
                        // Math.Min: Uniform01 в float может округлиться до 1.0f — держим ровно 1–3 камня.
                        int count = 1 + Math.Min(2, (int)(VoxelHash.Uniform01(VoxelHash.Mix(site.OriginSeed, 201, 0, 0, 0)) * 3f));
                        int placed = 0;
                        for (int i = 0; i < count; i++)
                        {
                            ulong ph = VoxelHash.Mix(site.OriginSeed, 301 + i, 401, 0, 0);
                            int ix = Clamp(centerX + (int)(VoxelHash.Uniform01(ph) * 5f) - 2, hitMinX, hitMaxX);
                            int iz = Clamp(centerZ + (int)(VoxelHash.Uniform01(VoxelHash.Mix(ph, 1, 0, 0, 0)) * 5f) - 2, hitMinZ, hitMaxZ);
                            bool duplicate = false;
                            for (int j = 0; j < placed; j++)
                            {
                                if (cellXs[j] == ix && cellZs[j] == iz)
                                {
                                    duplicate = true;
                                    break;
                                }
                            }

                            if (!duplicate)
                            {
                                cellXs[placed] = ix;
                                cellZs[placed] = iz;
                                placed++;
                            }
                        }

                        bool hit = false;
                        for (int i = 0; i < placed; i++)
                        {
                            if (cellXs[i] == x && cellZs[i] == z)
                            {
                                hit = true;
                                break;
                            }
                        }

                        if (hit && (!found || def.OriginProbability < bestProbability))
                        {
                            found = true;
                            bestProbability = def.OriginProbability;
                            result = def.Indicator;
                        }
                    }
                }
            }

            return found;
        }

        // ---- Small-присыпка: позиции в ячейке — чистые хэши (без хранения) ----

        private static bool TrySmallBlock(VoxelWorldSpec spec, VeinTable table, int x, int y, int z, out VoxelBlockId result)
        {
            result = VoxelBlockId.Stone;
            int cellX = VoxelHash.FloorDiv(x, OriginCellSize);
            int cellZ = VoxelHash.FloorDiv(z, OriginCellSize);

            for (int s = 0; s < table.Small.Count; s++)
            {
                SmallScatter scatter = table.Small[s];
                if (scatter.AveragePerCell <= 0f || scatter.Block == VoxelBlockId.Stone)
                {
                    continue;
                }

                int minY = Clamp(scatter.MinY, spec.PlayableMinY, spec.PlayableMaxY);
                int maxY = Clamp(scatter.MaxY, minY, spec.PlayableMaxY);
                if (y < minY || y > maxY)
                {
                    continue;
                }

                ulong seed = VoxelHash.Mix(spec.Seed ^ (ulong)table.Version, unchecked((long)VoxelHash.HashString("small:" + (int)scatter.Block)), cellX, cellZ, 31337);
                int count = PlacementCount(seed, scatter.AveragePerCell);
                for (int i = 0; i < count; i++)
                {
                    ulong ph = VoxelHash.Mix(seed, i, 101, 202, 303);
                    int px = cellX * OriginCellSize + (int)(VoxelHash.Uniform01(ph) * OriginCellSize);
                    int pz = cellZ * OriginCellSize + (int)(VoxelHash.Uniform01(VoxelHash.Mix(ph, 1, 0, 0, 0)) * OriginCellSize);
                    int py = minY + (int)(VoxelHash.Uniform01(VoxelHash.Mix(ph, 2, 0, 0, 0)) * (maxY - minY + 1));
                    if (px == x && pz == z && py == y)
                    {
                        result = scatter.Block;
                        return true;
                    }
                }
            }

            return false;
        }

        private static int PlacementCount(ulong seed, float average)
        {
            int whole = (int)average;
            float frac = average - whole;
            if (VoxelHash.Uniform01(VoxelHash.Mix(seed, 999, 0, 0, 0)) < frac)
            {
                whole++;
            }

            return whole;
        }

        // ---- Bedrock-карман: конус GT у пола (усики вверх отложены, см. 06_* §3) ----

        private static bool TryPocketBlock(VoxelWorldSpec spec, VeinTable table, int x, int y, int z, out VoxelBlockId result)
        {
            result = VoxelBlockId.Stone;
            int layer = y - (spec.FrameThickness + 1);
            if (layer < 0 || layer >= PocketConeWidths.Length || table.PocketOres.Count == 0)
            {
                return false;
            }

            int cellX = VoxelHash.FloorDiv(x, OriginCellSize);
            int cellZ = VoxelHash.FloorDiv(z, OriginCellSize);
            ulong seed = VoxelHash.Mix(spec.Seed ^ (ulong)table.Version, unchecked((long)VoxelHash.HashString("bedrock_pocket")), cellX, cellZ, 777);
            if (VoxelHash.Uniform01(seed) >= table.PocketProbability)
            {
                return false;
            }

            int cx = cellX * OriginCellSize + OriginCellSize / 2;
            int cz = cellZ * OriginCellSize + OriginCellSize / 2;
            int half = PocketConeWidths[layer] / 2;
            if (Math.Abs(x - cx) > half || Math.Abs(z - cz) > half)
            {
                return false;
            }

            int oreIndex = (int)(VoxelHash.Uniform01(VoxelHash.Mix(seed, 5, 0, 0, 0)) * table.PocketOres.Count);
            oreIndex = Math.Min(oreIndex, table.PocketOres.Count - 1);
            result = table.PocketOres[oreIndex];
            return true;
        }

        private static int Clamp(int v, int min, int max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        private static float Clamp01(float v)
        {
            return v < 0f ? 0f : (v > 1f ? 1f : v);
        }
    }
}
