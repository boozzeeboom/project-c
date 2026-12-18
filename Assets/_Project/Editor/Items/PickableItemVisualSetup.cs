#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using ProjectC.Items;

namespace ProjectC.Items.EditorTools
{
    /// <summary>
    /// T-ITEM-VIS01: создаёт общие материалы и префабы для 20 low-poly архетипов
    /// pickable-предметов и назначает их в ItemData.visualPrefab по ItemVisualMap.csv.
    /// Повторный запуск идемпотентен: материалы обновляются, префабы пересобираются,
    /// уже назначенный visualPrefab не перезаписывается.
    /// </summary>
    public static class PickableItemVisualSetup
    {
        private const string MODEL_DIR = "Assets/_Project/Art/Items/PickableModels";
        private const string MAT_DIR = MODEL_DIR + "/Materials";
        private const string PREFAB_DIR = "Assets/_Project/Prefabs/Items/PickableModels";
        private const string MAP_CSV = "Assets/_Project/Data/Items/ItemVisualMap.csv";
        private const string ITEMS_DIR = "Assets/_Project/Resources/Items";

        private static readonly string[] ModelGroups =
        {
            "Sack", "Crate", "Barrel", "Ingot", "Ore", "Crystal", "Bottle", "Can", "Pot", "Tool",
            "Blade", "Gun", "AmmoBox", "Cloth", "Book", "MedKit", "Device", "Lantern", "Cylinder", "Key",
            // T-GT01: формы GT-материалов (SM_Item_<Group>.fbx смоделированы в Blender)
            "Plate", "PlateCurved", "Gear", "GearSmall", "Rotor", "Screw", "Bolt", "Spring", "Ring",
            "FineCoil", "CableCoil", "FoilSheet", "CircuitBoard", "CircuitChip",
            // T-VOX10n: камень/булыжник — отдельный префаб на основе каменной глыбы SM_Item_Ore.
            "Stone"
        };

        private struct MatSpec
        {
            public string name;
            public Color color;
            public float metallic;
            public float smoothness;
            public Color emission;

            public MatSpec(string name, Color color, float metallic, float smoothness, Color emission = default)
            {
                this.name = name;
                this.color = color;
                this.metallic = metallic;
                this.smoothness = smoothness;
                this.emission = emission;
            }
        }

        private static readonly MatSpec[] Materials =
        {
            new MatSpec("M_Item_Wood_Dark",   C(0.145f, 0.085f, 0.045f), 0.0f, 0.25f),
            new MatSpec("M_Item_Wood_Pale",   C(0.420f, 0.290f, 0.150f), 0.0f, 0.30f),
            new MatSpec("M_Item_Iron",        C(0.105f, 0.115f, 0.125f), 0.85f, 0.45f),
            new MatSpec("M_Item_Steel",       C(0.420f, 0.440f, 0.470f), 0.90f, 0.68f),
            new MatSpec("M_Item_Brass",       C(0.520f, 0.350f, 0.100f), 1.00f, 0.70f),
            new MatSpec("M_Item_Cloth_Tan",   C(0.400f, 0.310f, 0.180f), 0.0f, 0.10f),
            new MatSpec("M_Item_Cloth_Olive", C(0.180f, 0.210f, 0.110f), 0.0f, 0.10f),
            new MatSpec("M_Item_Cloth_Red",   C(0.330f, 0.075f, 0.055f), 0.0f, 0.10f),
            new MatSpec("M_Item_Paper",       C(0.760f, 0.700f, 0.550f), 0.0f, 0.15f),
            new MatSpec("M_Item_Leather",     C(0.160f, 0.085f, 0.040f), 0.0f, 0.35f),
            new MatSpec("M_Item_Glass_Green", C(0.055f, 0.170f, 0.115f), 0.15f, 0.82f),
            new MatSpec("M_Item_Glass_Blue",  C(0.060f, 0.150f, 0.260f), 0.15f, 0.82f),
            new MatSpec("M_Item_Emissive_Cyan",  C(0.050f, 0.550f, 0.650f), 0.0f, 0.70f, C(0.05f, 0.65f, 0.80f) * 4f),
            new MatSpec("M_Item_Emissive_Warm",  C(1.000f, 0.420f, 0.080f), 0.0f, 0.70f, C(1.00f, 0.45f, 0.10f) * 6f),
            new MatSpec("M_Item_Emissive_Meziy", C(0.480f, 0.120f, 0.720f), 0.0f, 0.70f, C(0.55f, 0.12f, 0.85f) * 5f),
            new MatSpec("M_Item_Paint_Red",   C(0.500f, 0.055f, 0.035f), 0.10f, 0.40f),
            new MatSpec("M_Item_Paint_White", C(0.780f, 0.760f, 0.680f), 0.10f, 0.40f),
            new MatSpec("M_Item_Paint_Green", C(0.055f, 0.150f, 0.085f), 0.10f, 0.40f),
            new MatSpec("M_Item_Rubber",      C(0.025f, 0.025f, 0.028f), 0.0f, 0.10f),
            new MatSpec("M_Item_Liquid_Amber",C(0.550f, 0.200f, 0.040f), 0.0f, 0.75f),
            new MatSpec("M_Item_Stone",       C(0.400f, 0.380f, 0.350f), 0.0f, 0.12f),
        };

