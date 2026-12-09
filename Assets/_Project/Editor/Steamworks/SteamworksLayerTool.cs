// SteamworksLayerTool.cs (T-STEAM52)
// Слои префабов Steamworks и чистка layer-оверрайдов района.
//
// Правило: слой города (PRIMUM) должен стоять на префабе, а не на каждой сцене-инстансе.
// Тогда StwFillGenerator не обязан переписывать слои детям, и в сцене не появляется
// десятков тысяч оверрайдов m_Layer. Двери (DOOR_*) остаются на PRIMUM_DOORS:
// так они не попадают в NavMesh (PhysicsColliders) и видны VisibilityDirector'у.
//
// Меню:
//   ProjectC/Steamworks/Layers/1. Apply To Prefabs (All)
//   ProjectC/Steamworks/Layers/2. Revert District Layer Overrides

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Steamworks
{
    public static class SteamworksLayerTool
    {
        public const string CityLayerName = "PRIMUM";
        public const string DoorLayerName = "PRIMUM_DOORS";
        public const string DistrictRootName = "Primum_тороговая _аллея_жилые_районы_генератив_1";

        private const string MenuPath = "ProjectC/Steamworks/Layers/";

        public static int CityLayer
        {
            get { return LayerMask.NameToLayer(CityLayerName); }
        }

        /// <summary>Слой города на весь дом, PRIMUM_DOORS — на створки, петли и триггеры дверей.</summary>
        public static bool ApplyToPrefab(GameObject root, List<string> problems)
        {
            int city = CityLayer;
            int doors = LayerMask.NameToLayer(DoorLayerName);
            if (city < 0)
            {
                if (problems != null) problems.Add("нет слоя " + CityLayerName);
                return false;
            }
            if (doors < 0) doors = city;
            SetRecursive(root.transform, city, doors, root.transform);
            return true;
        }

        private static void SetRecursive(Transform transform, int city, int doors, Transform root)
        {
            bool inDoor = IsUnderDoor(transform, root);
            int layer = inDoor ? doors : city;
            if (transform.gameObject.layer != layer) transform.gameObject.layer = layer;
            for (int i = 0; i < transform.childCount; i++)
                SetRecursive(transform.GetChild(i), city, doors, root);
        }

        private static bool IsUnderDoor(Transform transform, Transform root)
        {
            for (var t = transform; t != null && t != root; t = t.parent)
            {
                if (t.name.StartsWith("DOOR_", StringComparison.Ordinal)) return true;
            }
            return false;
        }

        [MenuItem(MenuPath + "1. Apply To Prefabs (All)", false, 540)]
        public static void ApplyToAllPrefabs()
        {
            if (!EditorUtility.DisplayDialog("Steamworks: слои",
                    "Поставить PRIMUM на все префабы Steamworks, а DOOR_* — на PRIMUM_DOORS?",
                    "Применить", "Отмена"))
                return;

            var problems = new List<string>();
            var catalog = SteamworksPrefabBuilder.LoadCatalog();
            int ok = 0;
            if (catalog != null && catalog.items != null)
            {
                foreach (var entry in catalog.items)
                {
                    string path = "Assets/_Project/Prefabs/Steamworks/" +
                                  SteamworksPrefabBuilder.CategoryFolder(entry.kind) + "/" + entry.id + ".prefab";
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null)
                    {
                        problems.Add("нет префаба: " + path);
                        continue;
                    }
                    var instance = UnityEngine.Object.Instantiate(prefab);
                    try
                    {
                        if (ApplyToPrefab(instance, problems))
                        {
                            PrefabUtility.SaveAsPrefabAsset(instance, path);
                            ok++;
                        }
                    }
                    catch (Exception ex)
                    {
                        problems.Add(entry.id + ": " + ex.Message);
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(instance);
                    }
                }
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Report(problems, "Слои: " + ok + " префабов");
        }

        [MenuItem(MenuPath + "2. Revert District Layer Overrides", false, 541)]
        public static void RevertDistrictLayerOverrides()
        {
            var root = GameObject.Find(DistrictRootName);
            if (root == null)
            {
                Debug.LogError("[Steamworks] Нет района " + DistrictRootName + " в открытой сцене.");
                return;
            }
            if (!EditorUtility.DisplayDialog("Steamworks: слои района",
                    "Снять с инстансов района оверрайды m_Layer, чтобы слои брались из префаба?\n" +
                    "Сцену не сохраняю — проверьте и сохраните сами.", "Снять оверрайды", "Отмена"))
                return;

            int changed = 0;
            int skipped = 0;
            var transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                var go = transforms[i].gameObject;
                var source = PrefabUtility.GetCorrespondingObjectFromSource(go) as GameObject;
                if (source == null)
                {
                    skipped++;
                    continue;
                }
                if (go.layer == source.layer) continue;

                var so = new SerializedObject(go);
                var layerProperty = so.FindProperty("m_Layer");
                if (layerProperty == null) continue;
                PrefabUtility.RevertPropertyOverride(layerProperty, InteractionMode.AutomatedAction);
                changed++;
                if ((changed & 1023) == 0 && EditorUtility.DisplayCancelableProgressBar(
                        "Steamworks: слои района", "Снято оверрайдов: " + changed,
                        (float)i / transforms.Length))
                    break;
            }
            EditorUtility.ClearProgressBar();
            Debug.Log("[Steamworks] Снято оверрайдов слоя: " + changed + ", объектов без префаба: " + skipped);
        }

        private static void Report(List<string> problems, string message)
        {
            if (problems.Count == 0) Debug.Log("[Steamworks] " + message + " | проблем нет.");
            else
            {
                Debug.LogWarning("[Steamworks] " + message + " | проблем: " + problems.Count);
                int limit = Mathf.Min(problems.Count, 50);
                for (int i = 0; i < limit; i++) Debug.LogWarning("[Steamworks] " + problems[i]);
            }
        }
    }
}
#endif
