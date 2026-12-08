using System.Collections.Generic;
using ProjectC.World.Generation;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools
{
    /// <summary>Инспектор и меню генератора ферменных опор.</summary>
    public static class PlatformSupportTrussTool
    {
        public const string SupportPrefabFolder = "Assets/_Project/Prefabs/City/Supports";
        public const string SupportPrefabPath = SupportPrefabFolder + "/PM_CITY_SUPPORT_TRUSS.prefab";
        public const string SupportMaterialsFolder = "Assets/_Project/Materials/Supports";

        private const string SteelDarkPath = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat";
        private const string SteelPath = "Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat";

        public struct SupportMaterials
        {
            public Material structural;
            public Material brace;
            public Material footing;
        }

        // ============================================================
        // Меню
        // ============================================================

        [MenuItem("Tools/ProjectC/World/Support Truss/1. Создать опоры под выделенной площадкой", false, 921)]
        public static void CreateForSelection()
        {
            GameObject selected = Selection.activeGameObject;
            if (selected == null)
            {
                Debug.LogError("[Supports] Выделите площадку или её корень.");
                return;
            }

            PlatformSupportTruss existing = selected.GetComponentInParent<PlatformSupportTruss>();
            if (existing == null) existing = FindForPlatform(selected.transform);
            if (existing != null)
            {
                if (existing.Platform == null) existing.PlatformOverride = selected.transform;
                Debug.Log(PlatformSupportTrussBuilder.Rebuild(existing));
                return;
            }

            Transform platform = selected.transform;
            GameObject prefab = EnsurePrefab();
            if (prefab == null) return;

            Transform parent = ResolveSceneParent(platform);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            Undo.RegisterCreatedObjectUndo(instance, "Support truss root");

            instance.name = platform.name + "_SUPPORTS";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            var component = instance.GetComponent<PlatformSupportTruss>();
            if (component == null) component = instance.AddComponent<PlatformSupportTruss>();

            string filter = DetectFilter(platform);
            component.PlatformOverride = platform;
            component.FootprintFilter = filter;

            SupportMaterials mats = EnsureDefaultMaterials();
            component.StructuralMaterial = mats.structural;
            component.BraceMaterial = mats.brace;
            component.FootingMaterial = mats.footing;
            component.GeneratedId = "";
            EditorUtility.SetDirty(component);

            Selection.activeGameObject = instance;
            Debug.Log(PlatformSupportTrussBuilder.Rebuild(component));
        }

        [MenuItem("Tools/ProjectC/World/Support Truss/2. Пересобрать опоры у выделенного", false, 922)]
        public static void RebuildSelected()
        {
            List<PlatformSupportTruss> targets = FindTargets();
            if (targets.Count == 0)
            {
                Debug.LogWarning("[Supports] В выделении нет PlatformSupportTruss.");
                return;
            }

            for (int i = 0; i < targets.Count; i++)
                Debug.Log(PlatformSupportTrussBuilder.Rebuild(targets[i]));
        }

        [MenuItem("Tools/ProjectC/World/Support Truss/3. Снести опоры у выделенного", false, 923)]
        public static void RemoveSelected()
        {
            List<PlatformSupportTruss> targets = FindTargets();
            if (targets.Count == 0)
            {
                Debug.LogWarning("[Supports] В выделении нет PlatformSupportTruss.");
                return;
            }

            for (int i = 0; i < targets.Count; i++)
                Debug.Log(PlatformSupportTrussBuilder.Remove(targets[i]));
        }

        [MenuItem("Tools/ProjectC/World/Support Truss/4. Создать/обновить префаб-шаблон и материалы", false, 924)]
        public static void CreateOrUpdatePrefab()
        {
            GameObject prefab = EnsurePrefab();
            if (prefab == null) return;

            Selection.activeObject = prefab;
            Debug.Log($"[Supports] Префаб-шаблон: {SupportPrefabPath}");
        }

        [MenuItem("Tools/ProjectC/World/Support Truss/5. Активировать сгенерированные опоры", false, 925)]
        public static void ActivateSelected()
        {
            List<PlatformSupportTruss> targets = FindTargets();
            if (targets.Count == 0)
            {
                Debug.LogWarning("[Supports] В выделении нет PlatformSupportTruss.");
                return;
            }

            for (int i = 0; i < targets.Count; i++)
                Debug.Log(PlatformSupportTrussBuilder.ActivateGenerated(targets[i]));
        }

        // ============================================================
        // Префаб и материалы
        // ============================================================

        public static GameObject EnsurePrefab()
        {
            SupportMaterials mats = EnsureDefaultMaterials();
            if (mats.structural == null || mats.brace == null || mats.footing == null)
            {
                Debug.LogError("[Supports] Не нашлись исходные материалы стали — префаб не создан.");
                return null;
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SupportPrefabPath);
            if (prefab == null)
            {
                PlatformSupportTrussBuilder.EnsureFolder(SupportPrefabFolder);

                var go = new GameObject("PM_CITY_SUPPORT_TRUSS");
                var component = go.AddComponent<PlatformSupportTruss>();
                component.FootprintFilter = "PLATFORMS";
                component.StructuralMaterial = mats.structural;
                component.BraceMaterial = mats.brace;
                component.FootingMaterial = mats.footing;

                prefab = PrefabUtility.SaveAsPrefabAsset(go, SupportPrefabPath);
                Object.DestroyImmediate(go);

                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(SupportPrefabPath, ImportAssetOptions.ForceSynchronousImport);
                return prefab;
            }

            bool dirty = false;
            GameObject contents = PrefabUtility.LoadPrefabContents(SupportPrefabPath);
            try
            {
                var component = contents.GetComponent<PlatformSupportTruss>();
                if (component == null) component = contents.AddComponent<PlatformSupportTruss>();

                if (component.StructuralMaterial == null)
                {
                    component.StructuralMaterial = mats.structural;
                    dirty = true;
                }
                if (component.BraceMaterial == null)
                {
                    component.BraceMaterial = mats.brace;
                    dirty = true;
                }
                if (component.FootingMaterial == null)
                {
                    component.FootingMaterial = mats.footing;
                    dirty = true;
                }
                if (string.IsNullOrEmpty(component.FootprintFilter))
                {
                    component.FootprintFilter = "PLATFORMS";
                    dirty = true;
                }

                if (dirty)
                {
                    PrefabUtility.SaveAsPrefabAsset(contents, SupportPrefabPath);
                    AssetDatabase.SaveAssets();
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }

            return AssetDatabase.LoadAssetAtPath<GameObject>(SupportPrefabPath);
        }

        public static SupportMaterials EnsureDefaultMaterials()
        {
            PlatformSupportTrussBuilder.EnsureFolder(SupportMaterialsFolder);

            return new SupportMaterials
            {
                structural = LoadOrCreateMaterial(
                    SupportMaterialsFolder + "/M_TRUSS_Steel_Structure.mat", SteelDarkPath,
                    rustAmount: 1.4f, noiseSeed: 17.3f, rustThreshold: 0.52f, smoothness: 0.24f),
                brace = LoadOrCreateMaterial(
                    SupportMaterialsFolder + "/M_TRUSS_Steel_Brace.mat", SteelPath,
                    rustAmount: 1.15f, noiseSeed: 31.9f, rustThreshold: 0.6f, smoothness: 0.3f),
                footing = LoadOrCreateMaterial(
                    SupportMaterialsFolder + "/M_TRUSS_Steel_Footing.mat", SteelDarkPath,
                    rustAmount: 1.85f, noiseSeed: 47.1f, rustThreshold: 0.44f, smoothness: 0.18f)
            };
        }

        private static Material LoadOrCreateMaterial(string path, string sourcePath,
                                                    float rustAmount, float noiseSeed,
                                                    float rustThreshold, float smoothness)
        {
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Material source = AssetDatabase.LoadAssetAtPath<Material>(sourcePath);
            if (source == null)
            {
                Debug.LogError($"[Supports] Нет исходного материала {sourcePath}.");
                return null;
            }

            var material = new Material(source) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            if (material.HasProperty("_Rust_Amount")) material.SetFloat("_Rust_Amount", rustAmount);
            if (material.HasProperty("_Noise_Seed")) material.SetFloat("_Noise_Seed", noiseSeed);
            if (material.HasProperty("_Rust_Threshold")) material.SetFloat("_Rust_Threshold", rustThreshold);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);

            AssetDatabase.CreateAsset(material, path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.SaveAssets();
            return material;
        }

        // ============================================================
        // Выделение
        // ============================================================

        private static List<PlatformSupportTruss> FindTargets()
        {
            var result = new List<PlatformSupportTruss>();
            var seen = new HashSet<PlatformSupportTruss>();
            GameObject[] selected = Selection.gameObjects;
            for (int i = 0; i < selected.Length; i++)
            {
                PlatformSupportTruss found = selected[i].GetComponentInParent<PlatformSupportTruss>();
                if (found == null) found = selected[i].GetComponentInChildren<PlatformSupportTruss>();
                if (found == null) found = FindForPlatform(selected[i].transform);
                if (found != null && seen.Add(found)) result.Add(found);
            }

            return result;
        }

        private static PlatformSupportTruss FindForPlatform(Transform platform)
        {
            if (platform == null) return null;
            var all = Resources.FindObjectsOfTypeAll<PlatformSupportTruss>();
            var scene = platform.gameObject.scene;
            for (int i = 0; i < all.Length; i++)
            {
                PlatformSupportTruss candidate = all[i];
                if (candidate == null || !candidate.gameObject.scene.IsValid()) continue;
                if (candidate.gameObject.scene != scene) continue;

                Transform source = candidate.Platform;
                if (source == null) continue;
                if (source == platform || platform.IsChildOf(source) || source.IsChildOf(platform))
                    return candidate;
            }

            return null;
        }

        private static Transform ResolveSceneParent(Transform platform)
        {
            GameObject outermost = PrefabUtility.GetOutermostPrefabInstanceRoot(platform.gameObject);
            if (outermost != null && outermost.transform.parent != null)
                return outermost.transform.parent;

            return platform.parent != null ? platform.parent : platform;
        }

        private static string DetectFilter(Transform platform)
        {
            if (platform.name.IndexOf("PLATFORMS", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "PLATFORMS";

            Renderer[] renderers = platform.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null &&
                    renderers[i].gameObject.name.IndexOf("PLATFORMS", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return "PLATFORMS";
            }

            return "";
        }
    }

    [CustomEditor(typeof(PlatformSupportTruss))]
    public sealed class PlatformSupportTrussEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var target = (PlatformSupportTruss)this.target;

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Генерация", EditorStyles.boldLabel);

            if (GUILayout.Button("Пересобрать опоры", GUILayout.Height(30f)))
            {
                Debug.Log(PlatformSupportTrussBuilder.Rebuild(target));
            }

            if (target.HasGenerated && target.GeneratedRoot != null && !target.GeneratedRoot.activeSelf)
            {
                if (GUILayout.Button("Активировать сгенерированное", GUILayout.Height(24f)))
                    Debug.Log(PlatformSupportTrussBuilder.ActivateGenerated(target));
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Только план (dry run)"))
                    Debug.Log(PlatformSupportTrussBuilder.Rebuild(target, true));

                if (GUILayout.Button("Снести сгенерированное"))
                    Debug.Log(PlatformSupportTrussBuilder.Remove(target));
            }

            if (target.HasGenerated)
            {
                string folder = $"{PlatformSupportTrussBuilder.GeneratedRoot}/{target.EffectiveId}";
                EditorGUILayout.HelpBox(
                    $"Сгенерировано: опор {target.GeneratedTowers}, вершин {target.GeneratedVertices:N0}.\n" +
                    $"Меши: {folder}\n" +
                    "После пересборки площадки нажмите «Пересобрать опоры».",
                    MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox(
                    "Опоры ещё не собраны. Площадка берётся из поля Platform (иначе — родитель).\n" +
                    "Меши пекутся в ассеты, в рантайме генерации нет.",
                    MessageType.None);
            }
        }
    }
}
