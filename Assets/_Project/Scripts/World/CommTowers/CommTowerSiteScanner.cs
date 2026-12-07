// CommTowerSiteScanner.cs (T-COMMT10)
// Чистая функция поиска площадок под башни связи: локальные пики рельефа.
// Используется рантайм-спавнером и editor-превью (без Play Mode).
//
// Правила площадки:
//   • высота не ниже minPeakY и выше всех ячеек в окне peakWindow;
//   • превышение над кольцом prominenceRadiusCells не меньше minProminence;
//   • уклон под пятном siteRadius не больше maxSlope;
//   • нет чужих коллайдеров в радиусе пятна (игнорируем TerrainCollider);
//   • расстояние до других башен не меньше minSiteSpacing;
//   • вариант и поворот — из детерминированного RNG ячейки.

using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.CommTowers
{
    public static class CommTowerSiteScanner
    {
        /// <summary>Высота поверхности в мировых XZ.</summary>
        public delegate float HeightSampler(float worldX, float worldZ);

        /// <summary>Занято ли место authored-контентом (true = ставить нельзя).</summary>
        public delegate bool OccupancyProbe(Vector3 worldPoint, float radius);

        public struct Site
        {
            public Vector3 worldPos;
            public float yaw;
            public int variant;
            public float prominence;
            public float slope;
            public float groundY;
            /// <summary>Перепад рельефа под пятном (max - min), м.</summary>
            public float relief;
        }

        public struct Stats
        {
            public int heightSamples;
            public int candidates;
            public int rejectedSlope;
            public int rejectedOccupied;
            public int rejectedSpacing;
            public int rejectedChance;
        }

        public static List<Site> Scan(Vector3 terrainOrigin, Vector3 terrainSize,
            CommTowerWorldConfig config, HeightSampler sampler, OccupancyProbe probe,
            out Stats stats)
        {
            stats = default;
            var sites = new List<Site>(32);
            if (config == null || sampler == null) return sites;

            float step = Mathf.Clamp(config.scanCellSize, 300f, 1600f);
            int nx = Mathf.Max(8, Mathf.FloorToInt(terrainSize.x / step));
            int nz = Mathf.Max(8, Mathf.FloorToInt(terrainSize.z / step));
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

            float radius = Mathf.Max(12f, config.siteRadius);
            int variantCount = Mathf.Max(1, config.prefabNames != null ? config.prefabNames.Length : 1);
            int win = Mathf.Clamp(config.peakWindow, 1, 4);
            int ring = Mathf.Clamp(config.prominenceRadiusCells, 2, 6);
            var accepted = new List<Vector3>(32);

            for (int i = win; i <= nx - win; i++)
            {
                for (int j = win; j <= nz - win; j++)
                {
                    float height = heights[i * stride + j];
                    if (height < config.minPeakY) continue;

                    bool isMax = true;
                    for (int di = -win; di <= win && isMax; di++)
                    {
                        for (int dj = -win; dj <= win; dj++)
                        {
                            if (di == 0 && dj == 0) continue;
                            if (heights[(i + di) * stride + (j + dj)] > height + 0.01f)
                            {
                                isMax = false;
                                break;
                            }
                        }
                    }
                    if (!isMax) continue;
                    stats.candidates++;

                    float low = height;
                    for (int d = 0; d < 8; d++)
                    {
                        float a = d * Mathf.PI * 0.25f;
                        int ax = Mathf.Clamp(i + Mathf.RoundToInt(Mathf.Cos(a) * ring), 0, nx);
                        int az = Mathf.Clamp(j + Mathf.RoundToInt(Mathf.Sin(a) * ring), 0, nz);
                        low = Mathf.Min(low, heights[ax * stride + az]);
                    }
                    float prominence = height - low;
                    if (prominence < config.minProminence) continue;

                    float cellX = terrainOrigin.x + (i + 0.5f) * step;
                    float cellZ = terrainOrigin.z + (j + 0.5f) * step;
                    float half = step * 0.45f;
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
                            if (wh > bestHeight)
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

                    // Сажаем по нижней точке пятна: база не висит над склоном.
                    float groundY = minFootprint - config.sink;
                    var worldPoint = new Vector3(bestX, groundY, bestZ);

                    if (probe != null && probe(worldPoint, radius * 0.8f))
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
                        prominence = prominence,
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
