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
        }

        public struct Stats
        {
            public int heightSamples;
            public int basins;
            public int rejectedSlope;
            public int rejectedOccupied;
            public int rejectedSpacing;
            public int rejectedChance;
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
                    heights[i * stride + j] = sampler(x, z);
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
                    if (height > config.maxGroundY) continue;

                    float riseSum = 0f;
                    float minRise = float.MaxValue;
                    for (int di = -1; di <= 1; di++)
                    {
                        for (int dj = -1; dj <= 1; dj++)
                        {
                            if (di == 0 && dj == 0) continue;
                            float rise = heights[(i + di) * stride + (j + dj)] - height;
                            riseSum += rise;
                            minRise = Mathf.Min(minRise, rise);
                        }
                    }
                    float basinDepth = riseSum / 8f;
                    if (basinDepth < config.minBasinDepth) continue;
                    if (minRise < config.minBasinDepth * config.basinEdgeAllowance) continue;
                    stats.basins++;

                    float cellX = terrainOrigin.x + (i + 0.5f) * step;
                    float cellZ = terrainOrigin.z + (j + 0.5f) * step;
                    float half = step * 0.32f;
                    float bestX = cellX;
                    float bestZ = cellZ;
                    float bestHeight = sampler(cellX, cellZ);
                    for (int a = -1; a <= 1; a++)
                    {
                        for (int b = -1; b <= 1; b++)
                        {
                            float wx = cellX + a * half;
                            float wz = cellZ + b * half;
                            float wh = sampler(wx, wz);
                            if (wh < bestHeight)
                            {
                                bestHeight = wh;
                                bestX = wx;
                                bestZ = wz;
                            }
                        }
                    }

                    float minFootprint = bestHeight;
                    float maxFootprint = bestHeight;
                    for (int s = 0; s < 8; s++)
                    {
                        float angle = s * Mathf.PI * 0.25f;
                        float wh = sampler(bestX + Mathf.Cos(angle) * radius,
                                           bestZ + Mathf.Sin(angle) * radius);
                        minFootprint = Mathf.Min(minFootprint, wh);
                        maxFootprint = Mathf.Max(maxFootprint, wh);
                    }
                    float slope = (maxFootprint - minFootprint) / (2f * radius);
                    if (slope > config.maxSlope)
                    {
                        stats.rejectedSlope++;
                        continue;
                    }

                    // Сажаем по НИЖНЕЙ точке пятна: иначе на неровном дне угол
                    // висит в воздухе. Верхняя часть основания уходит в грунт.
                    float groundY = minFootprint - config.sink;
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
