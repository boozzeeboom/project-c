// TerrainWaterDeepen.cs (T-WATER02) — ремап origin/size Terrain_0_0 (600/4400 -> 0/5000)
// + котловины морей ниже SEA=450 блюр-полем индикаторов компонент (без плоского дна).
// Меню: ProjectC/World/Water/Deepen Preview (dry-run), ProjectC/World/Water/Deepen Apply.
// План: docs/world/global_water/02_TERRAIN_DEEPENING_EDIT.md. v2: гаусс-одиночки v1 давали
// лишь 0.73% моря ямами в центрах — заменены на поле: new = old - blur(DeltaMax * indicator),
// где индикатор = компоненты ниже 1100 м. Непрерывный берег, дно сохраняет микрорельеф базы.
#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectC.EditorTools.WorldWater
{
    public static class TerrainWaterDeepen
    {
        private const string TerrainGuid = "196ca9d2684de5f4db5e95878bf42e80";
        private const string BackupAssetPath = "Assets/_Project/Data/World/Terrain_0_0_TerrainData_backup_TWATER02.asset";
        private const string ScenePath = "Assets/_Project/Scenes/World/WorldScene_0_0.unity";
        private const string BackupScenePath = "Assets/_Project/Scenes/World/WorldScene_0_0_backup_TWATER02.unity";
        private const float SeaLevel = 450f;
        private const float OldOriginY = 600f;
        private const float NewSizeY = 5000f;
        private const float HardMinWorld = 150f;
        private const int BlurRadiusCells = 20; // ~1560 м: ширина пляжа

        private struct Disk { public float x, z, r; }
        private struct Comp { public int cells; public float minW, cx, cz, deltaMax, floor; public bool edge; }

        [MenuItem("ProjectC/World/Water/Deepen Preview (dry-run)")]
        public static void Preview() => Run(false);

        [MenuItem("ProjectC/World/Water/Deepen Apply")]
        public static void Apply() => Run(true);

        private static void Run(bool apply)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(TerrainGuid);
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(assetPath);
            if (data == null) { Debug.LogError("[WaterDeepen] TerrainData не найден по GUID"); return; }
            if (Mathf.Approximately(data.size.y, NewSizeY))
            {
                Debug.LogWarning("[WaterDeepen] size.y уже " + NewSizeY + " — ремап уже применён; запуск прерван (повторный Apply запрещён).");
                return;
            }

            int res = data.heightmapResolution;
            float cell = data.size.x / (res - 1);
            float[,] hNorm = data.GetHeights(0, 0, res, res);
            // ВНИМАНИЕ: GetHeights индексируется [z,x] (проверено по пикам Main/East через GetHeight).
            // Внутренняя сетка тулзы — world[x,z]; транспонируем на чтении и записи.
            var world = new float[res, res];
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                    world[x, z] = OldOriginY + hNorm[z, x] * data.size.y;

            List<Comp> comps = SelectComponents(world, res, cell);
            float[,] carve = BuildCarveField(world, res, comps);
            List<Disk> disks = BuildDisks();
            float[,] ruinFactor = BuildRuinFactor(res, cell);

            var sb = new StringBuilder();
            sb.AppendLine($"[WaterDeepen] apply={apply} components={comps.Count} disks={disks.Count} blurR={BlurRadiusCells}");
            foreach (var c in comps)
                sb.AppendLine($"  C center=({c.cx:F0},{c.cz:F0}) cells={c.cells} min={c.minW:F0} deltaMax={c.deltaMax:F0} floor={c.floor:F0} edge={c.edge}");

            var newNorm = new float[res, res]; // внутренняя раскладка world[x,z], метры
            int belowSea = 0, carved = 0, clamped = 0;
            float minNew = float.MaxValue;
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                {
                    float wx = x * cell, wz = z * cell;
                    float oldW = world[x, z];
                    float mask = MaskFactor(wx, wz, oldW, disks) * ruinFactor[x, z];
                    float carvedW = oldW - carve[x, z] * mask;
                    if (carvedW < HardMinWorld) { carvedW = HardMinWorld; clamped++; }
                    if (carve[x, z] * mask > 0.5f) carved++;
                    if (carvedW < SeaLevel) belowSea++;
                    if (carvedW < minNew) minNew = carvedW;
                    newNorm[x, z] = carvedW;
                }
            sb.AppendLine($"  cellsBelowSea={belowSea} ({belowSea * 100f / (res * res):F2}%) carvedCells={carved} clampedHardMin={clamped} minNewWorld={minNew:F1}");

            (float x, float z, string n)[] controls =
            {
                (40000f, 40000f, "PRIMUM"), (37835f, 40877f, "PeakMain"), (44077f, 38324f, "PeakEast"),
                (35044f, 49744f, "Secund"), (56538f, 24629f, "MegaFarm"), (65791f, 60477f, "BasinMinGlobal")
            };
            foreach (var c in controls)
            {
                int ix = Mathf.Clamp(Mathf.RoundToInt(c.x / cell), 0, res - 1);
                int iz = Mathf.Clamp(Mathf.RoundToInt(c.z / cell), 0, res - 1);
                float nw = newNorm[ix, iz];
                sb.AppendLine($"  control {c.n} old={world[ix, iz]:F1} new={nw:F1} d={nw - world[ix, iz]:F1}");
            }
            Debug.Log(sb.ToString());
            if (!apply) { Debug.Log("[WaterDeepen] DRY-RUN: ассет и сцена не тронуты."); return; }

            EnsureBackups(assetPath);
            data.size = new Vector3(data.size.x, NewSizeY, data.size.z);
            var setNorm = new float[res, res]; // обратно в раскладку GetHeights [z,x]
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                    setNorm[z, x] = newNorm[x, z] / NewSizeY;
            data.SetHeights(0, 0, setNorm);
            EditorUtility.SetDirty(data); // basemap пересчитается при импорте/перерисовке (публичного SetBasemapDirty в 6000.5 нет)

            var scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.isLoaded)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            var terrainGo = GameObject.Find("Terrain_0_0");
            if (terrainGo == null) { Debug.LogError("[WaterDeepen] Terrain_0_0 не найден — трансформ НЕ двинут, высоты уже применены! Нужна ручная правка Y сцены."); return; }
            Vector3 p = terrainGo.transform.position;
            terrainGo.transform.position = new Vector3(p.x, 0f, p.z);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[WaterDeepen] APPLIED: size.y=" + NewSizeY + ", Terrain_0_0.y=0, сцена сохранена.");
        }

        private static void EnsureBackups(string assetPath)
        {
            if (!AssetDatabase.LoadAssetAtPath<Object>(BackupAssetPath))
                AssetDatabase.CopyAsset(assetPath, BackupAssetPath);
            if (!AssetDatabase.LoadAssetAtPath<Object>(BackupScenePath))
                AssetDatabase.CopyAsset(ScenePath, BackupScenePath);
            Debug.Log("[WaterDeepen] бэкапы готовы: " + BackupAssetPath + " ; " + BackupScenePath);
        }

        // Компоненты ниже 1100 м с площадью >=800 ячеек (~4.9 км2); deltaMax доводит минимум до целевого дна.
        private static List<Comp> SelectComponents(float[,] world, int res, float cell)
        {
            var list = new List<Comp>();
            var visited = new bool[res, res];
            var stack = new Stack<int>();
            const float level = 1100f;
            for (int sx = 0; sx < res; sx++)
                for (int sz = 0; sz < res; sz++)
                {
                    if (visited[sx, sz] || world[sx, sz] >= level) continue;
                    int cells = 0, minIx = sx, minIz = sz;
                    float mn = float.MaxValue;
                    bool edge = false;
                    stack.Push(sx * res + sz);
                    visited[sx, sz] = true;
                    while (stack.Count > 0)
                    {
                        int cur = stack.Pop();
                        int cx = cur / res, cz = cur % res;
                        cells++;
                        if (world[cx, cz] < mn) { mn = world[cx, cz]; minIx = cx; minIz = cz; }
                        if (cx == 0 || cz == 0 || cx == res - 1 || cz == res - 1) edge = true;
                        Push(cx - 1, cz); Push(cx + 1, cz); Push(cx, cz - 1); Push(cx, cz + 1);
                    }
                    void Push(int nx, int nz)
                    {
                        if (nx < 0 || nz < 0 || nx >= res || nz >= res || visited[nx, nz] || world[nx, nz] >= level) return;
                        visited[nx, nz] = true;
                        stack.Push(nx * res + nz);
                    }
                    if (cells < 800) continue;
                    float floor = edge ? SeaLevel - 200f : SeaLevel - 120f;
                    float deltaMax = mn - floor + 40f;
                    if (deltaMax < 150f) continue;
                    list.Add(new Comp { cells = cells, minW = mn, cx = minIx * cell, cz = minIz * cell, deltaMax = deltaMax, floor = floor, edge = edge });
                }
            list.Sort((a, b) => b.cells.CompareTo(a.cells));
            return list;
        }

        // Поле карва: W = deltaMax внутри выбранных компонент, затем сепарабельный box-blur.
        // new = old - blur(W): в центре большой компоненты new ~ floor + (old-min) (микрорельеф жив),
        // на границе old=1100 блюр ~половина deltaMax — непрерывный пляж шириной ~2*радиус блюра.
        private static float[,] BuildCarveField(float[,] world, int res, List<Comp> comps)
        {
            // Целиком перестраиваем поле по компонентам: повторяем BFS с записью deltaMax по ячейкам.
            var w = new float[res, res];
            var visited = new bool[res, res];
            var stack = new Stack<int>();
            var cellList = new List<int>();
            const float level = 1100f;
            float cell = 80000f / (res - 1);
            for (int sx = 0; sx < res; sx++)
                for (int sz = 0; sz < res; sz++)
                {
                    if (visited[sx, sz] || world[sx, sz] >= level) continue;
                    cellList.Clear();
                    float mn = float.MaxValue;
                    stack.Push(sx * res + sz);
                    visited[sx, sz] = true;
                    while (stack.Count > 0)
                    {
                        int cur = stack.Pop();
                        int cx = cur / res, cz = cur % res;
                        cellList.Add(cur);
                        if (world[cx, cz] < mn) mn = world[cx, cz];
                        Push(cx - 1, cz); Push(cx + 1, cz); Push(cx, cz - 1); Push(cx, cz + 1);
                    }
                    void Push(int nx, int nz)
                    {
                        if (nx < 0 || nz < 0 || nx >= res || nz >= res || visited[nx, nz] || world[nx, nz] >= level) return;
                        visited[nx, nz] = true;
                        stack.Push(nx * res + nz);
                    }
                    if (cellList.Count < 800) continue;
                    // floor по совпадению с выбранной компонентой ищем по минимуму/размеру из списка
                    float deltaMax = -1f;
                    foreach (var c in comps)
                        if (c.cells == cellList.Count && Mathf.Approximately(c.minW, mn)) { deltaMax = c.deltaMax; break; }
                    if (deltaMax < 0f) continue;
                    foreach (int id in cellList) w[id / res, id % res] = deltaMax;
                }
            _ = cell;
            return BoxBlur(w, res, BlurRadiusCells);
        }

        private static float[,] BoxBlur(float[,] src, int res, int rad)
        {
            var tmp = new float[res, res];
            var dst = new float[res, res];
            int win = 2 * rad + 1;
            // горизонтальный проход (край реплицируется)
            for (int z = 0; z < res; z++)
            {
                float sum = 0f;
                for (int x = -rad; x <= rad; x++) sum += src[Mathf.Clamp(x, 0, res - 1), z];
                for (int x = 0; x < res; x++)
                {
                    tmp[x, z] = sum / win;
                    int xOut = Mathf.Clamp(x - rad, 0, res - 1);
                    int xIn = Mathf.Clamp(x + rad + 1, 0, res - 1);
                    sum += src[xIn, z] - src[xOut, z];
                }
            }
            // вертикальный проход
            for (int x = 0; x < res; x++)
            {
                float sum = 0f;
                for (int z = -rad; z <= rad; z++) sum += tmp[x, Mathf.Clamp(z, 0, res - 1)];
                for (int z = 0; z < res; z++)
                {
                    dst[x, z] = sum / win;
                    int zOut = Mathf.Clamp(z - rad, 0, res - 1);
                    int zIn = Mathf.Clamp(z + rad + 1, 0, res - 1);
                    sum += tmp[x, zIn] - tmp[x, zOut];
                }
            }
            return dst;
        }

        private static List<Disk> BuildDisks()
        {
            var disks = new List<Disk>
            {
                new Disk { x = 35044f, z = 49744f, r = 3000f },   // Secund (живой корень сцены)
                new Disk { x = 15733f, z = 61731f, r = 2000f },   // Secund по occlusion-доку (страховка до A5)
                new Disk { x = 4428f, z = 2931f, r = 2000f },     // Tertius occlusion
                new Disk { x = 76842f, z = 70471f, r = 2000f },   // Quartus occlusion
                new Disk { x = 56538f, z = 24629f, r = 2000f },   // мега-ферма
            };
            var primum = GameObject.Find("PRIMUM");
            if (primum != null) disks.Add(new Disk { x = primum.transform.position.x, z = primum.transform.position.z, r = 3000f });
            else disks.Add(new Disk { x = 40000f, z = 40000f, r = 3000f });
            var farms = GameObject.Find("Primum_farms");
            if (farms != null)
            {
                for (int i = 0; i < farms.transform.childCount; i++)
                {
                    var child = farms.transform.GetChild(i);
                    Bounds? b = null;
                    foreach (var r in child.GetComponentsInChildren<Renderer>())
                        b = b == null ? r.bounds : BoundsUnion(b.Value, r.bounds);
                    if (b == null) continue;
                    float halfDiag = 0.5f * Mathf.Sqrt(b.Value.size.x * b.Value.size.x + b.Value.size.z * b.Value.size.z);
                    float rad = Mathf.Clamp(halfDiag + 1000f, 2500f, 4000f);
                    disks.Add(new Disk { x = b.Value.center.x, z = b.Value.center.z, r = rad });
                }
            }
            return disks;
        }

        private static Bounds BoundsUnion(Bounds a, Bounds b)
        {
            a.Encapsulate(b.min);
            a.Encapsulate(b.max);
            return a;
        }

        private static float[,] BuildRuinFactor(int res, float cell)
        {
            var f = new float[res, res];
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++) f[x, z] = 1f;
            var ruins = GameObject.Find("RuinsValleys");
            if (ruins == null) return f;
            int radCells = Mathf.CeilToInt(800f / cell);
            for (int i = 0; i < ruins.transform.childCount; i++)
            {
                Vector3 p = ruins.transform.GetChild(i).position;
                int cx = Mathf.RoundToInt(p.x / cell), cz = Mathf.RoundToInt(p.z / cell);
                for (int ix = Mathf.Max(0, cx - radCells); ix <= Mathf.Min(res - 1, cx + radCells); ix++)
                    for (int iz = Mathf.Max(0, cz - radCells); iz <= Mathf.Min(res - 1, cz + radCells); iz++)
                    {
                        float dx = ix * cell - p.x, dz = iz * cell - p.z;
                        float d = Mathf.Sqrt(dx * dx + dz * dz);
                        float v = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - 400f) / 400f)); // 0 внутри 400м (без карва), 1 снаружи 800м
                        if (v < f[ix, iz]) f[ix, iz] = v;
                    }
            }
            return f;
        }

        private static float MaskFactor(float wx, float wz, float oldWorldH, List<Disk> disks)
        {
            float m = 1f;
            float gate = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((oldWorldH - 1400f) / 300f));
            m = Mathf.Min(m, gate);
            float edgeDist = Mathf.Min(Mathf.Min(wx, wz), Mathf.Min(80000f - wx, 80000f - wz));
            m = Mathf.Min(m, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edgeDist / 2000f)));
            foreach (var d in disks)
            {
                float dx = wx - d.x, dz = wz - d.z;
                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                if (dist > d.r + 1500f) continue;
                float v = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((dist - d.r) / 1500f));
                if (v < m) m = v;
            }
            {
                float seg = DistToSegment(wx, wz, 40246f, 40007f, 45437f, 39873f);
                float v = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((seg - 1000f) / 1500f));
                if (v < m) m = v;
            }
            return m;
        }

        private static float DistToSegment(float px, float pz, float ax, float az, float bx, float bz)
        {
            float abx = bx - ax, abz = bz - az;
            float t = Mathf.Clamp01(((px - ax) * abx + (pz - az) * abz) / (abx * abx + abz * abz));
            float dx = px - (ax + abx * t), dz = pz - (az + abz * t);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
#endif
