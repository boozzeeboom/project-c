#if UNITY_EDITOR
using System.Text;
using ProjectC.Items.Network;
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

            if (root.GetComponent<PickupItemNetworkState>() == null)
            {
                root.AddComponent<PickupItemNetworkState>();
                PrefabUtility.SaveAsPrefabAsset(root, DROP_PREFAB);
                AssetDatabase.SaveAssets();
                Debug.Log($"[PickableItemVisuals] Добавлен PickupItemNetworkState в {DROP_PREFAB}.");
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

        [MenuItem("Tools/Project C/Items/Pickable Visuals/Report Registry Visuals")]
        public static void ReportRegistryVisuals()
        {
            const string registryPath = "Assets/_Project/Resources/Items/Data/ItemRegistry.asset";
            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(registryPath);
            if (registry == null)
            {
                Debug.LogError($"[PickableItemVisuals] Не найден ItemRegistry: {registryPath}");
                return;
            }

            var sb = new StringBuilder();
            int total = 0;
            int nullVisual = 0;
            int missingAsset = 0;

            foreach (var entry in registry.GetEntries())
            {
                total++;
                if (entry.item == null)
                {
                    missingAsset++;
                    continue;
                }
                if (entry.item.visualPrefab == null)
                {
                    nullVisual++;
                    if (nullVisual <= 40)
                    {
                        var path = AssetDatabase.GetAssetPath(entry.item);
                        sb.AppendLine($"  null: {entry.item.itemName} ({entry.item.itemType}) -> {path}");
                    }
                }
            }

            Debug.Log($"[PickableItemVisuals] Registry: total={total}, nullVisual={nullVisual}, missingAsset={missingAsset}\n{sb}");
        }

        [MenuItem("Tools/Project C/Items/Pickable Visuals/Report All Item Visuals")]
        public static void ReportAllItemVisuals()
        {
            var sb = new StringBuilder();
            int total = 0;
            int nullVisual = 0;
            var byFolder = new System.Collections.Generic.Dictionary<string, int>();

            foreach (var guid in AssetDatabase.FindAssets("t:ItemData"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
                if (item == null) continue;
                total++;
                if (item.visualPrefab == null)
                {
                    nullVisual++;
                    var folder = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
                    byFolder.TryGetValue(folder, out var n);
                    byFolder[folder] = n + 1;
                    if (nullVisual <= 40)
                        sb.AppendLine($"  null: {item.itemName} ({item.itemType}) -> {path}");
                }
            }

            var folders = new StringBuilder();
            foreach (var kv in byFolder)
                folders.AppendLine($"  {kv.Value,4}  {kv.Key}");

            Debug.Log($"[PickableItemVisuals] All ItemData: total={total}, nullVisual={nullVisual}\n{sb}\nFolders with nulls:\n{folders}");
        }

        [MenuItem("Tools/Project C/Items/Pickable Visuals/Report Drop Ids 1871 1947")]
        public static void ReportDropIds()
        {
            const string registryPath = "Assets/_Project/Resources/Items/Data/ItemRegistry.asset";
            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(registryPath);
            if (registry == null)
            {
                Debug.LogError("[PickableItemVisuals] ItemRegistry не найден.");
                return;
            }

            foreach (int id in new[] { 1871, 1947 })
            {
                if (registry.TryGetItem(id, out var item) && item != null)
                {
                    var path = AssetDatabase.GetAssetPath(item);
                    Debug.Log($"[PickableItemVisuals] id={id}: '{item.itemName}' ({item.itemType}), " +
                              $"visual={(item.visualPrefab != null ? item.visualPrefab.name : "<null>")}, path={path}");
                }
                else
                {
                    Debug.Log($"[PickableItemVisuals] id={id}: NOT IN REGISTRY");
                }
            }
        }

        [MenuItem("Tools/Project C/Items/Pickable Visuals/Report Drop Area")]
        public static void ReportDropArea()
        {
            var points = new[]
            {
                new Vector3(-96.72f, -72.64f, 82.04f),
                new Vector3(-102.25f, -72.64f, 82.93f)
            };

            foreach (var point in points)
            {
                var hits = Physics.OverlapSphere(point, 2.5f, ~0, QueryTriggerInteraction.Ignore);
                Debug.Log($"[PickableItemVisuals] Drop area {point}: colliders={hits.Length}");
                int shown = 0;
                foreach (var hit in hits)
                {
                    if (hit == null) continue;
                    var t = hit.transform;
                    string path = t.name;
                    var p = t.parent;
                    for (int i = 0; i < 4 && p != null; i++)
                    {
                        path = p.name + "/" + path;
                        p = p.parent;
                    }
                    Debug.Log($"[PickableItemVisuals]   {hit.GetType().Name} layer={t.gameObject.layer} " +
                              $"bounds={hit.bounds.size} at={hit.bounds.center} path={path}");
                    if (++shown >= 12) break;
                }
            }
        }

        [MenuItem("Tools/Project C/Items/Pickable Visuals/Report Prefab Bounds")]
        public static void ReportPrefabBounds()
        {
            int count = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.Contains("Prefabs/Items/PickableModels/")) continue;
                count++;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;

                var renderers = prefab.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0)
                {
                    Debug.Log($"[PickableItemVisuals] Bounds {prefab.name}: NO RENDERERS");
                    continue;
                }

                Bounds bounds = renderers[0].bounds;
                int verts = 0;
                foreach (var r in renderers)
                {
                    bounds.Encapsulate(r.bounds);
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null) verts += mf.sharedMesh.vertexCount;
                }

                Debug.Log($"[PickableItemVisuals] Bounds {prefab.name}: size={bounds.size}, center={bounds.center}, verts={verts}, renderers={renderers.Length}");
            }
            Debug.Log($"[PickableItemVisuals] Prefab bounds scanned={count}");
        }

        [MenuItem("Tools/Project C/Items/Pickable Visuals/Test Drop Visual Spawn")]
        public static void TestDropVisualSpawn()
        {
            const string dropPrefabPath = "Assets/_Project/Prefabs/PickupItem_Test.prefab";
            var dropPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(dropPrefabPath);
            if (dropPrefab == null)
            {
                Debug.LogError($"[PickableItemVisuals] Не найден {dropPrefabPath}");
                return;
            }

            ItemData sample = null;
            foreach (var guid in AssetDatabase.FindAssets("t:ItemData"))
            {
                var item = AssetDatabase.LoadAssetAtPath<ItemData>(AssetDatabase.GUIDToAssetPath(guid));
                if (item != null && item.itemName == "Cargo Power of Attorney")
                {
                    sample = item;
                    break;
                }
            }
            if (sample == null)
            {
                Debug.LogError("[PickableItemVisuals] Не найден образец ItemData 'Cargo Power of Attorney'.");
                return;
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(dropPrefab);
            var pickup = instance.GetComponent<PickupItem>();
            pickup.itemData = sample;

            var method = typeof(PickupItem).GetMethod("EnsureVisualFromItemData",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic);
            method?.Invoke(pickup, null);

            var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
            var sb = new StringBuilder();
            foreach (var r in renderers)
            {
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                sb.Append(" [").Append(r.gameObject.name)
                  .Append(" mesh=").Append(mesh != null ? mesh.name : "<null>")
                  .Append(" verts=").Append(mesh != null ? mesh.vertexCount : -1)
                  .Append(" idx=").Append(mesh != null && mesh.subMeshCount > 0 ? mesh.GetIndexCount(0).ToString() : "-")
                  .Append(" readable=").Append(mesh != null && mesh.isReadable)
                  .Append(" meshBounds=").Append(mesh != null ? mesh.bounds.size.ToString() : "-")
                  .Append(" enabled=").Append(r.enabled)
                  .Append(" active=").Append(r.gameObject.activeInHierarchy)
                  .Append(" lossy=").Append(r.transform.lossyScale)
                  .Append(" local=").Append(r.transform.localScale)
                  .Append(" bounds=").Append(r.bounds.size).Append(']');
            }
            Debug.Log($"[PickableItemVisuals] Test drop spawn: item='{sample.itemName}', " +
                      $"visual='{sample.visualPrefab.name}', renderers={renderers.Length}:{sb}");

            var direct = (GameObject)PrefabUtility.InstantiatePrefab(sample.visualPrefab);
            var directRenderer = direct.GetComponentInChildren<MeshRenderer>(true);
            var directMesh = directRenderer != null ? directRenderer.GetComponent<MeshFilter>()?.sharedMesh : null;
            Debug.Log($"[PickableItemVisuals] Direct prefab '{sample.visualPrefab.name}': " +
                      $"rendererBounds={(directRenderer != null ? directRenderer.bounds.size.ToString() : "-")}, " +
                      $"meshBounds={(directMesh != null ? directMesh.bounds.size.ToString() : "-")}, " +
                      $"verts={(directMesh != null ? directMesh.vertexCount : -1)}");
            Object.DestroyImmediate(direct);

            Object.DestroyImmediate(instance);
        }
    }
}
#endif
