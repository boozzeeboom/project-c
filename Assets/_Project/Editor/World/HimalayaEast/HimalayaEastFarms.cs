// HimalayaEastFarms.cs (T-HIMALAYA01) — генерация/постановка ферм веток, паромные маршруты, аудит.
// Дизайн: docs/dev/T-HIMALAYA01_EAST_BRANCHES.md. Меню: ProjectC/World/Himalaya East/3..6.
// Всё под WorldRoot_0_0 (Floating Origin везёт бесплатно: фермы-контейнер, якоря, ветки).

using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectC.Editor.FarmGenerator;
using ProjectC.World.Parom;

namespace ProjectC.EditorTools.HimalayaEast
{
    public static partial class HimalayaEastBuilder
    {
        private const string GeneratedFolder = "Assets/_Project/Prefabs/City/Farms/Generated";
        private const string StationFarmPrefabPath = "Assets/_Project/Prefabs/Stations/Parom/ParomStation_Farm.prefab";

        // ---------------- Меню 3: фермы ----------------

        [MenuItem("ProjectC/World/Himalaya East/3. Generate + Place Farms (ALL)", false, 3)]
        public static void PlaceAllMenu()
        {
            Debug.Log(PlaceFarms("ALL"));
        }

        /// <summary>Постановка ферм по селектору: ALL | CENTRALS | B1..B10 (только ветка) | код "3-4".
        /// Идемпотентно: существующие инстансы пропускаются. Возвращает сводку.</summary>
        public static string PlaceFarms(string selector)
        {
            var layout = BuildLayout();
            var worldRoot = GameObject.Find("WorldRoot_0_0");
            if (worldRoot == null) return "[HimalayaEast] ERROR: WorldRoot_0_0 не найден (нужна открытая WorldScene_0_0)";
            var containerT = worldRoot.transform.Find(ContainerName);
            if (containerT == null)
            {
                var c = new GameObject(ContainerName);
                c.transform.SetParent(worldRoot.transform, false);
                containerT = c.transform;
            }

            var sites = new List<FarmSite>();
            string sel = (selector ?? "ALL").ToUpperInvariant();
            var codeSet = new HashSet<string>();
            foreach (var part in sel.Split(','))
            {
                string p = part.Trim();
                if (p.Length > 0) codeSet.Add(p);
            }
            foreach (var s in layout.Sites)
            {
                bool take =
                    sel == "ALL" ||
                    (sel == "CENTRALS" && s.IsCentral) ||
                    (sel.StartsWith("B") && !s.IsCentral && ("B" + s.CentralIndex) == sel) ||
                    codeSet.Contains(s.Code.ToUpperInvariant());
                if (take) sites.Add(s);
            }

            var sb = new StringBuilder();
            int placed = 0, skipped = 0, failed = 0, towers = 0;
            foreach (var site in sites)
            {
                string instName = "Farm_" + site.Code.Replace("-", "_");
                string prefabPath = GeneratedFolder + "/FARM_GEN_" + site.NamespaceId + ".prefab";
                if (containerT.Find(instName) != null) { skipped++; continue; }

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null)
                {
                    var settings = new FarmGenerationSettings
                    {
                        seed = site.Seed,
                        namespaceId = site.NamespaceId,
                        displayName = site.DisplayName,
                        theme = site.Theme,
                        randomTheme = false,
                        houses = site.Houses,
                        industrial = site.Industrial,
                        dockPads = site.Pads,
                        propsPerPlatform = 8,
                    };
                    var report = FarmGenerator.Generate(settings);
                    if (!report.Ok)
                    {
                        failed++;
                        Debug.LogError($"[HimalayaEast] генерация {site.Code} провалена:\n" + string.Join("\n", report.problems));
                        continue;
                    }
                    AssetDatabase.Refresh();
                    prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    if (prefab == null) { failed++; Debug.LogError($"[HimalayaEast] префаб {site.Code} не загрузился после генерации: {prefabPath}"); continue; }
                }

                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, containerT);
                if (inst == null) { failed++; continue; }
                inst.name = instName;
                float y = SampleFinalHeight(site.XZ.x, site.XZ.y) + FarmLift(site);
                inst.transform.position = new Vector3(site.XZ.x, y, site.XZ.y);
                inst.transform.rotation = Quaternion.Euler(0f, site.YawDeg, 0f);

