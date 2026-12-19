// T-FARMLIGHT01: свет генеративных ферм (Assets/_Project/Prefabs/City/Farms/Generated/FARM_GEN_*).
//
// «Правильно» для PRIMUM = лампа на реальный прибор. В префабах FARM_GEN_* приборы — это
// фонари на площадках (Body_Lantern в Model площадки) и на фасадах зданий (Body_Lantern в Buildings),
// поэтому источники ставятся в центр каждого фонаря, который находится кластеризацией треугольников
// меша M_PC_Lantern* (DockPad-индикаторы DPME_* пропускаются — это не освещение).
//
// Префаб-инстанс — существующий PM_LIGHT_* (как у PRIMUM/старых ферм): платформы — STREET_WALL
// (range 9, intensity 2.2), здания — FACADE_WALL (range 6, intensity 1.6). Light в префабе выключен,
// включает ближайшие PrimumLightPool (корень HimalayaEast_Generated подключается в пуле автоматически),
// яркость по времени суток ведёт ALIC группой PRIMUM_FARMLIGHT (BootstrapScene, как PRIMUM_OUTLIGHT).
//
// Контейнер «PRIMUM_FARMLIGHT» — прямой ребёнок корня префаба FARM_GEN_*, identity, слой 8, static=0,
// как в старых фермах FARM_0_4_CEREAL. Расстановка идемпотентна: старый контейнер удаляется и собирается заново.
//
// Меню: ProjectC → World → Farm Generator → Свет: …
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ProjectC.Core;
using ProjectC.World;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectC.Editor.FarmGenerator
{
    public static class GeneratedFarmLighting
    {
        public const string GeneratedFolder = "Assets/_Project/Prefabs/City/Farms/Generated";
        private const string LightsFolder = "Assets/_Project/Prefabs/City/Lights";
        public const string ContainerName = "PRIMUM_FARMLIGHT";
        public const string NamePrefix = "PRIMUM_FARMLIGHT_";
        public const string AlicGroupId = "PRIMUM_FARMLIGHT";
        private const string PlatformLightPrefab = "PM_LIGHT_STREET_WALL";
        private const string BuildingLightPrefab = "PM_LIGHT_FACADE_WALL";
        private const int CityLayer = 8;
        private const float ClusterRadius = 1.8f;
        private const string LanternMaterialPrefix = "M_PC_Lantern";
        private const string BuildRootName = "WorldRoot_0_0";
        private const string GeneratedFarmsRootName = "HimalayaEast_Generated";

        private struct Fixture
        {
            public Vector3 center;
            public bool building;
            public string key;
        }

        private struct Tri
        {
            public Vector3 a;
            public Vector3 b;
            public Vector3 c;
            public Vector3 centroid;
        }

        public struct ApplyStats
        {
            public int total;
            public int platform;
            public int building;
        }

        // ------------------------------------------------------------------ меню

        [MenuItem("ProjectC/World/Farm Generator/Свет: расставить лампы во всех префабах (ALL)", false, 434)]
        public static void MenuApplyAll()
        {
            Debug.Log(ApplyAll());
        }

        [MenuItem("ProjectC/World/Farm Generator/Свет: настроить группу PRIMUM_FARMLIGHT (ALIC)", false, 435)]
        public static void MenuEnsureGroup()
        {
            Debug.Log(EnsureAlicGroup());
        }

        [MenuItem("ProjectC/World/Farm Generator/Свет: проверить (verify)", false, 436)]
        public static void MenuVerify()
        {
            Debug.Log(Verify());
        }

        // ------------------------------------------------------------------ применение

        /// <summary>Идемпотентно расставляет лампы во всех префабах FARM_GEN_* в GeneratedFolder.</summary>
        public static string ApplyAll()
        {
            if (EditorApplication.isPlaying)
                return "[FarmLighting] Play Mode: расстановка ламп запрещена (останови Play Mode).";

            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { GeneratedFolder });
            var sb = new StringBuilder();
            sb.AppendLine("[FarmLighting] Расстановка ламп PRIMUM_FARMLIGHT в префабах генеративных ферм");
            int prefabs = 0, total = 0, platform = 0, building = 0, skipped = 0;
            var lines = new List<string>();
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) continue;
                ApplyStats stats = ApplyToPrefab(path);
                prefabs++;
                total += stats.total;
                platform += stats.platform;
                building += stats.building;
                if (stats.total == 0) skipped++;
                lines.Add("  " + System.IO.Path.GetFileNameWithoutExtension(path) + ": " + stats.total +
                          " (платформы " + stats.platform + ", здания " + stats.building + ")");
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            sb.AppendLine("  префабов: " + prefabs + ", источников: " + total +
                          " (платформы " + platform + ", здания " + building + "), без приборов: " + skipped);
            for (int i = 0; i < lines.Count && i < 12; i++) sb.AppendLine(lines[i]);
            if (lines.Count > 12) sb.AppendLine("  … ещё " + (lines.Count - 12) + " префабов (см. Verify)");
            return sb.ToString();
        }

        /// <summary>Идемпотентная расстановка в одном префабе (LoadPrefabContents → SaveAsPrefabAsset).</summary>
        public static ApplyStats ApplyToPrefab(string assetPath)
        {
            var stats = new ApplyStats();
            if (string.IsNullOrEmpty(assetPath)) return stats;
            GameObject root = PrefabUtility.LoadPrefabContents(assetPath);
            if (root == null)
            {
                Debug.LogError("[FarmLighting] Не удалось загрузить префаб: " + assetPath);
                return stats;
            }
            try
            {
                bool hadContainer = root.transform.Find(ContainerName) != null;
                stats = ApplyToFarmRootInternal(root);
                if (stats.total > 0 || hadContainer)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, assetPath);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            return stats;
        }

        /// <summary>
        /// Строит источники прямо в корне фермы (используется FarmGenerator.Generate до SaveAsPrefabAsset
        /// и инструментом для уже собранных префабов). Возвращает число источников.
        /// </summary>
        public static int ApplyToFarmRoot(GameObject root)
        {
            return ApplyToFarmRootInternal(root).total;
        }

        private static ApplyStats ApplyToFarmRootInternal(GameObject root)
        {
            var stats = new ApplyStats();
            if (root == null) return stats;

            GameObject platformPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LightsFolder + "/" + PlatformLightPrefab + ".prefab");
            GameObject buildingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LightsFolder + "/" + BuildingLightPrefab + ".prefab");
            if (platformPrefab == null || buildingPrefab == null)
            {
                Debug.LogError("[FarmLighting] Нет световых префабов в " + LightsFolder + " (" + PlatformLightPrefab + ", " + BuildingLightPrefab + ")");
                return stats;
            }

            List<Fixture> fixtures = CollectFixtures(root);

            // Чистим прошлую расстановку (идемпотентность).
            Transform old = root.transform.Find(ContainerName);
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            if (fixtures.Count == 0) return stats;

            fixtures.Sort((x, y) =>
            {
                int c = string.CompareOrdinal(x.key, y.key);
                if (c != 0) return c;
                c = x.center.x.CompareTo(y.center.x);
                if (c != 0) return c;
                c = x.center.z.CompareTo(y.center.z);
                if (c != 0) return c;
                return x.center.y.CompareTo(y.center.y);
            });

            var containerGo = new GameObject(ContainerName);
            containerGo.transform.SetParent(root.transform, false);
            containerGo.transform.localPosition = Vector3.zero;
            containerGo.transform.localRotation = Quaternion.identity;
            containerGo.transform.localScale = Vector3.one;
            containerGo.layer = CityLayer;
            GameObjectUtility.SetStaticEditorFlags(containerGo, (StaticEditorFlags)0);

            var counters = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Fixture f in fixtures)
            {
                counters.TryGetValue(f.key, out int index);
                index++;
                counters[f.key] = index;

                GameObject prefab = f.building ? buildingPrefab : platformPrefab;
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, containerGo.transform);
                if (inst == null) continue;
                inst.name = NamePrefix + Sanitize(f.key) + "_" + index.ToString("00", CultureInfo.InvariantCulture);
                inst.layer = CityLayer;
                inst.transform.localPosition = f.center;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;
                GameObjectUtility.SetStaticEditorFlags(inst, (StaticEditorFlags)0);

                stats.total++;
                if (f.building) stats.building++;
                else stats.platform++;
            }

            return stats;
        }

        // ------------------------------------------------------------------ сбор приборов

        /// <summary>
        /// Ищет фонари в геометрии M_PC_Lantern* (кроме DockPad-индикаторов DPME_*) и возвращает
        /// центр каждого прибора. Один прибор — 12 треугольников, собранных в кластер по 1.8 м
        /// (нужно, потому что меши зданий/площадок склеены по материалу: Body_Lantern содержит все фонари детали).
        /// </summary>
        private static List<Fixture> CollectFixtures(GameObject root)
        {
            var fixtures = new List<Fixture>();
            MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            Matrix4x4 worldToRoot = root.transform.worldToLocalMatrix;

            for (int r = 0; r < renderers.Length; r++)
            {
                MeshRenderer renderer = renderers[r];
                if (renderer == null) continue;
                if (renderer.name.StartsWith("DPME_", StringComparison.OrdinalIgnoreCase)) continue;

                string path = AnimationUtility.CalculateTransformPath(renderer.transform, root.transform);
                if (path.IndexOf("/Dockings/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.StartsWith("Dockings/", StringComparison.OrdinalIgnoreCase)) continue;

                Material[] materials = renderer.sharedMaterials;
                if (materials == null || materials.Length == 0) continue;
                bool anyLantern = false;
                for (int m = 0; m < materials.Length; m++)
                {
                    if (materials[m] != null && materials[m].name.StartsWith(LanternMaterialPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        anyLantern = true;
                        break;
                    }
                }
                if (!anyLantern) continue;

                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;

                Matrix4x4 toRoot = worldToRoot * renderer.transform.localToWorldMatrix;
                var tris = new List<Tri>(64);
                Mesh.MeshDataArray data = default;
                bool acquired = false;
                NativeArray<Vector3> verts = default;
                try
                {
                    data = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(filter.sharedMesh);
                    acquired = true;
                    if (data.Length == 0) continue;

                    Mesh.MeshData md = data[0];
                    verts = new NativeArray<Vector3>(md.vertexCount, Allocator.Temp);
                    md.GetVertices(verts);

                    for (int s = 0; s < md.subMeshCount; s++)
                    {
                        Material material = s < materials.Length ? materials[s] : materials[0];
                        if (material == null || !material.name.StartsWith(LanternMaterialPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                        int indexCount = md.GetSubMesh(s).indexCount;
                        if (indexCount < 3) continue;

                        var indices = new NativeArray<int>(indexCount, Allocator.Temp);
                        try
                        {
                            md.GetIndices(indices, s);
                            for (int t = 0; t + 2 < indexCount; t += 3)
                            {
                                Vector3 a = toRoot.MultiplyPoint3x4(verts[indices[t]]);
                                Vector3 b = toRoot.MultiplyPoint3x4(verts[indices[t + 1]]);
                                Vector3 c = toRoot.MultiplyPoint3x4(verts[indices[t + 2]]);
                                tris.Add(new Tri { a = a, b = b, c = c, centroid = (a + b + c) / 3f });
                            }
                        }
                        finally
                        {
                            indices.Dispose();
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[FarmLighting] " + root.name + "/" + path + ": не удалось прочитать меш — " + ex.Message);
                    continue;
                }
                finally
                {
                    if (verts.IsCreated) verts.Dispose();
                    if (acquired) data.Dispose();
                }

                if (tris.Count == 0) continue;

                bool building;
                string key = KeyFromPath(path, renderer.name, out building);

                int n = tris.Count;
                int[] parent = new int[n];
                for (int i = 0; i < n; i++) parent[i] = i;

                var grid = new Dictionary<long, List<int>>(n);
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = tris[i].centroid;
                    long k = GridKey(Mathf.FloorToInt(p.x / ClusterRadius), Mathf.FloorToInt(p.y / ClusterRadius), Mathf.FloorToInt(p.z / ClusterRadius));
                    if (!grid.TryGetValue(k, out List<int> cell))
                    {
                        cell = new List<int>(4);
                        grid[k] = cell;
                    }
                    cell.Add(i);
                }

                float radiusSqr = ClusterRadius * ClusterRadius;
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = tris[i].centroid;
                    int cx = Mathf.FloorToInt(p.x / ClusterRadius);
                    int cy = Mathf.FloorToInt(p.y / ClusterRadius);
                    int cz = Mathf.FloorToInt(p.z / ClusterRadius);
                    for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (!grid.TryGetValue(GridKey(cx + dx, cy + dy, cz + dz), out List<int> cell)) continue;
                        for (int c = 0; c < cell.Count; c++)
                        {
                            int j = cell[c];
                            if (j <= i) continue;
                            if ((tris[j].centroid - p).sqrMagnitude <= radiusSqr) Union(parent, i, j);
                        }
                    }
                }

                var clusters = new Dictionary<int, List<int>>();
                for (int i = 0; i < n; i++)
                {
                    int rootIndex = Find(parent, i);
                    if (!clusters.TryGetValue(rootIndex, out List<int> list))
                    {
                        list = new List<int>(12);
                        clusters[rootIndex] = list;
                    }
                    list.Add(i);
                }

                foreach (KeyValuePair<int, List<int>> kv in clusters)
                {
                    Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                    Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                    List<int> list = kv.Value;
                    for (int k = 0; k < list.Count; k++)
                    {
                        Tri t = tris[list[k]];
                        Vector3[] pts = { t.a, t.b, t.c };
                        for (int q = 0; q < 3; q++)
                        {
                            if (pts[q].x < min.x) min.x = pts[q].x;
                            if (pts[q].y < min.y) min.y = pts[q].y;
                            if (pts[q].z < min.z) min.z = pts[q].z;
                            if (pts[q].x > max.x) max.x = pts[q].x;
                            if (pts[q].y > max.y) max.y = pts[q].y;
                            if (pts[q].z > max.z) max.z = pts[q].z;
                        }
                    }
                    fixtures.Add(new Fixture { center = (min + max) * 0.5f, building = building, key = key });
                }
            }

            return fixtures;
        }

        private static string KeyFromPath(string path, string rendererName, out bool building)
        {
            const string buildingsToken = "/Buildings/";
            int bi = path.IndexOf(buildingsToken, StringComparison.Ordinal);
            if (bi >= 0)
            {
                building = true;
                string rest = path.Substring(bi + buildingsToken.Length);
                int slash = rest.IndexOf('/');
                return slash >= 0 ? rest.Substring(0, slash) : rest;
            }

            if (path.StartsWith("Platforms/", StringComparison.Ordinal))
            {
                building = false;
                string rest = path.Substring("Platforms/".Length);
                int slash = rest.IndexOf('/');
                return slash >= 0 ? rest.Substring(0, slash) : rest;
            }

            building = true;
            return rendererName;
        }

        private static long GridKey(int cx, int cy, int cz)
        {
            const long off = 1000000L;
            return ((cx + off) << 42) | ((cy + off) << 21) | (cz + off);
        }

        private static int Find(int[] parent, int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]];
                x = parent[x];
            }
            return x;
        }

        private static void Union(int[] parent, int a, int b)
        {
            int ra = Find(parent, a);
            int rb = Find(parent, b);
            if (ra != rb) parent[ra] = rb;
        }

        private static string Sanitize(string key)
        {
            if (string.IsNullOrEmpty(key)) return "Light";
            var sb = new StringBuilder(key.Length);
            for (int i = 0; i < key.Length; i++)
            {
                char ch = key[i];
                sb.Append(char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_');
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ группа ALIC

        /// <summary>
        /// Добавляет в ALIC (DayNightController, BootstrapScene) группу PRIMUM_FARMLIGHT перед catch-all:
        /// параметры клонируются у PRIMUM_OUTLIGHT (множитель 20, кривая 0–5=1, 6–17=0, 19=0.25, 21–24=1;
        /// overrides выключены, flicker выключен). Идемпотентно; сохраняет сцену ALIC.
        /// </summary>
        public static string EnsureAlicGroup()
        {
            if (EditorApplication.isPlaying)
                return "[FarmLighting] Play Mode: настройка группы запрещена (останови Play Mode).";

            AdditionalLightIntensityController alic = null;
            AdditionalLightIntensityController[] all = UnityEngine.Object.FindObjectsByType<AdditionalLightIntensityController>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].gameObject.scene.path.EndsWith("BootstrapScene.unity", StringComparison.OrdinalIgnoreCase))
                {
                    alic = all[i];
                    break;
                }
            }
            if (alic == null && all.Length > 0) alic = all[0];
            if (alic == null)
                return "[FarmLighting] ALIC не найден в загруженных сценах (открой BootstrapScene).";

            AdditionalLightIntensityController.LightGroup[] groups = alic.EditorGroups ?? new AdditionalLightIntensityController.LightGroup[0];
            for (int i = 0; i < groups.Length; i++)
            {
                if (groups[i] != null && string.Equals(groups[i].nameContains, AlicGroupId, StringComparison.OrdinalIgnoreCase))
                    return "[FarmLighting] Группа " + AlicGroupId + " уже есть в ALIC (" + alic.name + ", index " + i + ").";
            }

            AdditionalLightIntensityController.LightGroup outdoor = null;
            for (int i = 0; i < groups.Length; i++)
            {
                if (groups[i] != null && string.Equals(groups[i].groupId, "PRIMUM_OUTLIGHT", StringComparison.OrdinalIgnoreCase))
                {
                    outdoor = groups[i];
                    break;
                }
            }

            var group = new AdditionalLightIntensityController.LightGroup
            {
                groupId = AlicGroupId,
                nameContains = AlicGroupId,
                intensityMultiplier = outdoor != null ? outdoor.intensityMultiplier : 20f,
                intensityByHour = outdoor != null && outdoor.intensityByHour != null
                    ? CopyCurve(outdoor.intensityByHour)
                    : CreateOutdoorCurve(),
                overrides = new AdditionalLightIntensityController.LightOverrides(),
                flickerEnabled = false
            };

            var list = new List<AdditionalLightIntensityController.LightGroup>(groups);
            int insertAt = list.Count;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && string.IsNullOrEmpty(list[i].nameContains))
                {
                    insertAt = i;
                    break;
                }
            }
            list.Insert(insertAt, group);

            alic.EditorGroups = list.ToArray();
            EditorUtility.SetDirty(alic);
            UnityEngine.SceneManagement.Scene scene = alic.gameObject.scene;
            if (scene.IsValid() && scene.isLoaded)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            return "[FarmLighting] Группа " + AlicGroupId + " добавлена в ALIC (" + alic.name + ", index " + insertAt +
                   "): multiplier=" + group.intensityMultiplier.ToString("0.##", CultureInfo.InvariantCulture) +
                   ", кривая PRIMUM_OUTLIGHT; сцена сохранена: " + scene.path;
        }

        private static AnimationCurve CopyCurve(AnimationCurve source)
        {
            var copy = new AnimationCurve(source.keys)
            {
                preWrapMode = source.preWrapMode,
                postWrapMode = source.postWrapMode
            };
            return copy;
        }

        private static AnimationCurve CreateOutdoorCurve()
        {
            return new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(5f, 1f),
                new Keyframe(6f, 0f),
                new Keyframe(17f, 0f),
                new Keyframe(19f, 0.25f),
                new Keyframe(21f, 1f),
                new Keyframe(24f, 1f));
        }

        // ------------------------------------------------------------------ проверка

        public static string Verify()
        {
            var sb = new StringBuilder();
            sb.AppendLine("[FarmLighting] Проверка света генеративных ферм");

            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { GeneratedFolder });
            int prefabs = 0, total = 0, platform = 0, building = 0;
            int minPer = int.MaxValue, maxPer = 0;
            int missingContainer = 0, badName = 0, badLayer = 0, badShadows = 0, badSource = 0, enabledInEdit = 0, badTransform = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) continue;
                prefabs++;
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                if (root == null) { missingContainer++; continue; }
                try
                {
                    Transform container = root.transform.Find(ContainerName);
                    if (container == null) { missingContainer++; continue; }
                    if (container.localPosition != Vector3.zero || container.localRotation != Quaternion.identity || container.localScale != Vector3.one)
                        badTransform++;

                    Light[] lights = container.GetComponentsInChildren<Light>(true);
                    total += lights.Length;
                    if (lights.Length < minPer) minPer = lights.Length;
                    if (lights.Length > maxPer) maxPer = lights.Length;
                    for (int i = 0; i < lights.Length; i++)
                    {
                        Light l = lights[i];
                        if (l == null) continue;
                        if (!l.name.StartsWith(NamePrefix, StringComparison.Ordinal)) badName++;
                        if (l.gameObject.layer != CityLayer) badLayer++;
                        if (l.shadows != LightShadows.None) badShadows++;
                        if (l.enabled) enabledInEdit++;
                        GameObject src = PrefabUtility.GetCorrespondingObjectFromSource(l.gameObject);
                        if (src == null || !src.name.StartsWith("PM_LIGHT_", StringComparison.Ordinal)) badSource++;
                        bool isBuilding = UnityEditor.AnimationUtility.CalculateTransformPath(l.transform, root.transform)
                            .IndexOf("/Buildings/", StringComparison.Ordinal) >= 0;
                        if (l.name.Contains("House_") || l.name.Contains("PM_FRM_PT_")) isBuilding = true;
                        if (isBuilding) building++;
                        else platform++;
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
            if (minPer == int.MaxValue) minPer = 0;
            sb.AppendLine("  префабов: " + prefabs + ", источников: " + total +
                          " (платформы ~" + platform + ", здания ~" + building + "), на префаб min/max: " + minPer + "/" + maxPer);
            sb.AppendLine("  проверки префабов: без контейнера " + missingContainer +
                          ", кривые имена " + badName + ", не слой 8 " + badLayer +
                          ", с тенями " + badShadows + ", не PM_LIGHT_* " + badSource +
                          ", включены в edit-mode " + enabledInEdit + ", контейнер не identity " + badTransform);

            Transform world = null;
            GameObject worldGo = GameObject.Find(BuildRootName);
            if (worldGo != null) world = worldGo.transform;
            Transform gen = world != null ? world.Find(GeneratedFarmsRootName) : null;
            if (gen != null)
            {
                int sceneLights = 0, sceneEnabled = 0, instances = 0;
                for (int i = 0; i < gen.childCount; i++)
                {
                    Transform farm = gen.GetChild(i);
                    if (farm.name.EndsWith("_SupportsV2", StringComparison.Ordinal)) continue;
                    instances++;
                    Light[] ls = farm.GetComponentsInChildren<Light>(true);
                    sceneLights += ls.Length;
                    for (int k = 0; k < ls.Length; k++) if (ls[k] != null && ls[k].enabled) sceneEnabled++;
                }
                sb.AppendLine("  сцена: HimalayaEast_Generated ферм-инстансов " + instances +
                              ", ламп в них " + sceneLights + ", включено сейчас " + sceneEnabled);
            }
            else sb.AppendLine("  сцена: HimalayaEast_Generated не найдена (открой WorldScene_0_0)");

            PrimumLightPool pool = world != null ? world.Find("PRIMUM_LIGHTS")?.GetComponent<PrimumLightPool>() : null;
            if (pool != null)
            {
                var so = new SerializedObject(pool);
                SerializedProperty extra = so.FindProperty("extraLightRoots");
                SerializedProperty auto = so.FindProperty("includeGeneratedFarmsRoot");
                sb.AppendLine("  пул: includeGeneratedFarmsRoot=" + (auto == null ? "?" : auto.boolValue.ToString()) +
                              ", extraLightRoots=" + (extra == null ? "?" : extra.arraySize.ToString()) +
                              " (HimalayaEast_Generated подключается автоматически как сосед PRIMUM_LIGHTS)");
            }
            else sb.AppendLine("  пул: ❌ PrimumLightPool на PRIMUM_LIGHTS не найден");

            AdditionalLightIntensityController[] alics = UnityEngine.Object.FindObjectsByType<AdditionalLightIntensityController>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            bool groupFound = false;
            for (int a = 0; a < alics.Length; a++)
            {
                var groups = alics[a] != null ? alics[a].EditorGroups : null;
                if (groups == null) continue;
                for (int i = 0; i < groups.Length; i++)
                {
                    if (groups[i] == null || !string.Equals(groups[i].nameContains, AlicGroupId, StringComparison.OrdinalIgnoreCase)) continue;
                    groupFound = true;
                    sb.AppendLine("  ALIC: группа " + groups[i].groupId + " index " + i + " / " + groups.Length +
                                  ", multiplier=" + groups[i].intensityMultiplier.ToString("0.##", CultureInfo.InvariantCulture) +
                                  ", flicker=" + groups[i].flickerEnabled);
                }
            }
            if (!groupFound) sb.AppendLine("  ALIC: ❌ группы " + AlicGroupId + " нет");

            bool ok = prefabs > 0 && total > 0 && missingContainer == 0 && badName == 0 && badLayer == 0 &&
                      badShadows == 0 && badSource == 0 && enabledInEdit == 0 && badTransform == 0 &&
                      gen != null && pool != null && groupFound;
            sb.AppendLine(ok ? "  ИТОГ: ✅ OK" : "  ИТОГ: ❌ есть замечания");
            return sb.ToString();
        }
    }
}
