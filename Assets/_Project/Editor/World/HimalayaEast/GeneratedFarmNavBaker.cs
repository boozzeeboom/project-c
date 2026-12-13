// GeneratedFarmNavBaker.cs (T-HIMALAYA01 этап 3) — бейк навмеша КАЖДОГО префаба фермы:
// NavMeshSurface-фрейм GeneratedFarmNavFrame_<код> в корне префаба FARM_GEN_* (identity,
// локальные координаты фермы) + NavMeshData-ассет рядом с префабами. Источники собираются
// вручную из коллайдеров prefab-contents (паттерн NpcDeckNavRebaker: CollectSources в
// contents даёт 0): не-триггерные коллайдеры слоёв Default|PRIMUM, кроме поддерева Dockings
// (левитирующие пады кораблей — не ходибельная зона). Меню: ProjectC/World/Himalaya East/11.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

namespace ProjectC.EditorTools.HimalayaEast
{
    public static class GeneratedFarmNavBaker
    {
        private const string NavMeshFolder = "Assets/_Project/Prefabs/City/Farms/Generated/NavMeshes";
        private const string ContainerName = "HimalayaEast_Generated";

        [MenuItem("ProjectC/World/Himalaya East/11. Bake Farm NavMeshes (into prefabs)", false, 11)]
        public static void BakeMenu()
        {
            Debug.Log(BakeFarmNavMeshes(null));
        }

        /// <summary>Запечь навмеш в префабы ферм (null = все 59 по раскладке). Идемпотентно:
        /// существующий фрейм/ассет заменяются. После перегенерации префабов FarmGenerator-ом
        /// шаг нужно повторять (генератор фрейм не ставит).</summary>
        public static string BakeFarmNavMeshes(IEnumerable<string> codes)
        {
            var worldRoot = GameObject.Find("WorldRoot_0_0");
            if (worldRoot == null) return "[FarmNavBaker] ERROR: WorldRoot_0_0 не найден";
            var container = worldRoot.transform.Find(ContainerName);
            if (container == null) return "[FarmNavBaker] ERROR: контейнер ферм не найден";
            var only = codes != null ? new HashSet<string>(codes) : null;

            var sb = new StringBuilder();
            int ok = 0, fail = 0;
            foreach (var site in HimalayaEastBuilder.BuildLayout().Sites)
            {
                if (only != null && !only.Contains(site.Code)) continue;
                var farm = container.Find("Farm_" + site.Code.Replace("-", "_"));
                if (farm == null) { sb.AppendLine($"  {site.Code}: инстанс НЕ НАЙДЕН"); fail++; continue; }
                string prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(farm.gameObject);
                if (string.IsNullOrEmpty(prefabPath)) { sb.AppendLine($"  {site.Code}: не инстанс префаба"); fail++; continue; }
                string line = BakeOne(site.Code, prefabPath, out bool success);
                sb.AppendLine(line);
                if (success) ok++; else fail++;
            }
            AssetDatabase.SaveAssets();
            sb.Insert(0, $"[FarmNavBaker] готово: ok={ok} fail={fail}\n");
            return sb.ToString();
        }