        private static Color C(float r, float g, float b) => new Color(r, g, b, 1f);

        [MenuItem("Tools/Project C/Items/Pickable Visuals/Setup All")]
        public static void SetupAll()
        {
            EnsureFolder(MODEL_DIR);
            EnsureFolder(MAT_DIR);
            EnsureFolder(PREFAB_DIR);

            var shared = CreateOrUpdateMaterials();
            var prefabs = BuildPrefabs(shared);
            int assigned = AssignItemData(prefabs);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[PickableItemVisuals] Готово: материалов={shared.Count}, префабов={prefabs.Count}, ItemData назначено={assigned}.");
            Verify();
        }

        [MenuItem("Tools/Project C/Items/Pickable Visuals/Verify")]
        public static void Verify()
        {
            var fbx = AssetDatabase.FindAssets("t:Model", new[] { MODEL_DIR });
            var prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { PREFAB_DIR });
            var items = AssetDatabase.FindAssets("t:ItemData", new[] { ITEMS_DIR });

            int assigned = 0;
            int nullVisual = 0;
            int missingRenderers = 0;
            var usedPrefabs = new HashSet<string>();

            foreach (var guid in items)
            {
                var item = AssetDatabase.LoadAssetAtPath<ItemData>(AssetDatabase.GUIDToAssetPath(guid));
                if (item == null) continue;
                if (item.visualPrefab != null)
                {
                    assigned++;
                    usedPrefabs.Add(AssetDatabase.GetAssetPath(item.visualPrefab));
                }
                else
                {
                    nullVisual++;
                }
            }

