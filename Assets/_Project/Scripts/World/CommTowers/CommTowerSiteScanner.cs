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
using ProjectC.World.FloatingOrigin; // T-WATER04: высоты в authored-метрах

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
            public int rejectedLowFootprint; // T-WATER04: край пятна ниже 600 м authored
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
                    heights[i * stride + j] = WorldAltitude.FromRuntimeY(sampler(x, z)); // T-WATER04: authored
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
                    float bestHeight = WorldAltitude.FromRuntimeY(sampler(cellX, cellZ));
                    for (int a = -1; a <= 1; a++)
                    {
                        for (int b = -1; b <= 1; b++)
                        {
                            float wx = cellX + a * half;
                            float wz = cellZ + b * half;
                            float wh = WorldAltitude.FromRuntimeY(sampler(wx, wz));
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
                        float wh = WorldAltitude.FromRuntimeY(sampler(bestX + Mathf.Cos(angle) * radius,
                                           bestZ + Mathf.Sin(angle) * radius));
                        minFootprint = Mathf.Min(minFootprint, wh);
                        maxFootprint = Mathf.Max(maxFootprint, wh);
                    }
                    // T-WATER04: страж пятна — край не ниже 600 м authored (выше моря 450 с запасом).
                    if (minFootprint < 600f)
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

                    // Сажаем по нижней точке пятна: база не висит над склоном.
                    // minFootprint authored; worldPos нужен runtime.
                    float groundY = WorldAltitude.ToRuntimeY(minFootprint) - config.sink;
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

        /// <summary>
        /// Отбор башен из найденных площадок по высотным полосам по кругу.
        /// Прямой топ-N по prominence даёт только самые высокие вершины — на
        /// рабочей высоте полёта башен не видно. Полосы разносят башни по всему
        /// диапазону рельефа. Используется и спавнером, и превью.
        /// </summary>
        public static List<Site> SelectByElevationBands(List<Site> sites, int limit)
        {
            var result = new List<Site>(Mathf.Max(0, limit));
            if (sites == null || sites.Count == 0 || limit <= 0) return result;

            const float bandHeight = 350f;
            var bands = new SortedDictionary<int, List<Site>>();
            for (int i = 0; i < sites.Count; i++)
            {
                int band = Mathf.FloorToInt(sites[i].groundY / bandHeight);
                if (!bands.TryGetValue(band, out List<Site> list))
                {
                    list = new List<Site>(8);
                    bands.Add(band, list);
                }
                list.Add(sites[i]);
            }

            var cursors = new Dictionary<int, int>(bands.Count);
            foreach (int band in bands.Keys) cursors[band] = 0;

            bool added = true;
            while (result.Count < limit && added)
            {
                added = false;
                foreach (KeyValuePair<int, List<Site>> pair in bands)
                {
                    int cursor = cursors[pair.Key];
                    if (cursor >= pair.Value.Count) continue;
                    result.Add(pair.Value[cursor]);
                    cursors[pair.Key] = cursor + 1;
                    added = true;
                    if (result.Count >= limit) break;
                }
            }
            return result;
        }

        /// <summary>Короткая сводка распределения площадок по высотам — для логов.</summary>
        public static string DescribeElevation(IReadOnlyList<Site> sites)
        {
            int low = 0, mid = 0, high = 0, top = 0;
            if (sites != null)
            {
                for (int i = 0; i < sites.Count; i++)
                {
                    float y = sites[i].groundY;
                    if (y < 1000f) low++;
                    else if (y < 2000f) mid++;
                    else if (y < 3000f) high++;
                    else top++;
                }
            }
            return $"высоты: <1 км {low}, 1–2 км {mid}, 2–3 км {high}, 3+ км {top}";
        }
    }
}