        private static string BakeOne(string code, string prefabPath, out bool success)
        {
            success = false;
            string codeU = code.Replace("-", "_");
            string frameName = "GeneratedFarmNavFrame_" + codeU;
            GameObject contents = null;
            try
            {
                contents = PrefabUtility.LoadPrefabContents(prefabPath);
                if (contents == null) return $"  {code}: LoadPrefabContents null";
                var rootT = contents.transform;
                bool rootIdentity = rootT.localPosition == Vector3.zero
                    && rootT.localRotation == Quaternion.identity
                    && rootT.localScale == Vector3.one;

                var existingFrame = rootT.Find(frameName);
                if (existingFrame != null) UnityEngine.Object.DestroyImmediate(existingFrame.gameObject);

                // Источники: коллайдеры в локальном пространстве корня префаба.
                int primumLayer = LayerMask.NameToLayer("PRIMUM");
                int layerMask = (1 << 0) | (primumLayer >= 0 ? (1 << primumLayer) : 0);
                var sources = new List<NavMeshBuildSource>();
                var bounds = new Bounds();
                bool hasBounds = false;
                int skippedTrigger = 0, skippedLayer = 0, skippedDock = 0, skippedShape = 0;
                var colliders = contents.GetComponentsInChildren<Collider>(false);
                var toLocal = rootT.worldToLocalMatrix;
                var parentT = contents.transform.parent; // null в contents
                for (int i = 0; i < colliders.Length; i++)
                {
                    var col = colliders[i];
                    if (col == null) continue;
                    if (col.isTrigger) { skippedTrigger++; continue; }
                    if ((layerMask & (1 << col.gameObject.layer)) == 0) { skippedLayer++; continue; }
                    if (IsUnderDockings(col.transform, rootT)) { skippedDock++; continue; }
                    var tr = col.transform;
                    if (col is BoxCollider box)
                    {
                        var absScale = new Vector3(Mathf.Abs(tr.lossyScale.x), Mathf.Abs(tr.lossyScale.y), Mathf.Abs(tr.lossyScale.z));
                        var centerLocal = toLocal.MultiplyPoint3x4(tr.TransformPoint(box.center));
                        var rotLocal = Quaternion.Inverse(rootT.rotation) * tr.rotation;
                        var sizeLocal = Vector3.Scale(box.size, absScale);
                        sources.Add(new NavMeshBuildSource
                        {
                            shape = NavMeshBuildSourceShape.Box,
                            size = sizeLocal,
                            transform = Matrix4x4.TRS(centerLocal, rotLocal, Vector3.one),
                            area = 0,
                            component = box,
                        });
                        EncapsulateBox(ref bounds, ref hasBounds, centerLocal, rotLocal, sizeLocal);
                    }
                    else if (col is MeshCollider meshCol && meshCol.sharedMesh != null)
                    {
                        var m = toLocal * tr.localToWorldMatrix;
                        sources.Add(new NavMeshBuildSource
                        {
                            shape = NavMeshBuildSourceShape.Mesh,
                            sourceObject = meshCol.sharedMesh,
                            transform = m,
                            area = 0,
                            component = meshCol,
                        });
                        EncapsulateTransformed(ref bounds, ref hasBounds, meshCol.sharedMesh.bounds, m);
                    }
                    else { skippedShape++; }
                }
                if (sources.Count == 0 || !hasBounds)
                    return $"  {code}: нет источников навмеша (skip trig={skippedTrigger} layer={skippedLayer} dock={skippedDock} shape={skippedShape})";

                // Фрейм в корне префаба (identity): данные — в локальных координатах фермы.
                var frame = new GameObject(frameName);
                frame.transform.SetParent(rootT, false);
                frame.transform.localPosition = Vector3.zero;
                frame.transform.localRotation = Quaternion.identity;
                frame.transform.localScale = Vector3.one;
                var surface = frame.AddComponent<NavMeshSurface>();

                var settings = surface.GetBuildSettings();
                var bakeBounds = bounds;
                bakeBounds.Expand(new Vector3(6f, 10f, 6f));
                var baked = NavMeshBuilder.BuildNavMeshData(settings, sources, bakeBounds, Vector3.zero, Quaternion.identity);
                if (baked == null) return $"  {code}: BuildNavMeshData вернул null (источников {sources.Count})";

                string assetPath = NavMeshFolder + "/NavMesh-" + Path.GetFileNameWithoutExtension(prefabPath) + ".asset";
                EnsureFolder(NavMeshFolder);
                if (AssetDatabase.LoadAssetAtPath<NavMeshData>(assetPath) != null)
                    AssetDatabase.DeleteAsset(assetPath);
                baked.name = Path.GetFileNameWithoutExtension(assetPath);
                AssetDatabase.CreateAsset(baked, assetPath);
                var asset = AssetDatabase.LoadAssetAtPath<NavMeshData>(assetPath);
                if (asset == null) return $"  {code}: не удалось создать ассет {assetPath}";

                var volSize = bounds.size + new Vector3(20f, 30f, 20f);
                surface.enabled = true;
                surface.collectObjects = CollectObjects.Volume;
                surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
                surface.layerMask = layerMask;
                surface.agentTypeID = 0;
                surface.center = bounds.center;
                surface.size = new Vector3(Mathf.Max(volSize.x, 10f), Mathf.Max(volSize.y, 20f), Mathf.Max(volSize.z, 10f));
                surface.navMeshData = asset;
                EditorUtility.SetDirty(surface);

                PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
                success = true;
                return $"  {code}: источников={sources.Count} (skip trig={skippedTrigger} layer={skippedLayer} dock={skippedDock} shape={skippedShape})" +
                       $" bounds={bounds.size.ToString("F0")} rootIdentity={rootIdentity} data={assetPath}";
            }
            catch (Exception ex)
            {
                return $"  {code}: ИСКЛЮЧЕНИЕ {ex.GetType().Name}: {ex.Message}";
            }
            finally
            {
                if (contents != null) PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static bool IsUnderDockings(Transform t, Transform root)
        {
            for (Transform p = t; p != null && p != root; p = p.parent)
                if (p.name == "Dockings") return true;
            return false;
        }

        private static void EncapsulateBox(ref Bounds bounds, ref bool has, Vector3 center, Quaternion rot, Vector3 size)
        {
            for (int i = 0; i < 8; i++)
            {
                var corner = center + rot * new Vector3(
                    (i & 1) == 0 ? -size.x * 0.5f : size.x * 0.5f,
                    (i & 2) == 0 ? -size.y * 0.5f : size.y * 0.5f,
                    (i & 4) == 0 ? -size.z * 0.5f : size.z * 0.5f);
                if (!has) { bounds = new Bounds(corner, Vector3.zero); has = true; }
                else bounds.Encapsulate(corner);
            }
        }

        private static void EncapsulateTransformed(ref Bounds bounds, ref bool has, Bounds local, Matrix4x4 m)
        {
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(
                    (i & 1) == 0 ? local.min.x : local.max.x,
                    (i & 2) == 0 ? local.min.y : local.max.y,
                    (i & 4) == 0 ? local.min.z : local.max.z);
                var wp = m.MultiplyPoint3x4(corner);
                if (!has) { bounds = new Bounds(wp, Vector3.zero); has = true; }
                else bounds.Encapsulate(wp);
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(leaf))
            {
                EnsureFolder(parent);
                if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(parent, leaf);
            }
        }
    }
}
