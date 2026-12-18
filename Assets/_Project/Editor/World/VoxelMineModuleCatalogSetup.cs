#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProjectC.World.VoxelMine.EditorTools
{
    // T-VOX37: создаёт/перезаполняет каталог mesh-модулей шахты в Resources.
    // Меню: Tools → Project C → World → Voxel Mine → Setup Module Catalog.
    public static class VoxelMineModuleCatalogSetup
    {
        private const string TargetDir = "Assets/_Project/Resources/World/VoxelMine";
        private const string TargetPath = TargetDir + "/VoxelMineModuleCatalog.asset";
        private const string PrefabDir = "Assets/_Project/Prefabs/Mining_parts/";

        [MenuItem("Tools/Project C/World/Voxel Mine/Setup Module Catalog")]
        public static void Setup()
        {
            EnsureFolder("Assets/_Project/Resources/World");
            EnsureFolder(TargetDir);

            VoxelMineModuleCatalog catalog = AssetDatabase.LoadAssetAtPath<VoxelMineModuleCatalog>(TargetPath);
            bool created = false;
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<VoxelMineModuleCatalog>();
                created = true;
            }

            List<VoxelMineModuleEntry> entries = new List<VoxelMineModuleEntry>
            {
                Module("crate", "Ящик", "PM_MINE_PROP_CRATE", 1, 1, 1),
                Module("barrel", "Бочка", "PM_MINE_PROP_BARREL", 1, 1, 1),
                Module("rail_4m", "Рельсы 4 м", "PM_MINE_RAIL_STRAIGHT_4M", 4, 1, 1),
                Module("rail_bumper", "Упор рельсов", "PM_MINE_RAIL_BUMPER", 1, 1, 2),
            };

            SerializedObject so = new SerializedObject(catalog);
            SerializedProperty list = so.FindProperty("_entries");
            list.arraySize = entries.Count;
            for (int i = 0; i < entries.Count; i++)
            {
                VoxelMineModuleEntry e = entries[i];
                SerializedProperty el = list.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("Id").stringValue = e.Id;
                el.FindPropertyRelative("DisplayName").stringValue = e.DisplayName;
                el.FindPropertyRelative("Prefab").objectReferenceValue = e.Prefab;
                el.FindPropertyRelative("SizeX").intValue = e.SizeX;
                el.FindPropertyRelative("SizeY").intValue = e.SizeY;
                el.FindPropertyRelative("SizeZ").intValue = e.SizeZ;
                el.FindPropertyRelative("CostItemName").stringValue = e.CostItemName;
                el.FindPropertyRelative("CostItemIdHint").intValue = e.CostItemIdHint;
                el.FindPropertyRelative("CostQuantity").intValue = e.CostQuantity;
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            if (created)
            {
                AssetDatabase.CreateAsset(catalog, TargetPath);
            }
            else
            {
                EditorUtility.SetDirty(catalog);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[VoxelMine] T-VOX37: каталог модулей готов: " + TargetPath + " (модулей=" + entries.Count + ")");
        }

        private static VoxelMineModuleEntry Module(string id, string displayName, string prefabName, int sx, int sy, int sz)
        {
            string path = PrefabDir + prefabName + ".prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning("[VoxelMine] T-VOX37: префаб модуля не найден: " + path);
            }

            return new VoxelMineModuleEntry
            {
                Id = id,
                DisplayName = displayName,
                Prefab = prefab,
                SizeX = sx,
                SizeY = sy,
                SizeZ = sz,
                CostItemName = "",
                CostItemIdHint = 0,
                CostQuantity = 0,
            };
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = System.IO.Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
