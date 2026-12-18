#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectC.World.NpcPrimum;

namespace ProjectC.EditorTools.Npc
{
    /// <summary>
    /// T-PERF69: бейк раскладок толпы для GTA-стриминга. Один ассет PrimumCrowdLayout на
    /// директора (город, генеративная ферма, ручные фермы) в открытой сцене; директор получает
    /// ссылку bakedLayout, после чего в Play Mode тела живут только в кольцах у камеры.
    ///
    /// Запуск: Tools/Project C/NPC/Crowd Streaming/1) Bake layouts for open scene.
    /// Сцена и ассеты сохраняются; метаданные создаёт Unity (AssetDatabase), не руками.
    /// </summary>
    public static class PrimumCrowdStreamingBaker
    {
        private const string RootFolder = "Assets/_Project/Data/NPC/CrowdLayouts";
        private const string MenuRoot = "Tools/Project C/NPC/Crowd Streaming/";

        [MenuItem(MenuRoot + "1) Bake layouts for open scene", priority = 330)]
        public static void BakeOpenScene()
        {
            string summary = BakeOpenSceneInternal();
            Debug.Log("[PrimumCrowdStreamingBaker] " + summary);
        }

        [MenuItem(MenuRoot + "2) Audit layouts in open scene (no Play Mode)", priority = 331)]
        public static void AuditOpenScene()
        {
            Debug.Log("[PrimumCrowdStreamingBaker] " + AuditOpenSceneInternal());
        }

        /// <summary>T-PERF69: read-only проверка назначенных layouts в активной сцене.</summary>
        public static string AuditOpenSceneInternal()
        {
            Scene scene = SceneManager.GetActiveScene();
            var directors = UnityEngine.Object
                .FindObjectsByType<PrimumNpcCrowdDirector>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(d => d != null && d.gameObject.scene == scene)
                .OrderBy(d => HierarchyPath(d.transform), StringComparer.Ordinal)
                .ToArray();

            int withLayout = 0, missing = 0, mismatch = 0, badDef = 0, badModel = 0, badRoute = 0, pinned = 0;
            int totalEntries = 0;
            for (int i = 0; i < directors.Length; i++)
            {
                var d = directors[i];
                var l = d.BakedLayout;
                if (l == null) { missing++; continue; }
                withLayout++;
                int n = l.entries != null ? l.entries.Length : 0;
                totalEntries += n;
                int models = d.Config != null && d.Config.modelCatalog != null ? d.Config.modelCatalog.Length : 0;
                if (n != d.TargetCount || l.config != d.Config || l.zoneKind != d.Zone) mismatch++;
                if (l.entries == null) continue;
                for (int e = 0; e < n; e++)
                {
                    var entry = l.entries[e];
                    if (entry.definition == null) badDef++;
                    if (entry.modelIndex < 0 || entry.modelIndex >= models) badModel++;
                    if (entry.routeLocal == null || entry.routeLocal.Length < 2) badRoute++;
                    if (entry.pinned) pinned++;
                }
            }
            return $"audit: directors={directors.Length} withLayout={withLayout} missing={missing} " +
                   $"mismatch={mismatch} entries={totalEntries} badDef={badDef} badModel={badModel} " +
                   $"badRoute={badRoute} pinned={pinned} scene={scene.path}";
        }

        /// <summary>Возвращает краткую сводку (удобно вызывать из Unity MCP execute_code).</summary>
        public static string BakeOpenSceneInternal()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
                throw new InvalidOperationException("Нет загруженной активной сцены для бейка толпы.");

            string sceneFolder = RootFolder + "/" + SanitizeFileName(scene.name);
            EnsureFolder(RootFolder);
            EnsureFolder(sceneFolder);

            var directors = UnityEngine.Object
                .FindObjectsByType<PrimumNpcCrowdDirector>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(d => d != null && d.gameObject.scene == scene)
                .OrderBy(d => HierarchyPath(d.transform), StringComparer.Ordinal)
                .ToArray();

            if (directors.Length == 0)
                throw new InvalidOperationException($"В сцене '{scene.path}' нет PrimumNpcCrowdDirector.");

            int totalEntries = 0;
            int failed = 0;
            int pinned = 0;
            var sb = new StringBuilder();
            var usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < directors.Length; i++)
            {
                PrimumNpcCrowdDirector director = directors[i];
                PrimumCrowdLayout layout = director.BakeStreamingLayout();
                string assetPath = $"{sceneFolder}/{SanitizeFileName(director.name)}_{i:D3}.asset";
                if (!usedPaths.Add(assetPath))
                    assetPath = $"{sceneFolder}/{SanitizeFileName(director.name)}_{i:D3}_b.asset";

                var existing = AssetDatabase.LoadAssetAtPath<PrimumCrowdLayout>(assetPath);
                if (existing != null)
                {
                    EditorUtility.CopySerialized(layout, existing);
                    UnityEngine.Object.DestroyImmediate(layout);
                    layout = existing;
                    EditorUtility.SetDirty(layout);
                }
                else
                {
                    AssetDatabase.CreateAsset(layout, assetPath);
                }

                var so = new SerializedObject(director);
                var baked = so.FindProperty("bakedLayout");
                if (baked == null)
                {
                    failed++;
                    Debug.LogError("[PrimumCrowdStreamingBaker] Нет поля bakedLayout у " + HierarchyPath(director.transform));
                    continue;
                }
                baked.objectReferenceValue = layout;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(director);

                int count = layout.entries != null ? layout.entries.Length : 0;
                totalEntries += count;
                for (int e = 0; e < count; e++)
                    if (layout.entries[e].pinned) pinned++;
                if (count != director.TargetCount) failed++;

                sb.AppendLine($"  [{i:D2}] {HierarchyPath(director.transform)} zone={director.Zone} " +
                              $"target={director.TargetCount} entries={count} asset={assetPath}");
            }

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            sb.Append($"baked={directors.Length} totalEntries={totalEntries} pinned={pinned} failed={failed} scene={scene.path}");
            return sb.ToString();
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = System.IO.Path.GetDirectoryName(folder).Replace('\\', '/');
            string name = System.IO.Path.GetFileName(folder);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        private static string SanitizeFileName(string value)
        {
            if (string.IsNullOrEmpty(value)) return "unnamed";
            var chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                if (!char.IsLetterOrDigit(c) && c != '_' && c != '-') chars[i] = '_';
            }
            return new string(chars);
        }

        private static string HierarchyPath(Transform t)
        {
            var parts = new List<string>();
            for (var cur = t; cur != null; cur = cur.parent) parts.Add(cur.name);
            parts.Reverse();
            return string.Join("/", parts);
        }
    }
}
#endif
