// HimalayaEastRaise.cs (T-HIMALAYA01 этап 3) — подъём ферм с террейном площадки ниже 1860 м:
// поселения не должны быть ниже 1850 (решение пользователя). Террейн, корень фермы и якорь
// станции сдвигаются на одну delta; опоры V2 пересобираются по новому террейну.
// Меню: ProjectC/World/Himalaya East/10. Raise Farms Below 1860 (terrain+farming+station).

using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectC.EditorTools.HimalayaEast
{
    public static partial class HimalayaEastBuilder
    {
        internal const float MinFarmTerrain = 1870f; // 1850 минимум поселения + запас 20 м (интерполяция/маска съедают метры)

        [MenuItem("ProjectC/World/Himalaya East/10. Raise Farms Below 1870 (terrain+farming+station)", false, 10)]
        public static void RaiseMenu()
        {
            Debug.Log(RaiseFarmsBelow1860());
        }

        private sealed class RaiseItem
        {
            public FarmSite Site;
            public Transform Farm;
            public Transform Station;
            public float TerrainBefore;
            public float Delta;
            public Bounds Footprint;
        }

        /// <summary>Поднять каждую ферму с террейном площадки &lt;1860 вместе с террейном:
        /// вес террейна — прямоугольник footprint+120 м (полный) с растушёвкой 650 м и защитной
        /// маской поселений/старых коридоров; корень фермы и якорь станции += delta; опоры V2
        /// под поднятыми фермами пересобираются. Коридоры после подъёма перерезать меню 7.</summary>
        public static string RaiseFarmsBelow1860(IEnumerable<string> onlyCodes = null)
        {
            var layout = BuildLayout();
            var worldRoot = GameObject.Find("WorldRoot_0_0");
            if (worldRoot == null) return "[HimalayaEast] ERROR: WorldRoot_0_0 не найден";
            var containerT = worldRoot.transform.Find(ContainerName);
            if (containerT == null) return "[HimalayaEast] ERROR: контейнер ферм не найден";
            string assetPath = AssetDatabase.GUIDToAssetPath(TerrainGuid);
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(assetPath);
            if (data == null) return "[HimalayaEast] ERROR: TerrainData не найден";
            int res = data.heightmapResolution;
            float cell = data.size.x / (res - 1);
            var srcN = data.GetHeights(0, 0, res, res);
            var h = new float[res, res];
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                    h[x, z] = srcN[z, x] * data.size.y;

            // Защитная маска: 1 — можно трогать (как в GradeCorridors).
            var mask = new float[res, res];
            for (int x = 0; x < res; x++) for (int z = 0; z < res; z++) mask[x, z] = 1f;
            foreach (var p in ProtectedSettlements)
                ApplyDiscMask(mask, res, cell, p.C.x, p.C.y, p.R, p.R + 1500f);
            foreach (var route in ExistingRoutePts)
                for (int i = 0; i + 1 < route.Length; i++)
                    ApplySegmentMask(mask, res, cell, route[i], route[i + 1], 800f, 2200f);

            // Дельты считаем по исходным высотам (до правок).
            var items = new List<RaiseItem>();
            var sb = new StringBuilder();
            var only = onlyCodes != null ? new HashSet<string>(onlyCodes) : null;
            foreach (var s in layout.Sites)
            {
                if (only != null && !only.Contains(s.Code)) continue;
                var farm = containerT.Find("Farm_" + s.Code.Replace("-", "_"));
                if (farm == null) { sb.AppendLine($"  {s.Code}: ФЕРМА НЕ НАЙДЕНА"); continue; }
                float terr = SampleFinalHeight(farm.position.x, farm.position.z);
                if (terr >= MinFarmTerrain) continue;
                var rends = farm.GetComponentsInChildren<Renderer>(false);
                if (rends.Length == 0) { sb.AppendLine($"  {s.Code}: нет рендереров — пропуск"); continue; }
                var fp = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) fp.Encapsulate(rends[i].bounds);
                items.Add(new RaiseItem
                {
                    Site = s,
                    Farm = farm,
                    Station = FindStationAnchor(worldRoot.transform, s.Code),
                    TerrainBefore = terr,
                    Delta = MinFarmTerrain - terr,
                    Footprint = fp,
                });
            }
            if (items.Count == 0) return "[HimalayaEast] Raise: ферм ниже 1860 нет — ничего не сделано";

            // Поле подъёма террейна (максимум по фермам на ячейку).
            var raise = new float[res, res];
            foreach (var it in items)
            {
                float minX = it.Footprint.min.x - 120f, maxX = it.Footprint.max.x + 120f;
                float minZ = it.Footprint.min.z - 120f, maxZ = it.Footprint.max.z + 120f;
                float inf = 120f + 650f;
                int x0 = Mathf.Max(0, Mathf.FloorToInt((it.Footprint.min.x - inf) / cell));
                int x1 = Mathf.Min(res - 1, Mathf.CeilToInt((it.Footprint.max.x + inf) / cell));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((it.Footprint.min.z - inf) / cell));
                int z1 = Mathf.Min(res - 1, Mathf.CeilToInt((it.Footprint.max.z + inf) / cell));
                for (int x = x0; x <= x1; x++)
                {
                    float px = x * cell;
                    float dx = px < minX ? minX - px : (px > maxX ? px - maxX : 0f);
                    for (int z = z0; z <= z1; z++)
                    {
                        if (mask[x, z] <= 0f) continue;
                        float pz = z * cell;
                        float dz = pz < minZ ? minZ - pz : (pz > maxZ ? pz - maxZ : 0f);
                        float d = Mathf.Sqrt(dx * dx + dz * dz);
                        if (d >= 650f) continue;
                        float w = (1f - S01(0f, 650f, d)) * mask[x, z];
                        float v = it.Delta * w;
                        if (v > raise[x, z]) raise[x, z] = v;
                    }
                }
            }
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                    h[x, z] += raise[x, z];

            var norm = new float[res, res];
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                    norm[z, x] = h[x, z] / data.size.y;
            data.SetHeights(0, 0, norm);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();

            // Корни ферм + якоря станций едут на ту же delta; опоры пересобираются по новому террейну.
            float maxDelta = 0f;
            foreach (var it in items)
            {
                maxDelta = Mathf.Max(maxDelta, it.Delta);
                Undo.RecordObject(it.Farm, "HimalayaEast raise farm");
                it.Farm.position += Vector3.up * it.Delta;
                string stInfo = "станция НЕ НАЙДЕНА";
                if (it.Station != null)
                {
                    Undo.RecordObject(it.Station, "HimalayaEast raise station");
                    it.Station.position += Vector3.up * it.Delta;
                    stInfo = "станция +" + it.Delta.ToString("F0");
                }
                string sup = ProjectC.EditorTools.FarmPlatformSupportV2Tool.Build(it.Farm.gameObject);
                int nl = sup.IndexOf(System.Environment.NewLine);
                string supFirst = nl > 0 ? sup.Substring(0, nl) : sup;
                sb.AppendLine($"  {it.Site.Code}: террейн {it.TerrainBefore:F0} -> {MinFarmTerrain:F0} (delta +{it.Delta:F0}), {stInfo} | {supFirst}");
            }
            EditorSceneManager.MarkSceneDirty(worldRoot.scene);
            EditorSceneManager.SaveScene(worldRoot.scene);
            sb.Insert(0, $"[HimalayaEast] RaiseBelow1870: поднято ферм={items.Count}, макс.delta={maxDelta:F0} м. Далее: GradeCorridors (меню 7) + Audit (меню 5).\n");
            return sb.ToString();
        }
    }
}
