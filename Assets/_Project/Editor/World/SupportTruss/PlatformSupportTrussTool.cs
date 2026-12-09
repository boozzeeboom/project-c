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

        /// <summary>
        /// Каноническая ржавая сталь проекта (та же, что на станциях парома).
        /// Опоры не плодят собственные M_TRUSS_* копии: один материал на все три слота.
        /// </summary>
        public const string SupportMaterialPath = "Assets/_Project/Materials/Steel/archive/M_PC_Steel_Rusted.mat";

        private const string LegacySupportMaterialsFolder = "Assets/_Project/Materials/Supports/";
        private const string LegacySupportMaterialPrefix = "M_TRUSS_Steel_";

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

                if (IsLegacyMaterial(component.StructuralMaterial))
                {
                    component.StructuralMaterial = mats.structural;
                    dirty = true;
                }
                if (IsLegacyMaterial(component.BraceMaterial))
                {
                    component.BraceMaterial = mats.brace;
                    dirty = true;
                }
                if (IsLegacyMaterial(component.FootingMaterial))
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
            Material steel = LoadSupportMaterial();

            return new SupportMaterials
            {
                structural = steel,
                brace = steel,
                footing = steel
            };
        }

        /// <summary>
        /// Подставляет каноническую сталь в слоты опоры, если они пустые или остались
        /// от старого генератора (M_TRUSS_Steel_*). Осознанно назначенные материалы не трогает.
        /// </summary>
        public static void ApplyDefaultMaterials(PlatformSupportTruss target)
        {
            if (target == null) return;

            SupportMaterials mats = EnsureDefaultMaterials();
            if (mats.structural == null) return;

            bool dirty = false;
            if (IsLegacyMaterial(target.StructuralMaterial)) { target.StructuralMaterial = mats.structural; dirty = true; }
            if (IsLegacyMaterial(target.BraceMaterial)) { target.BraceMaterial = mats.brace; dirty = true; }
            if (IsLegacyMaterial(target.FootingMaterial)) { target.FootingMaterial = mats.footing; dirty = true; }
            if (dirty) EditorUtility.SetDirty(target);
        }

        private static Material LoadSupportMaterial()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(SupportMaterialPath);
            if (material == null)
                Debug.LogError($"[Supports] Нет материала опор {SupportMaterialPath}.");
            return material;
        }

        private static bool IsLegacyMaterial(Material material)
        {
            if (material == null) return true;
            if (material.name.StartsWith(LegacySupportMaterialPrefix, System.StringComparison.Ordinal)) return true;
            string path = AssetDatabase.GetAssetPath(material);
            return path != null && path.StartsWith(LegacySupportMaterialsFolder, System.StringComparison.OrdinalIgnoreCase);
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
