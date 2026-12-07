// CommTowerSitePreview.cs (T-COMMT10)
// Меню: ProjectC/Stations/Comm Towers/5. Preview Spawn Sites
// Сканирует террейн открытой WorldScene_0_0 и ставит префабы башен в сцену
// как временные объекты с HideFlags.DontSave — без Play Mode и без записи сцены.

#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectC.World.CommTowers;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectC.EditorTools.Stations.CommTowers
{
    public static class CommTowerSitePreview
    {
        private const string PreviewRootName = "CommTowers_PREVIEW";
        private const string WorldScenePath = "Assets/_Project/Scenes/World/WorldScene_0_0.unity";
        private const string ConfigPath =
            "Assets/_Project/Resources/World/CommTowers/CommTowerWorldConfig.asset";
        private const string WorldRootName = "WorldRoot_0_0";

        [MenuItem("ProjectC/Stations/Comm Towers/5. Preview Spawn Sites", false, 356)]
        public static void Preview()
        {
            Scene scene = SceneManager.GetSceneByName("WorldScene_0_0");
            if (!scene.isLoaded)
            {
                Debug.LogError("[CommTowers] WorldScene_0_0 не загружена — превью работает по ней.");
                return;
            }

            Clear();

            Transform worldRoot = FindDeep(scene, WorldRootName);
            Terrain terrain = worldRoot != null ? worldRoot.GetComponentInChildren<Terrain>(true)
                                                : FindTerrain(scene);
            if (terrain == null || terrain.terrainData == null)
            {
                Debug.LogError("[CommTowers] В WorldScene_0_0 не найден Terrain.");
                return;
            }

            var config = AssetDatabase.LoadAssetAtPath<CommTowerWorldConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<CommTowerWorldConfig>();
                Debug.LogWarning("[CommTowers] Нет конфига в Resources — превью на дефолтах.");
            }
            config.EnsureVersion();

            TerrainData data = terrain.terrainData;
            Vector3 origin = terrain.transform.position;
            Vector3 size = data.size;

            List<CommTowerSiteScanner.Site> sites = CommTowerSiteScanner.Scan(
                origin, size, config,
                (x, z) => CommTowerTerrainSampler.SampleWorld(data, origin, x, z),
                HasBlockingColliders,
                out CommTowerSiteScanner.Stats stats);
            sites.Sort((a, b) => b.prominence.CompareTo(a.prominence));
            List<CommTowerSiteScanner.Site> selected =
                CommTowerSiteScanner.SelectByElevationBands(sites, config.maxTowers);

            var root = new GameObject(PreviewRootName);
            root.hideFlags = HideFlags.DontSave | HideFlags.DontSaveInEditor |
                             HideFlags.DontSaveInBuild;
            if (worldRoot != null) root.transform.SetParent(worldRoot, false);

            int placed = 0;
            for (int i = 0; i < selected.Count; i++)
            {
                int variant = Mathf.Clamp(selected[i].variant, 0, config.prefabNames.Length - 1);
                string prefabPath = CommTowerPrefabBuilder.PrefabPath(variant + 1);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null)
                {
                    Debug.LogWarning("[CommTowers] Нет префаба для превью: " + prefabPath);
                    continue;
                }

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                instance.name = "PREVIEW_" + i.ToString("000") + "_" + prefab.name;
                instance.transform.position = selected[i].worldPos;
                instance.transform.rotation = Quaternion.Euler(0f, selected[i].yaw, 0f);
                placed++;
            }

            Debug.Log($"[CommTowers] Превью: {placed} башен из {sites.Count} площадок " +
                      $"(кандидатов {stats.candidates}, уклон {stats.rejectedSlope}, " +
                      $"занято {stats.rejectedOccupied}, интервал {stats.rejectedSpacing}). " +
                      CommTowerSiteScanner.DescribeElevation(selected) + ". " +
                      DescribeSpawnDistance(scene, selected) + ". " +
                      "Объекты с DontSave — 5b очищает.");
        }

        /// <summary>Диагностика: насколько близко первая башня к точке респауна.</summary>
        private static string DescribeSpawnDistance(Scene scene,
            List<CommTowerSiteScanner.Site> selected)
        {
            Transform spawn = FindDeep(scene, "Respawn_Default");
            if (spawn == null || selected == null || selected.Count == 0) return "спавн не найден";

            float best = float.MaxValue;
            for (int i = 0; i < selected.Count; i++)
                best = Mathf.Min(best, Vector3.Distance(spawn.position, selected[i].worldPos));
            return $"ближайшая к Respawn_Default {best / 1000f:F1} км";
        }

        [MenuItem("ProjectC/Stations/Comm Towers/5b. Clear Site Preview", false, 357)]
        public static void ClearMenu()
        {
            Clear();
            Debug.Log("[CommTowers] Превью площадок удалено.");
        }

        private static void Clear()
        {
            Scene scene = SceneManager.GetSceneByName("WorldScene_0_0");
            if (!scene.isLoaded) return;
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                if (go.name == PreviewRootName)
                {
                    Object.DestroyImmediate(go);
                    return;
                }
                Transform found = FindDeep(go.transform, PreviewRootName);
                if (found != null)
                {
                    Object.DestroyImmediate(found.gameObject);
                    return;
                }
            }
        }

        private static bool HasBlockingColliders(Vector3 worldPoint, float radius)
        {
            Vector3 probe = worldPoint + Vector3.up * radius;
            Collider[] hits = Physics.OverlapSphere(probe, radius, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] == null) continue;
                if (hits[i] is TerrainCollider) continue;
                return true;
            }
            return false;
        }

        private static Terrain FindTerrain(Scene scene)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                Terrain terrain = go.GetComponentInChildren<Terrain>(true);
                if (terrain != null) return terrain;
            }
            return null;
        }

        private static Transform FindDeep(Scene scene, string name)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                if (go.name == name) return go.transform;
                Transform found = FindDeep(go.transform, name);
                if (found != null) return found;
            }
            return null;
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name == name) return child;
                Transform found = FindDeep(child, name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
#endif
