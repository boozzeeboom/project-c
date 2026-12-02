#if UNITY_EDITOR
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectC.Items.EditorTools
{
    /// <summary>
    /// T-ITEM-VIS01: убирает старые primitive-заглушки из префаба дропа.
    /// Раньше PickupItem_Test.prefab содержал child "Visual" с встроенным кубом,
    /// из-за чего все выброшенные предметы выглядели кубами.
    /// </summary>
    public static class PickableItemVisualFixer
    {
        private const string DROP_PREFAB = "Assets/_Project/Prefabs/PickupItem_Test.prefab";

        [MenuItem("Tools/Project C/Items/Pickable Visuals/Fix Drop Pickup Prefab")]
        public static void FixDropPickupPrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(DROP_PREFAB);
            if (root == null)
            {
                Debug.LogError($"[PickableItemVisuals] Не найден префаб: {DROP_PREFAB}");
                return;
            }

            int removed = 0;
            foreach (var meshFilter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (meshFilter == null || meshFilter.sharedMesh == null) continue;
                if (!IsBuiltinPrimitive(meshFilter.sharedMesh.name)) continue;

                // Корень трогать нельзя — на нём PickupItem/NetworkObject.
                if (meshFilter.gameObject == root) continue;

                Debug.Log($"[PickableItemVisuals] Удаляю заглушку '{meshFilter.gameObject.name}' ({meshFilter.sharedMesh.name}) из {DROP_PREFAB}.");
                Object.DestroyImmediate(meshFilter.gameObject);
                removed++;
            }

            if (removed > 0)
            {
                PrefabUtility.SaveAsPrefabAsset(root, DROP_PREFAB);
                AssetDatabase.SaveAssets();
            }

            PrefabUtility.UnloadPrefabContents(root);
            Debug.Log($"[PickableItemVisuals] Fix Drop Pickup Prefab: удалено заглушек={removed}.");
        }

        private static bool IsBuiltinPrimitive(string meshName)
        {
            switch (meshName)
            {
                case "Cube":
                case "Cube Instance":
                case "Sphere":
                case "Sphere Instance":
                case "Cylinder":
                case "Cylinder Instance":
                case "Capsule":
                case "Capsule Instance":
                case "Plane":
                case "Plane Instance":
                case "Quad":
                case "Quad Instance":
                    return true;
                default:
                    return false;
            }
        }

        [MenuItem("Tools/Project C/Items/Pickable Visuals/Report Open Scene Pickups")]
        public static void ReportOpenScenePickups()
        {
            var sb = new StringBuilder();
            int total = 0;
            int withVisual = 0;
            int placeholders = 0;

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;

                foreach (var pickup in Object.FindObjectsByType<PickupItem>(FindObjectsInactive.Include))
                {
                    if (pickup.gameObject.scene != scene) continue;
                    total++;

                    var item = pickup.itemData;
                    bool hasVisual = item != null && item.visualPrefab != null;
                    if (hasVisual) withVisual++;

                    int rootRenderers = 0;
                    int primitiveChildren = 0;
                    foreach (var r in pickup.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var mf = r.GetComponent<MeshFilter>();
                        bool primitive = mf != null && mf.sharedMesh != null && IsBuiltinPrimitive(mf.sharedMesh.name);
                        if (r.gameObject == pickup.gameObject) rootRenderers++;
                        else if (primitive) primitiveChildren++;
                    }
                    placeholders += rootRenderers + primitiveChildren;

                    sb.AppendLine($"  {scene.name}/{pickup.name}: item='{(item != null ? item.itemName : "<null>")}', " +
                                  $"visual='{(hasVisual ? item.visualPrefab.name : "<none>")}', " +
                                  $"rootRenderers={rootRenderers}, primitiveChildren={primitiveChildren}");
                }
            }

            Debug.Log($"[PickableItemVisuals] Open-scene pickups: total={total}, withVisual={withVisual}, placeholders={placeholders}\n{sb}");
        }
    }
}
#endif
