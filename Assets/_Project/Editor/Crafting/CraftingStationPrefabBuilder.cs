// =====================================================================================
// CraftingStationPrefabBuilder.cs — импорт FBX крафт-станций и сборка префабов
// =====================================================================================
// Меню:
//   ProjectC/Crafting/Stations/1. Import Station FBX & Build Prefabs
//
// Что делает:
//   1. Настраивает ModelImporter для всех FBX из Assets/_Project/Art/Models/Stations/Crafting:
//      метры 1:1, без камер/света/анимации, материалы — внешние процедурные M_PC_*,
//      ремап по имени в палитру проекта (тот же приём, что в ShipModuleLowPolyImporter).
//   2. Собирает префабы Assets/_Project/Prefabs/Stations/Crafting/<Station>.prefab:
//      корень с NetworkObject + trigger BoxCollider (2.6 x 2.4 x 2.6) + CraftingStation
//      (конфиг из Resources/Crafting/Stations), дочерний визуал Model и твёрдый коллайдер.
//   3. Пишет отчёт docs/Crafting_system/STATIONS_ART_REPORT.md.
//
// Не запускать в Play Mode. Скрипт идемпотентен: перезаписывает префабы.
// =====================================================================================

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ProjectC.Crafting;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Crafting
{
    public static class CraftingStationPrefabBuilder
    {
        private const string ModelDir = "Assets/_Project/Art/Models/Stations/Crafting";
        private const string PrefabDir = "Assets/_Project/Prefabs/Stations/Crafting";
        private const string StationConfigDir = "Assets/_Project/Resources/Crafting/Stations";
        private const string ReportPath = "docs/Crafting_system/STATIONS_ART_REPORT.md";

        // Явная палитра: имя материала в FBX -> ассет проекта. Ремап по имени
        // ненадёжен из-за архивных дублей (M_PC_Bronze в ARCHIVE_NOTUSED).
        private static readonly Dictionary<string, string> MaterialMap = new Dictionary<string, string>
        {
            { "M_PC_Concrete", "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat" },
            { "M_PC_Concrete_Limewash", "Assets/_Project/Materials/Concrete/M_PC_Concrete_Limewash.mat" },
            { "M_PC_Cobble", "Assets/_Project/Materials/Cobble/M_PC_Cobble.mat" },
            { "M_PC_Cobble_Granite", "Assets/_Project/Materials/Cobble/M_PC_Cobble_Granite.mat" },
            { "M_PC_Brick_Red", "Assets/_Project/Materials/Brick/M_PC_Brick_Red.mat" },
            { "M_PC_Steel_v2", "Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat" },
            { "M_PC_Steel_v2_Dark", "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat" },
            { "M_PC_IronRust", "Assets/_Project/Materials/Iron/M_PC_IronRust.mat" },
            { "M_PC_Bronze", "Assets/_Project/Materials/Bronze/M_PC_Bronze.mat" },
            { "M_PC_Bronze_Brass", "Assets/_Project/Materials/Bronze/M_PC_Bronze_Brass.mat" },
            { "M_PC_Wood", "Assets/_Project/Materials/Wood/M_PC_Wood.mat" },
            { "M_PC_Wood_Dark", "Assets/_Project/Materials/Wood/M_PC_Wood_Dark.mat" },
            { "M_PC_Wood_Ochre", "Assets/_Project/Materials/Wood/M_PC_Wood_Ochre.mat" },
            { "M_PC_Wood_Red", "Assets/_Project/Materials/Wood/M_PC_Wood_Red.mat" },
            { "M_PC_Wood_Green", "Assets/_Project/Materials/Wood/M_PC_Wood_Green.mat" },
            { "M_PC_Tiles_Copper", "Assets/_Project/Materials/Tiles/M_PC_Tiles_Copper.mat" },
            { "M_PC_Glass_Amber", "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Amber.mat" },
            { "M_PC_Glass_Green", "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Green.mat" },
            { "M_PC_Glass_Dark", "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Dark.mat" },
            { "M_PC_Lantern", "Assets/_Project/Materials/Lantern/M_PC_Lantern.mat" },
            { "M_PC_Lantern_Red", "Assets/_Project/Materials/Lantern/M_PC_Lantern_Red.mat" },
            { "M_PC_Lantern_Green", "Assets/_Project/Materials/Lantern/M_PC_Lantern_Green.mat" },
            { "M_PC_Lantern_Cool", "Assets/_Project/Materials/Lantern/M_PC_Lantern_Cool.mat" },
            { "M_PC_Fabric", "Assets/_Project/Materials/Fabric/M_PC_Fabric.mat" },
            { "M_PC_Fabric_Canvas", "Assets/_Project/Materials/Fabric/M_PC_Fabric_Canvas.mat" },
            { "M_PC_Fabric_Cream", "Assets/_Project/Materials/Fabric/M_PC_Fabric_Cream.mat" },
            { "M_PC_Fabric_Bordeaux", "Assets/_Project/Materials/Fabric/M_PC_Fabric_Bordeaux.mat" },
            { "M_PC_Fabric_Green", "Assets/_Project/Materials/Fabric/M_PC_Fabric_Green.mat" },
            { "M_PC_Plastic_Rubber", "Assets/_Project/Materials/Plastic/M_PC_Plastic_Rubber.mat" },
            { "M_PC_Plastic_Red", "Assets/_Project/Materials/Plastic/M_PC_Plastic_Red.mat" },
            { "M_Cable", "Assets/_Project/Materials/Wires/M_Cable.mat" },
            { "M_Rope", "Assets/_Project/Materials/Wires/M_Rope.mat" },
        };

        private sealed class BuildRow
        {
            public string Name;
            public string FbxPath;
            public string PrefabPath;
            public int Renderers;
            public int Triangles;
            public int Verts;
            public readonly List<string> Materials = new List<string>();
            public readonly List<string> Problems = new List<string>();
            public Bounds Bounds;
        }

        [MenuItem("ProjectC/Crafting/Stations/1. Import Station FBX & Build Prefabs", priority = 240)]
        public static void BuildAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[CraftingStationPrefabBuilder] Остановите Play Mode перед запуском.");
                return;
            }

            EnsureFolder("Assets/_Project/Prefabs/Stations");
            EnsureFolder(PrefabDir);

            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ModelDir });
            var fbxPaths = new List<string>();
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;
                fbxPaths.Add(path);
            }
            fbxPaths.Sort(StringComparer.Ordinal);

            var rows = new List<BuildRow>(fbxPaths.Count);
            foreach (string fbxPath in fbxPaths)
            {
                string stationName = Path.GetFileNameWithoutExtension(fbxPath);
                EditorUtility.DisplayProgressBar("Crafting Stations", "Import " + stationName,
                    (float)rows.Count / Mathf.Max(1, fbxPaths.Count));
                var row = new BuildRow { Name = stationName, FbxPath = fbxPath };

                ConfigureImporter(fbxPath, row);
                AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);

                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (model == null)
                {
                    row.Problems.Add("FBX не загрузился: " + fbxPath);
                    rows.Add(row);
                    continue;
                }

                BuildPrefab(stationName, model, row);
                rows.Add(row);
            }
            EditorUtility.ClearProgressBar();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            WriteReport(rows);

            int problemCount = 0;
            foreach (var r in rows) problemCount += r.Problems.Count;
            Debug.Log($"[CraftingStationPrefabBuilder] Префабов: {rows.Count}, проблем: {problemCount}. Отчёт: {ReportPath}");
            foreach (var r in rows)
                foreach (string p in r.Problems)
                    Debug.LogWarning("[CraftingStationPrefabBuilder] " + r.Name + ": " + p);
        }

        [MenuItem("ProjectC/Crafting/Stations/2. Validate Station Prefabs", priority = 241)]
        public static void ValidateAll()
        {
            var problems = new List<string>();
            int checkedCount = 0;
            foreach (var cfg in new[]
                     {
                         "Station_CraftingTable", "Station_WeaponsmithAnvil", "Station_ArmorsmithBench",
                         "Station_TechLab", "Station_Shipyard",
                         // T-GT01: GT-станции (появятся на этапе моделей; до тех пор валидатор честно ругается)
                         "Station_Crusher", "Station_Smelter", "Station_FormingPress",
                         "Station_Lathe", "Station_Wiremill", "Station_Assembler", "Station_ChemicalReactor"
                     })
            {
                string prefabPath = PrefabDir + "/" + cfg + ".prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null)
                {
                    problems.Add("Нет префаба: " + prefabPath);
                    continue;
                }
                checkedCount++;
                var station = prefab.GetComponent<CraftingStation>();
                if (station == null) problems.Add(cfg + ": нет CraftingStation");
                else if (station.Config == null) problems.Add(cfg + ": CraftingStation.Config == null");
                // T-GT01: твёрдый Collision нужен всем FBX-станциям билдера (у CompanionWorkbench его нет — он вне этого списка)
                var collisionTr = prefab.transform.Find("Collision");
                if (collisionTr == null || collisionTr.GetComponent<BoxCollider>() == null ||
                    collisionTr.GetComponent<BoxCollider>().isTrigger)
                    problems.Add(cfg + ": нет не-trigger BoxCollider на Collision");
                if (prefab.GetComponentsInChildren<Animator>(true).Length > 0)
                    problems.Add(cfg + ": есть Animator в детях (билдер должен сносить)");
                var mech = prefab.GetComponent<StationMechanismAnimator>();
                if (mech != null && station != null && station.Config != null &&
                    (int)station.Config.StationType >= 6 && mech.MechPartCount == 0)
                    problems.Add(cfg + ": StationMechanismAnimator есть, но MECH/MACH-частей не найдено");
                if (prefab.GetComponent<NetworkObject>() == null) problems.Add(cfg + ": нет NetworkObject");
                var trigger = prefab.GetComponent<BoxCollider>();
                if (trigger == null || !trigger.isTrigger) problems.Add(cfg + ": нет trigger BoxCollider на корне");
                if (prefab.GetComponentsInChildren<MeshRenderer>(true).Length == 0)
                    problems.Add(cfg + ": нет мешей");
                foreach (var mr in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    foreach (var m in mr.sharedMaterials)
                    {
                        if (m == null) { problems.Add(cfg + ": пустой слот материала"); continue; }
                        if (!m.name.StartsWith("M_PC_") && !m.name.StartsWith("M_Cable") &&
                            !m.name.StartsWith("M_Rope") && !m.name.StartsWith("M_Wire"))
                            problems.Add(cfg + ": материал не из палитры: " + m.name);
                    }
                }
            }
            Debug.Log($"[CraftingStationPrefabBuilder] Проверено префабов: {checkedCount}, проблем: {problems.Count}");
            foreach (string p in problems) Debug.LogWarning("[CraftingStationPrefabBuilder] " + p);
        }

        // ============================================================
        // Importer
        // ============================================================

        private static void ConfigureImporter(string fbxPath, BuildRow row)
        {
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                row.Problems.Add("Нет ModelImporter");
                return;
            }

            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = false;

            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importVisibility = false;
            importer.importConstraints = false;

            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = false;
            importer.weldVertices = true;
            importer.generateSecondaryUV = false;
            importer.indexFormat = ModelImporterIndexFormat.UInt16;

            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;

            foreach (var kv in MaterialMap)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(kv.Value);
                if (mat == null)
                {
                    row.Problems.Add("не найден материал палитры: " + kv.Value);
                    continue;
                }
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), mat);
            }

            importer.SaveAndReimport();
        }

        // ============================================================
        // Prefab
        // ============================================================

        private static void BuildPrefab(string stationName, GameObject model, BuildRow row)
        {
            string prefabPath = PrefabDir + "/" + stationName + ".prefab";
            row.PrefabPath = prefabPath;

            var root = new GameObject(stationName);
            try
            {
                var instance = UnityEngine.Object.Instantiate(model);
                instance.name = "Model";
                instance.transform.SetParent(root.transform, false);

                // Визуал не должен тащить физику/анимацию/камеры из FBX.
                foreach (var c in instance.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(c);
                foreach (var rb in instance.GetComponentsInChildren<Rigidbody>(true))
                    UnityEngine.Object.DestroyImmediate(rb);
                foreach (var an in instance.GetComponentsInChildren<Animator>(true))
                    UnityEngine.Object.DestroyImmediate(an);
                foreach (var cam in instance.GetComponentsInChildren<Camera>(true))
                    UnityEngine.Object.DestroyImmediate(cam);
                foreach (var l in instance.GetComponentsInChildren<Light>(true))
                    UnityEngine.Object.DestroyImmediate(l);

                var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
                row.Renderers = renderers.Length;
                if (renderers.Length == 0) row.Problems.Add("в модели нет MeshRenderer");

                var bounds = new Bounds(Vector3.zero, Vector3.zero);
                bool hasBounds = false;
                foreach (var mr in renderers)
                {
                    if (!hasBounds) { bounds = mr.bounds; hasBounds = true; }
                    else bounds.Encapsulate(mr.bounds);

                    var meshFilter = mr.GetComponent<MeshFilter>();
                    if (meshFilter != null && meshFilter.sharedMesh != null)
                    {
                        row.Verts += meshFilter.sharedMesh.vertexCount;
                        try { row.Triangles += meshFilter.sharedMesh.triangles.Length / 3; }
                        catch (Exception) { /* mesh не Read/Write — счётчик треугольников пропускаем */ }
                    }

                    foreach (var m in mr.sharedMaterials)
                    {
                        if (m == null) { row.Problems.Add("пустой слот материала"); continue; }
                        if (!row.Materials.Contains(m.name)) row.Materials.Add(m.name);
                        if (!m.name.StartsWith("M_PC_") && !m.name.StartsWith("M_Cable") &&
                            !m.name.StartsWith("M_Rope") && !m.name.StartsWith("M_Wire"))
                            row.Problems.Add("материал не из палитры: " + m.name);
                    }
                }
                row.Bounds = bounds;

                // Игровой корень: trigger для CraftingStation.OnTriggerEnter + NetworkObject.
                root.transform.position = Vector3.zero;

                var trigger = root.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                // Trigger всегда чуть больше твёрдого коллайдера, иначе игрок
                // упирается в корпус раньше, чем попадает в зону OnTriggerEnter.
                trigger.size = new Vector3(
                    Mathf.Clamp(hasBounds ? bounds.size.x * 1.05f : 2.6f, 2.8f, 6.8f),
                    2.4f,
                    Mathf.Clamp(hasBounds ? bounds.size.z * 1.05f : 2.4f, 2.6f, 5.0f));
                trigger.center = new Vector3(0f, 1.2f, 0f);

                root.AddComponent<NetworkObject>();

                var station = root.AddComponent<CraftingStation>();
                var config = AssetDatabase.LoadAssetAtPath<CraftingStationConfig>(
                    StationConfigDir + "/" + stationName + ".asset");
                if (config == null)
                {
                    row.Problems.Add("не найден конфиг " + stationName + ".asset");
                }
                else
                {
                    var so = new SerializedObject(station);
                    var cfgProp = so.FindProperty("_config");
                    if (cfgProp != null) cfgProp.objectReferenceValue = config;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                // T-GT01: драйвер движущихся частей (ищет _MECH_/_MACH_ по именам детей;
                // без этой строки следующую пересборку префаба сотрёт компонент)
                root.AddComponent<StationMechanismAnimator>();

                // Твёрдый коллайдер по нижней части модели: сквозь станцию не пройти,
                // но навесы/вывеска на высоте головы не мешают.
                var solid = new GameObject("Collision");
                solid.transform.SetParent(root.transform, false);
                var solidCol = solid.AddComponent<BoxCollider>();
                float solidHeight = Mathf.Min(1.15f, Mathf.Max(0.4f, hasBounds ? bounds.max.y : 1.15f));
                var center = hasBounds ? bounds.center : Vector3.zero;
                var size = hasBounds ? bounds.size : new Vector3(1f, 1f, 1f);
                solidCol.size = new Vector3(size.x * 0.94f, solidHeight, size.z * 0.94f);
                solidCol.center = new Vector3(center.x, solidHeight * 0.5f, center.z);

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                if (prefab == null) row.Problems.Add("PrefabUtility.SaveAsPrefabAsset вернул null");
            }
            catch (Exception ex)
            {
                row.Problems.Add("ошибка сборки префаба — " + ex.Message);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        // ============================================================
        // Report / utils
        // ============================================================

        private static void WriteReport(List<BuildRow> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Crafting Stations — Art Prefabs Report");
            sb.AppendLine();
            sb.AppendLine("> Автогенерация: `ProjectC/Crafting/Stations/1. Import Station FBX & Build Prefabs`.");
            sb.AppendLine("> FBX: `Assets/_Project/Art/Models/Stations/Crafting/`, префабы: `Assets/_Project/Prefabs/Stations/Crafting/`.");
            sb.AppendLine();
            sb.AppendLine("| Станция | FBX | Префаб | Мешей | Треугольников | Вершин | Материалы |");
            sb.AppendLine("|---|---|---|---:|---:|---:|---|");
            foreach (var r in rows)
            {
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "| {0} | `{1}` | `{2}` | {3} | {4} | {5} | {6} |",
                    r.Name, r.FbxPath, r.PrefabPath, r.Renderers, r.Triangles, r.Verts,
                    string.Join(", ", r.Materials)));
            }
            sb.AppendLine();
            sb.AppendLine("## Габариты (по MeshRenderer bounds)");
            sb.AppendLine();
            foreach (var r in rows)
            {
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "- **{0}**: {1:F2} x {2:F2} x {3:F2} м (W x H x D), центр {4:F2},{5:F2},{6:F2}",
                    r.Name, r.Bounds.size.x, r.Bounds.size.y, r.Bounds.size.z,
                    r.Bounds.center.x, r.Bounds.center.y, r.Bounds.center.z));
            }
            sb.AppendLine();
            sb.AppendLine("## Проблемы");
            sb.AppendLine();
            bool any = false;
            foreach (var r in rows)
            {
                foreach (string p in r.Problems)
                {
                    any = true;
                    sb.AppendLine("- **" + r.Name + "**: " + p);
                }
            }
            if (!any) sb.AppendLine("Нет.");
            sb.AppendLine();

            try
            {
                string abs = Path.Combine(Directory.GetCurrentDirectory(), ReportPath);
                Directory.CreateDirectory(Path.GetDirectoryName(abs));
                File.WriteAllText(abs, sb.ToString(), new UTF8Encoding(false));
                AssetDatabase.ImportAsset(ReportPath);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[CraftingStationPrefabBuilder] Не удалось записать отчёт: " + ex.Message);
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
