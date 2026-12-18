#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace ProjectC.World.VoxelMine.EditorTools
{
    // T-VOX10n: материал основного камня шахты. Берёт шейдер/настройки каменной кладки
    // (M_PC_Cobble) и сохраняет отдельный ассет в Resources — VoxelMineWorldView грузит его
    // для VoxelBlockId.Stone вместо плоской заливки цветом.
    // Меню: Tools → Project C → World → Voxel Mine → Setup Stone Material.
    public static class VoxelStoneAssetSetup
    {
        private const string SourceMatPath = "Assets/_Project/Materials/Cobble/M_PC_Cobble.mat";
        private const string TargetDir = "Assets/_Project/Resources/World/VoxelMine";
        private const string TargetMatPath = TargetDir + "/VoxelStone.mat";

        [MenuItem("Tools/Project C/World/Voxel Mine/Setup Stone Material")]
        public static void Setup()
        {
            EnsureFolder("Assets/_Project/Resources/World");
            EnsureFolder(TargetDir);

            Material source = AssetDatabase.LoadAssetAtPath<Material>(SourceMatPath);
            if (source == null)
            {
                Debug.LogError("[VoxelMine] Не найден исходный материал камня: " + SourceMatPath);
                return;
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(TargetMatPath);
            if (mat == null)
            {
                mat = new Material(source);
                AssetDatabase.CreateAsset(mat, TargetMatPath);
            }
            else
            {
                mat.shader = source.shader;
                mat.CopyPropertiesFromMaterial(source);
            }

            mat.name = "VoxelStone";
            if (mat.HasProperty("_Stone_Color")) mat.SetColor("_Stone_Color", new Color(0.36f, 0.35f, 0.33f, 1f));
            if (mat.HasProperty("_Stone_Light_Color")) mat.SetColor("_Stone_Light_Color", new Color(0.52f, 0.50f, 0.46f, 1f));
            if (mat.HasProperty("_Stone_Scale")) mat.SetFloat("_Stone_Scale", 2.2f);
            if (mat.HasProperty("_Moss_Amount")) mat.SetFloat("_Moss_Amount", 0.15f);
            if (mat.HasProperty("_Lichen_Amount")) mat.SetFloat("_Lichen_Amount", 0.15f);
            if (mat.HasProperty("_Dirt_Amount")) mat.SetFloat("_Dirt_Amount", 0.25f);
            if (mat.HasProperty("_Crack_Amount")) mat.SetFloat("_Crack_Amount", 0.5f);

            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[VoxelMine] VoxelStone material готов: " + TargetMatPath + " (shader=" + mat.shader.name + ")");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            var leaf = System.IO.Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