            foreach (var guid in prefabs)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;
                var renderers = prefab.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) missingRenderers++;
                foreach (var r in renderers)
                {
                    if (r.sharedMaterials == null || r.sharedMaterials.Length == 0) missingRenderers++;
                }
            }

            Debug.Log($"[PickableItemVisuals] Verify: FBX={fbx.Length}, prefabs={prefabs.Length}, " +
                      $"ItemData={items.Length}, с visual={assigned}, без visual={nullVisual}, " +
                      $"уникальных prefab'ов используется={usedPrefabs.Count}, проблемных renderer'ов={missingRenderers}.");
        }

        // T-VOX10n: точечный запуск для камня — создаёт/обновляет M_Item_Stone и PF_Item_Stone,
        // назначает visualPrefab предмету «Камень» (Item_Resources_Stone). Повторный запуск безопасен.
        [MenuItem("Tools/Project C/Items/Pickable Visuals/Setup Stone")]
        public static void SetupStoneVisual()
        {
            EnsureFolder(MODEL_DIR);
            EnsureFolder(MAT_DIR);
            EnsureFolder(PREFAB_DIR);

            var shared = CreateOrUpdateMaterials();
            var prefab = BuildPrefab("Stone", shared);
            if (prefab == null)
            {
                Debug.LogError("[PickableItemVisuals] Stone: префаб не собран.");
                return;
            }

            const string itemPath = ITEMS_DIR + "/Item_Resources_Stone.asset";
            var item = AssetDatabase.LoadAssetAtPath<ItemData>(itemPath);
            if (item == null)
            {
                Debug.LogError("[PickableItemVisuals] Stone: не найден ItemData " + itemPath);
                return;
            }

            item.visualPrefab = prefab;
            EditorUtility.SetDirty(item);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[PickableItemVisuals] Stone: visualPrefab=" + AssetDatabase.GetAssetPath(prefab)
                + " -> " + item.itemName + " (" + itemPath + ")");
        }

        private static Dictionary<string, Material> CreateOrUpdateMaterials()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (shader == null)
            {
                Debug.LogError("[PickableItemVisuals] Не найден URP Lit shader.");
                return new Dictionary<string, Material>();
            }

            var result = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            foreach (var spec in Materials)
            {
                var path = $"{MAT_DIR}/{spec.name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(shader) { name = spec.name };
                    AssetDatabase.CreateAsset(mat, path);
                }
                else if (mat.shader != shader)
                {
                    mat.shader = shader;
                }

                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", spec.color);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", spec.color);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", spec.metallic);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", spec.smoothness);
                if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", spec.smoothness);

                if (spec.emission.maxColorComponent > 0.001f)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", spec.emission);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                }

                EditorUtility.SetDirty(mat);
                result[spec.name] = mat;
            }
            return result;
        }

        private static Dictionary<string, GameObject> BuildPrefabs(Dictionary<string, Material> shared)
        {
            var result = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);

            foreach (var group in ModelGroups)
            {
                var prefab = BuildPrefab(group, shared);
                if (prefab != null) result[group] = prefab;
            }
            return result;
        }

        private static GameObject BuildPrefab(string group, Dictionary<string, Material> shared)
        {
            // T-VOX10n: отдельной FBX для камня нет — каменная глыба берётся из SM_Item_Ore
            // и перекрашивается в M_Item_Stone (без рудных материалов).
            var modelGroup = string.Equals(group, "Stone", StringComparison.OrdinalIgnoreCase) ? "Ore" : group;
            var fbxPath = $"{MODEL_DIR}/SM_Item_{modelGroup}.fbx";
            var prefabPath = $"{PREFAB_DIR}/PF_Item_{group}.prefab";
            if (!File.Exists(fbxPath))
            {
                Debug.LogError($"[PickableItemVisuals] Нет модели: {fbxPath}");
                return null;
            }

            var importer = (ModelImporter)AssetImporter.GetAtPath(fbxPath);
            if (importer != null)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
                importer.SearchAndRemapMaterials(ModelImporterMaterialName.BasedOnMaterialName,
                                                 ModelImporterMaterialSearch.Everywhere);
                importer.SaveAndReimport();
            }

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (model == null)
            {
                Debug.LogError($"[PickableItemVisuals] Не загрузилась модель: {fbxPath}");
                return null;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
            if (PrefabUtility.IsPartOfPrefabInstance(go))
                PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = "PF_Item_" + group;
            if (string.Equals(group, "Stone", StringComparison.OrdinalIgnoreCase)
                && shared.TryGetValue("M_Item_Stone", out var stoneMat) && stoneMat != null)
            {
                SetAllMaterials(go, stoneMat);
            }
            else
            {
                ReplaceMaterials(go, shared);
            }

            foreach (var col in go.GetComponentsInChildren<Collider>(true))
                UnityEngine.Object.DestroyImmediate(col);

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            UnityEngine.Object.DestroyImmediate(go);
            return prefab;
        }

        private static void SetAllMaterials(GameObject go, Material material)
        {
            foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
            {
                var mats = renderer.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = material;
                renderer.sharedMaterials = mats;
            }
        }

        private static void ReplaceMaterials(GameObject go, Dictionary<string, Material> shared)
        {
            foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
            {
                var mats = renderer.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null) continue;
                    if (shared.TryGetValue(src.name, out var target))
                    {
                        mats[i] = target;
                    }
                    else
                    {
                        Debug.LogWarning($"[PickableItemVisuals] {go.name}: неизвестный материал '{src.name}'.");
                    }
                }
                renderer.sharedMaterials = mats;
            }
        }

        private static int AssignItemData(Dictionary<string, GameObject> prefabs)
        {
            if (!File.Exists(MAP_CSV))
            {
                Debug.LogError($"[PickableItemVisuals] Нет карты: {MAP_CSV}");
                return 0;
            }

            var map = ReadMap(MAP_CSV);
            var prefabByGroup = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in prefabs)
            {
                var path = $"{PREFAB_DIR}/PF_Item_{kv.Key}.prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null) prefabByGroup[kv.Key] = prefab;
            }

            int assigned = 0;
            int skippedExisting = 0;
            int missingGroup = 0;
            int missingPrefab = 0;
            var groupsUsed = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var guid in AssetDatabase.FindAssets("t:ItemData", new[] { ITEMS_DIR }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
                if (item == null || string.IsNullOrEmpty(item.itemName)) continue;

                if (item.visualPrefab != null)
                {
                    var existingPath = AssetDatabase.GetAssetPath(item.visualPrefab);
                    if (!string.IsNullOrEmpty(existingPath) &&
                        existingPath.StartsWith(PREFAB_DIR, StringComparison.OrdinalIgnoreCase))
                    {
                        skippedExisting++;
                        continue;
                    }
                }

                if (!map.TryGetValue(item.itemName, out var group))
                {
                    missingGroup++;
                    if (missingGroup <= 30) Debug.Log($"[PickableItemVisuals] нет группы: '{item.itemName}' ({item.itemType})");
                    continue;
                }
                if (string.Equals(group, "BarStack", StringComparison.OrdinalIgnoreCase)) group = "Ingot";
                if (!prefabByGroup.TryGetValue(group, out var prefab))
                {
                    missingPrefab++;
                    continue;
                }

                item.visualPrefab = prefab;
                EditorUtility.SetDirty(item);
                assigned++;
                groupsUsed[group] = groupsUsed.TryGetValue(group, out var n) ? n + 1 : 1;
            }

            Debug.Log($"[PickableItemVisuals] ItemData: назначено={assigned}, уже было={skippedExisting}, " +
                      $"нет группы={missingGroup}, нет prefab={missingPrefab}.");
            foreach (var kv in groupsUsed)
                Debug.Log($"[PickableItemVisuals]   {kv.Key}: {kv.Value}");

            return assigned;
        }

        private static Dictionary<string, string> ReadMap(string csvPath)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var lines = File.ReadAllLines(csvPath, Encoding.UTF8);
            if (lines.Length == 0) return result;

            var header = ParseCsvLine(lines[0]);
            int nameIdx = IndexOf(header, "Name");
            int groupIdx = IndexOf(header, "Group");
            if (nameIdx < 0 || groupIdx < 0)
            {
                Debug.LogError("[PickableItemVisuals] В CSV нет колонок Name/Group.");
                return result;
            }

            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                var cols = ParseCsvLine(lines[i]);
                if (cols.Count <= Mathf.Max(nameIdx, groupIdx)) continue;
                var name = cols[nameIdx].Trim();
                var group = cols[groupIdx].Trim();
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(group)) continue;
                result[name] = group;
            }
            return result;
        }

        private static int IndexOf(List<string> list, string value)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Trim(), value, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        private static List<string> ParseCsvLine(string line)
        {
            var cols = new List<string>();
            var sb = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (ch == '"')
                {
                    if (quoted && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        sb.Append('"');
                        i++;
                    }
                    else
                    {
                        quoted = !quoted;
                    }
                }
                else if (ch == ',' && !quoted)
                {
                    cols.Add(sb.ToString());
                    sb.Length = 0;
                }
                else
                {
                    sb.Append(ch);
                }
            }
            cols.Add(sb.ToString());
            return cols;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            var leaf = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
