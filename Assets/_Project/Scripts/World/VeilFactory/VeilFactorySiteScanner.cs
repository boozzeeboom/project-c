// VeilFactorySiteScanner.cs (T-VEIL01)
// Чистая функция поиска площадок под заводы VEIL: низины на террейне.
// Используется и рантайм-спавнером, и editor-превью (без Play Mode).
//
// Правила площадки:
//   • высота ниже maxGroundY (только низменности);
//   • дно низины: средний подъём 8 соседей по грубой сетке >= minBasinDepth,
//     а худшее направление — не ниже minBasinDepth * basinEdgeAllowance
//     (одна открытая сторона допустима: оттуда игрок и подъезжает);
//   • уклон под пятном завода не больше maxSlope;
//   • нет чужих коллайдеров в радиусе siteRadius (город/фермы/доки);
//   • расстояние до других заводов не меньше minSiteSpacing;
//   • вариант и поворот — из детерминированного RNG ячейки.

using System.Collections.Generic;
using UnityEngine;
using ProjectC.World.FloatingOrigin; // T-WATER04: высоты сравниваем в authored-метрах

namespace ProjectC.World.VeilFactory
{
    public static class VeilFactorySiteScanner
    {
        /// <summary>Высота поверхности в мировых XZ (мир/террейн).</summary>
        public delegate float HeightSampler(float worldX, float worldZ);

        /// <summary>Занято ли место authored-контентом (true = ставить нельзя).</summary>
        public delegate bool OccupancyProbe(Vector3 worldPoint, float radius);

        public struct Site
        {
            public Vector3 worldPos;
            public float yaw;
            public int variant;
            public float basinDepth;
            public float slope;
            public float groundY;
            /// <summary>Перепад рельефа под пятном (max - min), м. Нужен для цоколя.</summary>
            public float relief;
            /// <summary>T-KNFACT01: индекс ячейки грубой сетки (i,j) — основа стабильного factoryId:
            /// id/yaw/variant все функции ячейки, отказ соседа по занятости не сдвигает остальных.</summary>
            public int cellI;
            public int cellJ;
        }

        public struct Stats
        {
            public int heightSamples;
            public int basins;
            public int rejectedSlope;
            public int rejectedOccupied;
            public int rejectedSpacing;
            public int rejectedChance;
            // T-WATER04
            public int rejectedHeightLow;
            public int rejectedHeightHigh;
            public int basinsCoastal;
            public int rejectedShore;
            public int rejectedLowFootprint;
        }

