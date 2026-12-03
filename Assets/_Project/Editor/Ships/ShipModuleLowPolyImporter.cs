// =====================================================================================
// ShipModuleLowPolyImporter.cs — импорт low-poly FBX модулей корабля (T-MOD07)
// =====================================================================================
// Меню:
//   ProjectC/Ships/Module Visuals (L1)/3. Import Low-Poly Module FBX & Assign To ShipModule Assets
//
// Что делает:
//   1. Настраивает ModelImporter для всех FBX из Assets/_Project/Art/Models/Ships/Modules:
//      метры 1:1 (useFileScale + globalScale=1), без камер/света/анимации, без сжатия меша,
//      материалы — внешние, с ремапом по имени на процедурную палитру M_PC_*.
//   2. Собирает префабы Assets/_Project/Prefabs/Ships/Modules/<MODULE_ID>.prefab:
//      чистый корень в оригине (поверхность крепления) + инстанс модели с импортными
//      ориентацией/масштабом, без коллайдеров.
//   3. Привязывает префаб к ShipModule.visualPrefab и сбрасывает ручные офсеты,
//      оставляя preferredMountZone (днище / передняя крыша / корма).
//   4. Пишет отчёт docs/Ships/customisation/04_MODULE_LOWPOLY_REPORT.md.
// =====================================================================================

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ProjectC.Ship;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Ships
{
    public static class ShipModuleLowPolyImporter
    {
        private const string ModelDir = "Assets/_Project/Art/Models/Ships/Modules";
        private const string PrefabDir = "Assets/_Project/Prefabs/Ships/Modules";
        private const string ModuleDataDir = "Assets/_Project/Data/Modules";
        private const string ReportPath = "docs/Ships/customisation/04_MODULE_LOWPOLY_REPORT.md";

        [MenuItem("ProjectC/Ships/Module Visuals (L1)/3. Import Low-Poly Module FBX & Assign To ShipModule Assets", false, 152)]
        public static void ImportAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[ShipModuleLowPolyImporter] Остановите Play Mode перед запуском.");
                return;
            }

            EnsureFolder(PrefabDir);

            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ModelDir });
            var fbxPaths = new List<string>();
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;
                if (Path.GetFileNameWithoutExtension(path).StartsWith("_", StringComparison.Ordinal)) continue;
                fbxPaths.Add(path);
            }
            fbxPaths.Sort(StringComparer.Ordinal);

            var rows = new List<ReportRow>(fbxPaths.Count);
            var problems = new List<string>();

            for (int i = 0; i < fbxPaths.Count; i++)
            {
                string fbxPath = fbxPaths[i];
                string moduleId = Path.GetFileNameWithoutExtension(fbxPath);
                EditorUtility.DisplayProgressBar("T-MOD07", "Import " + moduleId, (float)i / fbxPaths.Count);
                if (!ConfigureImporter(fbxPath, problems)) continue;
                AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);
            }
            EditorUtility.ClearProgressBar();

            AssetDatabase.Refresh();

            for (int i = 0; i < fbxPaths.Count; i++)
            {
                string fbxPath = fbxPaths[i];
                string moduleId = Path.GetFileNameWithoutExtension(fbxPath);
                EditorUtility.DisplayProgressBar("T-MOD07", "Prefab " + moduleId, (float)i / fbxPaths.Count);

                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (model == null)
                {
                    problems.Add("Не загрузилась модель: " + fbxPath);
                    continue;
                }

                var prefab = BuildPrefab(moduleId, model, problems);
                if (prefab == null) continue;

                var row = ValidatePrefab(moduleId, fbxPath, prefab, problems);
                if (AssignToModule(moduleId, prefab, problems))
                    row.assigned = true;
                rows.Add(row);
            }

            EditorUtility.ClearProgressBar();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            WriteReport(rows, problems);
            Debug.Log($"[ShipModuleLowPolyImporter] Импортировано {rows.Count} модулей, проблем: {problems.Count}. Отчёт: {ReportPath}");
            foreach (string p in problems)
                Debug.LogWarning("[ShipModuleLowPolyImporter] " + p);
        }

        // ============================================================
        // Model importer
        // ============================================================

        private static bool ConfigureImporter(string fbxPath, List<string> problems)
        {
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                problems.Add("Нет ModelImporter: " + fbxPath);
                return false;
            }

            // Калибровка T-MOD07: 1 Blender-метр = 1 Unity-метр, оси Blender→Unity:
            // +X→-X (право/лево), +Y→-Z (вперёд), +Z→+Y (вверх), выхлоп двигателя = -Z.
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = false;

            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importVisibility = false;

            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = false;
            importer.weldVertices = true;
            importer.generateSecondaryUV = false;
            importer.indexFormat = ModelImporterIndexFormat.UInt16;

            // Материалы — внешние процедурные M_PC_*: ремап по имени в палитру проекта.
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.SaveAndReimport();
            importer.SearchAndRemapMaterials(ModelImporterMaterialName.BasedOnMaterialName,
                                            ModelImporterMaterialSearch.Everywhere);
            return true;
        }

        // ============================================================
        // Prefab
        // ============================================================

        private static GameObject BuildPrefab(string moduleId, GameObject model, List<string> problems)
        {
            string prefabPath = PrefabDir + "/" + moduleId + ".prefab";
            var root = new GameObject(moduleId);
            try
            {
                var instance = UnityEngine.Object.Instantiate(model);
                instance.name = moduleId + "_Model";
                instance.transform.SetParent(root.transform, false);

                // Визуал модуля не должен тащить физику/анимацию из FBX.
                foreach (var collider in instance.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(collider);
                foreach (var body in instance.GetComponentsInChildren<Rigidbody>(true))
                    UnityEngine.Object.DestroyImmediate(body);
                foreach (var animator in instance.GetComponentsInChildren<Animator>(true))
                    UnityEngine.Object.DestroyImmediate(animator);

                var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
                if (renderers.Length == 0)
                    problems.Add(moduleId + ": в модели нет MeshRenderer");

                foreach (var mr in renderers)
                {
                    if (mr.sharedMaterials == null || mr.sharedMaterials.Length == 0)
                    {
                        problems.Add(moduleId + ": у MeshRenderer нет материалов");
                        continue;
                    }
                    for (int i = 0; i < mr.sharedMaterials.Length; i++)
                    {
                        var mat = mr.sharedMaterials[i];
                        if (mat == null)
                        {
                            problems.Add(moduleId + ": пустой материал в слоте " + i);
                            continue;
                        }
                        if (!mat.name.StartsWith("M_PC_", StringComparison.Ordinal))
                            problems.Add(moduleId + ": материал слота " + i + " не из палитры: " + mat.name);
                    }
                }

                return PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            catch (Exception ex)
            {
                problems.Add(moduleId + ": ошибка сборки префаба — " + ex.Message);
                return null;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        // ============================================================
        // Validation
        // ============================================================

        private struct ReportRow
        {
            public string moduleId;
            public string prefabPath;
            public string materials;
            public int triangles;
            public int subMeshes;
            public Vector3 sizeMeters;
            public bool assigned;
        }

        private static ReportRow ValidatePrefab(string moduleId, string fbxPath, GameObject prefab, List<string> problems)
        {
            var row = new ReportRow
            {
                moduleId = moduleId,
                prefabPath = AssetDatabase.GetAssetPath(prefab),
                materials = "<none>"
            };

            var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
            if (filters.Length == 0)
            {
                problems.Add(moduleId + ": в префабе нет MeshFilter");
                return row;
            }

            var sb = new StringBuilder();
            int tris = 0;
            int subMeshes = 0;
            Bounds worldBounds = default;
            bool hasBounds = false;

            foreach (var mf in filters)
            {
                var mesh = mf.sharedMesh;
                if (mesh == null)
                {
                    problems.Add(moduleId + ": пустой sharedMesh");
                    continue;
                }
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    int indexCount = (int)mesh.GetIndexCount(s);
                    tris += indexCount / 3;
                    subMeshes++;
                }
                Bounds b = mesh.bounds;
                Matrix4x4 matrix = mf.transform.localToWorldMatrix;
                for (int cx = -1; cx <= 1; cx += 2)
                    for (int cy = -1; cy <= 1; cy += 2)
                        for (int cz = -1; cz <= 1; cz += 2)
                        {
                            Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3(cx, cy, cz));
                            Vector3 worldCorner = matrix.MultiplyPoint3x4(corner);
                            if (!hasBounds) { worldBounds = new Bounds(worldCorner, Vector3.zero); hasBounds = true; }
                            else worldBounds.Encapsulate(worldCorner);
                        }

                var mr = mf.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    foreach (var mat in mr.sharedMaterials)
                        sb.Append(mat != null ? mat.name : "<null>").Append('|');
                }
            }

            if (hasBounds && worldBounds.size.sqrMagnitude < 0.0001f)
                problems.Add(moduleId + ": нулевые габариты префаба");
            if (filters[0].sharedMesh != null && filters[0].sharedMesh.subMeshCount > 0 &&
                filters[0].sharedMesh.GetIndexCount(0) == 0)
                problems.Add(moduleId + ": пустой меш");

            row.triangles = tris;
            row.subMeshes = subMeshes;
            row.sizeMeters = worldBounds.size;
            row.materials = sb.ToString().TrimEnd('|');
            if (hasBounds) CheckMountOrientation(moduleId, worldBounds, problems);
            return row;
        }

        /// <summary>
        /// Проверка, что геометрия растёт от оригинала в нужную сторону (T-MOD07):
        /// днище — вниз, крыша — вверх, двигатель — выхлопом назад (-Z).
        /// </summary>
        private static void CheckMountOrientation(string moduleId, Bounds bounds, List<string> problems)
        {
            // У ROLL-модулей рёбра обхватывают барабан и намеренно уходят в обшивку до ~0.19 м.
            const float tolerance = 0.20f;
            ModuleMountZone zone = ResolveMountZone(moduleId);
            if (zone == ModuleMountZone.BottomHull && bounds.max.y > tolerance)
                problems.Add(moduleId + $": днищевой модуль торчит выше оригинала (max.y={bounds.max.y:F2})");
            if (zone == ModuleMountZone.FrontRoof && bounds.min.y < -tolerance)
                problems.Add(moduleId + $": крышевой модуль уходит ниже оригинала (min.y={bounds.min.y:F2})");
            if (zone == ModuleMountZone.Stern && bounds.min.z > -0.05f)
                problems.Add(moduleId + $": двигатель не направлен назад (min.z={bounds.min.z:F2})");
        }

        // ============================================================
        // ShipModule assignment
        // ============================================================

        private static bool AssignToModule(string moduleId, GameObject prefab, List<string> problems)
        {
            string assetPath = ModuleDataDir + "/" + moduleId + ".asset";
            var module = AssetDatabase.LoadAssetAtPath<ShipModule>(assetPath);
            if (module == null)
            {
                problems.Add("Нет ShipModule-ассета: " + assetPath);
                return false;
            }

            module.visualPrefab = prefab;
            module.visualSocketPath = string.Empty;
            module.attachPositionOffset = Vector3.zero;
            module.attachRotationOffset = Vector3.zero;
            module.attachScale = Vector3.one;
            module.attachAxis = ModuleAttachAxis.Slot;
            module.normalizeToHullScale = true;
            module.preferredMountZone = ResolveMountZone(moduleId);

            EditorUtility.SetDirty(module);
            return true;
        }

        private static ModuleMountZone ResolveMountZone(string moduleId)
        {
            if (moduleId.IndexOf("COMM", StringComparison.OrdinalIgnoreCase) >= 0 ||
                moduleId.IndexOf("ALT_UPPER", StringComparison.OrdinalIgnoreCase) >= 0)
                return ModuleMountZone.FrontRoof;

            if (moduleId.IndexOf("ENGINE", StringComparison.OrdinalIgnoreCase) >= 0)
                return ModuleMountZone.Stern;

            return ModuleMountZone.BottomHull;
        }

        // ============================================================
        // Report
        // ============================================================

        private static void WriteReport(List<ReportRow> rows, List<string> problems)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# T-MOD07: Low-poly визуалы всех модулей корабля");
            sb.AppendLine();
            sb.AppendLine($"**Дата прогона:** {DateTime.Now:yyyy-MM-dd HH:mm}  ");
            sb.AppendLine("**Импорт:** `useFileScale=true`, `globalScale=1`, `bakeAxisConversion=false`, метры 1:1, материалы — процедурная палитра `M_PC_*`.  ");
            sb.AppendLine($"**Префабы:** `{PrefabDir}/<MODULE_ID>.prefab` (корень в оригине = поверхность крепления).  ");
            sb.AppendLine();
            sb.AppendLine("## Сводка");
            sb.AppendLine();
            sb.AppendLine($"- Модулей импортировано: **{rows.Count}**  ");
            sb.AppendLine($"- Назначено `ShipModule.visualPrefab`: **{rows.FindAll(r => r.assigned).Count}**  ");
            sb.AppendLine($"- Проблем: **{problems.Count}**  ");
            sb.AppendLine();
            sb.AppendLine("## Модули");
            sb.AppendLine();
            sb.AppendLine("| Модуль | Три | Сабмеши | Габарит (W × H × L, м) | Материалы | Ассет |");
            sb.AppendLine("|---|---:|---:|---|---|---|");
            foreach (var r in rows)
            {
                sb.Append("| `").Append(r.moduleId).Append("` | ")
                  .Append(r.triangles).Append(" | ")
                  .Append(r.subMeshes).Append(" | ")
                  .Append(r.sizeMeters.x.ToString("0.00", CultureInfo.InvariantCulture)).Append(" × ")
                  .Append(r.sizeMeters.y.ToString("0.00", CultureInfo.InvariantCulture)).Append(" × ")
                  .Append(r.sizeMeters.z.ToString("0.00", CultureInfo.InvariantCulture)).Append(" | ")
                  .Append(r.materials).Append(" | ")
                  .Append(r.assigned ? "✓" : "—").AppendLine(" |");
            }

            if (problems.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("## Проблемы");
                sb.AppendLine();
                foreach (string p in problems) sb.AppendLine("- " + p);
            }

            string fullPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ReportPath));
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath) ?? Path.GetFullPath("."));
            File.WriteAllText(fullPath, sb.ToString(), Encoding.UTF8);
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            string name = Path.GetFileName(folder);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }
    }
}
#endif
