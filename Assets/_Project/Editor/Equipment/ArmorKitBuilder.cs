using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectC.Equipment;
using ProjectC.Equipment.Visual;
using ProjectC.Items;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectC.Editor.Equipment
{
    public static class ArmorKitBuilder
    {
        // T-GT01R1: человеческие имена брони (словарь из T-GT01_NAMES_FIX §1.3.1; ключ = код Clothing_ARM_*)
        private static readonly System.Collections.Generic.Dictionary<string, string> HumanArmorNames = new System.Collections.Generic.Dictionary<string, string>
        {
            ["Clothing_ARM_01_STEEL_BACK"] = "Стальная наспинная пластина",
            ["Clothing_ARM_01_STEEL_BELT"] = "Стальной пояс",
            ["Clothing_ARM_01_STEEL_CHEST"] = "Стальной нагрудник",
            ["Clothing_ARM_01_STEEL_FEET"] = "Стальные сапоги",
            ["Clothing_ARM_01_STEEL_HEAD"] = "Стальной шлем",
            ["Clothing_ARM_01_STEEL_LEGS"] = "Стальные поножи",
            ["Clothing_ARM_01_STEEL_SHOULDERS"] = "Стальные наплечники",
            ["Clothing_ARM_02_COMPOSITE_BACK"] = "Композитная наспинная пластина",
            ["Clothing_ARM_02_COMPOSITE_BELT"] = "Композитный пояс",
            ["Clothing_ARM_02_COMPOSITE_CHEST"] = "Композитный нагрудник",
            ["Clothing_ARM_02_COMPOSITE_FEET"] = "Композитные сапоги",
            ["Clothing_ARM_02_COMPOSITE_HEAD"] = "Композитный шлем",
            ["Clothing_ARM_02_COMPOSITE_LEGS"] = "Композитные поножи",
            ["Clothing_ARM_02_COMPOSITE_SHOULDERS"] = "Композитные наплечники",
            ["Clothing_ARM_03_BRONZE_BACK"] = "Бронзовая наспинная пластина",
            ["Clothing_ARM_03_BRONZE_BELT"] = "Бронзовый пояс",
            ["Clothing_ARM_03_BRONZE_CHEST"] = "Бронзовый нагрудник",
            ["Clothing_ARM_03_BRONZE_FEET"] = "Бронзовые сапоги",
            ["Clothing_ARM_03_BRONZE_HEAD"] = "Бронзовый шлем",
            ["Clothing_ARM_03_BRONZE_LEGS"] = "Бронзовые поножи",
            ["Clothing_ARM_03_BRONZE_SHOULDERS"] = "Бронзовые наплечники",
            ["Clothing_ARM_04_AGRAV_BACK"] = "Антигравитационная наспинная пластина",
            ["Clothing_ARM_04_AGRAV_BELT"] = "Антигравитационный пояс",
            ["Clothing_ARM_04_AGRAV_CHEST"] = "Антигравитационный нагрудник",
            ["Clothing_ARM_04_AGRAV_FEET"] = "Антигравитационные сапоги",
            ["Clothing_ARM_04_AGRAV_HEAD"] = "Антигравитационный шлем",
            ["Clothing_ARM_04_AGRAV_LEGS"] = "Антигравитационные поножи",
            ["Clothing_ARM_04_AGRAV_SHOULDERS"] = "Антигравитационные наплечники",
            ["Clothing_ARM_05_MEDICAL_BACK"] = "Медицинская наспинная пластина",
            ["Clothing_ARM_05_MEDICAL_BELT"] = "Медицинский пояс",
            ["Clothing_ARM_05_MEDICAL_CHEST"] = "Медицинский нагрудник",
            ["Clothing_ARM_05_MEDICAL_FEET"] = "Медицинские сапоги",
            ["Clothing_ARM_05_MEDICAL_FIELD_CHEST"] = "Полевой медицинский нагрудник",
            ["Clothing_ARM_05_MEDICAL_FIELD_FEET"] = "Полевые медицинские сапоги",
            ["Clothing_ARM_05_MEDICAL_FIELD_LEGS"] = "Полевые медицинские поножи",
            ["Clothing_ARM_05_MEDICAL_FIELD_SHOULDERS"] = "Полевые медицинские наплечники",
            ["Clothing_ARM_05_MEDICAL_LEGS"] = "Медицинские поножи",
            ["Clothing_ARM_05_MEDICAL_SHOULDERS"] = "Медицинские наплечники",
            ["Clothing_ARM_06_CHEMICAL_BACK"] = "Химическая наспинная пластина",
            ["Clothing_ARM_06_CHEMICAL_BELT"] = "Химический пояс",
            ["Clothing_ARM_07_ENGINEER_BACK"] = "Инженерная наспинная пластина",
            ["Clothing_ARM_07_ENGINEER_BELT"] = "Инженерный пояс",
            ["Clothing_ARM_07_THOUGHTS_ENGINEER_CHEST"] = "Нагрудник инженера мысли",
            ["Clothing_ARM_07_THOUGHTS_ENGINEER_FEET"] = "Сапоги инженера мысли",
            ["Clothing_ARM_07_THOUGHTS_ENGINEER_LEGS"] = "Поножи инженера мысли",
            ["Clothing_ARM_07_THOUGHTS_ENGINEER_SHOULDERS"] = "Наплечники инженера мысли",
            ["Clothing_ARM_08_RESEARCH_BACK"] = "Исследовательская наспинная пластина",
            ["Clothing_ARM_08_RESEARCH_BELT"] = "Исследовательский пояс",
            ["Clothing_ARM_09_SUPERHEAVY_CHEST"] = "Сверхтяжёлый нагрудник",
            ["Clothing_ARM_09_SUPERHEAVY_FEET"] = "Сверхтяжёлые сапоги",
            ["Clothing_ARM_09_SUPERHEAVY_HANDS"] = "Сверхтяжёлые перчатки",
            ["Clothing_ARM_09_SUPERHEAVY_LAMES_CHEST"] = "Сверхтяжёлый ламеллярный нагрудник",
            ["Clothing_ARM_09_SUPERHEAVY_LEGS"] = "Сверхтяжёлые поножи",
            ["Clothing_ARM_09_SUPERHEAVY_SHOULDERS"] = "Сверхтяжёлые наплечники",
            ["Clothing_ARM_10_TANK_CHEST"] = "Танковый нагрудник",
            ["Clothing_ARM_10_TANK_FEET"] = "Танковые сапоги",
            ["Clothing_ARM_10_TANK_HANDS"] = "Танковые перчатки",
            ["Clothing_ARM_10_TANK_LAMES_CHEST"] = "Танковый ламеллярный нагрудник",
            ["Clothing_ARM_10_TANK_LEGS"] = "Танковые поножи",
            ["Clothing_ARM_10_TANK_SHOULDERS"] = "Танковые наплечники",
            ["Clothing_ARM_11_RANGER_BELT"] = "Рейнджерский пояс",
            ["Clothing_ARM_11_RANGER_CHEST"] = "Рейнджерский нагрудник",
            ["Clothing_ARM_11_RANGER_FEET"] = "Рейнджерские сапоги",
            ["Clothing_ARM_11_RANGER_HANDS"] = "Рейнджерские перчатки",
            ["Clothing_ARM_11_RANGER_LEGS"] = "Рейнджерские поножи",
            ["Clothing_ARM_11_RANGER_SHOULDERS"] = "Рейнджерские наплечники",
            ["Clothing_ARM_12_CHROME_BELT"] = "Хромовый пояс",
            ["Clothing_ARM_12_CHROME_CHEST"] = "Хромовый нагрудник",
            ["Clothing_ARM_12_CHROME_FEET"] = "Хромовые сапоги",
            ["Clothing_ARM_12_CHROME_HANDS"] = "Хромовые перчатки",
            ["Clothing_ARM_12_CHROME_LEGS"] = "Хромовые поножи",
            ["Clothing_ARM_12_CHROME_SHOULDERS"] = "Хромовые наплечники",
            ["Clothing_ARM_13_RUNIC_BELT"] = "Рунический пояс",
            ["Clothing_ARM_13_RUNIC_CHEST"] = "Рунический нагрудник",
            ["Clothing_ARM_13_RUNIC_FEET"] = "Рунические сапоги",
            ["Clothing_ARM_13_RUNIC_HANDS"] = "Рунические перчатки",
            ["Clothing_ARM_13_RUNIC_LEGS"] = "Рунические поножи",
            ["Clothing_ARM_13_RUNIC_SHOULDERS"] = "Рунические наплечники",
            ["Clothing_ARM_14_KORU_BELT"] = "Корундовый пояс",
            ["Clothing_ARM_14_KORU_CHEST"] = "Корундовый нагрудник",
            ["Clothing_ARM_14_KORU_FEET"] = "Корундовые сапоги",
            ["Clothing_ARM_14_KORU_HANDS"] = "Корундовые перчатки",
            ["Clothing_ARM_14_KORU_LEGS"] = "Корундовые поножи",
            ["Clothing_ARM_14_KORU_SHOULDERS"] = "Корундовые наплечники"
        };

        private static string HumanArmorName(string line, string slot)
        {
            string armorKey = $"Clothing_ARM_{line}_{slot}";
            return HumanArmorNames.TryGetValue(armorKey, out var humanName) ? humanName : armorKey;
        }

        private const string ArmorSourceRoot = "Assets/Generated_Models_Rebaked_Decimated/02_Armor";
        private const string MirrorMeshDir = "Assets/_Project/Generated/Armor/Mirror";
        private const string SkinnedMeshDir = "Assets/_Project/Generated/Armor/Skinned";
        private const string MaterialDir = "Assets/_Project/Materials/Armor";
        private const string PrefabDir = "Assets/_Project/Prefabs/Equipment/Armor";
        private const string PreviewPrefabDir = "Assets/_Project/Prefabs/Equipment/Armor/_Preview";
        private const string PreviewPrefabPath = "Assets/_Project/Prefabs/Equipment/Armor/_Preview/ArmorPreview.prefab";
        private const string PickupPrefabDir = "Assets/_Project/Prefabs/Items";
        private const string PickupPrefabPath = "Assets/_Project/Prefabs/Items/Pickup_Armor.prefab";
        private const string ClothingDir = "Assets/_Project/Resources/Equipment/Clothing/Armor";
        private const string ItemRegistryPath = "Assets/_Project/Resources/Items/Data/ItemRegistry.asset";
        private const string SlotIconsDir = "Assets/_Project/UI/Icons/Equipment/Slots";
        private const string ReportDir = "Tools/Blender/CharacterRetopo/_reports/armor_items";
        private const string PreviewRenderDir = "Tools/Blender/CharacterRetopo/_reports/armor_items/preview";

        public enum PartKind
        {
            Head,
            Chest,
            Back,
            UtilityBelt,
            Mantle,
            Shoulders,
            Hands,
            Feet,
            LegsBelt,
            LegsThigh,
            LegsKnee
        }

        public class ArmorPartSpec
        {
            public string categoryFolder;
            public string modelName;
            public PartKind kind;
            public bool isPaired;
            public string nodeName;
            public HumanBodyBones boneL;
            public HumanBodyBones boneR;
            public float baseScale;
            public bool swapLR;
            public float yawOffsetL;
            public float yawOffsetR;
            public float pitchOffset;
            public float rollOffset;
            public Vector3 worldOffsetL;
            public Vector3 worldOffsetR;
            // Целевой габарит в метрах по осям мира. Если задан — масштаб считается
            // по замеру меша под этот габарит, а baseScale не используется.
            public Vector3 targetSize;
        }

        public class ArmorItemSpec
        {
            public string line;
            public string slotTag;
            public string displayName;
            public EquipSlot equipSlot;
            public int tier;
            public int baseDef;
            public float weightKg;
            public List<ArmorPartSpec> parts = new List<ArmorPartSpec>();
        }

        [MenuItem("Tools/Project C/Armor/Build Armor Kits (Idempotent)")]
        public static void BuildArmorKits()
        {
            EnsureFolders();
            FixFbxScaleInternal();

            List<ArmorItemSpec> specs = GetAllItemSpecs();

            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/NetworkPlayer.prefab");
            Animator refAnimator = playerPrefab != null ? playerPrefab.GetComponentInChildren<Animator>(true) : null;

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                Debug.LogError("[ArmorKitBuilder] Shader 'Universal Render Pipeline/Lit' not found!");
                return;
            }

            var meshCache = new Dictionary<string, (Mesh single, Mesh mirror, float split, float twoLobe, bool wasCut)>(StringComparer.Ordinal);

            foreach (var item in specs)
            {
                foreach (var part in item.parts)
                {
                    if (meshCache.ContainsKey(part.modelName)) continue;

                    string fbxPath = $"{ArmorSourceRoot}/{part.categoryFolder}/{part.modelName}/{part.modelName}_Dec.fbx";
                    Mesh srcMesh = LoadMeshFromFbx(fbxPath);
                    if (srcMesh == null)
                    {
                        Debug.LogError($"[ArmorKitBuilder] Missing mesh at {fbxPath}");
                        continue;
                    }

                    BuildCanonicalAndMirrorMeshAssets(
                        part,
                        srcMesh,
                        $"{MirrorMeshDir}/{part.modelName}_Mirror.asset",
                        out Mesh singleMesh,
                        out Mesh mirrorMesh);

                    meshCache[part.modelName] = (singleMesh, mirrorMesh, 0f, 0f, false);
                }
            }

            // Скин-меши для суставных деталей (ноги/башмаки/кисти): placed в bind pose тела, веса по зонам.
            var skinSets = BuildAllSkinnedAssets(specs, meshCache, playerPrefab);

            var createdItems = new List<(ArmorItemSpec spec, ClothingItemData data)>();
            foreach (var spec in specs)
            {
                string matPath = $"{MaterialDir}/M_ARM_{spec.line}_{spec.slotTag}.mat";
                Dictionary<string, Material> partMats = CreateOrUpdateItemMaterials(spec, matPath, urpLit);

                string visualPrefabPath = $"{PrefabDir}/PF_ARM_{spec.line}_{spec.slotTag}.prefab";
                GameObject visualPrefab = CreateOrUpdateVisualPrefab(spec, visualPrefabPath, meshCache, partMats);

                string eqPrefabPath = $"{PrefabDir}/PF_ARM_{spec.line}_{spec.slotTag}_Eq.prefab";
                GameObject eqPrefab = CreateOrUpdateEquippedPrefab(spec, eqPrefabPath, meshCache, partMats, refAnimator, skinSets);

                string itemAssetPath = $"{ClothingDir}/Clothing_ARM_{spec.line}_{spec.slotTag}.asset";
                ClothingItemData itemData = CreateOrUpdateClothingItem(spec, itemAssetPath, visualPrefab, eqPrefab);
                createdItems.Add((spec, itemData));
            }

            UpdateItemRegistryAppendOnly(createdItems.Select(x => x.data).ToList());
            CreateOrUpdatePickupArmorPrefab(createdItems.FirstOrDefault().data);
            FixLegacyClothingAndWeapons();
            CreateOrUpdateArmorPreviewPrefab(specs);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[ArmorKitBuilder] Successfully built {specs.Count} armor kits, materials, prefabs, ClothingItemData, ItemRegistry, Pickup_Armor, and ArmorPreview!");
        }

        [MenuItem("Tools/Project C/Armor/4. Render ArmorPreview in Prefab Mode")]
        public static void RenderArmorPreviewInPrefabMode()
        {
            Directory.CreateDirectory(PreviewRenderDir);
            PrefabStage stage = PrefabStageUtility.OpenPrefab(PreviewPrefabPath);
            if (stage == null || stage.prefabContentsRoot == null)
            {
                Debug.LogError($"[ArmorKitBuilder] Failed to open PrefabStage for {PreviewPrefabPath}");
                return;
            }

            GameObject root = stage.prefabContentsRoot;
            var camGo = new GameObject("__PreviewCam__");
            var lightGo1 = new GameObject("__PreviewLightKey__");
            var lightGo2 = new GameObject("__PreviewLightFill__");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(camGo, stage.scene);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightGo1, stage.scene);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightGo2, stage.scene);

            try
            {
                var l1 = lightGo1.AddComponent<Light>();
                l1.type = LightType.Directional;
                l1.intensity = 1.35f;
                l1.color = Color.white;
                lightGo1.transform.rotation = Quaternion.Euler(35f, 155f, 0f);

                var l2 = lightGo2.AddComponent<Light>();
                l2.type = LightType.Directional;
                l2.intensity = 1.0f;
                l2.color = new Color(0.92f, 0.95f, 1.0f);
                lightGo2.transform.rotation = Quaternion.Euler(25f, -25f, 0f);

                var cam = camGo.AddComponent<Camera>();
                cam.scene = stage.scene;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.16f, 0.18f, 0.21f, 1f);
                cam.orthographic = true;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 50f;

                Bounds totalBounds = CalculateHierarchyBounds(root);

                // 1. Render overall front / side / back at 1024x1024
                RenderOrthoView(cam, totalBounds.center, new Vector3(0f, 0f, 1f), Vector3.up, Mathf.Max(totalBounds.extents.x, totalBounds.extents.y) * 1.08f, 1024, Path.Combine(PreviewRenderDir, "front.png"));
                RenderOrthoView(cam, totalBounds.center, new Vector3(1f, 0f, 0f), Vector3.up, Mathf.Max(totalBounds.extents.z, totalBounds.extents.y) * 1.08f, 1024, Path.Combine(PreviewRenderDir, "side.png"));
                RenderOrthoView(cam, totalBounds.center, new Vector3(0f, 0f, -1f), Vector3.up, Mathf.Max(totalBounds.extents.x, totalBounds.extents.y) * 1.08f, 1024, Path.Combine(PreviewRenderDir, "back.png"));

                // 2. Render per-mannequin grid contact sheet (front, side, back) so every mannequin is crystal clear
                var mannequins = new List<Transform>();
                foreach (Transform child in root.transform)
                {
                    if (child.name.StartsWith("Mannequin_", StringComparison.Ordinal))
                        mannequins.Add(child);
                }

                RenderMannequinSheet(cam, mannequins, new Vector3(0f, 0f, 1f), Path.Combine(PreviewRenderDir, "mannequins_front.png"));
                RenderMannequinSheet(cam, mannequins, new Vector3(1f, 0f, 0f), Path.Combine(PreviewRenderDir, "mannequins_side.png"));
                RenderMannequinSheet(cam, mannequins, new Vector3(0f, 0f, -1f), Path.Combine(PreviewRenderDir, "mannequins_back.png"));

                var idleMannequins = new List<Transform>();
                foreach (Transform child in root.transform)
                {
                    if (child.name.StartsWith("IdleCheck_", StringComparison.Ordinal))
                        idleMannequins.Add(child);
                }
                if (idleMannequins.Count > 0)
                {
                    RenderMannequinSheet(cam, idleMannequins, new Vector3(0f, 0f, 1f), Path.Combine(PreviewRenderDir, "idle_check_front.png"));
                    RenderMannequinSheet(cam, idleMannequins, new Vector3(1f, 0f, 0f), Path.Combine(PreviewRenderDir, "idle_check_side.png"));
                    RenderMannequinSheet(cam, idleMannequins, new Vector3(0f, 0f, -1f), Path.Combine(PreviewRenderDir, "idle_check_back.png"));
                }

                Debug.Log($"[ArmorKitBuilder] Rendered Prefab Mode views (front/side/back + mannequin sheets) to {PreviewRenderDir}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(camGo);
                UnityEngine.Object.DestroyImmediate(lightGo1);
                UnityEngine.Object.DestroyImmediate(lightGo2);
                StageUtility.GoToMainStage();
            }
        }

        private static Bounds CalculateHierarchyBounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(root.transform.position, Vector3.one);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                b.Encapsulate(renderers[i].bounds);
            }
            return b;
        }

        private static void RenderOrthoView(Camera cam, Vector3 center, Vector3 camOffsetDir, Vector3 up, float orthoSize, int res, string outPath)
        {
            cam.orthographic = true;
            cam.orthographicSize = Mathf.Max(0.5f, orthoSize);
            cam.transform.position = center + camOffsetDir.normalized * 12f;
            cam.transform.LookAt(center, up);

            var rt = RenderTexture.GetTemporary(res, res, 24, RenderTextureFormat.ARGB32);
            RenderTexture prev = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(res, res, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, res, res), 0, 0);
                tex.Apply();
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            finally
            {
                cam.targetTexture = null;
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        private static void RenderMannequinSheet(Camera cam, List<Transform> mannequins, Vector3 viewDir, string outPath)
        {
            // Isolate each mannequin temporarily so neighbors don't overlap in side view
            const int CellW = 340;
            const int CellH = 512;
            const int Cols = 6;
            int rows = Mathf.CeilToInt((float)mannequins.Count / Cols);
            var sheet = new Texture2D(Cols * CellW, rows * CellH, TextureFormat.RGB24, false);
            var rt = RenderTexture.GetTemporary(CellW, CellH, 24, RenderTextureFormat.ARGB32);
            RenderTexture prev = RenderTexture.active;

            try
            {
                var parentRoot = mannequins.Count > 0 ? mannequins[0].parent : null;
                var allSiblings = new List<GameObject>();
                if (parentRoot != null)
                {
                    foreach (Transform ch in parentRoot) allSiblings.Add(ch.gameObject);
                }

                for (int i = 0; i < mannequins.Count; i++)
                {
                    foreach (var sib in allSiblings) sib.SetActive(sib == mannequins[i].gameObject);

                    Bounds b = CalculateHierarchyBounds(mannequins[i].gameObject);
                    cam.orthographic = true;
                    cam.orthographicSize = Mathf.Max(0.95f, b.extents.y * 1.06f);
                    cam.transform.position = b.center + viewDir.normalized * 8f;
                    cam.transform.LookAt(b.center, Vector3.up);

                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;

                    var cell = new Texture2D(CellW, CellH, TextureFormat.RGB24, false);
                    cell.ReadPixels(new Rect(0, 0, CellW, CellH), 0, 0);
                    cell.Apply();

                    int col = i % Cols;
                    int row = i / Cols;
                    int yFlip = (rows - 1 - row) * CellH;
                    sheet.SetPixels(col * CellW, yFlip, CellW, CellH, cell.GetPixels());
                    UnityEngine.Object.DestroyImmediate(cell);
                }
            }
            finally
            {
                if (mannequins.Count > 0 && mannequins[0].parent != null)
                {
                    foreach (Transform ch in mannequins[0].parent) ch.gameObject.SetActive(true);
                }
                cam.targetTexture = null;
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }

            sheet.Apply();
            File.WriteAllBytes(outPath, sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
        }

        private static void EnsureFolders()
        {
            string[] folders = {
                MirrorMeshDir,
                SkinnedMeshDir,
                MaterialDir,
                PrefabDir,
                PreviewPrefabDir,
                PickupPrefabDir,
                ClothingDir,
                ReportDir,
                PreviewRenderDir
            };
            foreach (string f in folders)
            {
                if (!Directory.Exists(f))
                {
                    Directory.CreateDirectory(f);
                }
            }
            AssetDatabase.Refresh();
        }

        private static void FixFbxScaleInternal()
        {
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ArmorSourceRoot });
            var toFix = new List<ModelImporter>();
            foreach (string g in guids)
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                if (!p.EndsWith("_Dec.fbx", StringComparison.OrdinalIgnoreCase)) continue;
                var imp = AssetImporter.GetAtPath(p) as ModelImporter;
                if (imp != null && (!imp.useFileScale || Mathf.Abs(imp.globalScale - 100f) > 0.001f || !imp.isReadable))
                {
                    toFix.Add(imp);
                }
            }
            if (toFix.Count == 0) return;

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var imp in toFix)
                {
                    imp.useFileScale = true;
                    imp.globalScale = 100f;
                    // Чтение вершин нужно для реза и запечённого зеркала.
                    imp.isReadable = true;
                    imp.SaveAndReimport();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            AssetDatabase.Refresh();
        }

        private static Mesh LoadMeshFromFbx(string fbxPath)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(fbxPath);
            if (mesh != null) return mesh;
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            {
                if (obj is Mesh m) return m;
            }
            return null;
        }

        public static void AnalyzeMeshForCut(Mesh mesh, bool isPairedSlot, string modelName, out float split, out float twoLobe, out bool shouldCut)
        {
            AnalyzeMeshSymmetry(mesh, out int triCount, out split, out float twoLobeXY, out float twoLobeXZ, out int crossCenterTris, out int compCount);
            twoLobe = Mathf.Max(twoLobeXY, twoLobeXZ);
            shouldCut = isPairedSlot && (split >= 0.35f && split <= 0.65f) && (twoLobe >= 0.30f) && (crossCenterTris == 0);
        }

        private static Mesh CutLargestHalf(Mesh src, string newName)
        {
            Vector3[] verts = src.vertices;
            Vector3[] norms = src.normals;
            Vector4[] tangs = src.tangents;
            Vector2[] uvs = src.uv;
            int[] tris = src.triangles;
            int triCount = tris.Length / 3;
            float cx = src.bounds.center.x;

            var leftTris = new List<int>();
            var rightTris = new List<int>();
            for (int t = 0; t < triCount; t++)
            {
                int i0 = tris[t * 3], i1 = tris[t * 3 + 1], i2 = tris[t * 3 + 2];
                float cX = (verts[i0].x + verts[i1].x + verts[i2].x) / 3f;
                if (cX < cx)
                {
                    leftTris.Add(i0); leftTris.Add(i1); leftTris.Add(i2);
                }
                else
                {
                    rightTris.Add(i0); rightTris.Add(i1); rightTris.Add(i2);
                }
            }

            List<int> chosen = leftTris.Count >= rightTris.Count ? leftTris : rightTris;
            var oldToNew = new Dictionary<int, int>();
            var newVerts = new List<Vector3>();
            var newNorms = new List<Vector3>();
            var newTangs = new List<Vector4>();
            var newUvs = new List<Vector2>();
            var newTris = new int[chosen.Count];

            bool hasNorms = norms != null && norms.Length == verts.Length;
            bool hasTangs = tangs != null && tangs.Length == verts.Length;
            bool hasUvs = uvs != null && uvs.Length == verts.Length;

            for (int i = 0; i < chosen.Count; i++)
            {
                int oldIdx = chosen[i];
                if (!oldToNew.TryGetValue(oldIdx, out int newIdx))
                {
                    newIdx = newVerts.Count;
                    oldToNew[oldIdx] = newIdx;
                    newVerts.Add(verts[oldIdx]);
                    if (hasNorms) newNorms.Add(norms[oldIdx]);
                    if (hasTangs) newTangs.Add(tangs[oldIdx]);
                    if (hasUvs) newUvs.Add(uvs[oldIdx]);
                }
                newTris[i] = newIdx;
            }

            var m = new Mesh { name = newName };
            if (newVerts.Count > 65535) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(newVerts);
            if (hasNorms) m.SetNormals(newNorms);
            if (hasTangs) m.SetTangents(newTangs);
            if (hasUvs) m.SetUVs(0, newUvs);
            m.triangles = newTris;
            m.RecalculateBounds();

            Vector3 offset = m.bounds.center;
            for (int i = 0; i < newVerts.Count; i++) newVerts[i] -= offset;
            m.SetVertices(newVerts);
            m.RecalculateBounds();
            return m;
        }

        private static Mesh CreateOrUpdateMirrorMeshAsset(Mesh srcSingle, Mesh cutSingleToSave, string assetPath, string mirrorName)
        {
            Vector3[] verts = srcSingle.vertices;
            Vector3[] norms = srcSingle.normals;
            Vector4[] tangs = srcSingle.tangents;
            Vector2[] uvs = srcSingle.uv;
            int[] tris = srcSingle.triangles;

            var mVerts = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                mVerts[i] = new Vector3(-v.x, v.y, v.z);
            }

            var mNorms = new Vector3[norms != null ? norms.Length : 0];
            for (int i = 0; i < mNorms.Length; i++)
            {
                Vector3 n = norms[i];
                mNorms[i] = new Vector3(-n.x, n.y, n.z);
            }

            var mTangs = new Vector4[tangs != null ? tangs.Length : 0];
            for (int i = 0; i < mTangs.Length; i++)
            {
                Vector4 tg = tangs[i];
                mTangs[i] = new Vector4(-tg.x, tg.y, tg.z, tg.w);
            }

            var mTris = new int[tris.Length];
            int triCount = tris.Length / 3;
            for (int t = 0; t < triCount; t++)
            {
                mTris[t * 3] = tris[t * 3];
                mTris[t * 3 + 1] = tris[t * 3 + 2];
                mTris[t * 3 + 2] = tris[t * 3 + 1];
            }

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing == null)
            {
                existing = new Mesh { name = mirrorName };
                FillMeshData(existing, mirrorName, mVerts, mNorms, mTangs, uvs, mTris);
                AssetDatabase.CreateAsset(existing, assetPath);
            }
            else
            {
                existing.Clear();
                FillMeshData(existing, mirrorName, mVerts, mNorms, mTangs, uvs, mTris);
                EditorUtility.SetDirty(existing);
            }

            if (cutSingleToSave != null)
            {
                Mesh existingSingle = AssetDatabase.LoadAllAssetsAtPath(assetPath)
                    .OfType<Mesh>()
                    .FirstOrDefault(x => x != existing && x.name == cutSingleToSave.name);
                if (existingSingle == null)
                {
                    AssetDatabase.AddObjectToAsset(cutSingleToSave, assetPath);
                }
                else
                {
                    existingSingle.Clear();
                    FillMeshData(existingSingle, cutSingleToSave.name, cutSingleToSave.vertices, cutSingleToSave.normals, cutSingleToSave.tangents, cutSingleToSave.uv, cutSingleToSave.triangles);
                    EditorUtility.SetDirty(existingSingle);
                }
            }

            return existing;
        }

        private static void FillMeshData(Mesh m, string name, Vector3[] verts, Vector3[] norms, Vector4[] tangs, Vector2[] uvs, int[] tris)
        {
            m.name = name;
            if (verts.Length > 65535) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.vertices = verts;
            if (norms != null && norms.Length == verts.Length) m.normals = norms;
            if (tangs != null && tangs.Length == verts.Length) m.tangents = tangs;
            if (uvs != null && uvs.Length == verts.Length) m.uv = uvs;
            m.triangles = tris;
            m.RecalculateBounds();
        }

        private static Dictionary<string, Material> CreateOrUpdateItemMaterials(ArmorItemSpec spec, string matPath, Shader urpLit)
        {
            var result = new Dictionary<string, Material>(StringComparer.Ordinal);

            ArmorPartSpec primaryPart = spec.parts.FirstOrDefault(p => p.kind == PartKind.LegsThigh) ?? spec.parts[0];
            string primaryTexPath = $"{ArmorSourceRoot}/{primaryPart.categoryFolder}/{primaryPart.modelName}/{primaryPart.modelName}_Dec_BaseColor.png";
            Texture2D primaryTex = AssetDatabase.LoadAssetAtPath<Texture2D>(primaryTexPath);

            Material mainMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            string mainMatName = Path.GetFileNameWithoutExtension(matPath);
            if (mainMat == null)
            {
                mainMat = new Material(urpLit) { name = mainMatName };
                ApplyArmorMaterialSettings(mainMat, urpLit, primaryTex);
                AssetDatabase.CreateAsset(mainMat, matPath);
            }
            else
            {
                mainMat.name = mainMatName;
                ApplyArmorMaterialSettings(mainMat, urpLit, primaryTex);
                EditorUtility.SetDirty(mainMat);
            }
            result[primaryPart.modelName] = mainMat;

            var allSubMats = AssetDatabase.LoadAllAssetsAtPath(matPath).OfType<Material>().ToList();
            foreach (var part in spec.parts)
            {
                if (result.ContainsKey(part.modelName)) continue;
                string subMatName = $"{mainMatName}_{part.nodeName}";
                string texPath = $"{ArmorSourceRoot}/{part.categoryFolder}/{part.modelName}/{part.modelName}_Dec_BaseColor.png";
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

                Material subMat = allSubMats.FirstOrDefault(m => m != mainMat && m.name == subMatName);
                if (subMat == null)
                {
                    subMat = new Material(urpLit) { name = subMatName };
                    ApplyArmorMaterialSettings(subMat, urpLit, tex);
                    AssetDatabase.AddObjectToAsset(subMat, matPath);
                }
                else
                {
                    ApplyArmorMaterialSettings(subMat, urpLit, tex);
                    EditorUtility.SetDirty(subMat);
                }
                result[part.modelName] = subMat;
            }

            return result;
        }

        private static void ApplyArmorMaterialSettings(Material mat, Shader urpLit, Texture2D baseMap)
        {
            mat.shader = urpLit;
            mat.SetTexture("_BaseMap", baseMap);
            mat.SetColor("_BaseColor", Color.white);
            mat.mainTexture = baseMap;
            mat.color = Color.white;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.35f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.15f);
        }

        // ===== Скин-экипировка (суставные детали): placed-меши в bind pose тела + веса по зонам =====

        private sealed class SkeletonBindData
        {
            public Matrix4x4 worldToLocal;
            public Matrix4x4 normalMatrix;
            public readonly Dictionary<HumanBodyBones, Vector3> bonePos = new Dictionary<HumanBodyBones, Vector3>();
            public readonly Dictionary<HumanBodyBones, Matrix4x4> bindposeByBone = new Dictionary<HumanBodyBones, Matrix4x4>();
            public float floorY;
            public float centerX;
        }

        private sealed class PlacedSegment
        {
            public Mesh mesh;
            public Vector3 centerWorld;
        }

        private sealed class SkinMeshData
        {
            public string name;
            public Vector3[] verts;
            public Vector3[] norms;
            public Vector4[] tangs;
            public Vector2[] uvs;
            public List<int[]> subTris = new List<int[]>();
            public BoneWeight[] weights;
            public Matrix4x4[] bindposes;
        }

        private static float Smooth01(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        private static SkeletonBindData CaptureSkeletonBindData(GameObject template, string label)
        {
            if (template == null) return null;
            UnityEngine.SceneManagement.Scene scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            GameObject inst = null;
            Mesh baked = null;
            try
            {
                inst = (GameObject)UnityEngine.Object.Instantiate(template);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(inst, scene);
                Animator anim = inst.GetComponentInChildren<Animator>(true);
                if (anim == null)
                {
                    Debug.LogWarning($"[ArmorKitBuilder] bind capture ({label}): no Animator on template '{template.name}'");
                    return null;
                }
                anim.enabled = false;

                SkinnedMeshRenderer bodySmr = null;
                int bestVerts = -1;
                foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    int vc = smr.sharedMesh != null ? smr.sharedMesh.vertexCount : 0;
                    if (vc > bestVerts) { bestVerts = vc; bodySmr = smr; }
                }
                if (bodySmr == null)
                {
                    Debug.LogWarning($"[ArmorKitBuilder] bind capture ({label}): no SkinnedMeshRenderer on template '{template.name}'");
                    return null;
                }

                var data = new SkeletonBindData();
                data.worldToLocal = bodySmr.worldToLocalMatrix;
                data.normalMatrix = data.worldToLocal.inverse.transpose;
                Mesh bodyMesh = bodySmr.sharedMesh;
                foreach (HumanBodyBones b in Enum.GetValues(typeof(HumanBodyBones)))
                {
                    if (b == HumanBodyBones.LastBone) continue;
                    Transform t = anim.GetBoneTransform(b);
                    if (t == null) continue;
                    data.bonePos[b] = t.position;
                    if (bodyMesh != null && bodySmr.bones != null && bodyMesh.bindposes != null)
                    {
                        for (int j = 0; j < bodySmr.bones.Length && j < bodyMesh.bindposes.Length; j++)
                        {
                            if (bodySmr.bones[j] == t) { data.bindposeByBone[b] = bodyMesh.bindposes[j]; break; }
                        }
                    }
                }
                if (data.bonePos.TryGetValue(HumanBodyBones.LeftFoot, out Vector3 fl) &&
                    data.bonePos.TryGetValue(HumanBodyBones.RightFoot, out Vector3 fr))
                    data.centerX = (fl.x + fr.x) * 0.5f;

                float floorY = float.MaxValue;
                baked = new Mesh();
                try
                {
                    bodySmr.BakeMesh(baked);
                    Matrix4x4 l2w = bodySmr.localToWorldMatrix;
                    foreach (Vector3 v in baked.vertices)
                    {
                        float wy = l2w.MultiplyPoint3x4(v).y;
                        if (wy < floorY) floorY = wy;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[ArmorKitBuilder] bind capture ({label}): BakeMesh failed: {e.Message}");
                }
                if (floorY == float.MaxValue)
                {
                    float sum = 0f; int n = 0;
                    foreach (var tb in new[] { HumanBodyBones.LeftToes, HumanBodyBones.RightToes })
                        if (data.bonePos.TryGetValue(tb, out Vector3 tp)) { sum += tp.y - 0.030f; n++; }
                    if (n > 0) floorY = sum / n;
                }
                data.floorY = floorY == float.MaxValue ? 0f : floorY;
                Debug.Log($"[ArmorKitBuilder] bind capture ({label}): floorY={data.floorY:F3} bones={data.bonePos.Count} bindposes={data.bindposeByBone.Count}");
                return data;
            }
            finally
            {
                if (baked != null) UnityEngine.Object.DestroyImmediate(baked);
                if (inst != null) UnityEngine.Object.DestroyImmediate(inst);
                UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static float CanonicalShaftAvgZ(Mesh mesh)
        {
            Vector3[] verts = mesh.vertices;
            if (verts.Length == 0) return 0f;
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                if (verts[i].y < minY) minY = verts[i].y;
                if (verts[i].y > maxY) maxY = verts[i].y;
            }
            float cut = maxY - (maxY - minY) * 0.15f;
            float sum = 0f; int n = 0;
            for (int i = 0; i < verts.Length; i++) if (verts[i].y >= cut) { sum += verts[i].z; n++; }
            return n > 0 ? sum / n : 0f;
        }

        private static Func<Vector3, BoneWeight> FeetWeightFn(SkeletonBindData bind, bool left)
        {
            Vector3 ankle = bind.bonePos[left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot];
            Vector3 shinPos = bind.bonePos[left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg];
            Vector3 toePos = bind.bonePos[left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes];
            Vector3 shinDir = (shinPos - ankle).normalized;
            Vector3 toeDir = (toePos - ankle).normalized;
            return v =>
            {
                float s = Vector3.Dot(v - ankle, shinDir);
                float wShin = Smooth01(-0.015f, 0.055f, s);
                float d = Vector3.Dot(v - toePos, toeDir);
                float wToe = Smooth01(-0.035f, 0.010f, d) * (1f - wShin);
                float wFoot = Mathf.Clamp01(1f - wShin - wToe);
                float sum = Mathf.Max(1e-5f, wShin + wFoot + wToe);
                return new BoneWeight { boneIndex0 = 0, weight0 = wShin / sum, boneIndex1 = 1, weight1 = wFoot / sum, boneIndex2 = 2, weight2 = wToe / sum, boneIndex3 = 0, weight3 = 0f };
            };
        }

        private static Func<Vector3, BoneWeight> LegsWeightFn(SkeletonBindData bind, bool left)
        {
            Vector3 upperPos = bind.bonePos[left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg];
            Vector3 kneePos = bind.bonePos[left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg];
            Vector3 legDown = (kneePos - upperPos).normalized;
            return v =>
            {
                float d = Vector3.Dot(v - kneePos, legDown);
                float wLower = Smooth01(-0.07f, 0.01f, d);
                return new BoneWeight { boneIndex0 = 0, weight0 = 1f - wLower, boneIndex1 = 1, weight1 = wLower, boneIndex2 = 0, weight2 = 0f, boneIndex3 = 0, weight3 = 0f };
            };
        }

        private static Func<Vector3, BoneWeight> HandsWeightFn(SkeletonBindData bind, bool left)
        {
            Vector3 elbowPos = bind.bonePos[left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm];
            Vector3 wristPos = bind.bonePos[left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand];
            Vector3 armDir = (wristPos - elbowPos).normalized;
            return v =>
            {
                float d = Vector3.Dot(v - wristPos, armDir);
                float wHand = Smooth01(-0.035f, 0.015f, d);
                return new BoneWeight { boneIndex0 = 0, weight0 = 1f - wHand, boneIndex1 = 1, weight1 = wHand, boneIndex2 = 0, weight2 = 0f, boneIndex3 = 0, weight3 = 0f };
            };
        }

        private static Vector3 FeetCenterWorld(Mesh canon, SkeletonBindData bind, bool left)
        {
            Vector3 ankle = bind.bonePos[left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot];
            Vector3 shinPos = bind.bonePos[left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg];
            Vector3 shinDir = (shinPos - ankle).normalized;
            float shaftC = CanonicalShaftAvgZ(canon);
            float offsetY = canon.bounds.size.y * 0.5f - (ankle.y - bind.floorY) + 0.004f;
            Vector3 shaftTarget = ankle + shinDir * 0.085f;
            float offsetZ = (shaftTarget.z - ankle.z) - shaftC;
            float sign = ankle.x < bind.centerX ? -1f : 1f;
            return ankle + new Vector3(sign * 0.006f, offsetY, offsetZ);
        }

        // Unity-скиннинг ломается (NaN в BakeMesh/рендере), если единственное влияние вершины
        // сидит не в слоте 0 (проверено на toe-зоне башмаков): сортируем влияния по убыванию веса.
        private static BoneWeight SortBoneWeightDescending(BoneWeight w)
        {
            var pairs = new List<KeyValuePair<int, float>>(4);
            if (w.weight0 > 0f) pairs.Add(new KeyValuePair<int, float>(w.boneIndex0, w.weight0));
            if (w.weight1 > 0f) pairs.Add(new KeyValuePair<int, float>(w.boneIndex1, w.weight1));
            if (w.weight2 > 0f) pairs.Add(new KeyValuePair<int, float>(w.boneIndex2, w.weight2));
            if (w.weight3 > 0f) pairs.Add(new KeyValuePair<int, float>(w.boneIndex3, w.weight3));
            pairs.Sort((a, b) => b.Value.CompareTo(a.Value));
            var r = new BoneWeight();
            if (pairs.Count > 0) { r.boneIndex0 = pairs[0].Key; r.weight0 = pairs[0].Value; }
            if (pairs.Count > 1) { r.boneIndex1 = pairs[1].Key; r.weight1 = pairs[1].Value; }
            if (pairs.Count > 2) { r.boneIndex2 = pairs[2].Key; r.weight2 = pairs[2].Value; }
            if (pairs.Count > 3) { r.boneIndex3 = pairs[3].Key; r.weight3 = pairs[3].Value; }
            return r;
        }

        private static SkinMeshData BuildSkinData(string meshName, List<PlacedSegment> segs, SkeletonBindData bind, HumanBodyBones[] bones, Func<Vector3, BoneWeight> weightFn)
        {
            var data = new SkinMeshData { name = meshName };
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tangs = new List<Vector4>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            foreach (var seg in segs)
            {
                int offset = verts.Count;
                Vector3[] sv = seg.mesh.vertices;
                Vector3[] sn = seg.mesh.normals;
                Vector4[] st = seg.mesh.tangents;
                Vector2[] su = seg.mesh.uv;
                bool hasN = sn != null && sn.Length == sv.Length;
                bool hasT = st != null && st.Length == sv.Length;
                bool hasU = su != null && su.Length == sv.Length;
                for (int i = 0; i < sv.Length; i++)
                {
                    Vector3 world = sv[i] + seg.centerWorld;
                    verts.Add(bind.worldToLocal.MultiplyPoint3x4(world));
                    Vector3 nrm = hasN ? bind.normalMatrix.MultiplyVector(sn[i]) : Vector3.up;
                    norms.Add(nrm.sqrMagnitude > 1e-8f ? nrm.normalized : Vector3.up);
                    if (hasT)
                    {
                        Vector3 tw = bind.normalMatrix.MultiplyVector(new Vector3(st[i].x, st[i].y, st[i].z));
                        tangs.Add(tw.sqrMagnitude > 1e-8f ? new Vector4(tw.x, tw.y, tw.z, st[i].w).normalized : new Vector4(1, 0, 0, 1));
                    }
                    else tangs.Add(new Vector4(1, 0, 0, 1));
                    uvs.Add(hasU ? su[i] : Vector2.zero);
                    weights.Add(SortBoneWeightDescending(weightFn(world)));
                }
                int[] srcTris = seg.mesh.triangles;
                var tris = new int[srcTris.Length];
                for (int i = 0; i < srcTris.Length; i++) tris[i] = srcTris[i] + offset;
                data.subTris.Add(tris);
            }
            data.bindposes = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                if (!bind.bindposeByBone.TryGetValue(bones[i], out Matrix4x4 bp))
                {
                    Debug.LogError($"[ArmorKitBuilder] BuildSkinData({meshName}): no bindpose for bone {bones[i]}");
                    return null;
                }
                data.bindposes[i] = bp;
            }
            data.verts = verts.ToArray();
            data.norms = norms.ToArray();
            data.tangs = tangs.ToArray();
            data.uvs = uvs.ToArray();
            data.weights = weights.ToArray();
            return data;
        }

        private static void ApplySkinDataToMesh(Mesh target, SkinMeshData d)
        {
            target.name = d.name;
            target.Clear();
            if (d.verts.Length > 65535) target.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            target.SetVertices(d.verts);
            target.SetNormals(d.norms);
            target.SetTangents(d.tangs);
            target.SetUVs(0, d.uvs);
            target.subMeshCount = d.subTris.Count;
            for (int i = 0; i < d.subTris.Count; i++) target.SetTriangles(d.subTris[i], i);
            target.boneWeights = d.weights;
            target.bindposes = d.bindposes;
            target.RecalculateBounds();
        }

        private static Mesh UpsertSkinMesh(string assetPath, SkinMeshData d, bool isMain)
        {
            Mesh existing = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                var mm = o as Mesh;
                if (mm != null && mm.name == d.name) { existing = mm; break; }
            }
            if (existing == null)
            {
                existing = new Mesh { name = d.name };
                ApplySkinDataToMesh(existing, d);
                if (isMain) AssetDatabase.CreateAsset(existing, assetPath);
                else AssetDatabase.AddObjectToAsset(existing, assetPath);
            }
            else
            {
                ApplySkinDataToMesh(existing, d);
                EditorUtility.SetDirty(existing);
            }
            return existing;
        }

        private static SkinMeshSet SaveSkinSet(string stem, SkinMeshData maleL, SkinMeshData maleR, SkinMeshData femaleL, SkinMeshData femaleR)
        {
            if (maleL == null || maleR == null || femaleL == null || femaleR == null)
            {
                Debug.LogError($"[ArmorKitBuilder] SaveSkinSet({stem}): skin data missing");
                return null;
            }
            string pathM = $"{SkinnedMeshDir}/{stem}_SkinM.asset";
            string pathF = $"{SkinnedMeshDir}/{stem}_SkinF.asset";
            return new SkinMeshSet
            {
                maleL = UpsertSkinMesh(pathM, maleL, true),
                maleR = UpsertSkinMesh(pathM, maleR, false),
                femaleL = UpsertSkinMesh(pathF, femaleL, true),
                femaleR = UpsertSkinMesh(pathF, femaleR, false),
            };
        }

        private static Dictionary<string, SkinMeshSet> BuildAllSkinnedAssets(
            List<ArmorItemSpec> specs,
            Dictionary<string, (Mesh single, Mesh mirror, float split, float twoLobe, bool wasCut)> meshCache,
            GameObject playerPrefab)
        {
            var result = new Dictionary<string, SkinMeshSet>(StringComparer.Ordinal);
            GameObject maleTemplate = null, femaleTemplate = null;
            Animator refAnim = playerPrefab != null ? playerPrefab.GetComponentInChildren<Animator>(true) : null;
            var customApplier = playerPrefab != null ? playerPrefab.GetComponent<ProjectC.Player.CharacterCustomisationApplier>() : null;
            if (customApplier != null)
            {
                var so = new SerializedObject(customApplier);
                maleTemplate = so.FindProperty("_maleModel")?.objectReferenceValue as GameObject;
                femaleTemplate = so.FindProperty("_femaleModel")?.objectReferenceValue as GameObject;
            }
            if (maleTemplate == null && refAnim != null) maleTemplate = refAnim.gameObject;

            var maleBind = CaptureSkeletonBindData(maleTemplate, "male");
            if (maleBind == null)
            {
                Debug.LogError("[ArmorKitBuilder] Cannot build skinned assets: male skeleton capture failed");
                return result;
            }
            var femaleBind = femaleTemplate != null ? CaptureSkeletonBindData(femaleTemplate, "female") : null;
            if (femaleBind == null)
            {
                Debug.LogWarning("[ArmorKitBuilder] Female skeleton capture failed/unavailable; female skin variants fall back to male bind");
                femaleBind = maleBind;
            }

            foreach (var spec in specs)
            {
                foreach (var part in spec.parts)
                {
                    if (part.kind == PartKind.Feet)
                    {
                        string key = "FEET_" + part.modelName;
                        if (result.ContainsKey(key)) continue;
                        var cache = meshCache[part.modelName];
                        Mesh canonL = part.swapLR ? cache.mirror : cache.single;
                        Mesh canonR = part.swapLR ? cache.single : cache.mirror;
                        string stem = part.modelName;
                        var maleL = BuildSkinData(stem + "_SkinL_M",
                            new List<PlacedSegment> { new PlacedSegment { mesh = canonL, centerWorld = FeetCenterWorld(canonL, maleBind, true) } },
                            maleBind, new[] { HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes }, FeetWeightFn(maleBind, true));
                        var maleR = BuildSkinData(stem + "_SkinR_M",
                            new List<PlacedSegment> { new PlacedSegment { mesh = canonR, centerWorld = FeetCenterWorld(canonR, maleBind, false) } },
                            maleBind, new[] { HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes }, FeetWeightFn(maleBind, false));
                        var femaleL = BuildSkinData(stem + "_SkinL_F",
                            new List<PlacedSegment> { new PlacedSegment { mesh = canonL, centerWorld = FeetCenterWorld(canonL, femaleBind, true) } },
                            femaleBind, new[] { HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes }, FeetWeightFn(femaleBind, true));
                        var femaleR = BuildSkinData(stem + "_SkinR_F",
                            new List<PlacedSegment> { new PlacedSegment { mesh = canonR, centerWorld = FeetCenterWorld(canonR, femaleBind, false) } },
                            femaleBind, new[] { HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes }, FeetWeightFn(femaleBind, false));
                        var set = SaveSkinSet(stem, maleL, maleR, femaleL, femaleR);
                        if (set != null) result[key] = set;
                    }
                    else if (part.kind == PartKind.Hands)
                    {
                        string key = "HANDS_" + part.modelName;
                        if (result.ContainsKey(key)) continue;
                        var cache = meshCache[part.modelName];
                        Mesh canonL = part.swapLR ? cache.mirror : cache.single;
                        Mesh canonR = part.swapLR ? cache.single : cache.mirror;
                        string stem = part.modelName;
                        PlacedSegment Seg(Mesh canon, SkeletonBindData bind, bool left)
                        {
                            var anchor = left ? part.boneL : part.boneR;
                            Vector3 off = left ? part.worldOffsetL : part.worldOffsetR;
                            return new PlacedSegment { mesh = canon, centerWorld = bind.bonePos[anchor] + off };
                        }
                        var maleL = BuildSkinData(stem + "_SkinL_M",
                            new List<PlacedSegment> { Seg(canonL, maleBind, true) },
                            maleBind, new[] { HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand }, HandsWeightFn(maleBind, true));
                        var maleR = BuildSkinData(stem + "_SkinR_M",
                            new List<PlacedSegment> { Seg(canonR, maleBind, false) },
                            maleBind, new[] { HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand }, HandsWeightFn(maleBind, false));
                        var femaleL = BuildSkinData(stem + "_SkinL_F",
                            new List<PlacedSegment> { Seg(canonL, femaleBind, true) },
                            femaleBind, new[] { HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand }, HandsWeightFn(femaleBind, true));
                        var femaleR = BuildSkinData(stem + "_SkinR_F",
                            new List<PlacedSegment> { Seg(canonR, femaleBind, false) },
                            femaleBind, new[] { HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand }, HandsWeightFn(femaleBind, false));
                        var set = SaveSkinSet(stem, maleL, maleR, femaleL, femaleR);
                        if (set != null) result[key] = set;
                    }
                }

                if (spec.equipSlot == EquipSlot.Legs)
                {
                    string key = "LEGS_" + spec.line;
                    if (!result.ContainsKey(key))
                    {
                        var thighPart = spec.parts.FirstOrDefault(p => p.kind == PartKind.LegsThigh);
                        var kneePart = spec.parts.FirstOrDefault(p => p.kind == PartKind.LegsKnee);
                        if (thighPart != null)
                        {
                            string stem = "LEGS_" + spec.line;
                            List<PlacedSegment> Segs(SkeletonBindData bind, bool left)
                            {
                                var segs = new List<PlacedSegment>();
                                var tCache = meshCache[thighPart.modelName];
                                Mesh tCanon = left
                                    ? (thighPart.swapLR ? tCache.mirror : tCache.single)
                                    : (thighPart.swapLR ? tCache.single : tCache.mirror);
                                Vector3 tAnchor = bind.bonePos[left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg];
                                segs.Add(new PlacedSegment { mesh = tCanon, centerWorld = tAnchor + (left ? thighPart.worldOffsetL : thighPart.worldOffsetR) });
                                if (kneePart != null)
                                {
                                    var kCache = meshCache[kneePart.modelName];
                                    Mesh kCanon = left
                                        ? (kneePart.swapLR ? kCache.mirror : kCache.single)
                                        : (kneePart.swapLR ? kCache.single : kCache.mirror);
                                    Vector3 kAnchor = bind.bonePos[left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg];
                                    segs.Add(new PlacedSegment { mesh = kCanon, centerWorld = kAnchor + (left ? kneePart.worldOffsetL : kneePart.worldOffsetR) });
                                }
                                return segs;
                            }
                            var maleL = BuildSkinData(stem + "_SkinL_M", Segs(maleBind, true), maleBind,
                                new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg }, LegsWeightFn(maleBind, true));
                            var maleR = BuildSkinData(stem + "_SkinR_M", Segs(maleBind, false), maleBind,
                                new[] { HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg }, LegsWeightFn(maleBind, false));
                            var femaleL = BuildSkinData(stem + "_SkinL_F", Segs(femaleBind, true), femaleBind,
                                new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg }, LegsWeightFn(femaleBind, true));
                            var femaleR = BuildSkinData(stem + "_SkinR_F", Segs(femaleBind, false), femaleBind,
                                new[] { HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg }, LegsWeightFn(femaleBind, false));
                            var set = SaveSkinSet(stem, maleL, maleR, femaleL, femaleR);
                            if (set != null) result[key] = set;
                        }
                    }
                }
            }
            Debug.Log($"[ArmorKitBuilder] Skinned assets built: {result.Count} sets");
            return result;
        }

        private static GameObject CreateOrUpdateVisualPrefab(
            ArmorItemSpec spec,
            string prefabPath,
            Dictionary<string, (Mesh single, Mesh mirror, float split, float twoLobe, bool wasCut)> meshCache,
            Dictionary<string, Material> partMats)
        {
            ArmorPartSpec primaryPart = spec.parts.FirstOrDefault(p => p.kind == PartKind.LegsThigh) ?? spec.parts[0];
            Mesh mesh = meshCache[primaryPart.modelName].single;
            Material mat = partMats[primaryPart.modelName];

            string rootName = Path.GetFileNameWithoutExtension(prefabPath);
            var root = new GameObject(rootName);
            try
            {
                var mf = root.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;
                var mr = root.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;

                root.transform.localPosition = Vector3.zero;
                root.transform.localRotation = Quaternion.identity;
                root.transform.localScale = Vector3.one;

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        public sealed class SkinMeshSet
        {
            public Mesh maleL;
            public Mesh maleR;
            public Mesh femaleL;
            public Mesh femaleR;
        }

        private static GameObject AddSkinNode(Transform parentRoot, string nodeName, SkinMeshSet set, bool left, HumanBodyBones[] bones, Material[] mats)
        {
            var node = new GameObject(nodeName);
            node.transform.SetParent(parentRoot, false);
            var smr = node.AddComponent<SkinnedMeshRenderer>();
            Mesh maleMesh = left ? set.maleL : set.maleR;
            smr.sharedMesh = maleMesh;
            smr.sharedMaterials = mats;
            smr.bones = new Transform[0];
            smr.updateWhenOffscreen = true;
            var mount = node.AddComponent<EquipmentSkinMount>();
            mount.bones = bones;
            mount.rootBone = HumanBodyBones.Hips;
            mount.maleMesh = maleMesh;
            mount.femaleMesh = left ? set.femaleL : set.femaleR;
            return node;
        }

        private static GameObject CreateOrUpdateEquippedPrefab(
            ArmorItemSpec spec,
            string prefabPath,
            Dictionary<string, (Mesh single, Mesh mirror, float split, float twoLobe, bool wasCut)> meshCache,
            Dictionary<string, Material> partMats,
            Animator refAnimator,
            Dictionary<string, SkinMeshSet> skinSets)
        {
            string rootName = Path.GetFileNameWithoutExtension(prefabPath);
            var root = new GameObject(rootName);
            try
            {
                // LEGS: бедро+колено одним скин-мешом на ногу (кости UpperLeg/LowerLeg), а не двумя rigid-узлами.
                bool handled = false;
                if (spec.equipSlot == EquipSlot.Legs && skinSets != null && skinSets.TryGetValue("LEGS_" + spec.line, out var legsSet))
                {
                    var thighPart = spec.parts.FirstOrDefault(p => p.kind == PartKind.LegsThigh);
                    var kneePart = spec.parts.FirstOrDefault(p => p.kind == PartKind.LegsKnee);
                    if (thighPart != null)
                    {
                        Material[] legMats = kneePart != null
                            ? new[] { partMats[thighPart.modelName], partMats[kneePart.modelName] }
                            : new[] { partMats[thighPart.modelName] };
                        AddSkinNode(root.transform, "THIGH_L", legsSet, true,
                            new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg }, legMats);
                        AddSkinNode(root.transform, "THIGH_R", legsSet, false,
                            new[] { HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg }, legMats);
                        handled = true;
                    }
                }
                if (handled) { /* ноги собраны скин-узлами */ }
                else foreach (var part in spec.parts)
                {
                    var (singleMesh, mirrorMesh, _, _, _) = meshCache[part.modelName];
                    Material mat = partMats[part.modelName];

                    // FEET: скин по трём костям (голень/стопа/носок) вместо одного rigid-маунта на Foot.
                    if (part.kind == PartKind.Feet && skinSets != null && skinSets.TryGetValue("FEET_" + part.modelName, out var feetSet))
                    {
                        AddSkinNode(root.transform, part.nodeName + "_L", feetSet, true,
                            new[] { HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes }, new[] { mat });
                        AddSkinNode(root.transform, part.nodeName + "_R", feetSet, false,
                            new[] { HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes }, new[] { mat });
                        continue;
                    }

                    // HANDS: рукавицы/наручи через запястье — скин LowerArm/Hand вместо rigid на одной кости.
                    if (part.kind == PartKind.Hands && skinSets != null && skinSets.TryGetValue("HANDS_" + part.modelName, out var handsSet))
                    {
                        AddSkinNode(root.transform, part.nodeName + "_L", handsSet, true,
                            new[] { HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand }, new[] { mat });
                        AddSkinNode(root.transform, part.nodeName + "_R", handsSet, false,
                            new[] { HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand }, new[] { mat });
                        continue;
                    }

                    Vector3 worldOffL = part.worldOffsetL;
                    Vector3 worldOffR = part.worldOffsetR;

                    if (!part.isPaired)
                    {
                        var node = new GameObject(part.nodeName);
                        node.transform.SetParent(root.transform, false);
                        var mf = node.AddComponent<MeshFilter>();
                        mf.sharedMesh = singleMesh;
                        var mr = node.AddComponent<MeshRenderer>();
                        mr.sharedMaterial = mat;
                        var mount = node.AddComponent<EquipmentMirrorMount>();
                        mount.bone = part.boneL;
                        ComputeBoneLocalMount(refAnimator, part.boneL, Quaternion.identity, worldOffL, Vector3.one, null, out mount.localPosition, out mount.localEulerAngles, out mount.localScale);
                        node.transform.localPosition = mount.localPosition;
                        node.transform.localEulerAngles = mount.localEulerAngles;
                        node.transform.localScale = mount.localScale;
                    }
                    else
                    {
                        Mesh meshForL = part.swapLR ? mirrorMesh : singleMesh;
                        Mesh meshForR = part.swapLR ? singleMesh : mirrorMesh;

                        var nodeL = new GameObject($"{part.nodeName}_L");
                        nodeL.transform.SetParent(root.transform, false);
                        nodeL.AddComponent<MeshFilter>().sharedMesh = meshForL;
                        nodeL.AddComponent<MeshRenderer>().sharedMaterial = mat;
                        var mountL = nodeL.AddComponent<EquipmentMirrorMount>();
                        mountL.bone = part.boneL;
                        ComputeBoneLocalMount(refAnimator, part.boneL, Quaternion.identity, worldOffL, Vector3.one, null, out mountL.localPosition, out mountL.localEulerAngles, out mountL.localScale);
                        nodeL.transform.localPosition = mountL.localPosition;
                        nodeL.transform.localEulerAngles = mountL.localEulerAngles;
                        nodeL.transform.localScale = mountL.localScale;

                        var nodeR = new GameObject($"{part.nodeName}_R");
                        nodeR.transform.SetParent(root.transform, false);
                        nodeR.AddComponent<MeshFilter>().sharedMesh = meshForR;
                        nodeR.AddComponent<MeshRenderer>().sharedMaterial = mat;
                        var mountR = nodeR.AddComponent<EquipmentMirrorMount>();
                        mountR.bone = part.boneR;
                        ComputeBoneLocalMount(refAnimator, part.boneR, Quaternion.identity, worldOffR, Vector3.one, null, out mountR.localPosition, out mountR.localEulerAngles, out mountR.localScale);
                        nodeR.transform.localPosition = mountR.localPosition;
                        nodeR.transform.localEulerAngles = mountR.localEulerAngles;
                        nodeR.transform.localScale = mountR.localScale;
                    }
                }

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void ComputeBoneLocalMount(
            Animator refAnimator,
            HumanBodyBones bone,
            Quaternion desiredWorldRot,
            Vector3 desiredWorldOffsetFromBone,
            Vector3 scale,
            Mesh mesh,
            out Vector3 localPos,
            out Vector3 localEuler,
            out Vector3 localScale)
        {
            localScale = scale;
            Transform bt = (refAnimator != null && bone != HumanBodyBones.LastBone) ? refAnimator.GetBoneTransform(bone) : null;
            if (bt == null)
            {
                localPos = desiredWorldOffsetFromBone;
                localEuler = desiredWorldRot.eulerAngles;
                return;
            }

            Vector3 meshCenterShift = mesh != null ? (desiredWorldRot * Vector3.Scale(mesh.bounds.center, scale)) : Vector3.zero;
            Vector3 targetWorldPos = bt.position + desiredWorldOffsetFromBone - meshCenterShift;
            localPos = bt.InverseTransformPoint(targetWorldPos);
            Quaternion localRot = Quaternion.Inverse(bt.rotation) * desiredWorldRot;
            localEuler = localRot.eulerAngles;
        }

        private static void ComputeWorldOrientations(
            ArmorPartSpec part,
            Mesh srcMesh,
            out Quaternion worldRotL,
            out Quaternion worldRotR,
            out Vector3 worldOffL,
            out Vector3 worldOffR,
            out Vector3 worldScale)
        {
            Quaternion baseFront = Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(-90f, 0f, 0f);
            Quaternion baseBack = Quaternion.Euler(0f, -90f, 0f) * Quaternion.Euler(-90f, 0f, 0f);

            worldOffL = part.worldOffsetL;
            worldOffR = part.worldOffsetR;
            worldScale = Vector3.one * part.baseScale;

            switch (part.kind)
            {
                case PartKind.Head:
                case PartKind.Chest:
                case PartKind.Mantle:
                case PartKind.LegsBelt:
                case PartKind.UtilityBelt:
                    worldRotL = Quaternion.Euler(0f, part.yawOffsetL, 0f) * baseFront;
                    worldRotR = worldRotL;
                    break;
                case PartKind.Back:
                    worldRotL = Quaternion.Euler(0f, part.yawOffsetL, 0f) * baseBack;
                    worldRotR = worldRotL;
                    break;
                case PartKind.Feet:
                case PartKind.LegsKnee:
                case PartKind.LegsThigh:
                case PartKind.Shoulders:
                case PartKind.Hands:
                {
                    Quaternion rx = Quaternion.Euler(-90f, 0f, 0f);
                    worldRotL = Quaternion.Euler(part.pitchOffset, part.yawOffsetL, part.rollOffset) * rx;
                    Vector3 fwdL = worldRotL * Vector3.forward;
                    Vector3 upL = worldRotL * Vector3.up;
                    Vector3 fwdR = new Vector3(-fwdL.x, fwdL.y, fwdL.z);
                    Vector3 upR = new Vector3(-upL.x, upL.y, upL.z);
                    worldRotR = Quaternion.LookRotation(fwdR, upR);
                    break;
                }
                default:
                    worldRotL = baseFront;
                    worldRotR = baseFront;
                    break;
            }

            if (srcMesh == null) return;

            float shaftZ = 0f;
            if (part.kind == PartKind.Feet)
            {
                shaftZ = FitBootRotation(srcMesh, ref worldRotL);
                Vector3 fwdPairedL = worldRotL * Vector3.forward;
                Vector3 upPairedL = worldRotL * Vector3.up;
                worldRotR = Quaternion.LookRotation(
                    new Vector3(-fwdPairedL.x, fwdPairedL.y, fwdPairedL.z),
                    new Vector3(-upPairedL.x, upPairedL.y, upPairedL.z));
            }

            // Подгонка под целевой габарит слота. Масштаб задаётся в осях МЕША,
            // поэтому ось меша сначала отображается в мировую ось через поворот.
            if (part.targetSize != Vector3.zero)
            {
                worldScale = FitScale(srcMesh, worldRotL, part.targetSize, part.baseScale);
            }

            if (part.kind == PartKind.Feet && part.targetSize.y > 0.0001f)
            {
                // Подошва на уровне земли (кость стопы в 12.8 см над землёй).
                worldOffL.y = -0.1284f + part.targetSize.y * 0.5f;
                worldOffR.y = worldOffL.y;
                worldOffL.z = -shaftZ * worldScale.z + 0.02f;
                worldOffR.z = worldOffL.z;
            }
        }

        // Масштаб по осям меша: каждая ось меша через поворот уходит в мировую ось,
        // и делится целевой габарит этой мировой оси на локальный размер.
        private static Vector3 FitScale(Mesh mesh, Quaternion rot, Vector3 target, float fallback)
        {
            Vector3 ls = mesh.bounds.size;
            float[] local = { ls.x, ls.y, ls.z };
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
            float[] result = { -1f, -1f, -1f };
            for (int i = 0; i < 3; i++)
            {
                Vector3 w = rot * axes[i];
                int j = 0;
                float best = Mathf.Abs(w.x);
                if (Mathf.Abs(w.y) > best) { best = Mathf.Abs(w.y); j = 1; }
                if (Mathf.Abs(w.z) > best) { best = Mathf.Abs(w.z); j = 2; }
                float t = j == 0 ? target.x : (j == 1 ? target.y : target.z);
                if (t > 0.0001f && local[i] > 0.0001f) result[i] = t / local[i];
            }
            // Ось без целевого размера (например высота пояса) масштабируется
            // тем же коэффициентом, что и остальные, — пропорции модели сохраняются.
            float common = float.MaxValue;
            for (int i = 0; i < 3; i++) if (result[i] > 0f && result[i] < common) common = result[i];
            if (common == float.MaxValue) common = fallback;
            for (int i = 0; i < 3; i++)
            {
                if (result[i] <= 0f) result[i] = common;
            }
            return new Vector3(result[0], result[1], result[2]);
        }

        // Башмак: каблук/голенище — самая высокая полоса вершин. Носок обязан
        // смотреть вперёд (+Z). Возвращает Z голенища после разворота.
        private static float FitBootRotation(Mesh mesh, ref Quaternion rot)
        {
            Vector3[] verts = mesh.vertices;
            if (verts.Length == 0) return 0f;
            Vector3[] rv = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) rv[i] = rot * verts[i];

            float minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < rv.Length; i++)
            {
                if (rv[i].y < minY) minY = rv[i].y;
                if (rv[i].y > maxY) maxY = rv[i].y;
            }

            float cut = maxY - (maxY - minY) * 0.15f;
            float sum = 0f;
            int n = 0;
            for (int i = 0; i < rv.Length; i++) { if (rv[i].y < cut) continue; sum += rv[i].z; n++; }
            float shaftZ = n > 0 ? sum / n : 0f;

            if (shaftZ > 0f)
            {
                rot = Quaternion.Euler(0f, 180f, 0f) * rot;
                for (int i = 0; i < verts.Length; i++) rv[i] = rot * verts[i];

                minY = float.MaxValue;
                maxY = float.MinValue;
                for (int i = 0; i < rv.Length; i++)
                {
                    if (rv[i].y < minY) minY = rv[i].y;
                    if (rv[i].y > maxY) maxY = rv[i].y;
                }
                cut = maxY - (maxY - minY) * 0.15f;
                sum = 0f;
                n = 0;
                for (int i = 0; i < rv.Length; i++) { if (rv[i].y < cut) continue; sum += rv[i].z; n++; }
                shaftZ = n > 0 ? sum / n : 0f;
            }

            return shaftZ;
        }

        private static ClothingItemData CreateOrUpdateClothingItem(
            ArmorItemSpec spec,
            string assetPath,
            GameObject visualPrefab,
            GameObject eqPrefab)
        {
            ClothingItemData item = AssetDatabase.LoadAssetAtPath<ClothingItemData>(assetPath);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ClothingItemData>();
                PopulateClothingItem(item, spec, visualPrefab, eqPrefab);
                AssetDatabase.CreateAsset(item, assetPath);
            }
            else
            {
                PopulateClothingItem(item, spec, visualPrefab, eqPrefab);
                EditorUtility.SetDirty(item);
            }
            return item;
        }

        private static void PopulateClothingItem(
            ClothingItemData item,
            ArmorItemSpec spec,
            GameObject visualPrefab,
            GameObject eqPrefab)
        {
            item.itemName = spec.displayName;
            item.itemType = ItemType.Equipment;
            item.description = $"Armor set {spec.line} ({spec.slotTag}), Tier {spec.tier}.";
            item.icon = LoadSlotIcon(spec.equipSlot);
            item.equipSlot = EquipSlot.None;
            item.slot = spec.equipSlot;
            item.maxStack = 1;
            item.tier = spec.tier;
            item.armorDefense = Mathf.RoundToInt(spec.baseDef * (1f + 0.15f * (spec.tier - 1)));
            item.weightKg = spec.weightKg;
            item.basePrice = 120 * spec.tier;
            item.visualPrefab = visualPrefab;
            item.equippedVisualPrefab = eqPrefab;
            item.attachBoneOverride = HumanBodyBones.LastBone;
            item.attachPositionOffset = Vector3.zero;
            item.attachRotationOffset = Vector3.zero;
            item.attachScale = Vector3.one;
        }

        private static Sprite LoadSlotIcon(EquipSlot slot)
        {
            string iconName = slot switch
            {
                EquipSlot.Head => "Icon_Slot_Head.png",
                EquipSlot.Chest => "Icon_Slot_Chest.png",
                EquipSlot.Legs => "Icon_Slot_Legs.png",
                EquipSlot.Feet => "Icon_Slot_Feet.png",
                EquipSlot.Back => "Icon_Slot_Back.png",
                EquipSlot.Hands => "Icon_Slot_Hands.png",
                EquipSlot.Accessory1 => "Icon_Slot_Accessory.png",
                EquipSlot.Accessory2 => "Icon_Slot_Accessory.png",
                _ => "Icon_Slot_Chest.png"
            };
            return AssetDatabase.LoadAssetAtPath<Sprite>($"{SlotIconsDir}/{iconName}");
        }

        private static void UpdateItemRegistryAppendOnly(List<ClothingItemData> items)
        {
            ItemRegistry registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(ItemRegistryPath);
            if (registry == null)
            {
                Debug.LogError($"[ArmorKitBuilder] ItemRegistry not found at {ItemRegistryPath}");
                return;
            }

            var existingEntries = registry.GetEntries();
            int maxId = 0;
            var registeredSet = new HashSet<ItemData>();
            foreach (var e in existingEntries)
            {
                if (e.id > maxId) maxId = e.id;
                if (e.item != null) registeredSet.Add(e.item);
            }

            int added = 0;
            foreach (var item in items)
            {
                if (item == null || registeredSet.Contains(item)) continue;
                maxId++;
                registry.AddEntry(maxId, item);
                registeredSet.Add(item);
                added++;
            }

            if (added > 0)
            {
                EditorUtility.SetDirty(registry);
            }
            Debug.Log($"[ArmorKitBuilder] ItemRegistry updated (append-only): added {added} new items, total entries = {registry.Count}");
        }

        private static void CreateOrUpdatePickupArmorPrefab(ClothingItemData defaultItem)
        {
            var root = new GameObject("Pickup_Armor");
            try
            {
                root.AddComponent<NetworkObject>();
                var box = root.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.center = new Vector3(0f, 0.25f, 0f);
                box.size = new Vector3(0.6f, 0.6f, 0.6f);
                var pickup = root.AddComponent<PickupItem>();
                pickup.itemData = defaultItem;

                PrefabUtility.SaveAsPrefabAsset(root, PickupPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void CreateOrUpdateArmorPreviewPrefab(List<ArmorItemSpec> specs)
        {
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/NetworkPlayer.prefab");
            if (playerPrefab == null)
            {
                Debug.LogError("[ArmorKitBuilder] NetworkPlayer.prefab not found!");
                return;
            }
            Animator playerAnim = playerPrefab.GetComponentInChildren<Animator>(true);
            GameObject bodyTemplate = playerAnim != null ? playerAnim.gameObject : playerPrefab;
            var customApplier = playerPrefab.GetComponent<ProjectC.Player.CharacterCustomisationApplier>();
            GameObject maleRuntimeModel = null, femaleRuntimeModel = null;
            Material maleMat = null, femaleMat = null;
            if (customApplier != null)
            {
                var so = new SerializedObject(customApplier);
                maleRuntimeModel = so.FindProperty("_maleModel")?.objectReferenceValue as GameObject;
                femaleRuntimeModel = so.FindProperty("_femaleModel")?.objectReferenceValue as GameObject;
                maleMat = so.FindProperty("_maleMaterial")?.objectReferenceValue as Material;
                femaleMat = so.FindProperty("_femaleMaterial")?.objectReferenceValue as Material;
            }
            AnimationClip idleClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(
                "Assets/Kevin Iglesias/Human Animations/Animations/Male/Idles/HumanM@Idle01.fbx");

            var previewRoot = new GameObject("ArmorPreview");
            try
            {
                var lineGroups = new List<(string label, List<ArmorItemSpec> items)>();
                string[] orderedLines = {
                    "01_STEEL", "02_COMPOSITE", "03_BRONZE", "04_AGRAV",
                    "05_MEDICAL", "05_MEDICAL_FIELD", "06_CHEMICAL", "07_THOUGHTS_ENGINEER",
                    "07_ENGINEER", "08_RESEARCH", "09_SUPERHEAVY", "09_SUPERHEAVY_LAMES",
                    "10_TANK", "10_TANK_LAMES", "11_RANGER", "12_CHROME",
                    "13_RUNIC", "14_KORU"
                };

                foreach (string line in orderedLines)
                {
                    var matching = specs.Where(s => s.line == line).ToList();
                    if (matching.Count > 0)
                    {
                        lineGroups.Add((line, matching));
                    }
                }

                const int Cols = 6;
                const float SpacingX = 1.45f;
                const float SpacingZ = 1.80f;

                for (int i = 0; i < lineGroups.Count; i++)
                {
                    var (lineLabel, groupItems) = lineGroups[i];
                    int col = i % Cols;
                    int row = i / Cols;
                    float x = (col - (Cols - 1) * 0.5f) * SpacingX;
                    float z = -row * SpacingZ;

                    var mannequinHolder = new GameObject($"Mannequin_{lineLabel}");
                    mannequinHolder.transform.SetParent(previewRoot.transform, false);
                    mannequinHolder.transform.localPosition = new Vector3(x, 0f, z);

                    GameObject bodyInst = UnityEngine.Object.Instantiate(bodyTemplate, mannequinHolder.transform, false);
                    bodyInst.name = "Body";
                    bodyInst.transform.localPosition = Vector3.zero;
                    bodyInst.transform.localRotation = Quaternion.identity;
                    bodyInst.transform.localScale = Vector3.one;

                    Animator anim = bodyInst.GetComponent<Animator>();
                    if (anim == null) anim = bodyInst.GetComponentInChildren<Animator>(true);

                    foreach (var spec in groupItems)
                    {
                        string eqPath = $"{PrefabDir}/PF_ARM_{spec.line}_{spec.slotTag}_Eq.prefab";
                        GameObject eqPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(eqPath);
                        if (eqPrefab == null || anim == null) continue;

                        GameObject eqInst = UnityEngine.Object.Instantiate(eqPrefab);
                        var mounts = eqInst.GetComponentsInChildren<EquipmentMirrorMount>(true);
                        foreach (var mount in mounts)
                        {
                            Transform bone = ProjectC.Player.CharacterEquipmentVisualApplier.ResolveMountBone(
                                anim, mount.bone, spec.equipSlot, HumanBodyBones.LastBone, out HumanBodyBones effBone);
                            if (bone == null) continue;
                            GameObject node = mount.gameObject;
                            node.name = $"{spec.line}_{spec.slotTag}_{node.name}";
                            ProjectC.Player.CharacterEquipmentVisualApplier.ApplyMountToBone(anim, mount, effBone, bone);
                        }
                        foreach (var skinMount in eqInst.GetComponentsInChildren<EquipmentSkinMount>(true))
                        {
                            skinMount.gameObject.name = $"{spec.line}_{spec.slotTag}_{skinMount.gameObject.name}";
                            ProjectC.Player.CharacterEquipmentVisualApplier.ApplySkinMountToBody(anim, skinMount, false);
                        }
                        UnityEngine.Object.DestroyImmediate(eqInst);
                    }
                }

                // Also spawn 6 full-kit IdleCheck mannequins (3 Male + 3 Female in Idle01 pose)
                string[] sampleLines = { "01_STEEL", "04_AGRAV", "05_MEDICAL_FIELD", "09_SUPERHEAVY", "11_RANGER", "14_KORU" };
                for (int idx = 0; idx < sampleLines.Length; idx++)
                {
                    bool useFemale = (idx % 2 == 1) && femaleRuntimeModel != null;
                    GameObject srcBody = useFemale ? femaleRuntimeModel : (maleRuntimeModel != null ? maleRuntimeModel : bodyTemplate);
                    Material srcMat = useFemale ? femaleMat : maleMat;
                    string sLine = sampleLines[idx];
                    var groupItems = specs.Where(s => s.line == sLine).ToList();

                    var holder = new GameObject($"IdleCheck_{(useFemale ? "F" : "M")}_{sLine}");
                    holder.transform.SetParent(previewRoot.transform, false);
                    float x = (idx - (Cols - 1) * 0.5f) * SpacingX;
                    holder.transform.localPosition = new Vector3(x, 0f, -3 * SpacingZ);

                    GameObject bodyInst = UnityEngine.Object.Instantiate(srcBody, holder.transform, false);
                    bodyInst.name = "Body";
                    bodyInst.transform.localPosition = Vector3.zero;
                    bodyInst.transform.localRotation = Quaternion.identity;
                    bodyInst.transform.localScale = Vector3.one;

                    if (srcMat != null)
                    {
                        foreach (var smr in bodyInst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                            smr.sharedMaterial = srcMat;
                    }

                    Animator anim = bodyInst.GetComponent<Animator>() ?? bodyInst.GetComponentInChildren<Animator>(true);
                    foreach (var spec in groupItems)
                    {
                        string eqPath = $"{PrefabDir}/PF_ARM_{spec.line}_{spec.slotTag}_Eq.prefab";
                        GameObject eqPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(eqPath);
                        if (eqPrefab == null || anim == null) continue;

                        GameObject eqInst = UnityEngine.Object.Instantiate(eqPrefab);
                        var mounts = eqInst.GetComponentsInChildren<EquipmentMirrorMount>(true);
                        foreach (var mount in mounts)
                        {
                            Transform bone = ProjectC.Player.CharacterEquipmentVisualApplier.ResolveMountBone(
                                anim, mount.bone, spec.equipSlot, HumanBodyBones.LastBone, out HumanBodyBones effBone);
                            if (bone == null) continue;
                            mount.gameObject.name = $"{spec.line}_{spec.slotTag}_{mount.gameObject.name}";
                            ProjectC.Player.CharacterEquipmentVisualApplier.ApplyMountToBone(anim, mount, effBone, bone);
                        }
                        foreach (var skinMount in eqInst.GetComponentsInChildren<EquipmentSkinMount>(true))
                        {
                            skinMount.gameObject.name = $"{spec.line}_{spec.slotTag}_{skinMount.gameObject.name}";
                            ProjectC.Player.CharacterEquipmentVisualApplier.ApplySkinMountToBody(anim, skinMount, useFemale);
                        }
                        UnityEngine.Object.DestroyImmediate(eqInst);
                    }

                    if (idleClip != null)
                    {
                        idleClip.SampleAnimation(bodyInst, 0f);
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(previewRoot, PreviewPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(previewRoot);
            }
        }

        private static void BuildCanonicalAndMirrorMeshAssets(
            ArmorPartSpec part,
            Mesh srcMesh,
            string assetPath,
            out Mesh singleMesh,
            out Mesh mirrorMesh)
        {
            BuildCanonicalVerticesInWorldAxes(part, srcMesh, out Vector3[] cVerts, out Vector3[] cNorms, out Vector4[] cTangs, out Vector2[] uvs, out int[] tris);

            var mVerts = new Vector3[cVerts.Length];
            for (int i = 0; i < cVerts.Length; i++)
            {
                Vector3 v = cVerts[i];
                mVerts[i] = new Vector3(-v.x, v.y, v.z);
            }
            var mNorms = new Vector3[cNorms != null ? cNorms.Length : 0];
            for (int i = 0; i < mNorms.Length; i++)
            {
                Vector3 n = cNorms[i];
                mNorms[i] = new Vector3(-n.x, n.y, n.z);
            }
            var mTangs = new Vector4[cTangs != null ? cTangs.Length : 0];
            for (int i = 0; i < mTangs.Length; i++)
            {
                Vector4 tg = cTangs[i];
                mTangs[i] = new Vector4(-tg.x, tg.y, tg.z, -tg.w);
            }
            var mTris = new int[tris.Length];
            int triCount = tris.Length / 3;
            for (int t = 0; t < triCount; t++)
            {
                mTris[t * 3] = tris[t * 3];
                mTris[t * 3 + 1] = tris[t * 3 + 2];
                mTris[t * 3 + 2] = tris[t * 3 + 1];
            }

            string mirrorName = $"{part.modelName}_Mirror";
            string singleName = $"{part.modelName}_Single";

            Mesh mainAsset = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (part.isPaired)
            {
                if (mainAsset == null)
                {
                    mainAsset = new Mesh { name = mirrorName };
                    FillMeshData(mainAsset, mirrorName, mVerts, mNorms, mTangs, uvs, mTris);
                    AssetDatabase.CreateAsset(mainAsset, assetPath);
                }
                else
                {
                    mainAsset.Clear();
                    FillMeshData(mainAsset, mirrorName, mVerts, mNorms, mTangs, uvs, mTris);
                    EditorUtility.SetDirty(mainAsset);
                }

                Mesh subSingle = AssetDatabase.LoadAllAssetsAtPath(assetPath)
                    .OfType<Mesh>()
                    .FirstOrDefault(x => x != mainAsset && x.name == singleName);
                if (subSingle == null)
                {
                    subSingle = new Mesh { name = singleName };
                    FillMeshData(subSingle, singleName, cVerts, cNorms, cTangs, uvs, tris);
                    AssetDatabase.AddObjectToAsset(subSingle, assetPath);
                }
                else
                {
                    subSingle.Clear();
                    FillMeshData(subSingle, singleName, cVerts, cNorms, cTangs, uvs, tris);
                    EditorUtility.SetDirty(subSingle);
                }

                singleMesh = subSingle;
                mirrorMesh = mainAsset;
            }
            else
            {
                if (mainAsset == null)
                {
                    mainAsset = new Mesh { name = singleName };
                    FillMeshData(mainAsset, singleName, cVerts, cNorms, cTangs, uvs, tris);
                    AssetDatabase.CreateAsset(mainAsset, assetPath);
                }
                else
                {
                    mainAsset.Clear();
                    FillMeshData(mainAsset, singleName, cVerts, cNorms, cTangs, uvs, tris);
                    EditorUtility.SetDirty(mainAsset);
                }
                singleMesh = mainAsset;
                mirrorMesh = null;
            }
        }

        private static void BuildCanonicalVerticesInWorldAxes(
            ArmorPartSpec part,
            Mesh srcMesh,
            out Vector3[] outVerts,
            out Vector3[] outNorms,
            out Vector4[] outTangs,
            out Vector2[] outUvs,
            out int[] outTris)
        {
            Vector3[] srcV = srcMesh.vertices;
            Vector3[] srcN = srcMesh.normals;
            Vector4[] srcT = srcMesh.tangents;
            outUvs = srcMesh.uv;
            outTris = srcMesh.triangles;

            outVerts = new Vector3[srcV.Length];
            outNorms = new Vector3[srcN != null ? srcN.Length : 0];
            outTangs = new Vector4[srcT != null ? srcT.Length : 0];

            // Special PCA-based alignment for diagonal Bracers (Hands)
            if (part.kind == PartKind.Hands && part.modelName.Contains("BRACER", StringComparison.OrdinalIgnoreCase))
            {
                ComputeMeshPca(srcMesh, out Vector3 mean, out Vector3 axis0, out Vector3 axis1, out Vector3 axis2, out _, out float posSpread, out float negSpread);
                // Narrow end goes toward wrist (-X_world on LeftLowerArm in T-pose)
                Vector3 wristAxis = (posSpread >= negSpread) ? -axis0 : axis0;
                Vector3 u0 = wristAxis.normalized;
                Vector3 u1 = (axis1 - Vector3.Dot(axis1, u0) * u0).normalized;
                Vector3 u2 = Vector3.Cross(u0, u1).normalized;

                // Left forearm in T-pose: from elbow (-0.434, 1.437, -0.014) to wrist (-0.629, 1.425, -0.010)
                Vector3 armDirL = new Vector3(-0.998f, -0.061f, 0.020f).normalized;
                Vector3 armFwdL = Vector3.forward;
                armFwdL = (armFwdL - Vector3.Dot(armFwdL, armDirL) * armDirL).normalized;
                Vector3 armUpL = Vector3.Cross(armFwdL, armDirL).normalized;
                if (armUpL.y < 0f) armUpL = -armUpL;
                // Ensure right-handed mapping from (u0, u1, u2) to (armDirL, armFwdL, armUpL)
                float det = Vector3.Dot(Vector3.Cross(armDirL, armFwdL), armUpL);
                if (det < 0f) u2 = -u2;

                var pCoords = new Vector3[srcV.Length];
                Vector3 pMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                Vector3 pMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                for (int i = 0; i < srcV.Length; i++)
                {
                    Vector3 d = srcV[i] - mean;
                    Vector3 p = new Vector3(Vector3.Dot(d, u0), Vector3.Dot(d, u2), Vector3.Dot(d, u1));
                    pCoords[i] = p;
                    pMin = Vector3.Min(pMin, p);
                    pMax = Vector3.Max(pMax, p);
                }
                Vector3 pCenter = (pMin + pMax) * 0.5f;
                Vector3 pSize = Vector3.Max(pMax - pMin, new Vector3(1e-4f, 1e-4f, 1e-4f));
                Vector3 scale = new Vector3(
                    part.targetSize.x > 0f ? part.targetSize.x / pSize.x : part.baseScale,
                    part.targetSize.y > 0f ? part.targetSize.y / pSize.y : part.baseScale,
                    part.targetSize.z > 0f ? part.targetSize.z / pSize.z : part.baseScale);

                for (int i = 0; i < srcV.Length; i++)
                {
                    Vector3 p = Vector3.Scale(pCoords[i] - pCenter, scale);
                    outVerts[i] = armDirL * p.x + armUpL * p.y + armFwdL * p.z;
                }
                for (int i = 0; i < outNorms.Length; i++)
                {
                    Vector3 n = srcN[i];
                    Vector3 pn = new Vector3(Vector3.Dot(n, u0), Vector3.Dot(n, u2), Vector3.Dot(n, u1));
                    outNorms[i] = (armDirL * pn.x + armUpL * pn.y + armFwdL * pn.z).normalized;
                }
                for (int i = 0; i < outTangs.Length; i++)
                {
                    Vector3 t = new Vector3(srcT[i].x, srcT[i].y, srcT[i].z);
                    Vector3 pt = new Vector3(Vector3.Dot(t, u0), Vector3.Dot(t, u2), Vector3.Dot(t, u1));
                    Vector3 wt = (armDirL * pt.x + armUpL * pt.y + armFwdL * pt.z).normalized;
                    outTangs[i] = new Vector4(wt.x, wt.y, wt.z, srcT[i].w);
                }
                return;
            }

            // Determine canonical rotation from raw FBX space into character world space (Left side)
            Quaternion baseFront = Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(-90f, 0f, 0f);
            Quaternion baseBack = Quaternion.Euler(0f, -90f, 0f) * EulerMinus90X();
            Quaternion rotL;

            switch (part.kind)
            {
                case PartKind.Head:
                case PartKind.Chest:
                case PartKind.Mantle:
                case PartKind.LegsBelt:
                case PartKind.UtilityBelt:
                case PartKind.LegsKnee:
                    rotL = Quaternion.Euler(0f, part.yawOffsetL, 0f) * baseFront;
                    break;
                case PartKind.Back:
                    rotL = Quaternion.Euler(0f, part.yawOffsetL, 0f) * baseBack;
                    break;
                case PartKind.LegsThigh:
                    if (part.modelName.Contains("11_RANGER", StringComparison.OrdinalIgnoreCase))
                        rotL = Quaternion.Euler(part.pitchOffset, part.yawOffsetL, part.rollOffset) * EulerMinus90X();
                    else
                        rotL = Quaternion.Euler(part.pitchOffset, part.yawOffsetL, part.rollOffset) * baseFront;
                    break;
                case PartKind.Shoulders:
                    rotL = Quaternion.Euler(part.pitchOffset, part.yawOffsetL, part.rollOffset) * EulerMinus90X();
                    break;
                case PartKind.Hands:
                    // Gauntlets
                    if (part.modelName.Contains("09_SUPERHEAVY", StringComparison.OrdinalIgnoreCase))
                        rotL = Quaternion.LookRotation(new Vector3(-1f, 0f, 0f), new Vector3(0f, 0f, 1f));
                    else
                        rotL = Quaternion.Euler(0f, 0f, 90f);
                    break;
                case PartKind.Feet:
                    rotL = EulerMinus90X();
                    FitBootRotation(srcMesh, ref rotL);
                    break;
                default:
                    rotL = baseFront;
                    break;
            }

            Vector3 wMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 wMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (int i = 0; i < srcV.Length; i++)
            {
                Vector3 rv = rotL * srcV[i];
                outVerts[i] = rv;
                wMin = Vector3.Min(wMin, rv);
                wMax = Vector3.Max(wMax, rv);
            }

            Vector3 wCenter = (wMin + wMax) * 0.5f;
            Vector3 wSize = Vector3.Max(wMax - wMin, new Vector3(1e-4f, 1e-4f, 1e-4f));

            float sx = part.targetSize.x > 1e-4f ? part.targetSize.x / wSize.x : -1f;
            float sy = part.targetSize.y > 1e-4f ? part.targetSize.y / wSize.y : -1f;
            float sz = part.targetSize.z > 1e-4f ? part.targetSize.z / wSize.z : -1f;
            float common = float.MaxValue;
            if (sx > 0f && sx < common) common = sx;
            if (sy > 0f && sy < common) common = sy;
            if (sz > 0f && sz < common) common = sz;
            if (common == float.MaxValue) common = part.baseScale > 0f ? part.baseScale : 1f;
            if (sx <= 0f) sx = common;
            if (sy <= 0f) sy = common;
            if (sz <= 0f) sz = common;

            Vector3 worldScale = new Vector3(sx, sy, sz);
            for (int i = 0; i < outVerts.Length; i++)
            {
                outVerts[i] = Vector3.Scale(outVerts[i] - wCenter, worldScale);
            }

            // Auto-check and enforce mid-band torso clearance for Chest plates so ribcage/back/breasts never poke through
            if (part.kind == PartKind.Chest && !part.modelName.Contains("LAMES", StringComparison.OrdinalIgnoreCase))
            {
                EnforceChestMidBandClearance(outVerts, minWidthX: 0.525f, minDepthZ: 0.400f);
            }
            else if (part.kind == PartKind.UtilityBelt || part.kind == PartKind.LegsBelt)
            {
                EnforceBeltClearance(outVerts, minWidthX: 0.485f, minDepthZ: 0.365f);
            }

            Vector3 invScale = new Vector3(1f / Mathf.Max(1e-4f, worldScale.x), 1f / Mathf.Max(1e-4f, worldScale.y), 1f / Mathf.Max(1e-4f, worldScale.z));
            for (int i = 0; i < outNorms.Length; i++)
            {
                outNorms[i] = Vector3.Scale(rotL * srcN[i], invScale).normalized;
            }
            for (int i = 0; i < outTangs.Length; i++)
            {
                Vector3 t = rotL * new Vector3(srcT[i].x, srcT[i].y, srcT[i].z);
                Vector3 wt = Vector3.Scale(t, worldScale).normalized;
                outTangs[i] = new Vector4(wt.x, wt.y, wt.z, srcT[i].w);
            }
        }

        private static Quaternion EulerMinus90X() => Quaternion.Euler(-90f, 0f, 0f);

        private static void EnforceChestMidBandClearance(Vector3[] verts, float minWidthX, float minDepthZ)
        {
            float bMinX = float.MaxValue, bMaxX = float.MinValue;
            float bMinZ = float.MaxValue, bMaxZ = float.MinValue;
            int count = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                // Mid-ribcage band of the cuirass
                if (v.y < -0.11f || v.y > 0.11f) continue;
                count++;
                if (v.x < bMinX) bMinX = v.x;
                if (v.x > bMaxX) bMaxX = v.x;
                if (v.z < bMinZ) bMinZ = v.z;
                if (v.z > bMaxZ) bMaxZ = v.z;
            }
            if (count < 10) return;

            float midCenterZ = (bMinZ + bMaxZ) * 0.5f;
            float midWidthX = Mathf.Max(0.01f, bMaxX - bMinX);
            float midDepthZ = Mathf.Max(0.01f, bMaxZ - bMinZ);

            float boostX = midWidthX < minWidthX ? Mathf.Min(1.28f, minWidthX / midWidthX) : 1f;
            float boostZ = midDepthZ < minDepthZ ? Mathf.Min(1.32f, minDepthZ / midDepthZ) : 1f;

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                v.z -= midCenterZ * 0.65f;
                v.x *= boostX;
                v.z *= boostZ;
                verts[i] = v;
            }
        }

        private static void EnforceBeltClearance(Vector3[] verts, float minWidthX, float minDepthZ)
        {
            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                if (v.x < minX) minX = v.x; if (v.x > maxX) maxX = v.x;
                if (v.z < minZ) minZ = v.z; if (v.z > maxZ) maxZ = v.z;
            }
            float wX = Mathf.Max(0.01f, maxX - minX);
            float dZ = Mathf.Max(0.01f, maxZ - minZ);
            float boostX = wX < minWidthX ? minWidthX / wX : 1f;
            float boostZ = dZ < minDepthZ ? minDepthZ / dZ : 1f;
            if (boostX > 1.001f || boostZ > 1.001f)
            {
                for (int i = 0; i < verts.Length; i++)
                {
                    verts[i] = new Vector3(verts[i].x * boostX, verts[i].y, verts[i].z * boostZ);
                }
            }
        }

        public static List<ArmorItemSpec> GetAllItemSpecs()
        {
            var list = new List<ArmorItemSpec>();

            int GetTier(string line) => line switch
            {
                "01_STEEL" => 1,
                "02_COMPOSITE" => 2,
                "03_BRONZE" => 3,
                "04_AGRAV" => 4,
                "05_MEDICAL" => 5,
                "05_MEDICAL_FIELD" => 5,
                "06_CHEMICAL" => 3,
                "07_THOUGHTS_ENGINEER" => 5,
                "07_ENGINEER" => 5,
                "08_RESEARCH" => 4,
                "09_SUPERHEAVY" => 8,
                "09_SUPERHEAVY_LAMES" => 8,
                "10_TANK" => 9,
                "10_TANK_LAMES" => 9,
                "11_RANGER" => 6,
                "12_CHROME" => 7,
                "13_RUNIC" => 7,
                "14_KORU" => 10,
                _ => 1
            };

            // 1. HEAD (4)
            (string line, string model)[] heads = {
                ("01_STEEL", "CL_F_HEAD_HELMET_01_STEEL"),
                ("02_COMPOSITE", "CL_F_HEAD_HELMET_02_COMPOSITE"),
                ("03_BRONZE", "CL_F_HEAD_HELMET_03_BRONZE"),
                ("04_AGRAV", "CL_F_HEAD_HELMET_04_AGRAV"),
            };
            foreach (var h in heads)
            {
                list.Add(new ArmorItemSpec
                {
                    line = h.line,
                    slotTag = "HEAD",
                    displayName = HumanArmorName(h.line, "HEAD"),
                    equipSlot = EquipSlot.Head,
                    tier = GetTier(h.line),
                    baseDef = 4,
                    weightKg = 1.6f,
                    parts = {
                        new ArmorPartSpec
                        {
                            categoryFolder = "Head_Helmet",
                            modelName = h.model,
                            kind = PartKind.Head,
                            isPaired = false,
                            nodeName = "HEAD",
                            boneL = HumanBodyBones.Head,
                            baseScale = 0.30f,
                            targetSize = new Vector3(0.295f, 0.325f, 0.325f),
                            worldOffsetL = new Vector3(0f, 0.085f, 0.022f)
                        }
                    }
                });
            }

            // 2. CHEST (15)
            (string line, string model)[] chests = {
                ("01_STEEL", "CL_F_CHEST_PLATE_01_STEEL"),
                ("02_COMPOSITE", "CL_F_CHEST_PLATE_02_COMPOSITE"),
                ("03_BRONZE", "CL_F_CHEST_PLATE_03_BRONZE"),
                ("04_AGRAV", "CL_F_CHEST_PLATE_04_AGRAV"),
                ("05_MEDICAL", "CL_F_CHEST_PLATE_05_MEDICAL"),
                ("05_MEDICAL_FIELD", "CL_F_CHEST_PLATE_05_MEDICAL_FIELD"),
                ("07_THOUGHTS_ENGINEER", "CL_F_CHEST_PLATE_07_THOUGHTS_ENGINEER_v2"),
                ("09_SUPERHEAVY", "CL_F_CHEST_PLATE_09_SUPERHEAVY_v3b"),
                ("09_SUPERHEAVY_LAMES", "CL_F_CHEST_LAMES_09_SUPERHEAVY_v3b"),
                ("10_TANK", "CL_F_CHEST_PLATE_10_TANK"),
                ("10_TANK_LAMES", "CL_F_CHEST_LAMES_10_TANK"),
                ("11_RANGER", "CL_F_CHEST_PLATE_11_RANGER"),
                ("12_CHROME", "CL_F_CHEST_PLATE_12_CHROME"),
                ("13_RUNIC", "CL_F_CHEST_PLATE_13_RUNIC"),
                ("14_KORU", "CL_F_CHEST_PLATE_14_KORU"),
            };
            foreach (var c in chests)
            {
                bool isLames = c.line.EndsWith("_LAMES", StringComparison.Ordinal);
                float chestYaw = c.line == "10_TANK_LAMES" ? 90f : 0f;
                list.Add(new ArmorItemSpec
                {
                    line = c.line,
                    slotTag = "CHEST",
                    displayName = HumanArmorName(c.line, "CHEST"),
                    equipSlot = EquipSlot.Chest,
                    tier = GetTier(c.line),
                    baseDef = 9,
                    weightKg = 6.5f,
                    parts = {
                        new ArmorPartSpec
                        {
                            categoryFolder = "Chest",
                            modelName = c.model,
                            kind = PartKind.Chest,
                            isPaired = false,
                            nodeName = "CHEST",
                            boneL = isLames ? HumanBodyBones.Spine : HumanBodyBones.Chest,
                            baseScale = 0.55f,
                            yawOffsetL = chestYaw,
                            targetSize = isLames
                                ? new Vector3(0.54f, 0.39f, 0.38f)
                                : new Vector3(0.58f, 0.52f, 0.41f),
                            worldOffsetL = isLames ? new Vector3(0f, 0.03f, 0.008f) : new Vector3(0f, 0.085f, 0.012f)
                        }
                    }
                });
            }

            // 3. SHOULDERS (13)
            (string line, string model, bool isMantle, float yawL, float yawR, bool swap)[] shoulders = {
                ("01_STEEL", "CL_F_ACC_PAULDRON_01", false, 0f, 0f, false),
                ("02_COMPOSITE", "CL_F_ACC_PAULDRON_02_COMPOSITE", false, 0f, 0f, false),
                ("03_BRONZE", "CL_F_ACC_PAULDRON_03_BRONZE", false, 0f, 0f, false),
                ("04_AGRAV", "CL_F_ACC_PAULDRON_04_AGRAV", false, 180f, 0f, false),
                ("05_MEDICAL", "CL_F_ACC_PAULDRON_05_MEDICAL", false, 0f, 0f, false),
                ("05_MEDICAL_FIELD", "CL_F_ACC_PAULDRON_05_MEDICAL_FIELD", false, 0f, 0f, false),
                ("07_THOUGHTS_ENGINEER", "CL_F_ACC_PAULDRON_07_THOUGHTS_ENGINEER_v2", false, 0f, 0f, false),
                ("09_SUPERHEAVY", "CL_F_ACC_PAULDRON_09_SUPERHEAVY_v3b", false, 0f, 0f, false),
                ("10_TANK", "CL_F_ACC_PAULDRON_10_TANK", false, 0f, 0f, false),
                ("11_RANGER", "CL_F_ACC_MANTLE_11_RANGER", true, 0f, 0f, false),
                ("12_CHROME", "CL_F_ACC_PAULDRON_12_CHROME", false, 0f, 0f, false),
                ("13_RUNIC", "CL_F_ACC_PAULDRON_13_RUNIC", false, 0f, 0f, false),
                ("14_KORU", "CL_F_ACC_PAULDRON_14_KORU", false, 90f, 0f, false),
            };
            foreach (var s in shoulders)
            {
                if (s.isMantle)
                {
                    list.Add(new ArmorItemSpec
                    {
                        line = s.line,
                        slotTag = "SHOULDERS",
                        displayName = HumanArmorName(s.line, "SHOULDERS"),
                        equipSlot = EquipSlot.Accessory1,
                        tier = GetTier(s.line),
                        baseDef = 2,
                        weightKg = 1.4f,
                        parts = {
                            new ArmorPartSpec
                            {
                                categoryFolder = "Shoulders",
                                modelName = s.model,
                                kind = PartKind.Mantle,
                                isPaired = false,
                                nodeName = "MANTLE",
                                boneL = HumanBodyBones.Chest,
                                baseScale = 0.55f,
                                targetSize = new Vector3(0.60f, 0.45f, 0.43f),
                                worldOffsetL = new Vector3(0f, 0.13f, 0.008f)
                            }
                        }
                    });
                }
                else
                {
                    list.Add(new ArmorItemSpec
                    {
                        line = s.line,
                        slotTag = "SHOULDERS",
                        displayName = HumanArmorName(s.line, "SHOULDERS"),
                        equipSlot = EquipSlot.Accessory1,
                        tier = GetTier(s.line),
                        baseDef = 2,
                        weightKg = 1.4f,
                        parts = {
                            new ArmorPartSpec
                            {
                                categoryFolder = "Shoulders",
                                modelName = s.model,
                                kind = PartKind.Shoulders,
                                isPaired = true,
                                nodeName = "SHOULDERS",
                                boneL = HumanBodyBones.LeftShoulder,
                                boneR = HumanBodyBones.RightShoulder,
                                baseScale = 0.40f,
                                yawOffsetL = s.yawL,
                                yawOffsetR = s.yawR,
                                rollOffset = -12f,
                                swapLR = s.swap,
                                targetSize = new Vector3(0.255f, 0.26f, 0.28f),
                                worldOffsetL = new Vector3(-0.215f, 0.015f, -0.015f),
                                worldOffsetR = new Vector3(0.215f, 0.015f, -0.015f)
                            }
                        }
                    });
                }
            }

            // 4. HANDS (6)
            (string line, string model, bool isBracer)[] hands = {
                ("09_SUPERHEAVY", "CL_F_HANDS_GAUNTLET_09_SUPERHEAVY_v3b", false),
                ("10_TANK", "CL_F_HANDS_GAUNTLET_10_TANK", false),
                ("11_RANGER", "CL_F_HANDS_BRACER_11_RANGER_v2", true),
                ("12_CHROME", "CL_F_HANDS_BRACER_12_CHROME", true),
                ("13_RUNIC", "CL_F_HANDS_BRACER_13_RUNIC", true),
                ("14_KORU", "CL_F_HANDS_BRACER_14_KORU", true),
            };
            foreach (var h in hands)
            {
                list.Add(new ArmorItemSpec
                {
                    line = h.line,
                    slotTag = "HANDS",
                    displayName = HumanArmorName(h.line, "HANDS"),
                    equipSlot = EquipSlot.Hands,
                    tier = GetTier(h.line),
                    baseDef = 2,
                    weightKg = 0.7f,
                    parts = {
                        new ArmorPartSpec
                        {
                            categoryFolder = "Hands",
                            modelName = h.model,
                            kind = PartKind.Hands,
                            isPaired = true,
                            nodeName = "HANDS",
                            boneL = h.isBracer ? HumanBodyBones.LeftLowerArm : HumanBodyBones.LeftHand,
                            boneR = h.isBracer ? HumanBodyBones.RightLowerArm : HumanBodyBones.RightHand,
                            baseScale = 0.20f,
                            targetSize = h.isBracer
                                ? new Vector3(0.22f, 0.148f, 0.155f)
                                : new Vector3(0.22f, 0.125f, 0.16f),
                            worldOffsetL = h.isBracer
                                ? new Vector3(-0.102f, -0.004f, 0.004f)
                                : new Vector3(-0.012f, -0.002f, 0.004f),
                            worldOffsetR = h.isBracer
                                ? new Vector3(0.102f, -0.004f, 0.004f)
                                : new Vector3(0.012f, -0.002f, 0.004f)
                        }
                    }
                });
            }

            // 5. FEET (13)
            (string line, string model, float yaw)[] feet = {
                ("01_STEEL", "CL_F_FEET_BOOT_01_STEEL", 0f),
                ("02_COMPOSITE", "CL_F_FEET_BOOT_03_COMPOSITE", 0f),
                ("03_BRONZE", "CL_F_FEET_BOOT_04_BRONZE", 0f),
                ("04_AGRAV", "CL_F_FEET_BOOT_05_AGRAV", 0f),
                ("05_MEDICAL", "CL_F_FEET_BOOT_05_MEDICAL", 0f),
                ("05_MEDICAL_FIELD", "CL_F_FEET_BOOT_05_MEDICAL_FIELD", 0f),
                ("07_THOUGHTS_ENGINEER", "CL_F_FEET_BOOT_07_THOUGHTS_ENGINEER_v2", 0f),
                ("09_SUPERHEAVY", "CL_F_FEET_BOOT_09_SUPERHEAVY_v3b", 0f),
                ("10_TANK", "CL_F_FEET_BOOT_10_TANK", 0f),
                ("11_RANGER", "CL_F_FEET_BOOT_11_RANGER", 0f),
                ("12_CHROME", "CL_F_FEET_BOOT_12_CHROME", 0f),
                ("13_RUNIC", "CL_F_FEET_BOOT_13_RUNIC", 0f),
                ("14_KORU", "CL_F_FEET_BOOT_14_KORU", 0f),
            };
            foreach (var f in feet)
            {
                list.Add(new ArmorItemSpec
                {
                    line = f.line,
                    slotTag = "FEET",
                    displayName = HumanArmorName(f.line, "FEET"),
                    equipSlot = EquipSlot.Feet,
                    tier = GetTier(f.line),
                    baseDef = 3,
                    weightKg = 1.3f,
                    parts = {
                        new ArmorPartSpec
                        {
                            categoryFolder = "Feet",
                            modelName = f.model,
                            kind = PartKind.Feet,
                            isPaired = true,
                            nodeName = "FEET",
                            boneL = HumanBodyBones.LeftFoot,
                            boneR = HumanBodyBones.RightFoot,
                            baseScale = 0.38f,
                            yawOffsetL = f.yaw,
                            yawOffsetR = f.yaw,
                            targetSize = new Vector3(0.21f, 0.30f, 0.38f),
                            worldOffsetL = new Vector3(-0.006f, 0.017f, 0.052f),
                            worldOffsetR = new Vector3(0.006f, 0.017f, 0.052f)
                        }
                    }
                });
            }

            // 6. BACK (8)
            (string line, string model)[] backs = {
                ("01_STEEL", "CL_F_AIRTANK_01_STEEL"),
                ("02_COMPOSITE", "CL_F_AIRTANK_02_COMPOSITE"),
                ("03_BRONZE", "CL_F_AIRTANK_03_BRONZE"),
                ("04_AGRAV", "CL_F_AIRTANK_04_AGRAV"),
                ("05_MEDICAL", "CL_F_BACKPACK_05_MEDICAL"),
                ("06_CHEMICAL", "CL_F_BACKPACK_06_CHEMICAL"),
                ("07_ENGINEER", "CL_F_BACKPACK_07_ENGINEER"),
                ("08_RESEARCH", "CL_F_BACKPACK_08_RESEARCH"),
            };
            foreach (var b in backs)
            {
                list.Add(new ArmorItemSpec
                {
                    line = b.line,
                    slotTag = "BACK",
                    displayName = HumanArmorName(b.line, "BACK"),
                    equipSlot = EquipSlot.Back,
                    tier = GetTier(b.line),
                    baseDef = 2,
                    weightKg = 2.6f,
                    parts = {
                        new ArmorPartSpec
                        {
                            categoryFolder = "Backpacks_Airtanks",
                            modelName = b.model,
                            kind = PartKind.Back,
                            isPaired = false,
                            nodeName = "BACK",
                            boneL = HumanBodyBones.Chest,
                            baseScale = 0.55f,
                            targetSize = new Vector3(0.39f, 0.50f, 0.24f),
                            worldOffsetL = new Vector3(0f, 0.075f, -0.225f)
                        }
                    }
                });
            }

            // 7. UTILITY BELTS (4)
            (string line, string model, float yaw)[] uBelts = {
                ("05_MEDICAL", "CL_F_BELT_05_MEDICAL", 180f),
                ("06_CHEMICAL", "CL_F_BELT_06_CHEMICAL", 180f),
                ("07_ENGINEER", "CL_F_BELT_07_ENGINEER", 180f),
                ("08_RESEARCH", "CL_F_BELT_08_RESEARCH", 0f),
            };
            foreach (var ub in uBelts)
            {
                list.Add(new ArmorItemSpec
                {
                    line = ub.line,
                    slotTag = "BELT",
                    displayName = HumanArmorName(ub.line, "BELT"),
                    equipSlot = EquipSlot.Accessory2,
                    tier = GetTier(ub.line),
                    baseDef = 1,
                    weightKg = 0.9f,
                    parts = {
                        new ArmorPartSpec
                        {
                            categoryFolder = "Utility_Belts",
                            modelName = ub.model,
                            kind = PartKind.UtilityBelt,
                            isPaired = false,
                            nodeName = "BELT",
                            boneL = HumanBodyBones.Spine,
                            baseScale = 0.28f,
                            yawOffsetL = ub.yaw,
                            targetSize = new Vector3(0.49f, 0f, 0.37f),
                            worldOffsetL = new Vector3(0f, -0.042f, 0.002f)
                        }
                    }
                });
            }

            // 7b. LEGS BELTS — отдельные аксессуары (пояс не входит в комплект ног)
            (string line, string model)[] legBelts = {
                ("01_STEEL", "CL_F_LEGS_BELT_01_STEEL"),
                ("02_COMPOSITE", "CL_F_LEGS_BELT_02_COMPOSITE"),
                ("03_BRONZE", "CL_F_LEGS_BELT_03_BRONZE"),
                ("04_AGRAV", "CL_F_LEGS_BELT_04_AGRAV"),
                ("11_RANGER", "CL_F_LEGS_BELT_11_RANGER"),
                ("12_CHROME", "CL_F_LEGS_BELT_12_CHROME"),
                ("13_RUNIC", "CL_F_LEGS_BELT_13_RUNIC"),
                ("14_KORU", "CL_F_LEGS_BELT_14_KORU"),
            };
            foreach (var lb in legBelts)
            {
                list.Add(new ArmorItemSpec
                {
                    line = lb.line,
                    slotTag = "BELT",
                    displayName = HumanArmorName(lb.line, "BELT"),
                    equipSlot = EquipSlot.Accessory2,
                    tier = GetTier(lb.line),
                    baseDef = 1,
                    weightKg = 0.9f,
                    parts = {
                        new ArmorPartSpec
                        {
                            categoryFolder = "Legs",
                            modelName = lb.model,
                            kind = PartKind.LegsBelt,
                            isPaired = false,
                            nodeName = "BELT",
                            boneL = HumanBodyBones.Spine,
                            baseScale = 0.28f,
                            targetSize = new Vector3(0.49f, 0f, 0.37f),
                            worldOffsetL = new Vector3(0f, -0.042f, 0.002f)
                        }
                    }
                });
            }

            // 8. LEGS (13)
            (string line, string thighModel, string kneeModel)[] legs = {
                ("01_STEEL", "CL_F_LEGS_THIGH_01_STEEL", null),
                ("02_COMPOSITE", "CL_F_LEGS_THIGH_02_COMPOSITE", null),
                ("03_BRONZE", "CL_F_LEGS_THIGH_03_BRONZE", null),
                ("04_AGRAV", "CL_F_LEGS_THIGH_04_AGRAV", null),
                ("05_MEDICAL", "CL_F_LEGS_THIGH_05_MEDICAL", "CL_F_LEGS_KNEE_05_MEDICAL"),
                ("05_MEDICAL_FIELD", "CL_F_LEGS_THIGH_05_MEDICAL_FIELD", "CL_F_LEGS_KNEE_05_MEDICAL_FIELD"),
                ("07_THOUGHTS_ENGINEER", "CL_F_LEGS_THIGH_07_THOUGHTS_ENGINEER_v2", "CL_F_LEGS_KNEE_07_THOUGHTS_ENGINEER_v2"),
                ("09_SUPERHEAVY", "CL_F_LEGS_THIGH_09_SUPERHEAVY_v3b", "CL_F_LEGS_KNEE_09_SUPERHEAVY_v3b"),
                ("10_TANK", "CL_F_LEGS_THIGH_10_TANK", "CL_F_LEGS_KNEE_10_TANK"),
                ("11_RANGER", "CL_F_LEGS_THIGH_11_RANGER", "CL_F_LEGS_KNEE_11_RANGER_v2"),
                ("12_CHROME", "CL_F_LEGS_THIGH_12_CHROME", "CL_F_LEGS_KNEE_12_CHROME"),
                ("13_RUNIC", "CL_F_LEGS_THIGH_13_RUNIC", "CL_F_LEGS_KNEE_13_RUNIC"),
                ("14_KORU", "CL_F_LEGS_THIGH_14_KORU", "CL_F_LEGS_KNEE_14_KORU"),
            };

            foreach (var lg in legs)
            {
                var spec = new ArmorItemSpec
                {
                    line = lg.line,
                    slotTag = "LEGS",
                    displayName = HumanArmorName(lg.line, "LEGS"),
                    equipSlot = EquipSlot.Legs,
                    tier = GetTier(lg.line),
                    baseDef = 7,
                    weightKg = 5.0f
                };

                if (!string.IsNullOrEmpty(lg.thighModel))
                {
                    GetThighOrientation(lg.thighModel, out float yawL, out float yawR, out bool swap);
                    spec.parts.Add(new ArmorPartSpec
                    {
                        categoryFolder = "Legs",
                        modelName = lg.thighModel,
                        kind = PartKind.LegsThigh,
                        isPaired = true,
                        nodeName = "THIGH",
                        boneL = HumanBodyBones.LeftUpperLeg,
                        boneR = HumanBodyBones.RightUpperLeg,
                        baseScale = 0.46f,
                        yawOffsetL = yawL,
                        yawOffsetR = yawR,
                        swapLR = swap,
                        targetSize = new Vector3(0.28f, 0.42f, 0.31f),
                        worldOffsetL = new Vector3(-0.042f, -0.180f, 0.022f),
                        worldOffsetR = new Vector3(0.042f, -0.180f, 0.022f)
                    });
                }

                if (!string.IsNullOrEmpty(lg.kneeModel))
                {
                    GetKneeOrientation(lg.kneeModel, out float yawL, out float yawR, out bool swap);
                    spec.parts.Add(new ArmorPartSpec
                    {
                        categoryFolder = "Legs",
                        modelName = lg.kneeModel,
                        kind = PartKind.LegsKnee,
                        isPaired = true,
                        nodeName = "KNEE",
                        boneL = HumanBodyBones.LeftLowerLeg,
                        boneR = HumanBodyBones.RightLowerLeg,
                        baseScale = 0.20f,
                        yawOffsetL = yawL,
                        yawOffsetR = yawR,
                        swapLR = swap,
                        targetSize = new Vector3(0.21f, 0.24f, 0.245f),
                        worldOffsetL = new Vector3(-0.004f, -0.022f, 0.018f),
                        worldOffsetR = new Vector3(0.004f, -0.022f, 0.018f)
                    });
                }

                list.Add(spec);
            }

            return list;
        }

        private static void GetThighOrientation(string model, out float yawL, out float yawR, out bool swap)
        {
            switch (model)
            {
                case "CL_F_LEGS_THIGH_11_RANGER":
                    yawL = 0f; yawR = 0f; swap = false;
                    break;
                default:
                    yawL = -15f; yawR = 0f; swap = false;
                    break;
            }
        }

        private static void GetKneeOrientation(string model, out float yawL, out float yawR, out bool swap)
        {
            yawL = 0f;
            yawR = 0f;
            swap = false;
        }

        private static void FixLegacyClothingAndWeapons()
        {
            // 1. Bind legacy ClothingItemData assets (that previously pointed to PF_Item_Crate / PF_Item_Cloth / Human_Hammer)
            // to real armor visual & equipped prefabs so world pickups and equipped visuals look right.
            (string assetPath, string lineTag)[] legacyClothings = {
                ("Assets/_Project/Resources/Items/Clothing/Clothing_WorkerHelmet.asset", "01_STEEL_HEAD"),
                ("Assets/_Project/Resources/Items/Clothing/Clothing_SteelChestplate.asset", "01_STEEL_CHEST"),
                ("Assets/_Project/Resources/Items/Clothing/Clothing_TravelerBoots.asset", "11_RANGER_FEET"),
                ("Assets/_Project/Resources/Items/Clothing/Clothing_MerchantCloak.asset", "11_RANGER_SHOULDERS"),
                ("Assets/_Project/Resources/Items/Clothing/Clothing_SmithApron.asset", "03_BRONZE_CHEST"),
                ("Assets/_Project/Resources/Equipment/Clothing/Clothing_MiningHelmet.asset", "02_COMPOSITE_HEAD"),
                ("Assets/_Project/Resources/Equipment/Clothing/Clothing_SteelToeBoots.asset", "01_STEEL_FEET"),
                ("Assets/_Project/Resources/Equipment/Clothing/Clothing_WorkCoveralls.asset", "07_THOUGHTS_ENGINEER_CHEST"),
            };

            foreach (var (assetPath, lineTag) in legacyClothings)
            {
                var item = AssetDatabase.LoadAssetAtPath<ClothingItemData>(assetPath);
                if (item == null) continue;
                var visPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/PF_ARM_{lineTag}.prefab");
                var eqPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/PF_ARM_{lineTag}_Eq.prefab");
                if (visPrefab != null && eqPrefab != null)
                {
                    item.visualPrefab = visPrefab;
                    item.equippedVisualPrefab = eqPrefab;
                    item.attachBoneOverride = HumanBodyBones.LastBone;
                    item.attachPositionOffset = Vector3.zero;
                    item.attachRotationOffset = Vector3.zero;
                    item.attachScale = Vector3.one;
                    EditorUtility.SetDirty(item);
                }
            }

            // 2. Configure grip offsets & rotations for all WeaponItemData so weapons sit in RightHand by the grip
            // instead of piercing the wrist by the blade center.
            // In RightHand local space: +Y is along fingers, +Z is out of palm, -X is thumb direction (forward/up in Idle).
            string[] weaponGuids = AssetDatabase.FindAssets("t:WeaponItemData");
            foreach (string g in weaponGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(g);
                var wpn = AssetDatabase.LoadAssetAtPath<WeaponItemData>(path);
                if (wpn == null || wpn.visualPrefab == null) continue;

                string vpName = wpn.visualPrefab.name;
                wpn.attachBoneOverride = HumanBodyBones.RightHand;
                wpn.attachScale = Vector3.one;

                if (vpName.Contains("PISTOL", StringComparison.OrdinalIgnoreCase))
                {
                    wpn.attachPositionOffset = new Vector3(-0.04f, 0.08f, 0.03f);
                    wpn.attachRotationOffset = new Vector3(0f, -90f, -90f);
                }
                else if (vpName.Contains("XBOW", StringComparison.OrdinalIgnoreCase))
                {
                    wpn.attachPositionOffset = new Vector3(-0.10f, 0.09f, 0.04f);
                    wpn.attachRotationOffset = new Vector3(0f, -90f, -90f);
                }
                else if (vpName.Contains("BOW", StringComparison.OrdinalIgnoreCase))
                {
                    wpn.attachBoneOverride = HumanBodyBones.LeftHand;
                    wpn.attachPositionOffset = new Vector3(0.0f, 0.08f, 0.03f);
                    wpn.attachRotationOffset = new Vector3(0f, 0f, 90f);
                }
                else if (vpName.Contains("GSWORD", StringComparison.OrdinalIgnoreCase))
                {
                    wpn.attachPositionOffset = new Vector3(-0.42f, 0.08f, 0.03f);
                    wpn.attachRotationOffset = new Vector3(0f, 0f, 90f);
                }
                else if (vpName.Contains("SWORD", StringComparison.OrdinalIgnoreCase) || vpName.Contains("RAPIER", StringComparison.OrdinalIgnoreCase) || vpName.Contains("CANE", StringComparison.OrdinalIgnoreCase))
                {
                    wpn.attachPositionOffset = new Vector3(-0.30f, 0.08f, 0.03f);
                    wpn.attachRotationOffset = new Vector3(0f, 0f, 90f);
                }
                else if (vpName.Contains("AXE", StringComparison.OrdinalIgnoreCase))
                {
                    wpn.attachPositionOffset = new Vector3(-0.24f, 0.08f, 0.03f);
                    wpn.attachRotationOffset = new Vector3(0f, 0f, 90f);
                }
                else if (vpName.Contains("KNIFE", StringComparison.OrdinalIgnoreCase))
                {
                    wpn.attachPositionOffset = new Vector3(-0.09f, 0.08f, 0.03f);
                    wpn.attachRotationOffset = new Vector3(0f, 0f, 90f);
                }
                else
                {
                    // Legacy weapons (Weapon_IronDagger, Weapon_WoodenSword, etc.) — bind to real weapon visual prefabs if pointing to PF_Item_Crate
                    if (vpName == "PF_Item_Crate")
                    {
                        string replacement = path.Contains("Dagger", StringComparison.OrdinalIgnoreCase)
                            ? "Assets/_Project/Prefabs/Items/Weapons/PF_Item_WPN_KNIFE_01_STEEL.prefab"
                            : "Assets/_Project/Prefabs/Items/Weapons/PF_Item_WPN_SWORD_01_STEEL.prefab";
                        var repPf = AssetDatabase.LoadAssetAtPath<GameObject>(replacement);
                        if (repPf != null) wpn.visualPrefab = repPf;
                    }
                    wpn.attachPositionOffset = new Vector3(-0.25f, 0.08f, 0.03f);
                    wpn.attachRotationOffset = new Vector3(0f, 0f, 90f);
                }
                EditorUtility.SetDirty(wpn);
            }
        }

        [MenuItem("Tools/Project C/Armor/0. Fix FBX Scale & Inspect Meshes")]
        public static void FixFbxScaleAndInspect()
        {
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ArmorSourceRoot });
            var fbxPaths = new List<string>();
            foreach (string g in guids)
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                if (p.EndsWith("_Dec.fbx", StringComparison.OrdinalIgnoreCase))
                {
                    fbxPaths.Add(p);
                }
            }
            fbxPaths.Sort(StringComparer.Ordinal);

            int changedCount = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string path in fbxPaths)
                {
                    var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                    if (importer == null) continue;
                    bool dirty = false;
                    if (!importer.useFileScale)
                    {
                        importer.useFileScale = true;
                        dirty = true;
                    }
                    if (Mathf.Abs(importer.globalScale - 100f) > 0.001f)
                    {
                        importer.globalScale = 100f;
                        dirty = true;
                    }
                    if (dirty)
                    {
                        importer.SaveAndReimport();
                        changedCount++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            if (changedCount > 0)
            {
                AssetDatabase.Refresh();
            }

            Directory.CreateDirectory(ReportDir);
            var sb = new StringBuilder();
            sb.AppendLine("# Mesh Inspection Report (93 Decimated Armor Models)");
            sb.AppendLine($"Total FBX found: {fbxPaths.Count}, Reimported with globalScale=100: {changedCount}");
            sb.AppendLine();
            sb.AppendLine("| Model | globalScale | maxDim | Size (X,Y,Z) | Center (X,Y,Z) | Tris | Split | TwoLobeXY | TwoLobeXZ | CrossCenterTris | Components |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");

            foreach (string path in fbxPaths)
            {
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (mesh == null)
                {
                    var allObjs = AssetDatabase.LoadAllAssetsAtPath(path);
                    foreach (var o in allObjs)
                    {
                        if (o is Mesh m) { mesh = m; break; }
                    }
                }
                if (mesh == null)
                {
                    sb.AppendLine($"| {Path.GetFileNameWithoutExtension(path)} | ERR | NO MESH | - | - | - | - | - | - | - | - |");
                    continue;
                }

                Bounds b = mesh.bounds;
                float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                AnalyzeMeshSymmetry(mesh, out int triCount, out float split, out float twoLobeXY, out float twoLobeXZ, out int crossCenterTris, out int compCount);
                string modelName = Path.GetFileNameWithoutExtension(path);
                float gs = importer != null ? importer.globalScale : -1f;
                sb.AppendLine($"| {modelName} | {gs:F0} | {maxDim:F4} | ({b.size.x:F3}, {b.size.y:F3}, {b.size.z:F3}) | ({b.center.x:F3}, {b.center.y:F3}, {b.center.z:F3}) | {triCount} | {split:F3} | {twoLobeXY:F3} | {twoLobeXZ:F3} | {crossCenterTris} | {compCount} |");
            }

            string outPath = Path.Combine(ReportDir, "mesh_inspection.md");
            File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
            Debug.Log($"[ArmorKitBuilder] Fixed {changedCount}/{fbxPaths.Count} FBX globalScale=100. Report written to {outPath}");
        }

        public static void AnalyzeMeshSymmetry(
            Mesh mesh,
            out int triCount,
            out float split,
            out float twoLobeXY,
            out float twoLobeXZ,
            out int crossCenterTris,
            out int connectedComponents)
        {
            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            triCount = tris.Length / 3;
            Bounds b = mesh.bounds;
            float cx = b.center.x;
            float deadzone = b.extents.x * 0.10f;

            int leftCount = 0;
            int rightCount = 0;
            crossCenterTris = 0;

            const int Slices = 20;
            bool[] xyHasLeft = new bool[Slices];
            bool[] xyHasRight = new bool[Slices];
            bool[] xyHasCenter = new bool[Slices];

            bool[] xzHasLeft = new bool[Slices];
            bool[] xzHasRight = new bool[Slices];
            bool[] xzHasCenter = new bool[Slices];

            float minY = b.min.y, sizeY = Mathf.Max(1e-5f, b.size.y);
            float minZ = b.min.z, sizeZ = Mathf.Max(1e-5f, b.size.z);

            for (int t = 0; t < triCount; t++)
            {
                Vector3 v0 = verts[tris[t * 3]];
                Vector3 v1 = verts[tris[t * 3 + 1]];
                Vector3 v2 = verts[tris[t * 3 + 2]];
                Vector3 c = (v0 + v1 + v2) / 3f;

                if (c.x < cx) leftCount++;
                else rightCount++;

                float tMinX = Mathf.Min(v0.x, Mathf.Min(v1.x, v2.x));
                float tMaxX = Mathf.Max(v0.x, Mathf.Max(v1.x, v2.x));
                bool crossesCenter = (tMinX <= cx + deadzone && tMaxX >= cx - deadzone);
                if (tMinX < cx && tMaxX > cx) crossCenterTris++;

                int sy = Mathf.Clamp((int)(((c.y - minY) / sizeY) * Slices), 0, Slices - 1);
                int sz = Mathf.Clamp((int)(((c.z - minZ) / sizeZ) * Slices), 0, Slices - 1);

                if (c.x < cx - deadzone)
                {
                    xyHasLeft[sy] = true;
                    xzHasLeft[sz] = true;
                }
                else if (c.x > cx + deadzone)
                {
                    xyHasRight[sy] = true;
                    xzHasRight[sz] = true;
                }
                else
                {
                    xyHasCenter[sy] = true;
                    xzHasCenter[sz] = true;
                }

                if (crossesCenter)
                {
                    xyHasCenter[sy] = true;
                    xzHasCenter[sz] = true;
                }
            }

            split = triCount > 0 ? (float)Mathf.Min(leftCount, rightCount) / triCount : 0f;

            int xyActive = 0, xyTwoLobe = 0;
            int xzActive = 0, xzTwoLobe = 0;
            for (int i = 0; i < Slices; i++)
            {
                if (xyHasLeft[i] || xyHasRight[i] || xyHasCenter[i])
                {
                    xyActive++;
                    if (xyHasLeft[i] && xyHasRight[i] && !xyHasCenter[i]) xyTwoLobe++;
                }
                if (xzHasLeft[i] || xzHasRight[i] || xzHasCenter[i])
                {
                    xzActive++;
                    if (xzHasLeft[i] && xzHasRight[i] && !xzHasCenter[i]) xzTwoLobe++;
                }
            }

            twoLobeXY = xyActive > 0 ? (float)xyTwoLobe / xyActive : 0f;
            twoLobeXZ = xzActive > 0 ? (float)xzTwoLobe / xzActive : 0f;

            // Count connected components along X (left vs right clusters) using spatial welding
            connectedComponents = CountSpatialLeftRightIslands(verts, tris, cx);
        }

        private static int CountSpatialLeftRightIslands(Vector3[] verts, int[] tris, float cx)
        {
            // Check if any triangle spans across cx
            int triCount = tris.Length / 3;
            bool hasLeft = false, hasRight = false, bridges = false;
            for (int t = 0; t < triCount; t++)
            {
                float x0 = verts[tris[t * 3]].x;
                float x1 = verts[tris[t * 3 + 1]].x;
                float x2 = verts[tris[t * 3 + 2]].x;
                float minX = Mathf.Min(x0, Mathf.Min(x1, x2));
                float maxX = Mathf.Max(x0, Mathf.Max(x1, x2));
                if (maxX < cx) hasLeft = true;
                else if (minX > cx) hasRight = true;
                else bridges = true;
            }
            if (!bridges && hasLeft && hasRight) return 2;
            return 1;
        }

        [MenuItem("Tools/Project C/Armor/0b. Inspect Topology & Skeleton Bones")]
        public static void InspectTopologyAndBones()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Skeleton & Topology Inspection");

            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/NetworkPlayer.prefab");
            if (playerPrefab != null)
            {
                var anim = playerPrefab.GetComponentInChildren<Animator>(true);
                if (anim != null && anim.isHuman)
                {
                    sb.AppendLine("## NetworkPlayer Humanoid Bones");
                    HumanBodyBones[] testBones = {
                        HumanBodyBones.Head, HumanBodyBones.Spine, HumanBodyBones.Hips,
                        HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder,
                        HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm,
                        HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm,
                        HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
                        HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
                        HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
                        HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot
                    };
                    foreach (var hb in testBones)
                    {
                        Transform bt = anim.GetBoneTransform(hb);
                        if (bt != null)
                        {
                            sb.AppendLine($"- {hb} ({bt.name}): worldPos={bt.position:F3}, worldEuler={bt.eulerAngles:F1}, localScale={bt.localScale:F3}, lossyScale={bt.lossyScale:F3}, up={bt.up:F2}, forward={bt.forward:F2}, right={bt.right:F2}");
                        }
                    }
                }
            }

            string sampleFbx = "Assets/Generated_Models_Rebaked_Decimated/02_Armor/Chest/CL_F_CHEST_PLATE_01_STEEL/CL_F_CHEST_PLATE_01_STEEL_Dec.fbx";
            var fbxGo = AssetDatabase.LoadAssetAtPath<GameObject>(sampleFbx);
            if (fbxGo != null)
            {
                sb.AppendLine();
                sb.AppendLine($"## Sample FBX Root GameObject ({fbxGo.name})");
                sb.AppendLine($"- root localRotation={fbxGo.transform.localEulerAngles}, localScale={fbxGo.transform.localScale}");
                foreach (Transform child in fbxGo.transform)
                {
                    sb.AppendLine($"- child '{child.name}' localRotation={child.localEulerAngles}, localScale={child.localScale}");
                }
            }

            sb.AppendLine();
            sb.AppendLine("## Paired Models Topological Islands & Center Gap Analysis");
            sb.AppendLine("| Model | TotalTris | Islands (Major >=5% tris) | LeftIslandTris | RightIslandTris | SplitFormula | GapTwoLobeXY | GapTwoLobeXZ |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|");

            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ArmorSourceRoot });
            var fbxPaths = guids.Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith("_Dec.fbx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();

            foreach (string path in fbxPaths)
            {
                if (!path.Contains("/Shoulders/") && !path.Contains("/Hands/") && !path.Contains("/Feet/") && !path.Contains("/Legs/"))
                    continue;
                if (path.Contains("LEGS_BELT") || path.Contains("ACC_MANTLE"))
                    continue;

                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (mesh == null) continue;

                AnalyzeTopologicalIslands(mesh, out int totalTris, out int majorIslands, out int leftIslandTris, out int rightIslandTris, out float split, out float gapXY, out float gapXZ);
                sb.AppendLine($"| {Path.GetFileNameWithoutExtension(path)} | {totalTris} | {majorIslands} | {leftIslandTris} | {rightIslandTris} | {split:F3} | {gapXY:F3} | {gapXZ:F3} |");
            }

            string outPath = Path.Combine(ReportDir, "topology_and_bones.md");
            File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
            Debug.Log($"[ArmorKitBuilder] Wrote topology & bones report to {outPath}");
        }

        private static void AnalyzeTopologicalIslands(
            Mesh mesh,
            out int totalTris,
            out int majorIslands,
            out int leftIslandTris,
            out int rightIslandTris,
            out float split,
            out float gapXY,
            out float gapXZ)
        {
            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            totalTris = tris.Length / 3;
            Bounds b = mesh.bounds;
            float cx = b.center.x;

            int nVerts = verts.Length;
            int[] parent = new int[nVerts];
            for (int i = 0; i < nVerts; i++) parent[i] = i;
            int Find(int x)
            {
                while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; }
                return x;
            }
            void Union(int a, int bIdx)
            {
                int ra = Find(a), rb = Find(bIdx);
                if (ra != rb) parent[ra] = rb;
            }

            var posMap = new Dictionary<(int, int, int), int>();
            for (int i = 0; i < nVerts; i++)
            {
                Vector3 v = verts[i];
                var key = (Mathf.RoundToInt(v.x * 2000f), Mathf.RoundToInt(v.y * 2000f), Mathf.RoundToInt(v.z * 2000f));
                if (posMap.TryGetValue(key, out int prev)) Union(i, prev);
                else posMap[key] = i;
            }
            for (int t = 0; t < totalTris; t++)
            {
                int i0 = tris[t * 3], i1 = tris[t * 3 + 1], i2 = tris[t * 3 + 2];
                Union(i0, i1);
                Union(i1, i2);
            }

            var compTris = new Dictionary<int, int>();
            var compSumX = new Dictionary<int, float>();
            int leftTris = 0, rightTris = 0;
            for (int t = 0; t < totalTris; t++)
            {
                int i0 = tris[t * 3], i1 = tris[t * 3 + 1], i2 = tris[t * 3 + 2];
                Vector3 c = (verts[i0] + verts[i1] + verts[i2]) / 3f;
                if (c.x < cx) leftTris++; else rightTris++;
                int root = Find(i0);
                compTris[root] = compTris.TryGetValue(root, out int ct) ? ct + 1 : 1;
                compSumX[root] = compSumX.TryGetValue(root, out float sx) ? sx + c.x : c.x;
            }

            split = totalTris > 0 ? (float)Mathf.Min(leftTris, rightTris) / totalTris : 0f;
            majorIslands = 0;
            leftIslandTris = 0;
            rightIslandTris = 0;
            foreach (var kv in compTris)
            {
                if (kv.Value >= totalTris * 0.05f) majorIslands++;
                float avgX = compSumX[kv.Key] / kv.Value;
                if (avgX < cx) leftIslandTris += kv.Value;
                else rightIslandTris += kv.Value;
            }

            const int Slices = 20;
            float band = b.size.x * 0.05f;
            int activeY = 0, twoLobeY = 0;
            int activeZ = 0, twoLobeZ = 0;
            for (int s = 0; s < Slices; s++)
            {
                float y0 = b.min.y + (b.size.y * s) / Slices;
                float y1 = b.min.y + (b.size.y * (s + 1)) / Slices;
                bool lY = false, rY = false, cY = false;

                float z0 = b.min.z + (b.size.z * s) / Slices;
                float z1 = b.min.z + (b.size.z * (s + 1)) / Slices;
                bool lZ = false, rZ = false, cZ = false;

                for (int t = 0; t < totalTris; t++)
                {
                    Vector3 v0 = verts[tris[t * 3]], v1 = verts[tris[t * 3 + 1]], v2 = verts[tris[t * 3 + 2]];
                    Vector3 c = (v0 + v1 + v2) / 3f;
                    float minX = Mathf.Min(v0.x, Mathf.Min(v1.x, v2.x));
                    float maxX = Mathf.Max(v0.x, Mathf.Max(v1.x, v2.x));
                    bool hitsCenter = (minX <= cx + band && maxX >= cx - band);

                    if (c.y >= y0 && c.y <= y1)
                    {
                        if (hitsCenter) cY = true;
                        else if (c.x < cx - band) lY = true;
                        else if (c.x > cx + band) rY = true;
                    }
                    if (c.z >= z0 && c.z <= z1)
                    {
                        if (hitsCenter) cZ = true;
                        else if (c.x < cx - band) lZ = true;
                        else if (c.x > cx + band) rZ = true;
                    }
                }
                if (lY || rY || cY) { activeY++; if (lY && rY && !cY) twoLobeY++; }
                if (lZ || rZ || cZ) { activeZ++; if (lZ && rZ && !cZ) twoLobeZ++; }
            }
            gapXY = activeY > 0 ? (float)twoLobeY / activeY : 0f;
            gapXZ = activeZ > 0 ? (float)twoLobeZ / activeZ : 0f;
        }

        [MenuItem("Tools/Project C/Armor/0c. Render Contact Sheet of Paired Models")]
        public static void RenderPairedContactSheet()
        {
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ArmorSourceRoot });
            var fbxPaths = guids.Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith("_Dec.fbx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (litShader == null) litShader = Shader.Find("Standard");

            const int CellSize = 256;
            const int Cols = 8;
            int rows = Mathf.CeilToInt((float)fbxPaths.Count / Cols);
            var atlas = new Texture2D(Cols * CellSize, rows * CellSize, TextureFormat.RGBA32, false);
            var clearPixels = new Color[atlas.width * atlas.height];
            for (int i = 0; i < clearPixels.Length; i++) clearPixels[i] = new Color(0.18f, 0.20f, 0.22f, 1f);
            atlas.SetPixels(clearPixels);

            var pru = new PreviewRenderUtility();
            pru.cameraFieldOfView = 30f;
            pru.camera.nearClipPlane = 0.05f;
            pru.camera.farClipPlane = 20f;
            pru.camera.clearFlags = CameraClearFlags.SolidColor;
            pru.camera.backgroundColor = new Color(0.18f, 0.20f, 0.22f, 1f);
            if (pru.lights.Length > 0 && pru.lights[0] != null)
            {
                pru.lights[0].intensity = 1.4f;
                pru.lights[0].transform.rotation = Quaternion.Euler(35f, 35f, 0f);
            }
            if (pru.lights.Length > 1 && pru.lights[1] != null)
            {
                pru.lights[1].intensity = 0.9f;
                pru.lights[1].transform.rotation = Quaternion.Euler(340f, 215f, 0f);
            }

            var tempMat = new Material(litShader);
            var sb = new StringBuilder();
            sb.AppendLine("# Contact Sheet Index (Row, Col -> Model)");

            try
            {
                for (int idx = 0; idx < fbxPaths.Count; idx++)
                {
                    string path = fbxPaths[idx];
                    var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (mesh == null) continue;
                    string texPath = path.Replace("_Dec.fbx", "_Dec_BaseColor.png");
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                    tempMat.SetTexture("_BaseMap", tex);
                    tempMat.mainTexture = tex;

                    // Render with FBX root rotation (-90, 0, 0) so Z-up Blender mesh stands Y-up in Unity
                    Quaternion rot = Quaternion.Euler(-90f, 180f, 0f);
                    Bounds b = mesh.bounds;
                    Vector3 center = rot * b.center;
                    float radius = b.extents.magnitude;
                    float dist = Mathf.Max(0.5f, radius / Mathf.Tan(pru.cameraFieldOfView * 0.5f * Mathf.Deg2Rad) * 1.15f);

                    pru.camera.transform.position = center + new Vector3(0f, 0f, -dist);
                    pru.camera.transform.LookAt(center, Vector3.up);

                    var rect = new Rect(0, 0, CellSize, CellSize);
                    pru.BeginStaticPreview(rect);
                    pru.DrawMesh(mesh, Matrix4x4.TRS(Vector3.zero, rot, Vector3.one), tempMat, 0);
                    pru.camera.Render();
                    Texture2D cellTex = pru.EndStaticPreview();

                    int col = idx % Cols;
                    int row = idx / Cols;
                    int yFlip = (rows - 1 - row) * CellSize;
                    atlas.SetPixels(col * CellSize, yFlip, CellSize, CellSize, cellTex.GetPixels());
                    UnityEngine.Object.DestroyImmediate(cellTex);

                    sb.AppendLine($"- [{row}, {col}] (#{idx}): {Path.GetFileNameWithoutExtension(path)}");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tempMat);
                pru.Cleanup();
            }

            atlas.Apply();
            Directory.CreateDirectory(ReportDir);
            string pngPath = Path.Combine(ReportDir, "all_93_contact_sheet.png");
            File.WriteAllBytes(pngPath, atlas.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(atlas);
            File.WriteAllText(Path.Combine(ReportDir, "all_93_contact_sheet.md"), sb.ToString(), Encoding.UTF8);
            Debug.Log($"[ArmorKitBuilder] Rendered 93 models contact sheet to {pngPath}");
        }

        [MenuItem("Tools/Project C/Armor/0d. Render Paired & Problem Models Front+Side")]
        public static void RenderPairedFrontSide()
        {
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ArmorSourceRoot });
            var fbxPaths = guids.Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith("_Dec.fbx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();

            var sb = new StringBuilder();
            sb.AppendLine("# Paired Models Split & TwoLobe Analysis (X axis vs Y axis)");
            sb.AppendLine("| # | Category | Model | Size (X,Y,Z) | SplitX | TwoLobeX | SplitY | TwoLobeY |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|");

            var pairedPaths = new List<string>();
            for (int i = 0; i < fbxPaths.Count; i++)
            {
                string p = fbxPaths[i];
                if (!p.Contains("/Feet/") && !p.Contains("/Hands/") && !p.Contains("/Shoulders/") && !p.Contains("/Legs/"))
                    continue;
                if (p.Contains("LEGS_BELT") || p.Contains("MANTLE"))
                    continue;
                pairedPaths.Add(p);

                Mesh m = LoadMeshFromFbx(p);
                if (m == null) continue;
                ComputeSplitAndTwoLobeAxis(m, axis: 0, out float splitX, out float twoLobeX);
                ComputeSplitAndTwoLobeAxis(m, axis: 1, out float splitY, out float twoLobeY);
                Vector3 s = m.bounds.size;
                string cat = p.Split('/')[3];
                sb.AppendLine($"| {pairedPaths.Count - 1} | {cat} | {Path.GetFileNameWithoutExtension(p)} | ({s.x:F3}, {s.y:F3}, {s.z:F3}) | {splitX:F3} | {twoLobeX:F3} | {splitY:F3} | {twoLobeY:F3} |");
            }

            Directory.CreateDirectory(ReportDir);
            File.WriteAllText(Path.Combine(ReportDir, "orientation_analysis.md"), sb.ToString(), Encoding.UTF8);

            // Also render a contact sheet of the 53 paired models viewed along X (showing Y left-right and Z up-down)
            const int Cols = 8;
            int rows = (pairedPaths.Count + Cols - 1) / Cols;
            const int CellSize = 220;
            var atlas = new Texture2D(Cols * CellSize, rows * CellSize, TextureFormat.RGBA32, false);
            var pru = new PreviewRenderUtility();
            pru.camera.fieldOfView = 30f;
            pru.camera.nearClipPlane = 0.05f;
            pru.camera.farClipPlane = 20f;
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var tempMat = new Material(urpLit);
            try
            {
                for (int idx = 0; idx < pairedPaths.Count; idx++)
                {
                    string path = pairedPaths[idx];
                    Mesh mesh = LoadMeshFromFbx(path);
                    if (mesh == null) continue;
                    string dir = Path.GetDirectoryName(path)?.Replace('\\', '/') ?? "";
                    string texPath = $"{dir}/{Path.GetFileNameWithoutExtension(path)}_BaseColor.png";
                    Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                    tempMat.SetTexture("_BaseMap", tex);
                    tempMat.mainTexture = tex;

                    // Rotate so +Z_mesh is UP (+Y), -X_mesh is TOWARD CAMERA (-Z), +Y_mesh is RIGHT (+X)
                    Quaternion rot = Quaternion.Euler(0f, -90f, 0f) * Quaternion.Euler(-90f, 0f, 0f);
                    Bounds b = mesh.bounds;
                    float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                    float dist = Mathf.Max(0.5f, maxDim * 2.1f);
                    pru.camera.transform.position = new Vector3(0f, 0f, -dist);
                    pru.camera.transform.rotation = Quaternion.identity;
                    Vector3 rotatedCenter = rot * b.center;
                    pru.BeginStaticPreview(new Rect(0, 0, CellSize, CellSize));
                    pru.DrawMesh(mesh, -rotatedCenter, rot, tempMat, 0);
                    pru.camera.Render();
                    Texture2D cellTex = pru.EndStaticPreview();
                    int col = idx % Cols;
                    int row = idx / Cols;
                    int yFlip = (rows - 1 - row) * CellSize;
                    atlas.SetPixels(col * CellSize, yFlip, CellSize, CellSize, cellTex.GetPixels());
                    UnityEngine.Object.DestroyImmediate(cellTex);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tempMat);
                pru.Cleanup();
            }
            atlas.Apply();
            File.WriteAllBytes(Path.Combine(ReportDir, "paired_53_view_along_X.png"), atlas.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(atlas);
            Debug.Log("[ArmorKitBuilder] Wrote orientation_analysis.md and paired_53_view_along_X.png");
        }

        public static void ComputeSplitAndTwoLobeAxis(Mesh mesh, int axis, out float split, out float twoLobe)
        {
            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            Bounds b = mesh.bounds;
            int triCount = tris.Length / 3;
            if (triCount == 0) { split = 0f; twoLobe = 0f; return; }

            float centerA = axis == 0 ? b.center.x : b.center.y;
            float sizeA = axis == 0 ? b.size.x : b.size.y;
            float deadzone = sizeA * 0.06f;

            int otherAxis1 = axis == 0 ? 1 : 0;
            float min1 = otherAxis1 == 0 ? b.min.x : b.min.y;
            float size1 = Mathf.Max(0.0001f, otherAxis1 == 0 ? b.size.x : b.size.y);
            float min2 = b.min.z;
            float size2 = Mathf.Max(0.0001f, b.size.z);

            const int Slices = 20;
            bool[] s1L = new bool[Slices], s1R = new bool[Slices], s1C = new bool[Slices];
            bool[] s2L = new bool[Slices], s2R = new bool[Slices], s2C = new bool[Slices];

            int leftCount = 0, rightCount = 0;
            for (int t = 0; t < triCount; t++)
            {
                Vector3 v0 = verts[tris[t * 3]];
                Vector3 v1 = verts[tris[t * 3 + 1]];
                Vector3 v2 = verts[tris[t * 3 + 2]];
                Vector3 c = (v0 + v1 + v2) / 3f;
                float ca = axis == 0 ? c.x : c.y;
                if (ca < centerA) leftCount++; else rightCount++;

                float c1 = otherAxis1 == 0 ? c.x : c.y;
                float c2 = c.z;
                int idx1 = Mathf.Clamp((int)(((c1 - min1) / size1) * Slices), 0, Slices - 1);
                int idx2 = Mathf.Clamp((int)(((c2 - min2) / size2) * Slices), 0, Slices - 1);

                if (ca < centerA - deadzone) { s1L[idx1] = true; s2L[idx2] = true; }
                else if (ca > centerA + deadzone) { s1R[idx1] = true; s2R[idx2] = true; }
                else { s1C[idx1] = true; s2C[idx2] = true; }
            }

            split = (float)Mathf.Min(leftCount, rightCount) / triCount;
            int act1 = 0, two1 = 0, act2 = 0, two2 = 0;
            for (int s = 0; s < Slices; s++)
            {
                if (s1L[s] || s1R[s] || s1C[s]) { act1++; if (s1L[s] && s1R[s] && !s1C[s]) two1++; }
                if (s2L[s] || s2R[s] || s2C[s]) { act2++; if (s2L[s] && s2R[s] && !s2C[s]) two2++; }
            }
            float lobe1 = act1 > 0 ? (float)two1 / act1 : 0f;
            float lobe2 = act2 > 0 ? (float)two2 / act2 : 0f;
            twoLobe = Mathf.Max(lobe1, lobe2);
        }

        [MenuItem("Tools/Project C/Armor/0e. Audit Player Models & All Equippables")]
        public static void AuditPlayerModelsAndEquipment()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Player Models & Equippable Items Audit");

            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/NetworkPlayer.prefab");
            if (playerPrefab != null)
            {
                var customApplier = playerPrefab.GetComponent<ProjectC.Player.CharacterCustomisationApplier>();
                GameObject maleModel = null;
                GameObject femaleModel = null;
                if (customApplier != null)
                {
                    var so = new SerializedObject(customApplier);
                    maleModel = so.FindProperty("_maleModel")?.objectReferenceValue as GameObject;
                    femaleModel = so.FindProperty("_femaleModel")?.objectReferenceValue as GameObject;
                }

                var defaultVisual = playerPrefab.transform.Find("Visual_Model");
                GameObject defaultBody = (defaultVisual != null && defaultVisual.childCount > 0) ? defaultVisual.GetChild(0).gameObject : null;

                DumpBodyModel(sb, "Default Visual_Model/Child0 in NetworkPlayer.prefab", defaultBody);
                DumpBodyModel(sb, "CharacterCustomisationApplier._maleModel", maleModel);
                DumpBodyModel(sb, "CharacterCustomisationApplier._femaleModel", femaleModel);
            }

            sb.AppendLine();
            sb.AppendLine("## All Equippable ItemData Assets in Project");
            sb.AppendLine("| AssetPath | Type | Name | Slot | EquipSlot | visualPrefab | equippedVisualPrefab | attachBone | attachScale |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|");

            string[] itemGuids = AssetDatabase.FindAssets("t:ItemData");
            foreach (string g in itemGuids.OrderBy(AssetDatabase.GUIDToAssetPath))
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                var item = AssetDatabase.LoadAssetAtPath<ItemData>(p);
                if (item == null) continue;
                EquipSlot cSlot = (item is ClothingItemData cid) ? cid.slot : EquipSlot.None;
                bool isEquippable = item.itemType == ItemType.Equipment || item.equipSlot != EquipSlot.None || cSlot != EquipSlot.None || item is WeaponItemData || item is ModuleItemData;
                if (!isEquippable) continue;

                string vp = item.visualPrefab != null ? item.visualPrefab.name : "null";
                string eqp = item.equippedVisualPrefab != null ? item.equippedVisualPrefab.name : "null";
                sb.AppendLine($"| {p} | {item.GetType().Name} | {item.itemName} | {cSlot} | {item.equipSlot} | {vp} | {eqp} | {item.attachBoneOverride} | {item.attachScale} |");
            }

            Directory.CreateDirectory(ReportDir);
            string outPath = Path.Combine(ReportDir, "player_models_audit.md");
            File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
            Debug.Log($"[ArmorKitBuilder] Wrote player models & equippables audit to {outPath}");
        }

        private static void DumpBodyModel(StringBuilder sb, string label, GameObject modelAssetOrChild)
        {
            sb.AppendLine();
            sb.AppendLine($"## {label}");
            if (modelAssetOrChild == null)
            {
                sb.AppendLine("- NULL");
                return;
            }

            string assetPath = AssetDatabase.GetAssetPath(modelAssetOrChild);
            sb.AppendLine($"- Name: `{modelAssetOrChild.name}`, AssetPath: `{assetPath}`");

            GameObject inst = UnityEngine.Object.Instantiate(modelAssetOrChild);
            inst.transform.position = Vector3.zero;
            inst.transform.rotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            try
            {
                var anim = inst.GetComponent<Animator>() ?? inst.GetComponentInChildren<Animator>(true);
                sb.AppendLine($"- Animator: {(anim != null ? anim.name : "NULL")}, isHuman={(anim != null && anim.isHuman)}, avatar={(anim != null && anim.avatar != null ? anim.avatar.name : "NULL")}");

                var smrs = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                foreach (var smr in smrs)
                {
                    var baked = new Mesh();
                    smr.BakeMesh(baked);
                    Vector3[] v = baked.vertices;
                    Bounds wb = new Bounds();
                    for (int i = 0; i < v.Length; i++)
                    {
                        Vector3 wp = smr.transform.position + smr.transform.rotation * v[i];
                        if (i == 0) wb = new Bounds(wp, Vector3.zero);
                        else wb.Encapsulate(wp);
                    }
                    sb.AppendLine($"- SMR `{smr.name}`: localScale={smr.transform.localScale:F3}, lossyScale={smr.transform.lossyScale:F3}, worldBounds center={wb.center:F3}, size={wb.size:F3}, minY={wb.min.y:F3}, maxY={wb.max.y:F3}");
                    DumpBodySlices(sb, smr, baked);
                    UnityEngine.Object.DestroyImmediate(baked);
                }

                if (anim != null && anim.isHuman)
                {
                    sb.AppendLine("### Humanoid Bones (at Root pos=0, rot=identity, scale=1)");
                    sb.AppendLine("| Bone | TransformName | WorldPos | WorldEuler | LocalScale | LossyScale | Up | Forward | Right |");
                    sb.AppendLine("|---|---|---|---|---|---|---|---|---|");
                    HumanBodyBones[] testBones = {
                        HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest,
                        HumanBodyBones.Neck, HumanBodyBones.Head,
                        HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder,
                        HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm,
                        HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm,
                        HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
                        HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
                        HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
                        HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot,
                        HumanBodyBones.LeftToes, HumanBodyBones.RightToes
                    };
                    foreach (var hb in testBones)
                    {
                        Transform bt = anim.GetBoneTransform(hb);
                        if (bt == null)
                        {
                            sb.AppendLine($"| {hb} | NULL | - | - | - | - | - | - | - |");
                            continue;
                        }
                        sb.AppendLine($"| {hb} | {bt.name} | {bt.position:F3} | {bt.eulerAngles:F1} | {bt.localScale:F3} | {bt.lossyScale:F3} | {bt.up:F2} | {bt.forward:F2} | {bt.right:F2} |");
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(inst);
            }
        }

        private static void DumpBodySlices(StringBuilder sb, SkinnedMeshRenderer smr, Mesh baked)
        {
            Vector3[] verts = baked.vertices;
            var wv = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++)
                wv[i] = smr.transform.position + smr.transform.rotation * verts[i];

            sb.AppendLine("### Body Mesh Slices (World Space at Root=0)");
            sb.AppendLine("| Band (Y m) | Region | TorsoWidthX (|x|<0.24) | FullWidthX | DepthZ (min..max, size) | LeftLegX (x<0) | RightLegX (x>0) |");
            sb.AppendLine("|---|---|---|---|---|---|---|");
            (float y0, float y1, string label)[] bands = {
                (0.00f, 0.12f, "Foot Sole/Ankle"),
                (0.12f, 0.28f, "Boot Shaft / Lower Calf"),
                (0.28f, 0.46f, "Mid Calf / Shin"),
                (0.46f, 0.58f, "Knee"),
                (0.58f, 0.78f, "Lower/Mid Thigh"),
                (0.78f, 0.94f, "Upper Thigh / Hip"),
                (0.94f, 1.06f, "Pelvis / Belt (Hips)"),
                (1.06f, 1.20f, "Waist / Lower Spine"),
                (1.20f, 1.38f, "Chest / Ribcage"),
                (1.38f, 1.50f, "Shoulders / UpperChest"),
                (1.50f, 1.58f, "Neck"),
                (1.58f, 1.82f, "Head")
            };
            foreach (var b in bands)
            {
                float tMinX = float.MaxValue, tMaxX = float.MinValue;
                float fMinX = float.MaxValue, fMaxX = float.MinValue;
                float minZ = float.MaxValue, maxZ = float.MinValue;
                float lMinX = float.MaxValue, lMaxX = float.MinValue;
                float rMinX = float.MaxValue, rMaxX = float.MinValue;
                int count = 0;
                for (int i = 0; i < wv.Length; i++)
                {
                    Vector3 p = wv[i];
                    if (p.y < b.y0 || p.y > b.y1) continue;
                    count++;
                    if (p.x < fMinX) fMinX = p.x;
                    if (p.x > fMaxX) fMaxX = p.x;
                    if (Mathf.Abs(p.x) < 0.24f)
                    {
                        if (p.x < tMinX) tMinX = p.x;
                        if (p.x > tMaxX) tMaxX = p.x;
                        if (p.z < minZ) minZ = p.z;
                        if (p.z > maxZ) maxZ = p.z;
                    }
                    if (p.x < 0f && p.x > -0.25f)
                    {
                        if (p.x < lMinX) lMinX = p.x;
                        if (p.x > lMaxX) lMaxX = p.x;
                    }
                    if (p.x > 0f && p.x < 0.25f)
                    {
                        if (p.x < rMinX) rMinX = p.x;
                        if (p.x > rMaxX) rMaxX = p.x;
                    }
                }
                if (count == 0) continue;
                string torsoW = tMinX <= tMaxX ? $"{tMaxX - tMinX:F3} ({tMinX:F3}..{tMaxX:F3})" : "-";
                string fullW = $"{fMaxX - fMinX:F3} ({fMinX:F3}..{fMaxX:F3})";
                string depthZ = minZ <= maxZ ? $"{maxZ - minZ:F3} ({minZ:F3}..{maxZ:F3})" : "-";
                string legL = lMinX <= lMaxX ? $"{lMaxX - lMinX:F3} ({lMinX:F3}..{lMaxX:F3})" : "-";
                string legR = rMinX <= rMaxX ? $"{rMaxX - rMinX:F3} ({rMinX:F3}..{rMaxX:F3})" : "-";
                sb.AppendLine($"| {b.y0:F2}..{b.y1:F2} | {b.label} | {torsoW} | {fullW} | {depthZ} | {legL} | {legR} |");
            }
        }

        [MenuItem("Tools/Project C/Armor/0f. Inspect Idle Pose & Detailed Armor Mesh Axes")]
        public static void InspectIdlePoseAndArmorAxes()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Idle Pose & Detailed Armor Mesh Axes");

            string maleIdlePath = "Assets/Kevin Iglesias/Human Animations/Animations/Male/Idles/HumanM@Idle01.fbx";
            AnimationClip idleClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(maleIdlePath);
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/NetworkPlayer.prefab");
            if (playerPrefab != null && idleClip != null)
            {
                var customApplier = playerPrefab.GetComponent<ProjectC.Player.CharacterCustomisationApplier>();
                var so = new SerializedObject(customApplier);
                var maleModel = so.FindProperty("_maleModel")?.objectReferenceValue as GameObject;
                var femaleModel = so.FindProperty("_femaleModel")?.objectReferenceValue as GameObject;

                DumpIdlePoseModel(sb, "Male (_maleModel) in HumanM@Idle01", maleModel, idleClip);
                DumpIdlePoseModel(sb, "Female (_femaleModel) in HumanM@Idle01", femaleModel, idleClip);
            }

            // Also inspect principal axes and front/back/top/bottom features of all 93 armor meshes
            sb.AppendLine();
            sb.AppendLine("## All 93 Armor Meshes Feature Profile (in raw FBX local space)");
            sb.AppendLine("| Category | Model | BoundsSize (X,Y,Z) | BoundsCenter | TopZ_CenterXY | BotZ_CenterXY |NegX_SpanYZ | PosX_SpanYZ |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|");

            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ArmorSourceRoot });
            var fbxPaths = guids.Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith("_Dec.fbx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();

            foreach (string path in fbxPaths)
            {
                Mesh m = LoadMeshFromFbx(path);
                if (m == null) continue;
                Vector3[] v = m.vertices;
                Bounds b = m.bounds;
                float zTopCut = b.max.z - b.size.z * 0.2f;
                float zBotCut = b.min.z + b.size.z * 0.2f;
                Vector2 topXY = Vector2.zero, botXY = Vector2.zero;
                int nTop = 0, nBot = 0;
                float negXMaxZ = float.MinValue, negXMinZ = float.MaxValue;
                float posXMaxZ = float.MinValue, posXMinZ = float.MaxValue;
                for (int i = 0; i < v.Length; i++)
                {
                    Vector3 p = v[i];
                    if (p.z >= zTopCut) { topXY += new Vector2(p.x, p.y); nTop++; }
                    if (p.z <= zBotCut) { botXY += new Vector2(p.x, p.y); nBot++; }
                    if (p.x < b.center.x - b.size.x * 0.15f)
                    {
                        if (p.z > negXMaxZ) negXMaxZ = p.z;
                        if (p.z < negXMinZ) negXMinZ = p.z;
                    }
                    if (p.x > b.center.x + b.size.x * 0.15f)
                    {
                        if (p.z > posXMaxZ) posXMaxZ = p.z;
                        if (p.z < posXMinZ) posXMinZ = p.z;
                    }
                }
                if (nTop > 0) topXY /= nTop;
                if (nBot > 0) botXY /= nBot;
                string cat = path.Split('/')[3];
                sb.AppendLine($"| {cat} | {Path.GetFileNameWithoutExtension(path)} | ({b.size.x:F3},{b.size.y:F3},{b.size.z:F3}) | ({b.center.x:F3},{b.center.y:F3},{b.center.z:F3}) | ({topXY.x:F3},{topXY.y:F3}) | ({botXY.x:F3},{botXY.y:F3}) | {negXMinZ:F2}..{negXMaxZ:F2} | {posXMinZ:F2}..{posXMaxZ:F2} |");
            }

            string outPath = Path.Combine(ReportDir, "idle_pose_and_axes.md");
            File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
            Debug.Log($"[ArmorKitBuilder] Wrote idle pose & axes report to {outPath}");
        }

        private static void DumpIdlePoseModel(StringBuilder sb, string label, GameObject modelAsset, AnimationClip clip)
        {
            if (modelAsset == null) return;
            sb.AppendLine();
            sb.AppendLine($"## {label}");
            GameObject inst = UnityEngine.Object.Instantiate(modelAsset);
            inst.transform.position = Vector3.zero;
            inst.transform.rotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            try
            {
                clip.SampleAnimation(inst, 0f);
                var anim = inst.GetComponent<Animator>() ?? inst.GetComponentInChildren<Animator>(true);
                if (anim != null && anim.isHuman)
                {
                    sb.AppendLine("| Bone | WorldPos | WorldEuler | Up | Forward | Right |");
                    sb.AppendLine("|---|---|---|---|---|---|");
                    HumanBodyBones[] testBones = {
                        HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest,
                        HumanBodyBones.Neck, HumanBodyBones.Head,
                        HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder,
                        HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm,
                        HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm,
                        HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
                        HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
                        HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
                        HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot
                    };
                    foreach (var hb in testBones)
                    {
                        Transform bt = anim.GetBoneTransform(hb);
                        if (bt == null) continue;
                        sb.AppendLine($"| {hb} | {bt.position:F3} | {bt.eulerAngles:F1} | {bt.up:F2} | {bt.forward:F2} | {bt.right:F2} |");
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(inst);
            }
        }

        [MenuItem("Tools/Project C/Armor/0g. Render Weapon Models & Male/Female Bodies")]
        public static void RenderWeaponsAndBodies()
        {
            Directory.CreateDirectory(ReportDir);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            // 1. Render weapons contact sheet (1 family sample each: AXE, SWORD, GSWORD, RAPIER, KNIFE, CANE, BOW, XBOW, PISTOL)
            string[] wpnSamples = {
                "Assets/_Project/Prefabs/Items/Weapons/PF_Item_WPN_AXE_01_STEEL.prefab",
                "Assets/_Project/Prefabs/Items/Weapons/PF_Item_WPN_SWORD_01_STEEL.prefab",
                "Assets/_Project/Prefabs/Items/Weapons/PF_Item_WPN_GSWORD_01_STEEL.prefab",
                "Assets/_Project/Prefabs/Items/Weapons/PF_Item_WPN_RAPIER_01_STEEL.prefab",
                "Assets/_Project/Prefabs/Items/Weapons/PF_Item_WPN_KNIFE_01_STEEL.prefab",
                "Assets/_Project/Prefabs/Items/Weapons/PF_Item_WPN_CANE_01_STEEL.prefab",
                "Assets/_Project/Prefabs/Items/Weapons/PF_Item_WPN_BOW_01_STEEL.prefab",
                "Assets/_Project/Prefabs/Items/Weapons/PF_Item_WPN_XBOW_01_STEEL.prefab",
                "Assets/_Project/Prefabs/Items/Weapons/PF_Item_WPN_PISTOL_01_STEEL.prefab"
            };

            var sb = new StringBuilder();
            sb.AppendLine("# Weapons Prefab Inspection");
            sb.AppendLine("| Prefab | MeshBoundsLocal | ChildLocalRot | ChildLocalScale | WorldBounds (min..max, size) |");
            sb.AppendLine("|---|---|---|---|---|");
            foreach (string wp in wpnSamples)
            {
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>(wp);
                if (pf == null) continue;
                var mf = pf.GetComponentInChildren<MeshFilter>(true);
                var mr = pf.GetComponentInChildren<MeshRenderer>(true);
                if (mf == null || mf.sharedMesh == null || mr == null) continue;
                Bounds lb = mf.sharedMesh.bounds;
                Bounds wb = mr.bounds;
                sb.AppendLine($"| {pf.name} | center={lb.center:F3} size={lb.size:F3} | {mf.transform.localEulerAngles:F1} | {mf.transform.localScale:F3} | min={wb.min:F3} max={wb.max:F3} size={wb.size:F3} |");
            }

            // Also compute PCA principal axes of the 6 Hands models
            sb.AppendLine();
            sb.AppendLine("## Hands 6 Models PCA & Geometry Analysis");
            string[] handModels = {
                "CL_F_HANDS_GAUNTLET_09_SUPERHEAVY_v3b",
                "CL_F_HANDS_GAUNTLET_10_TANK",
                "CL_F_HANDS_BRACER_11_RANGER_v2",
                "CL_F_HANDS_BRACER_12_CHROME",
                "CL_F_HANDS_BRACER_13_RUNIC",
                "CL_F_HANDS_BRACER_14_KORU"
            };
            foreach (string hm in handModels)
            {
                string path = $"{ArmorSourceRoot}/Hands/{hm}/{hm}_Dec.fbx";
                Mesh m = LoadMeshFromFbx(path);
                if (m == null) continue;
                ComputeMeshPca(m, out Vector3 mean, out Vector3 axis0, out Vector3 axis1, out Vector3 axis2, out Vector3 extents, out float endPosSpread, out float endNegSpread);
                sb.AppendLine($"- `{hm}`: mean={mean:F3}, mainAxis(largest)={axis0:F3} (span={extents.x * 2f:F3}), midAxis={axis1:F3} (span={extents.y * 2f:F3}), thinAxis={axis2:F3} (span={extents.z * 2f:F3}), +mainEndSpread={endPosSpread:F3}, -mainEndSpread={endNegSpread:F3}");
            }

            File.WriteAllText(Path.Combine(ReportDir, "weapons_and_hands_pca.md"), sb.ToString(), Encoding.UTF8);
            Debug.Log("[ArmorKitBuilder] Wrote weapons_and_hands_pca.md");
        }

        public static void ComputeMeshPca(
            Mesh mesh,
            out Vector3 mean,
            out Vector3 axis0,
            out Vector3 axis1,
            out Vector3 axis2,
            out Vector3 extents,
            out float endPosSpread,
            out float endNegSpread)
        {
            Vector3[] v = mesh.vertices;
            mean = Vector3.zero;
            if (v.Length == 0)
            {
                axis0 = Vector3.forward; axis1 = Vector3.up; axis2 = Vector3.right;
                extents = Vector3.one; endPosSpread = 0f; endNegSpread = 0f;
                return;
            }
            for (int i = 0; i < v.Length; i++) mean += v[i];
            mean /= v.Length;

            float cxx = 0f, cxy = 0f, cxz = 0f, cyy = 0f, cyz = 0f, czz = 0f;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 d = v[i] - mean;
                cxx += d.x * d.x; cxy += d.x * d.y; cxz += d.x * d.z;
                cyy += d.y * d.y; cyz += d.y * d.z; czz += d.z * d.z;
            }
            float invN = 1f / v.Length;
            cxx *= invN; cxy *= invN; cxz *= invN; cyy *= invN; cyz *= invN; czz *= invN;

            // Power iteration for largest eigenvector (axis0)
            Vector3 a0 = new Vector3(1f, 1f, 1f).normalized;
            for (int it = 0; it < 40; it++)
            {
                Vector3 next = new Vector3(
                    cxx * a0.x + cxy * a0.y + cxz * a0.z,
                    cxy * a0.x + cyy * a0.y + cyz * a0.z,
                    cxz * a0.x + cyz * a0.y + czz * a0.z);
                if (next.sqrMagnitude > 1e-12f) a0 = next.normalized;
            }
            axis0 = a0;

            // Deflate covariance matrix to find second eigenvector (axis1)
            float lam0 = a0.x * (cxx * a0.x + cxy * a0.y + cxz * a0.z)
                       + a0.y * (cxy * a0.x + cyy * a0.y + cyz * a0.z)
                       + a0.z * (cxz * a0.x + cyz * a0.y + czz * a0.z);
            float dxx = cxx - lam0 * a0.x * a0.x;
            float dxy = cxy - lam0 * a0.x * a0.y;
            float dxz = cxz - lam0 * a0.x * a0.z;
            float dyy = cyy - lam0 * a0.y * a0.y;
            float dyz = cyz - lam0 * a0.y * a0.z;
            float dzz = czz - lam0 * a0.z * a0.z;

            Vector3 a1 = Mathf.Abs(a0.x) < 0.8f ? Vector3.Cross(a0, Vector3.right).normalized : Vector3.Cross(a0, Vector3.up).normalized;
            for (int it = 0; it < 40; it++)
            {
                Vector3 next = new Vector3(
                    dxx * a1.x + dxy * a1.y + dxz * a1.z,
                    dxy * a1.x + dyy * a1.y + dyz * a1.z,
                    dxz * a1.x + dyz * a1.y + dzz * a1.z);
                next -= Vector3.Dot(next, a0) * a0;
                if (next.sqrMagnitude > 1e-12f) a1 = next.normalized;
            }
            axis1 = a1;
            axis2 = Vector3.Cross(axis0, axis1).normalized;

            float min0 = float.MaxValue, max0 = float.MinValue;
            float min1 = float.MaxValue, max1 = float.MinValue;
            float min2 = float.MaxValue, max2 = float.MinValue;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 d = v[i] - mean;
                float p0 = Vector3.Dot(d, axis0);
                float p1 = Vector3.Dot(d, axis1);
                float p2 = Vector3.Dot(d, axis2);
                if (p0 < min0) min0 = p0; if (p0 > max0) max0 = p0;
                if (p1 < min1) min1 = p1; if (p1 > max1) max1 = p1;
                if (p2 < min2) min2 = p2; if (p2 > max2) max2 = p2;
            }
            extents = new Vector3((max0 - min0) * 0.5f, (max1 - min1) * 0.5f, (max2 - min2) * 0.5f);

            // Measure radial spread near +axis0 end vs -axis0 end (wrist end is narrower than elbow/cuff end)
            float posCut = min0 + (max0 - min0) * 0.75f;
            float negCut = min0 + (max0 - min0) * 0.25f;
            float posSum = 0f, negSum = 0f;
            int posCnt = 0, negCnt = 0;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 d = v[i] - mean;
                float p0 = Vector3.Dot(d, axis0);
                float r = Mathf.Sqrt( Mathf.Pow(Vector3.Dot(d, axis1), 2f) + Mathf.Pow(Vector3.Dot(d, axis2), 2f) );
                if (p0 >= posCut) { posSum += r; posCnt++; }
                if (p0 <= negCut) { negSum += r; negCnt++; }
            }
            endPosSpread = posCnt > 0 ? posSum / posCnt : 0f;
            endNegSpread = negCnt > 0 ? negSum / negCnt : 0f;
        }

        [MenuItem("Tools/Project C/Armor/0h. Analyze Shoulders & Thighs Orientation")]
        public static void AnalyzeShouldersAndThighs()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Shoulders & Thighs Cavity / Normal / Thickness Direction Analysis");
            sb.AppendLine("| Category | Model | Size (X,Y,Z) | AvgNormal | TopHalfCenter (X,Y,Z) | BotHalfCenter (X,Y,Z) | OuterDirGuess |");
            sb.AppendLine("|---|---|---|---|---|---|---|");

            string[] folders = { "Shoulders", "Legs" };
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ArmorSourceRoot });
            var fbxPaths = guids.Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith("_Dec.fbx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();

            foreach (string path in fbxPaths)
            {
                if (!path.Contains("/Shoulders/") && !path.Contains("/Legs/")) continue;
                Mesh m = LoadMeshFromFbx(path);
                if (m == null) continue;
                Vector3[] v = m.vertices;
                Vector3[] n = m.normals;
                Bounds b = m.bounds;
                Vector3 avgN = Vector3.zero;
                if (n != null && n.Length == v.Length)
                {
                    for (int i = 0; i < n.Length; i++) avgN += n[i];
                    avgN /= Mathf.Max(1, n.Length);
                }
                Vector3 topC = Vector3.zero, botC = Vector3.zero;
                int nTop = 0, nBot = 0;
                for (int i = 0; i < v.Length; i++)
                {
                    if (v[i].z >= b.center.z) { topC += v[i]; nTop++; }
                    else { botC += v[i]; nBot++; }
                }
                if (nTop > 0) topC /= nTop;
                if (nBot > 0) botC /= nBot;

                // For arch/cup shapes (like pauldrons/thighs/knees), the side with lower Z (skirt/hang) is the outer side!
                Vector3 skirtDir = (botC - topC);
                skirtDir.z = 0f;
                string cat = path.Split('/')[3];
                sb.AppendLine($"| {cat} | {Path.GetFileNameWithoutExtension(path)} | ({b.size.x:F3},{b.size.y:F3},{b.size.z:F3}) | ({avgN.x:F2},{avgN.y:F2},{avgN.z:F2}) | ({topC.x:F3},{topC.y:F3},{topC.z:F3}) | ({botC.x:F3},{botC.y:F3},{botC.z:F3}) | ({skirtDir.x:F3},{skirtDir.y:F3}) |");
            }

            File.WriteAllText(Path.Combine(ReportDir, "shoulders_thighs_analysis.md"), sb.ToString(), Encoding.UTF8);
            Debug.Log("[ArmorKitBuilder] Wrote shoulders_thighs_analysis.md");
        }
    }
}