        public static List<Site> Scan(Vector3 terrainOrigin, Vector3 terrainSize,
            VeilFactoryWorldConfig config, HeightSampler sampler, OccupancyProbe probe,
            out Stats stats)
        {
            stats = default;
            var sites = new List<Site>(64);
            if (config == null || sampler == null) return sites;

            float step = Mathf.Clamp(config.scanCellSize, 200f, 4000f);
            int nx = Mathf.Max(2, Mathf.FloorToInt(terrainSize.x / step));
            int nz = Mathf.Max(2, Mathf.FloorToInt(terrainSize.z / step));
            int stride = nz + 1;

            var heights = new float[(nx + 1) * stride];
            for (int i = 0; i <= nx; i++)
            {
                float x = terrainOrigin.x + Mathf.Min(i * step, terrainSize.x);
                for (int j = 0; j <= nz; j++)
                {
                    float z = terrainOrigin.z + Mathf.Min(j * step, terrainSize.z);
                    heights[i * stride + j] = WorldAltitude.FromRuntimeY(sampler(x, z)); // T-WATER04: authored
                }
            }
            stats.heightSamples = heights.Length;

            float radius = Mathf.Max(10f, config.siteRadius);
            int variantCount = Mathf.Max(1, config.prefabNames != null ? config.prefabNames.Length : 1);
            var accepted = new List<Vector3>(64);

            for (int i = 1; i < nx; i++)
            {
                for (int j = 1; j < nz; j++)
                {
                    float height = heights[i * stride + j];
                    // T-WATER04: жёсткая полоса высот (заводы выше моря). Высота узла уже authored.
                    if (height < config.minGroundY) { stats.rejectedHeightLow++; continue; }
                    if (height > config.maxGroundY) { stats.rejectedHeightHigh++; continue; }

                    float riseSum = 0f;
                    float minRise = float.MaxValue;
                    int dropped = 0;
                    int rising70 = 0;
                    for (int di = -1; di <= 1; di++)
                    {
                        for (int dj = -1; dj <= 1; dj++)
                        {
                            if (di == 0 && dj == 0) continue;
                            float neighbour = heights[(i + di) * stride + (j + dj)];
                            float rise = neighbour - height;
                            riseSum += rise;
                            minRise = Mathf.Min(minRise, rise);
                            if (neighbour < config.minGroundY) dropped++;
                            if (rise >= config.minBasinDepth) rising70++;
                        }
                    }
                    float basinDepth = riseSum / 8f;
                    // Режим A — прежняя закрытая чаша. Режим B (T-WATER04) — прибрежный уступ/устье:
                    // старый предикат на побережье не проходит никогда (морской сосед ниже сайта).
                    bool modeA = basinDepth >= config.minBasinDepth &&
                                 minRise >= config.minBasinDepth * config.basinEdgeAllowance;
                    bool modeB = config.enableCoastalBench &&
                                 dropped >= 1 && dropped <= config.maxDroppedNeighbours &&
                                 (8 - dropped) >= 5 &&
                                 rising70 >= config.coastalMinRisingNeighbours;
                    if (!modeA && !modeB) continue;
                    stats.basins++;
                    if (modeB && !modeA) stats.basinsCoastal++;

                    float cellX = terrainOrigin.x + (i + 0.5f) * step;
                    float cellZ = terrainOrigin.z + (j + 0.5f) * step;
                    float half = step * 0.32f;
                    float bestX = cellX;
                    float bestZ = cellZ;
                    // T-WATER04: уточнение — самая низкая точка ТОЛЬКО среди >= minGroundY
                    // (иначе береговой уступ уводит сайт под воду при живом узле).
                    float bestHeight = float.MaxValue;
                    for (int a = -1; a <= 1; a++)
                    {
                        for (int b = -1; b <= 1; b++)
                        {
                            float wx = cellX + a * half;
                            float wz = cellZ + b * half;
                            float wh = WorldAltitude.FromRuntimeY(sampler(wx, wz));
                            if (wh < config.minGroundY) continue;
                            if (wh < bestHeight)
                            {
                                bestHeight = wh;
                                bestX = wx;
                                bestZ = wz;
                            }
                        }
                    }
                    if (bestHeight == float.MaxValue) { stats.rejectedHeightLow++; continue; }

                    float minFootprint = bestHeight;
                    float maxFootprint = bestHeight;
                    for (int s = 0; s < 8; s++)
                    {
                        float angle = s * Mathf.PI * 0.25f;
                        float wh = WorldAltitude.FromRuntimeY(sampler(bestX + Mathf.Cos(angle) * radius,
                                           bestZ + Mathf.Sin(angle) * radius));
                        minFootprint = Mathf.Min(minFootprint, wh);
                        maxFootprint = Mathf.Max(maxFootprint, wh);
                    }
                    // T-WATER04: край пятна не ниже minGroundY.
                    if (minFootprint < config.minGroundY)
                    {
                        stats.rejectedLowFootprint++;
                        continue;
                    }
                    float slope = (maxFootprint - minFootprint) / (2f * radius);
                    if (slope > config.maxSlope)
                    {
                        stats.rejectedSlope++;
                        continue;
                    }
                    // T-WATER04: береговая проба — во все стороны ещё суша выше моря.
                    bool shoreBad = false;
                    for (int s = 0; s < 8 && !shoreBad; s++)
                    {
                        float angle = s * Mathf.PI * 0.25f;
                        float sh = WorldAltitude.FromRuntimeY(sampler(
                            bestX + Mathf.Cos(angle) * config.shoreProbeDistance,
                            bestZ + Mathf.Sin(angle) * config.shoreProbeDistance));
                        if (sh < config.seaLevelY) shoreBad = true;
                    }
                    if (shoreBad)
                    {
                        stats.rejectedShore++;
                        continue;
                    }

                    // Сажаем по НИЖНЕЙ точке пятна: иначе на неровном дне угол
                    // висит в воздухе. Верхняя часть основания уходит в грунт.
                    // minFootprint authored; worldPos нужен runtime (спавнер переводит в локальные).
                    float groundY = WorldAltitude.ToRuntimeY(minFootprint) - config.sink;
                    var worldPoint = new Vector3(bestX, groundY, bestZ);

                    if (probe != null && probe(worldPoint, radius))
                    {
                        stats.rejectedOccupied++;
                        continue;
                    }

                    bool tooClose = false;
                    float minSpacing = config.minSiteSpacing;
                    for (int s = 0; s < accepted.Count; s++)
                    {
                        float dx = accepted[s].x - worldPoint.x;
                        float dz = accepted[s].z - worldPoint.z;
                        if (dx * dx + dz * dz < minSpacing * minSpacing)
                        {
                            tooClose = true;
                            break;
                        }
                    }
                    if (tooClose)
                    {
                        stats.rejectedSpacing++;
                        continue;
                    }

                    // Шанс — последним: статистика выше показывает реальные кандидаты.
                    var rng = new System.Random(CellSeed(config.seed, i, j));
                    if (rng.NextDouble() > config.siteChance)
                    {
                        stats.rejectedChance++;
                        continue;
                    }

                    accepted.Add(worldPoint);
                    sites.Add(new Site
                    {
                        worldPos = worldPoint,
                        yaw = (float)(rng.NextDouble() * 360.0),
                        variant = rng.Next(variantCount),
                        basinDepth = basinDepth,
                        slope = slope,
                        groundY = minFootprint,
                        relief = maxFootprint - minFootprint,
                        cellI = i, // T-KNFACT01
                        cellJ = j,
                    });
                }
            }

            return sites;
        }

        private static int CellSeed(int seed, int i, int j)
        {
            unchecked
            {
                int h = seed * 73856093;
                h ^= i * 19349663;
                h ^= j * 83492791;
                return h;
            }
        }
    }
}
