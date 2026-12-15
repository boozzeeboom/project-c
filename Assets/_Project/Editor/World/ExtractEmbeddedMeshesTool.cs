// Project C: T-PERF60 — вынос зашитых в сцену мешей в ассеты + дедуп.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectC.EditorTools.World
{
    /// <summary>
    /// T-PERF60: WorldScene_0_0 раздулась до ~716 МБ YAML из-за 237 мешей, зашитых
    /// прямо в сцену (606 МБ, класс Mesh, в основном «Steel» по 200k–1M вершин).
    /// Следствия: открытие сцены ~95 с, восстановление бэкап-сцены при выходе из
    /// Play Mode ~61 с (Logs/Editor.log 15.12), редактор держит ~15 ГБ.
    /// Инструмент выносит embedded-меши загруженных сцен в .asset рядом с именем
    /// сцены, дедуплицирует по полному хэшу геометрии (позиции+нормали+UV+индексы)
    /// и переставляет ссылки MeshFilter/MeshCollider/SkinnedMeshRenderer.
    /// Preview — read-only. Apply сначала копирует .unity в .bak-T-PERF60-&lt;дата&gt;.unity.
    /// Риск: кастомные MonoBehaviour-поля со ссылками на эти меши инструмент не знает —
    /// поэтому бэкап обязателен, а Apply запускает человек после Preview.
    /// </summary>
    public static class ExtractEmbeddedMeshesTool
    {
        private const string OutputRoot = "Assets/_Project/Generated/SceneMeshes";
        // T-PERF60: мелкие embedded-примитивы префабов (десятки вершин) не трогаем —
        // сцену раздувают только крупные меши; порог отсекает тысячи мелких ассетов в Apply.
        private const int MinVertexCount = 10000;

        [MenuItem("ProjectC/World/Scene Health/Extract Embedded Meshes (Preview)")]
        private static void MenuPreview()
        {
            string summary = PreviewCore();
            EditorUtility.DisplayDialog("T-PERF60 Preview", summary, "OK");
        }

        [MenuItem("ProjectC/World/Scene Health/Extract Embedded Meshes (Apply)")]
        private static void MenuApply()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("T-PERF60", "Apply работает только в Edit Mode.", "OK");
                return;
            }

            string summary = PreviewCore();
            if (!EditorUtility.DisplayDialog("T-PERF60 Apply",
                    "Будет создан бэкап .unity, меши вынесены в ассеты, ссылки переставлены, сцена сохранена.\n\n" +
                    summary + "\n\nПродолжить?", "Apply", "Cancel"))
                return;

            ApplyCore();
        }

        // ------------------------------------------------------------------ Preview

        /// <summary>Read-only скан: сцены и ассеты не трогает. Возвращает сводку для диалога/лога.</summary>
        public static string PreviewCore()
        {
            var meshes = CollectEmbeddedMeshes(out var sceneOf);
            var sb = new StringBuilder();
            if (meshes.Count == 0)
            {
                sb.AppendLine("Embedded-мешей в загруженных сценах не найдено.");
                Debug.Log("[T-PERF60] " + sb);
                return sb.ToString();
            }

            var groups = GroupByHash(meshes, out long totalVerts);
            int duplicates = 0;
            foreach (var kv in groups) if (kv.Value.Count > 1) duplicates += kv.Value.Count - 1;

            var referrers = CountReferrers(new HashSet<Mesh>(meshes));
            sb.AppendLine($"Сцен: {CountScenes(sceneOf)}; embedded-мешей (≥{MinVertexCount} вершин): {meshes.Count}; вершин всего: {totalVerts:N0}.");
            sb.AppendLine($"Уникальных по хэшу геометрии: {groups.Count}; дублей: {duplicates}.");
            foreach (var kv in referrers)
                sb.AppendLine($"Ссылок {kv.Key}: {kv.Value}");

            var biggest = new List<KeyValuePair<string, List<Mesh>>>(groups);
            biggest.Sort((a, b) => ((long)b.Value[0].vertexCount * b.Value.Count).CompareTo((long)a.Value[0].vertexCount * a.Value.Count));
            sb.AppendLine("Крупнейшие группы (имя, вершин × копий):");
            int shown = 0;
            foreach (var kv in biggest)
            {
                if (shown++ >= 10) break;
                sb.AppendLine($"  {kv.Value[0].name}: {kv.Value[0].vertexCount:N0} × {kv.Value.Count}");
            }

            Debug.Log("[T-PERF60 Preview]\n" + sb);
            return sb.ToString();
        }

        // ------------------------------------------------------------------ Apply

        public static void ApplyCore()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Apply только в Edit Mode.");

            var meshes = CollectEmbeddedMeshes(out var sceneOf);
            if (meshes.Count == 0)
            {
                Debug.Log("[T-PERF60] Embedded-мешей нет — делать нечего.");
                return;
            }

            var groups = GroupByHash(meshes, out _);
            var scenes = new List<Scene>();
            var sizeBefore = new Dictionary<string, long>();
            foreach (var m in meshes)
            {
                var scene = sceneOf[m];
                if (scenes.Contains(scene)) continue;
                scenes.Add(scene);

                // Бэкап сцены ДО любых правок (T-PERF60: откат = вернуть этот файл).
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string backup = scene.path.Replace(".unity", "") + ".bak-T-PERF60-" + stamp + ".unity";
                File.Copy(scene.path, backup, overwrite: false);
                sizeBefore[scene.path] = new FileInfo(scene.path).Length;
                Debug.Log($"[T-PERF60] Бэкап сцены: {backup}");
            }

            // 1) Один ассет на уникальную геометрию; все копии указывают на него.
            var replacement = new Dictionary<Mesh, Mesh>();
            foreach (var kv in groups)
            {
                var representative = kv.Value[0];
                var assetMesh = EnsureMeshAsset(representative, kv.Key, sceneOf[representative].name);
                foreach (var old in kv.Value) replacement[old] = assetMesh;
            }
            AssetDatabase.SaveAssets();

            // 2) Перестановка ссылок известных компонентов в каждой сцене.
            int replaced = 0;
            replaced += ReplaceRefs<MeshFilter>(scenes, replacement, "m_Mesh");
            replaced += ReplaceRefs<MeshCollider>(scenes, replacement, "m_Mesh");
            replaced += ReplaceRefs<SkinnedMeshRenderer>(scenes, replacement, "m_Mesh");
            Debug.Log($"[T-PERF60] Переставлено ссылок: {replaced}");

            // 3) Старые embedded-объекты уходят из сцены; сцены сохраняются.
            foreach (var m in meshes) UnityEngine.Object.DestroyImmediate(m);

            foreach (var scene in scenes)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                long after = new FileInfo(scene.path).Length;
                Debug.Log($"[T-PERF60] {scene.path}: {sizeBefore[scene.path] / 1048576} МБ -> {after / 1048576} МБ");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[T-PERF60] Apply завершён. Проверьте сцену в Hierarchy и выйдите/зайдите в Play Mode.");
        }

        // ------------------------------------------------------------------ внутреннее

        // Mesh.scene не существует: сцену меша определяет компонент-ссылка в загруженной сцене.
        private static List<Mesh> CollectEmbeddedMeshes(out Dictionary<Mesh, Scene> sceneOf)
        {
            var map = new Dictionary<Mesh, Scene>();
            var result = new List<Mesh>();

            void Consider(Mesh mesh, Scene scene)
            {
                if (mesh == null || !scene.IsValid() || !scene.isLoaded) return;
                if (mesh.vertexCount < MinVertexCount) return;
                if (!string.IsNullOrEmpty(AssetDatabase.GetAssetPath(mesh))) return;
                if (map.ContainsKey(mesh)) return;
                map[mesh] = scene;
                result.Add(mesh);
            }

            foreach (var f in Resources.FindObjectsOfTypeAll<MeshFilter>())
                if (f != null) Consider(f.sharedMesh, f.gameObject.scene);
            foreach (var c in Resources.FindObjectsOfTypeAll<MeshCollider>())
                if (c != null) Consider(c.sharedMesh, c.gameObject.scene);
            foreach (var r in Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>())
                if (r != null) Consider(r.sharedMesh, r.gameObject.scene);

            sceneOf = map;
            return result;
        }

        private static int CountScenes(Dictionary<Mesh, Scene> sceneOf)
        {
            var seen = new HashSet<string>();
            foreach (var scene in sceneOf.Values) seen.Add(scene.name);
            return seen.Count;
        }

        private static Dictionary<string, List<Mesh>> GroupByHash(List<Mesh> meshes, out long totalVerts)
        {
            totalVerts = 0;
            var groups = new Dictionary<string, List<Mesh>>();
            foreach (var m in meshes)
            {
                totalVerts += m.vertexCount;
                string hash = HashMesh(m);
                if (!groups.TryGetValue(hash, out var list)) { list = new List<Mesh>(); groups[hash] = list; }
                list.Add(m);
            }
            return groups;
        }

        private static Dictionary<string, int> CountReferrers(HashSet<Mesh> embedded)
        {
            var counts = new Dictionary<string, int>();
            CountRefs<MeshFilter>(embedded, counts, f => f.sharedMesh);
            CountRefs<MeshCollider>(embedded, counts, c => c.sharedMesh);
            CountRefs<SkinnedMeshRenderer>(embedded, counts, r => r.sharedMesh);
            return counts;
        }

        private static void CountRefs<T>(HashSet<Mesh> embedded, Dictionary<string, int> counts, Func<T, Mesh> get)
            where T : Component
        {
            int n = 0;
            var all = Resources.FindObjectsOfTypeAll<T>();
            for (int i = 0; i < all.Length; i++)
            {
                var mesh = get(all[i]);
                if (mesh != null && embedded.Contains(mesh)) n++;
            }
            if (n > 0) counts[typeof(T).Name] = n;
        }

        private static int ReplaceRefs<T>(List<Scene> scenes, Dictionary<Mesh, Mesh> replacement, string propertyName)
            where T : Component
        {
            int replaced = 0;
            var all = Resources.FindObjectsOfTypeAll<T>();
            for (int i = 0; i < all.Length; i++)
            {
                var component = all[i];
                if (component == null || !scenes.Contains(component.gameObject.scene)) continue;

                Mesh current = null;
                if (component is MeshFilter f) current = f.sharedMesh;
                else if (component is MeshCollider c) current = c.sharedMesh;
                else if (component is SkinnedMeshRenderer r) current = r.sharedMesh;
                if (current == null || !replacement.TryGetValue(current, out var assetMesh)) continue;

                var so = new SerializedObject(component);
                var prop = so.FindProperty(propertyName);
                if (prop == null) { so.Dispose(); continue; }
                prop.objectReferenceValue = assetMesh;
                so.ApplyModifiedPropertiesWithoutUndo();
                so.Dispose();
                replaced++;
            }
            return replaced;
        }

        private static Mesh EnsureMeshAsset(Mesh representative, string hash, string sceneName)
        {
            string folder = OutputRoot + "/" + Sanitize(sceneName);
            EnsureFolder(folder);

            string baseName = Sanitize(representative.name) + "_" + hash.Substring(0, 12);
            string path = folder + "/" + baseName + ".asset";

            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null && existing.vertexCount == representative.vertexCount)
                return existing;

            var clone = UnityEngine.Object.Instantiate(representative);
            clone.name = baseName;
            AssetDatabase.CreateAsset(clone, path);
            return clone;
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            var parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        private static string Sanitize(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Mesh";
            var chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (chars[i] < 32 || "\"#%*:<>?/|\\".IndexOf(chars[i]) >= 0) chars[i] = '_';
            return new string(chars).Trim();
        }

        // FNV-1a по полной геометрии: коллизия = одинаковые позиции/нормали/UV/индексы.
        private static string HashMesh(Mesh mesh)
        {
            ulong h = 14695981039346656037UL;
            const ulong prime = 1099511628211UL;

            void Mix(ulong v) { h ^= v; h *= prime; h ^= v >> 32; h *= prime; }
            void MixFloat(float f) => Mix((uint)BitConverter.ToInt32(BitConverter.GetBytes(f), 0));

            Mix((ulong)mesh.vertexCount);
            Mix((ulong)mesh.subMeshCount);
            MixFloat(mesh.bounds.center.x); MixFloat(mesh.bounds.center.y); MixFloat(mesh.bounds.center.z);
            MixFloat(mesh.bounds.extents.x); MixFloat(mesh.bounds.extents.y); MixFloat(mesh.bounds.extents.z);

            var positions = new List<Vector3>();
            mesh.GetVertices(positions);
            foreach (var p in positions) { MixFloat(p.x); MixFloat(p.y); MixFloat(p.z); }

            if (mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal))
            {
                var normals = new List<Vector3>();
                mesh.GetNormals(normals);
                foreach (var p in normals) { MixFloat(p.x); MixFloat(p.y); MixFloat(p.z); }
            }

            if (mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0))
            {
                var uv = new List<Vector2>();
                mesh.GetUVs(0, uv);
                foreach (var p in uv) { MixFloat(p.x); MixFloat(p.y); }
            }

            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var indices = mesh.GetIndices(s);
                Mix((ulong)indices.Length);
                foreach (int idx in indices) Mix((ulong)idx);
            }

            return h.ToString("x16");
        }
    }
}
