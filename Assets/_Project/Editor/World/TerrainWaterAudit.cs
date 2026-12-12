// TerrainWaterAudit.cs (T-WATER01) — read-only аудит Terrain_0_0 под глобальную воду:
// гистограмма высот 1025x1025, компоненты низин ниже пробных уровней, профиль кромки,
// грунт под руинами (если сцена загружена). Меню: ProjectC/World/Water/Audit.
// Записи в ассет не делает; итог — консоль + Temp/water_audit.csv.
#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.WorldWater
{
    public static class TerrainWaterAudit
    {
        private const string TerrainGuid = "196ca9d2684de5f4db5e95878bf42e80"; // канонический TerrainData (00_COLLISION_AUDIT SS1)
        // GetHeights индексируется [z,x] (проверено по пикам через GetHeight, T-WATER02).
        // Origin берём с живого объекта сцены (600 до ремапа, 0 после).
        private static float OriginY() { var t = GameObject.Find("Terrain_0_0"); return t != null ? t.transform.position.y : 600f; }
        private static readonly float[] ProbeWorldLevels = { 1100f, 900f, 450f };

        [MenuItem("ProjectC/World/Water/Audit (histogram + basins)")]
        public static void RunAudit()
        {
            string path = AssetDatabase.GUIDToAssetPath(TerrainGuid);
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            if (data == null) { Debug.LogError("[WaterAudit] TerrainData не найден по GUID " + TerrainGuid); return; }

            int res = data.heightmapResolution;
            float sizeY = data.size.y;
            float originY = OriginY();
            float[,] h = data.GetHeights(0, 0, res, res); // [z,x], нормализовано 0..1; мир = originY + h*sizeY
            var sb = new StringBuilder();
            sb.AppendLine("section|key|value");

            // --- Гистограмма и перцентили ---
            var all = new float[res * res];
            int idx = 0;
            var bands = new Dictionary<int, int>();
            float minW = float.MaxValue, maxW = float.MinValue;
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                {
                    float w = originY + h[z, x] * sizeY;
                    all[idx++] = w;
                    if (w < minW) minW = w;
                    if (w > maxW) maxW = w;
                    int band = Mathf.FloorToInt(w / 50f);
                    bands.TryGetValue(band, out int c);
                    bands[band] = c + 1;
                }
            var sorted = (float[])all.Clone();
            System.Array.Sort(sorted);
            float Percentile(float p) => sorted[Mathf.Clamp(Mathf.FloorToInt(p * (sorted.Length - 1)), 0, sorted.Length - 1)];
            sb.AppendLine($"hist|min|{minW:F1}");
            sb.AppendLine($"hist|max|{maxW:F1}");
            sb.AppendLine($"hist|median|{Percentile(0.5f):F1}");
            sb.AppendLine($"hist|p10|{Percentile(0.10f):F1}");
            sb.AppendLine($"hist|p25|{Percentile(0.25f):F1}");
            sb.AppendLine($"hist|p75|{Percentile(0.75f):F1}");
            var bandKeys = new List<int>(bands.Keys);
            bandKeys.Sort();
            foreach (int b in bandKeys)
            {
                float lo = b * 50f;
                sb.AppendLine($"hist|{lo:F0}|{bands[b]}");
            }
            float Below(float level)
            {
                int c = 0;
                for (int i = 0; i < sorted.Length; i++) if (sorted[i] < level) c++; else break;
                return (float)c / sorted.Length * 100f;
            }
            foreach (float lv in new[] { 800f, 900f, 1000f, 1100f, 1200f, 1450f })
                sb.AppendLine($"hist|below{lv:F0}pct|{Below(lv):F2}");

            // --- Профиль кромки (мир) ---
            void Edge(string name, int i, bool isRow)
            {
                float mn = float.MaxValue, mx = float.MinValue; double sum = 0; int n = res;
                for (int k = 0; k < res; k++)
                {
                    float w = originY + (isRow ? h[i, k] : h[k, i]) * sizeY;
                    if (w < mn) mn = w;
                    if (w > mx) mx = w;
                    sum += w;
                }
                sb.AppendLine($"edge|{name}Min|{mn:F1}");
                sb.AppendLine($"edge|{name}Max|{mx:F1}");
                sb.AppendLine($"edge|{name}Mean|{(sum / n):F1}");
            }
            Edge("z0", 0, true); Edge("zMax", res - 1, true); Edge("x0", 0, false); Edge("xMax", res - 1, false);

            // --- Компоненты ниже пробных уровней (BFS 4-связность) ---
            var cellWorld = new float[res, res];
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                    cellWorld[x, z] = originY + h[z, x] * sizeY;

            foreach (float level in ProbeWorldLevels)
            {
                var visited = new bool[res, res];
                var comps = new List<(int cells, float minW, float cx, float cz, bool edge)>();
                var stack = new Stack<int>();
                for (int sx = 0; sx < res; sx++)
                    for (int sz = 0; sz < res; sz++)
                    {
                        if (visited[sx, sz] || cellWorld[sx, sz] >= level) continue;
                        int cells = 0;
                        float mn = float.MaxValue;
                        double sumX = 0, sumZ = 0;
                        bool edge = false;
                        stack.Push(sx * res + sz);
                        visited[sx, sz] = true;
                        while (stack.Count > 0)
                        {
                            int cur = stack.Pop();
                            int cx = cur / res, cz = cur % res;
                            cells++;
                            float w = cellWorld[cx, cz];
                            if (w < mn) mn = w;
                            sumX += cx; sumZ += cz;
                            if (cx == 0 || cz == 0 || cx == res - 1 || cz == res - 1) edge = true;
                            TryPush(cx - 1, cz); TryPush(cx + 1, cz); TryPush(cx, cz - 1); TryPush(cx, cz + 1);
                        }
                        float cell = data.size.x / (res - 1);
                        comps.Add((cells, mn, (float)(sumX / cells * cell), (float)(sumZ / cells * cell), edge));

                        void TryPush(int nx, int nz)
                        {
                            if (nx < 0 || nz < 0 || nx >= res || nz >= res || visited[nx, nz] || cellWorld[nx, nz] >= level) return;
                            visited[nx, nz] = true;
                            stack.Push(nx * res + nz);
                        }
                    }
                comps.Sort((a, b) => b.cells.CompareTo(a.cells));
                sb.AppendLine($"basins|below{level:F0}Count|{comps.Count}");
                int take = Mathf.Min(12, comps.Count);
                for (int i = 0; i < take; i++)
                {
                    var c = comps[i];
                    float cell = data.size.x / (res - 1);
                    sb.AppendLine($"basins|below{level:F0}#{i}|cells={c.cells} areaKm2={c.cells * cell * cell / 1e6f:F2} minY={c.minW:F1} centerXZ={c.cx:F0},{c.cz:F0} edge={c.edge}");
                }
            }

            // --- Грунт под руинами (если сцена загружена) ---
            var ruins = GameObject.Find("RuinsValleys");
            if (ruins != null)
            {
                int n = ruins.transform.childCount;
                int below900 = 0, below800 = 0;
                float mn = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = ruins.transform.GetChild(i).position;
                    float gx = Mathf.Clamp(p.x / data.size.x, 0f, 1f) * (res - 1);
                    float gz = Mathf.Clamp(p.z / data.size.z, 0f, 1f) * (res - 1);
                    int x0 = Mathf.FloorToInt(gx), z0 = Mathf.FloorToInt(gz);
                    int x1 = Mathf.Min(x0 + 1, res - 1), z1 = Mathf.Min(z0 + 1, res - 1);
                    float tx = gx - x0, tz = gz - z0;
                    float g = Mathf.Lerp(Mathf.Lerp(h[z0, x0], h[z0, x1], tx), Mathf.Lerp(h[z1, x0], h[z1, x1], tx), tz);
                    float gw = originY + g * sizeY;
                    if (gw < mn) mn = gw;
                    if (gw < 900f) below900++;
                    if (gw < 800f) below800++;
                }
                sb.AppendLine($"ruins|count|{n}");
                sb.AppendLine($"ruins|groundMin|{mn:F1}");
                sb.AppendLine($"ruins|groundBelow900|{below900}");
                sb.AppendLine($"ruins|groundBelow800|{below800}");
            }
            else sb.AppendLine("ruins|sceneNotLoaded|1");

            string csv = Path.GetFullPath("Temp/water_audit.csv");
            File.WriteAllText(csv, sb.ToString());
            Debug.Log($"[WaterAudit] min={minW:F1} median={Percentile(0.5f):F1} max={maxW:F1} below1100={Below(1100f):F1}% below900={Below(900f):F1}% | CSV: {csv}");
        }
    }
}
#endif