                string sup = FarmPlatformSupportTool.Build(inst);
                if (sup != null && sup.IndexOf("ERROR", StringComparison.Ordinal) >= 0)
                    Debug.LogError($"[HimalayaEast] опоры {site.Code}: {sup}");
                string act = FarmPlatformSupportTool.Activate(inst);
                if (act != null && act.IndexOf("ERROR", StringComparison.Ordinal) >= 0)
                    Debug.LogError($"[HimalayaEast] активация опор {site.Code}: {act}");
                placed++;
                Debug.Log($"[HimalayaEast] поставлена {site.Code} ({site.Role}, {site.Theme}) XZ=({site.XZ.x:F0},{site.XZ.y:F0}) Y={y:F0}");
                if (placed % 5 == 0) EditorSceneManager.SaveScene(inst.scene);
            }
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            sb.AppendLine($"[HimalayaEast] PlaceFarms({selector}): sites={sites.Count} placed={placed} skipped={skipped} failed={failed}");
            return sb.ToString();
        }

        [MenuItem("ProjectC/World/Himalaya East/3b. Rebuild Supports (ALL)", false, 35)]
        public static void RebuildSupportsMenu()
        {
            Debug.Log(RebuildSupports("ALL"));
        }

        /// <summary>Перепечь адаптивные опоры уже поставленных ферм (после перескульптуры террейна).
        /// Корень фермы при этом пересаживается на террейн+6 по центру штампа.</summary>
        public static string RebuildSupports(string selector)
        {
            var layout = BuildLayout();
            var worldRoot = GameObject.Find("WorldRoot_0_0");
            if (worldRoot == null) return "[HimalayaEast] ERROR: WorldRoot_0_0 не найден";
            var containerT = worldRoot.transform.Find(ContainerName);
            if (containerT == null) return "[HimalayaEast] ERROR: контейнер ферм не найден";
            string sel = (selector ?? "ALL").ToUpperInvariant();
            var codeSet = new HashSet<string>();
            foreach (var part in sel.Split(',')) { string p = part.Trim(); if (p.Length > 0) codeSet.Add(p); }
            int done = 0, missing = 0, errors = 0;
            foreach (var s in layout.Sites)
            {
                bool take = sel == "ALL" || (sel == "CENTRALS" && s.IsCentral) ||
                            (sel.StartsWith("B") && !s.IsCentral && ("B" + s.CentralIndex) == sel) ||
                            codeSet.Contains(s.Code.ToUpperInvariant());
                if (!take) continue;
                var inst = containerT.Find("Farm_" + s.Code.Replace("-", "_"));
                if (inst == null) { missing++; continue; }
                float y = SampleFinalHeight(s.XZ.x, s.XZ.y) + FarmLift(s);
                inst.position = new Vector3(s.XZ.x, y, s.XZ.y);
                string sup = FarmPlatformSupportTool.Build(inst.gameObject);
                if (sup != null && sup.IndexOf("ERROR", StringComparison.Ordinal) >= 0) { errors++; Debug.LogError($"[HimalayaEast] опоры {s.Code}: {sup}"); }
                string act = FarmPlatformSupportTool.Activate(inst.gameObject);
                if (act != null && act.IndexOf("ERROR", StringComparison.Ordinal) >= 0) { errors++; Debug.LogError($"[HimalayaEast] активация опор {s.Code}: {act}"); }
                done++;
            }
            EditorSceneManager.MarkSceneDirty(worldRoot.scene);
            EditorSceneManager.SaveScene(worldRoot.scene);
            return $"[HimalayaEast] RebuildSupports({selector}): done={done} missing={missing} errors={errors}";
        }

        /// <summary>Подъём фермы над террейном (м): настилы висят на адаптивных башнях до скалы,
        /// как у ручных ферм Примума (просветы 18–269 м). Детерминированно по сиду фермы.</summary>
        private static float FarmLift(FarmSite s) => 24f + (s.Seed % 17);

        // ---------------- Меню 4: паромы ----------------

        [MenuItem("ProjectC/World/Himalaya East/4. Build Ferry Routes", false, 4)]
        public static void BuildRoutesMenu()
        {
            Debug.Log(BuildFerryRoutes());
        }

        public static string BuildFerryRoutes()
        {
            var layout = BuildLayout();
            var worldRoot = GameObject.Find("WorldRoot_0_0");
            if (worldRoot == null) return "[HimalayaEast] ERROR: WorldRoot_0_0 не найден";
            var sb = new StringBuilder();
            int anchorsCreated = 0, routesCreated = 0, routesSkipped = 0;

            // Префабы кабинок и материал троса — с существующих веток (ParomRoute_01/02 не меняем).
            var route01 = worldRoot.transform.Find("ParomRoute_01");
            var route02 = worldRoot.transform.Find("ParomRoute_02");
            GameObject cityTrolley = route01 != null ? ReadRef(route01, "ParomRoute", "_trolleyPrefab") as GameObject : null;
            GameObject farmTrolley = route02 != null ? ReadRef(route02, "ParomRoute", "_trolleyPrefab") as GameObject : null;
            Material cableMat = route01 != null ? ReadRef(route01, "ParomRoute", "_cableMaterial") as Material : null;

            // Якоря центральных станций 1-0…10-0.
            var centralDirs = CentralRouteDirs(layout);
            var centralAnchors = new Dictionary<int, Transform>();
            for (int k = 1; k <= 10; k++)
            {
                var site = layout.Centrals[k - 1];
                centralAnchors[k] = GetOrCreateAnchor(site, centralDirs[k], worldRoot.transform, ref anchorsCreated);
            }

            // Центральная ветка: старт — существующий якорь Parom_C_End на 0-0 (только ссылка).
            var start0 = route01 != null ? route01.Find("Parom_C_End") : null;
            if (start0 == null) { sb.AppendLine("[HimalayaEast] ERROR: ParomRoute_01/Parom_C_End не найден — центральная ветка не строится"); }
            else
            {
                var anchors = new List<Transform> { start0 };
                for (int k = 1; k <= 10; k++) anchors.Add(centralAnchors[k]);
                if (CreateRoute(worldRoot.transform, "ParomRoute_Central", cityTrolley, cableMat, anchors, 11f, 30f, "Parom_Central_0_10")) routesCreated++;
                else routesSkipped++;
            }

            // Веточные ветки от каждой центральной станции.
            foreach (var kv in layout.Branches)
            {
                int k = kv.Key;
                var branch = kv.Value;
                if (branch.Count == 0) { sb.AppendLine($"[HimalayaEast] ветка {k}: пуста, маршрут не строится"); continue; }
                var anchors = new List<Transform> { centralAnchors[k] };
                for (int i = 0; i < branch.Count; i++)
                {
                    var next = i + 1 < branch.Count ? branch[i + 1].XZ : branch[i].XZ + (branch[i].XZ - (i == 0 ? layout.Centrals[k - 1].XZ : branch[i - 1].XZ));
                    var prev = i == 0 ? layout.Centrals[k - 1].XZ : branch[i - 1].XZ;
                    var dir = (next - prev).normalized;
                    anchors.Add(GetOrCreateAnchor(branch[i], dir, worldRoot.transform, ref anchorsCreated));
                }
                if (CreateRoute(worldRoot.transform, "ParomRoute_Branch_" + k, farmTrolley, cableMat, anchors, 9f, 20f, "Parom_Branch_" + k + "_0")) routesCreated++;
                else routesSkipped++;
            }

            EditorSceneManager.MarkSceneDirty(worldRoot.scene);
            EditorSceneManager.SaveScene(worldRoot.scene);
            sb.AppendLine($"[HimalayaEast] BuildFerryRoutes: routesCreated={routesCreated} routesSkipped={routesSkipped} anchorsCreated={anchorsCreated}");
            return sb.ToString();
        }

        private static bool CreateRoute(Transform worldRoot, string name, GameObject trolleyPrefab, Material cableMat,
            List<Transform> anchors, float speed, float dwell, string routeId)
        {
            if (worldRoot.Find(name) != null)
            {
                Debug.Log($"[HimalayaEast] ветка {name} уже существует — пропуск");
                return false;
            }
            var go = new GameObject(name);
            go.transform.SetParent(worldRoot, false);
            var route = go.AddComponent<ParomRoute>(); // NetworkObject подтянется (RequireComponent)
            var so = new SerializedObject(route);
            so.FindProperty("_startAnchor").objectReferenceValue = anchors[0];
            var inter = so.FindProperty("_intermediateAnchors");
            inter.arraySize = Mathf.Max(anchors.Count - 2, 0);
            for (int i = 1; i + 1 < anchors.Count; i++)
                inter.GetArrayElementAtIndex(i - 1).objectReferenceValue = anchors[i];
            so.FindProperty("_endAnchor").objectReferenceValue = anchors[anchors.Count - 1];
            so.FindProperty("_trolleyPrefab").objectReferenceValue = trolleyPrefab;
            so.FindProperty("_cabinHangDepth").floatValue = 4f;
            so.FindProperty("_speedMetersPerSecond").floatValue = speed;
            so.FindProperty("_dwellSeconds").floatValue = dwell;
            so.FindProperty("_cableMaterial").objectReferenceValue = cableMat;
            so.FindProperty("_routeId").stringValue = routeId;
            so.FindProperty("_previewWhenOffline").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            route.RebuildCables();
            Debug.Log($"[HimalayaEast] ветка {name}: станций={anchors.Count} routeId={routeId}");
            return true;
        }

        private static Dictionary<int, Vector2> CentralRouteDirs(LayoutData layout)
        {
            var pts = new List<Vector2> { new Vector2(45402f, 39668f) };
            foreach (var c in layout.Centrals) pts.Add(c.XZ);
            var dirs = new Dictionary<int, Vector2>();
            for (int k = 1; k <= 10; k++)
            {
                var prev = pts[k - 1];
                var next = k < 10 ? pts[k + 1] : pts[k] + (pts[k] - pts[k - 1]);
                dirs[k] = (next - prev).normalized;
            }
            return dirs;
        }

        private static Transform GetOrCreateAnchor(FarmSite site, Vector2 routeDirXZ, Transform worldRoot, ref int anchorsCreated)
        {
            string name = "Station_" + site.Code.Replace("-", "_");
            var existing = FindStationAnchor(worldRoot, site.Code);
            if (existing != null) return existing;

            var go = new GameObject(name);
            go.transform.SetParent(StationsParent(worldRoot, true), false);

            // Точка у кромки фермы: центр bounds + перпендикулярно маршруту на пол-диагонали.
            Vector2 centerXZ = site.XZ;
            float deckY = SampleFinalHeight(site.XZ.x, site.XZ.y) + 6f;
            var containerT = worldRoot.Find(ContainerName);
            var farmInst = containerT != null ? containerT.Find("Farm_" + site.Code.Replace("-", "_")) : null;
            float halfDiag = 90f;
            if (farmInst != null)
            {
                Bounds b = new Bounds(); bool has = false;
                foreach (var r in farmInst.GetComponentsInChildren<Renderer>())
                {
                    if (!has) { b = r.bounds; has = true; }
                    else { b.Encapsulate(r.bounds.min); b.Encapsulate(r.bounds.max); }
                }
                if (has)
                {
                    centerXZ = new Vector2(b.center.x, b.center.z);
                    halfDiag = 0.5f * Mathf.Sqrt(b.size.x * b.size.x + b.size.z * b.size.z);
                }
                foreach (Transform t in farmInst.GetComponentsInChildren<Transform>())
                    if (t.name.StartsWith("Market_zone_")) { deckY = t.position.y; break; }
            }
            float sideSign = ((site.CentralIndex + site.BranchIndex) % 2 == 0) ? 1f : -1f;
            var perp = new Vector2(-routeDirXZ.y, routeDirXZ.x) * sideSign;
            float off = Mathf.Clamp(halfDiag * 0.72f + 16f, 55f, 190f);
            var anchorXZ = centerXZ + perp * off;
            go.transform.position = new Vector3(anchorXZ.x, deckY + 4.2f, anchorXZ.y);
            float yaw = Mathf.Atan2(routeDirXZ.x, routeDirXZ.y) * Mathf.Rad2Deg;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            var station = go.AddComponent<ParomStation>();
            var so = new SerializedObject(station);
            so.FindProperty("_visualPrefab").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>(StationFarmPrefabPath);
            so.FindProperty("_localOffset").vector3Value = new Vector3(0f, -0.9f, 0f);
            so.FindProperty("_yawOffsetDegrees").floatValue = 0f;
            so.FindProperty("_visualScale").floatValue = 1f;
            so.FindProperty("_showPreviewInEditor").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            anchorsCreated++;
            Debug.Log($"[HimalayaEast] якорь {name} ({site.Code}) pos={go.transform.position}");
            return go.transform;
        }

        private static UnityEngine.Object ReadRef(Transform root, string compType, string prop)
        {
            var comp = root.GetComponent(compType);
            if (comp == null) return null;
            var so = new SerializedObject(comp);
            var p = so.FindProperty(prop);
            return p != null ? p.objectReferenceValue : null;
        }

        // ---------------- Меню 5: аудит ----------------

        [MenuItem("ProjectC/World/Himalaya East/5. Audit Himalaya East", false, 5)]
        public static void AuditMenu()
        {
            Debug.Log(AuditHimalayaEast());
        }

        public static string AuditHimalayaEast()
        {
            var layout = BuildLayout();
            var worldRoot = GameObject.Find("WorldRoot_0_0");
            var sb = new StringBuilder();
            if (worldRoot == null) return "[HimalayaEast] ERROR: WorldRoot_0_0 не найден";
            var containerT = worldRoot.transform.Find(ContainerName);
            int placedCount = 0;
            float minGap = float.MaxValue, maxGap = float.MinValue;
            foreach (var s in layout.Sites)
            {
                var inst = containerT != null ? containerT.Find("Farm_" + s.Code.Replace("-", "_")) : null;
                if (inst == null) { sb.AppendLine($"  NOT PLACED {s.Code}"); continue; }
                placedCount++;
                float gap = inst.position.y - SampleFinalHeight(s.XZ.x, s.XZ.y);
                minGap = Mathf.Min(minGap, gap); maxGap = Mathf.Max(maxGap, gap);
            }
            sb.AppendLine($"[HimalayaEast] AUDIT фермы: поставлено {placedCount}/{layout.Sites.Count}, зазор корень−террейн [{minGap:F1}..{maxGap:F1}] м");

            // Защищённые центры: высота террейна не должна была измениться (замер до скульптуры).
            var expected = new Dictionary<string, float>
            {
                { "PRIMUM", 2495f }, { "Farm0_0", 2392f }, { "Farm0_1", 2245f }, { "Farm0_2", 1871f },
                { "Farm0_3", 2292f }, { "Farm0_4", 1801f }, { "MegaFarm", 1055f }, { "Secund", 1158f },
            };
            foreach (var p in ProtectedSettlements)
            {
                float now = SampleFinalHeight(p.C.x, p.C.y);
                float exp = expected.TryGetValue(p.Name, out var e) ? e : float.NaN;
                sb.AppendLine($"  protect {p.Name}: террейн={now:F0} (было≈{exp:F0}) Δ={now - exp:F1}");
            }

            // Просветы тросов над террейном по всем новым веткам.
            var routeNames = new List<string> { "ParomRoute_Central" };
            for (int k = 1; k <= 10; k++) routeNames.Add("ParomRoute_Branch_" + k);
            foreach (var rn in routeNames)
            {
                var rt = worldRoot.transform.Find(rn);
                if (rt == null) { sb.AppendLine($"  route {rn}: НЕ НАЙДЕНА"); continue; }
                var anchors = ReadRouteAnchors(rt);
                float minClear = float.MaxValue;
                for (int i = 0; i + 1 < anchors.Count; i++)
                {
                    var a = anchors[i].position; var b = anchors[i + 1].position;
                    float segLen = Vector3.Distance(a, b);
                    int steps = Mathf.Max(2, Mathf.FloorToInt(segLen / 150f));
                    for (int sIdx = 0; sIdx <= steps; sIdx++)
                    {
                        float t = sIdx / (float)steps;
                        float cableY = Mathf.Lerp(a.y, b.y, t) - Mathf.Sin(Mathf.PI * t) * segLen * 0.05f;
                        float terrY = SampleFinalHeight(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.z, b.z, t));
                        minClear = Mathf.Min(minClear, cableY - terrY);
                    }
                }
                sb.AppendLine($"  route {rn}: станций={anchors.Count} мин.просвет троса над террейном={minClear:F0} м {(minClear < 25f ? "⚠ НИЗКО" : "")}");
            }
            return sb.ToString();
        }

        private static List<Transform> ReadRouteAnchors(Transform routeRoot)
        {
            var list = new List<Transform>();
            var comp = routeRoot.GetComponent("ParomRoute");
            if (comp == null) return list;
            var so = new SerializedObject(comp);
            var start = so.FindProperty("_startAnchor")?.objectReferenceValue as Transform;
            if (start != null) list.Add(start);
            var inter = so.FindProperty("_intermediateAnchors");
            if (inter != null)
                for (int i = 0; i < inter.arraySize; i++)
                {
                    var t = inter.GetArrayElementAtIndex(i).objectReferenceValue as Transform;
                    if (t != null) list.Add(t);
                }
            var end = so.FindProperty("_endAnchor")?.objectReferenceValue as Transform;
            if (end != null && end != start) list.Add(end);
            return list;
        }

        [MenuItem("ProjectC/World/Himalaya East/8. Adjust Station Sides (clearance)", false, 8)]
        public static void AdjustSidesMenu()
        {
            Debug.Log(AdjustStationSides());
        }

        /// <summary>Станции стоят у кромки фермы с одной стороны; если трос подходит со стороны
        /// подъёма склона, террейн у станции выше троса. Пробуем зеркальную сторону фермы и
        /// оставляем ту, где минимальный просвет по обоим инцидентным сегментам лучше.</summary>
        public static string AdjustStationSides()
        {
            var layout = BuildLayout();
            var worldRoot = GameObject.Find("WorldRoot_0_0");
            if (worldRoot == null) return "[HimalayaEast] ERROR: WorldRoot_0_0 не найден";
            var containerT = worldRoot.transform.Find(ContainerName);
            var siteByCode = new Dictionary<string, FarmSite>();
            foreach (var s in layout.Sites) siteByCode[s.Code] = s;

            var routeNames = new List<string> { "ParomRoute_Central" };
            for (int k = 1; k <= 10; k++) routeNames.Add("ParomRoute_Branch_" + k);
            var usage = new Dictionary<Transform, List<KeyValuePair<List<Vector3>, int>>>();
            foreach (var rn in routeNames)
            {
                var rt = worldRoot.transform.Find(rn);
                if (rt == null) continue;
                var anchors = ReadRouteAnchors(rt);
                var positions = new List<Vector3>();
                foreach (var a in anchors) positions.Add(a.position);
                for (int i = 0; i < anchors.Count; i++)
                {
                    if (!usage.TryGetValue(anchors[i], out var list)) { list = new List<KeyValuePair<List<Vector3>, int>>(); usage[anchors[i]] = list; }
                    list.Add(new KeyValuePair<List<Vector3>, int>(positions, i));
                }
            }

            float EvalClearance(List<KeyValuePair<List<Vector3>, int>> uses, Vector3 cand)
            {
                float worst = float.MaxValue;
                foreach (var u in uses)
                {
                    var pos = new List<Vector3>(u.Key);
                    int idx = u.Value;
                    pos[idx] = cand;
                    for (int seg = idx - 1; seg <= idx; seg++)
                    {
                        if (seg < 0 || seg + 1 >= pos.Count) continue;
                        var a = pos[seg]; var b = pos[seg + 1];
                        float segLen = Vector3.Distance(a, b);
                        int steps = Mathf.Max(2, Mathf.FloorToInt(segLen / 120f));
                        for (int si = 0; si <= steps; si++)
                        {
                            float t = si / (float)steps;
                            float cableY = Mathf.Lerp(a.y, b.y, t) - Mathf.Sin(Mathf.PI * t) * segLen * 0.05f;
                            float clear = cableY - SampleFinalHeight(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.z, b.z, t));
                            if (clear < worst) worst = clear;
                        }
                    }
                }
                return worst;
            }

            var sb = new StringBuilder();
            int flips = 0;
            foreach (var kv in usage)
            {
                var anchorT = kv.Key;
                if (!anchorT.name.StartsWith("Station_")) continue; // общий якорь 0-0 не трогаем
                string code = anchorT.name.Substring("Station_".Length).Replace("_", "-");
                if (!siteByCode.TryGetValue(code, out var site)) continue;
                Vector2 centerXZ = site.XZ;
                var farmInst = containerT != null ? containerT.Find("Farm_" + code.Replace("-", "_")) : null;
                if (farmInst != null)
                {
                    Bounds b = new Bounds(); bool has = false;
                    foreach (var r in farmInst.GetComponentsInChildren<Renderer>())
                    {
                        if (!has) { b = r.bounds; has = true; }
                        else { b.Encapsulate(r.bounds.min); b.Encapsulate(r.bounds.max); }
                    }
                    if (has) centerXZ = new Vector2(b.center.x, b.center.z);
                }
                var cur = anchorT.position;
                var cand = new Vector3(2f * centerXZ.x - cur.x, cur.y, 2f * centerXZ.y - cur.z);
                float curClear = EvalClearance(kv.Value, cur);
                float mirClear = EvalClearance(kv.Value, cand);
                if (mirClear > curClear + 5f)
                {
                    anchorT.position = cand;
                    var first = kv.Value[0];
                    var pos = first.Key;
                    int idx = first.Value;
                    Vector3 dirV = pos[Mathf.Min(idx + 1, pos.Count - 1)] - pos[Mathf.Max(idx - 1, 0)];
                    float yaw = Mathf.Atan2(dirV.x, dirV.z) * Mathf.Rad2Deg;
                    anchorT.rotation = Quaternion.Euler(0f, yaw, 0f);
                    flips++;
                    sb.AppendLine($"  flip {anchorT.name} ({code}): просвет {curClear:F0} -> {mirClear:F0} м");
                }
            }
            EditorSceneManager.MarkSceneDirty(worldRoot.scene);
            EditorSceneManager.SaveScene(worldRoot.scene);
            sb.Insert(0, $"[HimalayaEast] AdjustStationSides: перевёрнуто станций={flips}\n");
            return sb.ToString();
        }

        [MenuItem("ProjectC/World/Himalaya East/9. Fix Station (пилот 1-0)", false, 9)]
        public static void FixStationPilotMenu()
        {
            Debug.Log(FixStation("1-0"));
        }

        /// <summary>Фикс станции (пилот 1-0 + раскатка): игрок должен пройти с палубы фермы
        /// на посадку. Станции стоят у дальнего конца цепочки платформ (у 1-0 юзер сам довёл
        /// станцию к хабу) — соединение делаем от БЛИЖАЙШЕЙ к якорю палубы: если кромка палубы
        /// и платформа станции разнесены > 2 м, якорь сдвигается по XZ к палубе до перехлёста
        /// кромок 0,5 м (Y/поворот не трогаем: кабинка едет за якорем, тросы после раскатки
        /// перемеряются аудитом/резкой коридоров). Под платформу — РОВНО 1 центральная башня V2;
        /// проход: ступени-коллайдеры по линии палуба->станция + отключённые RailCol-панели
        /// перил этой палубы на стыке. Левитирующие пады кораблей опор не получают (по замыслу).</summary>
        public static string FixStation(string code)
        {
            var worldRoot = GameObject.Find("WorldRoot_0_0");
            if (worldRoot == null) return "[HimalayaEast] ERROR: WorldRoot_0_0 не найден";
            var containerT = worldRoot.transform.Find(ContainerName);
            var farm = containerT != null ? containerT.Find("Farm_" + code.Replace("-", "_")) : null;
            var anchor = FindStationAnchor(worldRoot.transform, code);
            if (farm == null) return $"[HimalayaEast] ERROR: ферма {code} не найдена";
            if (anchor == null) return $"[HimalayaEast] ERROR: станция {code} не найдена";
            var prev = anchor.Find("__PREVIEW_StationVisual");
            if (prev == null) return "[HimalayaEast] ERROR: нет превью визуала станции (ParomStation)";

            var sb = new StringBuilder();
            sb.AppendLine($"[HimalayaEast] FixStation {code}: pos={anchor.position} rotY={anchor.rotation.eulerAngles.y:F1}");

            // Ближайшая палуба фермы к якорю — от неё игрок заходит на станцию.
            var platformsGroup = farm.Find("Platforms");
            Transform deckHolder = null;
            float bestDist = float.MaxValue;
            if (platformsGroup != null)
            {
                foreach (Transform h in platformsGroup)
                {
                    if (!h.name.StartsWith("Platform_")) continue;
                    float dd = Vector2.Distance(new Vector2(h.position.x, h.position.z), new Vector2(anchor.position.x, anchor.position.z));
                    if (dd < bestDist) { bestDist = dd; deckHolder = h; }
                }
            }
            if (deckHolder == null) return "[HimalayaEast] ERROR: у фермы нет палуб Platform_*";

            // Уровень ходовой палубы: COL-коллайдер холдера, иначе Y холдера (все палубы на уровне корня).
            float deckWalkY = deckHolder.position.y;
            foreach (var col in deckHolder.GetComponentsInChildren<Collider>(true))
            {
                if (col.name == "COL") { deckWalkY = col.bounds.max.y; break; }
            }

            // Прямоугольник платформы станции в системе якоря (вершины Platform+Cobble детей превью)
            // и высота ходового настила (самый низкий по центруY ребёнок Platform — доска пола).
            var mnL = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var mxL = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            float platMinY = float.MaxValue;
            float floorTopY = float.MinValue;
            float floorCentreY = float.MaxValue;
            foreach (Transform child in prev)
            {
                bool isPlatform = child.name.IndexOf("Platform", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isCobble = child.name.IndexOf("Structure_Cobble", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isPlatform && !isCobble) continue;
                Bounds cb = new Bounds(); bool has = false;
                foreach (var r in child.GetComponentsInChildren<Renderer>(true))
                {
                    if (!has) { cb = r.bounds; has = true; }
                    else { cb.Encapsulate(r.bounds.min); cb.Encapsulate(r.bounds.max); }
                }
                if (!has) continue;
                platMinY = Mathf.Min(platMinY, cb.min.y);
                if (isPlatform && cb.center.y < floorCentreY) { floorCentreY = cb.center.y; floorTopY = cb.max.y; }
                foreach (var mf in child.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    var verts = mf.sharedMesh.vertices;
                    int stride = Mathf.Max(1, verts.Length / 1500);
                    for (int i = 0; i < verts.Length; i += stride)
                    {
                        var lp = anchor.InverseTransformPoint(mf.transform.TransformPoint(verts[i]));
                        mnL = Vector3.Min(mnL, lp); mxL = Vector3.Max(mxL, lp);
                    }
                }
            }
            if (floorTopY == float.MinValue || platMinY == float.MaxValue)
                return "[HimalayaEast] ERROR: не нашёл платформу в превью станции";
            sb.AppendLine($"  платформа станции: низ={platMinY:F2} настил верх={floorTopY:F2} палуба[{deckHolder.name}]WalkY={deckWalkY:F2} подъём={floorTopY - deckWalkY:F2} м rectL={mnL}->{mxL}");

            // Радиус кромки палубы в направлении станции (круг хаба — эллипс, прямоугольная палуба — луч в прямоугольник).
            float CalcEdgeR(Transform holderT, Vector2 dirDeckToAnchor)
            {
                float hx = 9f, hz = 9f;
                var lod = holderT.Find("Visual/LOD1");
                if (lod != null)
                {
                    var mf = lod.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null) { hx = mf.sharedMesh.bounds.extents.x - 0.3f; hz = mf.sharedMesh.bounds.extents.z - 0.3f; }
                }
                Vector3 dl = holderT.InverseTransformDirection(new Vector3(dirDeckToAnchor.x, 0f, dirDeckToAnchor.y));
                dl.y = 0f; dl.Normalize();
                if (holderT.name.IndexOf("Hub", StringComparison.OrdinalIgnoreCase) >= 0)
                    return 1f / Mathf.Sqrt((dl.x / hx) * (dl.x / hx) + (dl.z / hz) * (dl.z / hz));
                float tx = Mathf.Abs(dl.x) > 1e-4f ? hx / Mathf.Abs(dl.x) : float.MaxValue;
                float tz = Mathf.Abs(dl.z) > 1e-4f ? hz / Mathf.Abs(dl.z) : float.MaxValue;
                return Mathf.Min(tx, tz);
            }

            var deckC = new Vector2(deckHolder.position.x, deckHolder.position.z);
            var anchXZ = new Vector2(anchor.position.x, anchor.position.z);
            Vector2 dirDeckToAnchor = (anchXZ - deckC).normalized;
            Vector2 dirToDeck = -dirDeckToAnchor;
            float distDeckAnchor = Vector2.Distance(deckC, anchXZ);
            float edgeR = CalcEdgeR(deckHolder, dirDeckToAnchor);
            float halfAlong = float.MinValue;
            foreach (var cn in new[] { new Vector2(mnL.x, mnL.z), new Vector2(mxL.x, mnL.z), new Vector2(mnL.x, mxL.z), new Vector2(mxL.x, mxL.z) })
            {
                var wp = anchor.TransformPoint(new Vector3(cn.x, 0f, cn.y));
                float proj = Vector2.Dot(new Vector2(wp.x, wp.z) - anchXZ, dirToDeck);
                halfAlong = Mathf.Max(halfAlong, proj);
            }
            float gap = distDeckAnchor - (edgeR + halfAlong);
            sb.AppendLine($"  стык {deckHolder.name}-платформа: дистанция={distDeckAnchor:F1} кромкаПалубы={edgeR:F1} halfAlong={halfAlong:F1} зазор={gap:F1} м");
            if (gap > 2f)
            {
                float moveDist = gap + 0.5f;
                anchor.position += new Vector3(dirToDeck.x * moveDist, 0f, dirToDeck.y * moveDist);
                sb.AppendLine($"  якорь сдвинут к палубе на {moveDist:F1} м (зазор>2м): pos={anchor.position}");
                anchXZ = new Vector2(anchor.position.x, anchor.position.z);
                distDeckAnchor = Vector2.Distance(deckC, anchXZ);
            }

            // Сносим опоры/ступи прошлого запуска фикса.
            for (int i = anchor.childCount - 1; i >= 0; i--)
            {
                var ch = anchor.GetChild(i);
                if (ch.name.StartsWith("StationPylon") || ch.name.StartsWith("StationWalkway"))
                    Undo.DestroyObjectImmediate(ch.gameObject);
            }

            // РОВНО 1 опора под платформой станции — по центру платформы.
            var steel = new BoxMeshBuilder();
            var concrete = new BoxMeshBuilder();
            var centrePt = new Vector2((mnL.x + mxL.x) * 0.5f, (mnL.z + mxL.z) * 0.5f);
            float towerTopY = platMinY + 0.35f;
            int towersBuilt = 0;
            {
                var wp = anchor.TransformPoint(new Vector3(centrePt.x, 0f, centrePt.y));
                var topC = new Vector3(wp.x, towerTopY, wp.z);
                if (FarmPlatformSupportV2Tool.AppendTower(steel, concrete, v => anchor.InverseTransformPoint(v), topC, towerTopY, 1.6f, out _, out _))
                    towersBuilt++;
            }
            // T-PERF61: карточная башня вместо решётки (тот же AppendTower) — материал по режиму генератора.
            FarmPlatformSupportV2Tool.CreateMerged(anchor, "StationPylonSteel", steel,
                FarmPlatformSupportV2Tool.UseCards ? FarmPlatformSupportV2Tool.CardMaterialPath : "Assets/_Project/Materials/Iron/M_PC_IronRust.mat");
            FarmPlatformSupportV2Tool.CreateMerged(anchor, "StationPylonConcrete", concrete, "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat");
            sb.AppendLine($"  башен под станцией: {towersBuilt}/1");

            // Ступени-коллайдеры по линии палуба -> станция (без визуала: у станции своя лестница).
            edgeR = CalcEdgeR(deckHolder, dirDeckToAnchor);
            Vector2 rimPt2 = deckC + dirDeckToAnchor * edgeR;
            var ptA = new Vector3(deckC.x + dirDeckToAnchor.x * (edgeR - 2.4f), deckWalkY + 0.05f, deckC.y + dirDeckToAnchor.y * (edgeR - 2.4f));
            var ptB = new Vector3(deckC.x + dirDeckToAnchor.x * (edgeR + 2.8f), floorTopY + 0.02f, deckC.y + dirDeckToAnchor.y * (edgeR + 2.8f));
            float stepYaw = Mathf.Atan2(dirDeckToAnchor.x, dirDeckToAnchor.y) * Mathf.Rad2Deg;
            var stepsGO = new GameObject("StationWalkway");
            stepsGO.transform.SetParent(anchor, false);
            var stepsBase = new Vector3(ptA.x, deckWalkY, ptA.z);
            stepsGO.transform.position = stepsBase;
            stepsGO.transform.rotation = Quaternion.Euler(0f, stepYaw, 0f);
            float runLen = Vector2.Distance(new Vector2(ptA.x, ptA.z), new Vector2(ptB.x, ptB.z));
            for (int i = 0; i < 3; i++)
            {
                float f = (i + 0.5f) / 3f;
                float treadTop = deckWalkY + (floorTopY - deckWalkY) * ((i + 1f) / 3f);
                float boxH = treadTop - (deckWalkY - 0.6f);
                var sbc = stepsGO.AddComponent<BoxCollider>();
                sbc.center = new Vector3(0f, (treadTop + deckWalkY - 0.6f) * 0.5f - deckWalkY, runLen * f);
                sbc.size = new Vector3(2.4f, boxH, runLen / 3f + 0.3f);
            }
            sb.AppendLine($"  ступени: ход={runLen:F1} м подъём={floorTopY - deckWalkY:F2} м (3 коллайдера, без визуала)");

            // Открываем проход в перилах палубы на стыке: отключаем RailCol-панели на линии пути.
            int opened = 0;
            var railRoot = deckHolder.Find("COL_Railings");
            if (railRoot != null)
            {
                foreach (Transform panel in railRoot)
                {
                    if (!panel.gameObject.activeSelf) continue;
                    bool hit = false;
                    foreach (var col in panel.GetComponentsInChildren<Collider>(true))
                    {
                        Vector2 cp = new Vector2(col.bounds.center.x, col.bounds.center.z);
                        Vector2 rel = cp - rimPt2;
                        float along = Vector2.Dot(rel, dirDeckToAnchor);
                        float side = Mathf.Abs(Vector2.Dot(rel, new Vector2(-dirDeckToAnchor.y, dirDeckToAnchor.x)));
                        if (Mathf.Abs(along) < 1.2f && side < 1.5f) { hit = true; break; }
                    }
                    if (hit) { panel.gameObject.SetActive(false); opened++; }
                }
            }
            sb.AppendLine($"  перила [{deckHolder.name}]: отключено панелей на проходе = {opened} (визуал перил — в меше палубы)");

            EditorSceneManager.MarkSceneDirty(worldRoot.scene);
            EditorSceneManager.SaveScene(worldRoot.scene);
            sb.AppendLine($"  ИТОГ: игрок: палуба[{deckHolder.name}] (Y={deckWalkY:F2}) -> ступени -> платформа станции (Y={floorTopY:F2}) -> посадка в кабинку у якоря.");
            return sb.ToString();
        }

        [MenuItem("ProjectC/World/Himalaya East/7. Grade Ferry Corridors (by anchors)", false, 7)]
        public static void GradeCorridorsMenu()
        {
            Debug.Log(GradeCorridorsFromAnchors());
        }

        /// <summary>Дорезка террейна под фактическими линиями тросов (профиль V2, фидбек юзера
        /// «плоские дороги»): вместо широкого плоского дна (было: полная резка ±180 м на cable−40) —
        /// узкое дно ≤60 м от линии троса, растушёвка глубины 60→500 м и 2 прохода блюра 3×3 по
        /// полосе коридора: мягкая V-выемка/ущелье, подъёмы и спуски вдоль линии сглажены.
        /// Цель: террейн ≤ трос − 40 м у оси коридора (кривая с провисом 5%); после блюра —
        /// узкий кап ≤ трос − 38 м в полосе ±90 м. Диски ферм и защищённые поселения не трогаем.</summary>
        public static string GradeCorridorsFromAnchors()
        {
            var layout = BuildLayout();
            var worldRoot = GameObject.Find("WorldRoot_0_0");
            if (worldRoot == null) return "[HimalayaEast] ERROR: WorldRoot_0_0 не найден";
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

            var mask = new float[res, res];
            for (int x = 0; x < res; x++) for (int z = 0; z < res; z++) mask[x, z] = 1f;
            foreach (var p in ProtectedSettlements)
                ApplyDiscMask(mask, res, cell, p.C.x, p.C.y, p.R, p.R + 1500f);
            foreach (var route in ExistingRoutePts)
                for (int i = 0; i + 1 < route.Length; i++)
                    ApplySegmentMask(mask, res, cell, route[i], route[i + 1], 800f, 2200f);
            foreach (var s in layout.Sites)
                ApplyDiscMask(mask, res, cell, s.XZ.x, s.XZ.y, 80f, 220f);

            // Глубина резки на ячейку (макс по сегментам) + ближайшая дистанция/кап у оси.
            var depth = new float[res, res];
            var minDist = new float[res, res];
            var capY = new float[res, res];
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++) { minDist[x, z] = float.MaxValue; capY[x, z] = float.MaxValue; }

            var routeNames = new List<string> { "ParomRoute_Central" };
            for (int k = 1; k <= 10; k++) routeNames.Add("ParomRoute_Branch_" + k);
            foreach (var rn in routeNames)
            {
                var rt = worldRoot.transform.Find(rn);
                if (rt == null) continue;
                var anchors = ReadRouteAnchors(rt);
                for (int i = 0; i + 1 < anchors.Count; i++)
                {
                    var a = anchors[i].position; var b = anchors[i + 1].position;
                    float segLen = Vector3.Distance(a, b);
                    float minX = Mathf.Min(a.x, b.x) - 560f, maxX = Mathf.Max(a.x, b.x) + 560f;
                    float minZ = Mathf.Min(a.z, b.z) - 560f, maxZ = Mathf.Max(a.z, b.z) + 560f;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt(minX / cell)), x1 = Mathf.Min(res - 1, Mathf.CeilToInt(maxX / cell));
                    int z0 = Mathf.Max(0, Mathf.FloorToInt(minZ / cell)), z1 = Mathf.Min(res - 1, Mathf.CeilToInt(maxZ / cell));
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x * cell;
                        for (int z = z0; z <= z1; z++)
                        {
                            if (mask[x, z] <= 0f) continue;
                            float pz = z * cell;
                            Vector2 pp = new Vector2(px, pz);
                            Vector2 aa = new Vector2(a.x, a.z), bb = new Vector2(b.x, b.z);
                            var ab = bb - aa;
                            float t = Mathf.Clamp01(Vector2.Dot(pp - aa, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                            float cx = aa.x + ab.x * t, cz = aa.y + ab.y * t;
                            float dist = Mathf.Sqrt((px - cx) * (px - cx) + (pz - cz) * (pz - cz));
                            if (dist >= minDist[x, z]) { /* ближе сегмент уже учтён */ }
                            float cableY = Mathf.Lerp(a.y, b.y, t) - Mathf.Sin(Mathf.PI * t) * segLen * 0.05f;
                            if (dist < minDist[x, z]) { minDist[x, z] = dist; capY[x, z] = cableY - 38f; }
                            if (dist > 500f) continue;
                            float target = cableY - 40f;
                            if (h[x, z] <= target) continue;
                            float w = (1f - S01(60f, 500f, dist)) * mask[x, z];
                            float d = (h[x, z] - target) * w;
                            if (d > depth[x, z]) depth[x, z] = d;
                        }
                    }
                }
            }
            int cutCells = 0; float maxCut = 0f;
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                {
                    if (depth[x, z] <= 0f) continue;
                    h[x, z] -= depth[x, z];
                    if (depth[x, z] > 1f) { cutCells++; maxCut = Mathf.Max(maxCut, depth[x, z]); }
                }

            // Блюр коридора (сглаживание подъёмов/спусков и краёв выемки): 2 итерации 3×3
            // только в полосе minDist<520 и mask>0; соседи из защищённых зон в среднее не берём.
            int blurredCells = 0;
            for (int it = 0; it < 2; it++)
            {
                var src = (float[,])h.Clone();
                for (int x = 0; x < res; x++)
                    for (int z = 0; z < res; z++)
                    {
                        if (mask[x, z] <= 0f || minDist[x, z] >= 520f) continue;
                        float sum = 0f; int cnt = 0;
                        for (int dx = -1; dx <= 1; dx++)
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                int nx = x + dx, nz = z + dz;
                                if (nx < 0 || nz < 0 || nx >= res || nz >= res) continue;
                                if (mask[nx, nz] <= 0f) continue;
                                sum += src[nx, nz]; cnt++;
                            }
                        if (cnt > 0) h[x, z] = sum / cnt;
                        if (it == 0) blurredCells++;
                    }
            }
            // Узкий кап после блюра: ось коридора ±90 м не выше cable−38.
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                {
                    if (mask[x, z] <= 0f || minDist[x, z] >= 90f) continue;
                    if (h[x, z] > capY[x, z]) h[x, z] = capY[x, z];
                }

            var norm = new float[res, res];
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                    norm[z, x] = h[x, z] / data.size.y;
            data.SetHeights(0, 0, norm);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            return $"[HimalayaEast] GradeCorridorsV2: cutCells={cutCells} maxCut={maxCut:F0} м blurredCells={blurredCells}";
        }

        // ---------------- Меню 6: уборка ----------------

        [MenuItem("ProjectC/World/Himalaya East/6. Remove Generated (farms+routes, НЕ террейн)", false, 6)]
        public static void RemoveMenu()
        {
            if (!EditorUtility.DisplayDialog("Himalaya East — убрать генеративное",
                    "Удалить из сцены контейнер ферм, станции и новые паромные ветки?\nТеррейн НЕ откатывается (восстановление — из Q-бэкапа). Префабы/ассеты ферм останутся.",
                    "Удалить", "Отмена"))
                return;
            Debug.Log(RemoveGeneratedInternal());
        }

        public static string RemoveGeneratedInternal()
        {
            var worldRoot = GameObject.Find("WorldRoot_0_0");
            if (worldRoot == null) return "[HimalayaEast] ERROR: WorldRoot_0_0 не найден";
            int removed = 0;
            var containerT = worldRoot.transform.Find(ContainerName);
            if (containerT != null) { Undo.DestroyObjectImmediate(containerT.gameObject); removed++; }
            var toDelete = new List<GameObject>();
            foreach (Transform t in worldRoot.transform)
            {
                if (t.name.StartsWith("Station_") || t.name == "ParomRoute_Central" || t.name.StartsWith("ParomRoute_Branch_"))
                    toDelete.Add(t.gameObject);
            }
            var stationsT = worldRoot.transform.Find(StationsContainerName);
            if (stationsT != null) toDelete.Add(stationsT.gameObject);
            foreach (var go in toDelete) { Undo.DestroyObjectImmediate(go); removed++; }
            EditorSceneManager.MarkSceneDirty(worldRoot.scene);
            EditorSceneManager.SaveScene(worldRoot.scene);
            return $"[HimalayaEast] RemoveGenerated: удалено объектов верхнего уровня={removed} (террейн и ассеты не тронуты)";
        }

        // ---------------- Высота террейна (билинейно по GetHeight — паттерн VeilFactoryTerrainSampler) ----------------

        private static TerrainData _cachedTerrainData;
        private static Vector3 _cachedTerrainPos;

        internal static float SampleFinalHeight(float worldX, float worldZ)
        {
            if (_cachedTerrainData == null)
            {
                var terrGo = GameObject.Find("Terrain_0_0");
                if (terrGo == null) return 0f;
                var terr = terrGo.GetComponent<Terrain>();
                _cachedTerrainData = terr != null ? terr.terrainData : null;
                _cachedTerrainPos = terrGo.transform.position;
                if (_cachedTerrainData == null) return 0f;
            }
            var data = _cachedTerrainData;
            float lx = worldX - _cachedTerrainPos.x;
            float lz = worldZ - _cachedTerrainPos.z;
            int res = data.heightmapResolution;
            int last = res - 1;
            float fx = Mathf.Clamp01(lx / data.size.x) * last;
            float fz = Mathf.Clamp01(lz / data.size.z) * last;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, last);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, last);
            int x1 = Mathf.Min(x0 + 1, last);
            int z1 = Mathf.Min(z0 + 1, last);
            float tx = fx - x0, tz = fz - z0;
            float a = Mathf.Lerp(data.GetHeight(x0, z0), data.GetHeight(x1, z0), tx);
            float b = Mathf.Lerp(data.GetHeight(x0, z1), data.GetHeight(x1, z1), tx);
            return _cachedTerrainPos.y + Mathf.Lerp(a, b, tz);
        }
    }
}
