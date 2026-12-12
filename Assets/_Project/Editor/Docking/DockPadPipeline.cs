// T-DOCKPAD05: пайплайн dock pads (FBX → префабы DockPad_<Class>).
// По образцу PrimumPortV3Pipeline: ремап embedded-материалов FBX на палитру M_PC_*
// по ИМЕНИ (в Blender материалы названы ровно как палитра), префаб собирается в preview-сцене.
// Меню: ProjectC → Docking Pads → …
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectC.Docking.Stations;
using ProjectC.Player;

namespace ProjectC.EditorTools
{
    public static class DockPadPipeline
    {
        private const string ModelFolder = "Assets/_Project/Art/Models/DockPad";
        private const string PrefabFolder = "Assets/_Project/Prefabs/Docking";

        private sealed class PadSpec
        {
            public string ClassKey;          // Light / Medium / Heavy / HeavyII
            public ShipFlightClass FlightClass;
            public Vector3 ZoneSize;         // Unity: X ширина, Y высота, Z длина
            public float ContactHeight;      // contactHeightAbovePad (плоскость днища)
            public float ApproachSeconds;
            public float DepartSeconds;
            // Парк платформы в осях Blender (пространство родителя FBX PlatformRoot):
            // (0, +parkY, parkTopZ - contactZ_Blender)
            public Vector3 ParkOffsetBlender;
        }

        // Габариты — из билдера docs/dev/T-DOCKPAD01/build_dock_pads.py (CLASSES).
        // contactHeight = contactZ + py_h + 0.24 (верх контактной плиты коннектора).
        private static readonly PadSpec[] Specs =
        {
            new PadSpec { ClassKey = "Light",   FlightClass = ShipFlightClass.Light,
                ZoneSize = new Vector3(18f, 12f, 26f),  ContactHeight = 4.05f,
                ApproachSeconds = 3.5f, DepartSeconds = 3.5f,
                ParkOffsetBlender = new Vector3(0f, 29f, 1.1f - 3.0f) },
            new PadSpec { ClassKey = "Medium",  FlightClass = ShipFlightClass.Medium,
                ZoneSize = new Vector3(28f, 20f, 88f),  ContactHeight = 5.70f,
                ApproachSeconds = 4.5f, DepartSeconds = 4.5f,
                ParkOffsetBlender = new Vector3(0f, 74f, 1.6f - 4.2f) },
            new PadSpec { ClassKey = "Heavy",   FlightClass = ShipFlightClass.Heavy,
                ZoneSize = new Vector3(48f, 30f, 150f), ContactHeight = 7.24f,
                ApproachSeconds = 5.5f, DepartSeconds = 5.5f,
                ParkOffsetBlender = new Vector3(0f, 121f, 2.4f - 5.2f) },
            new PadSpec { ClassKey = "HeavyII", FlightClass = ShipFlightClass.HeavyII,
                ZoneSize = new Vector3(120f, 60f, 380f), ContactHeight = 10.12f,
                ApproachSeconds = 7f, DepartSeconds = 7f,
                ParkOffsetBlender = new Vector3(0f, 293f, 3.4f - 7.0f) },
        };

        private static string FbxPath(PadSpec s) => ModelFolder + "/DockPad_" + s.ClassKey + ".fbx";
        private static string PrefabPath(PadSpec s) => PrefabFolder + "/DockPad_" + s.ClassKey + ".prefab";
        private static string Absolute(string assetPath) =>
            Path.Combine(Directory.GetCurrentDirectory(), assetPath.Replace('/', Path.DirectorySeparatorChar));

        // =====================================================================
        // 1. Настройки импорта + ремап материалов на палитру (по образцу порта)
        // =====================================================================

        [MenuItem("ProjectC/Docking Pads/1. Import settings + Remap materials", false, 840)]
        public static void ConfigureAndRemap()
        {
            var palette = PrimumPortPipeline.LoadPalette();
            var problems = new List<string>();

            foreach (var spec in Specs)
            {
                string fbx = FbxPath(spec);
                var importer = AssetImporter.GetAtPath(fbx) as ModelImporter;
                if (importer == null) { problems.Add("нет ModelImporter (FBX не импортирован?): " + fbx); continue; }

                // Канон новых билдеров проекта (Steamworks/Stations/Ships):
                // ImportViaMaterialDescription + ремап по имени (AddRemap ниже).
                importer.globalScale = 1f;
                importer.meshCompression = ModelImporterMeshCompression.Off;
                importer.isReadable = false;
                importer.addCollider = false;
                importer.generateSecondaryUV = false;
                importer.bakeAxisConversion = false;
                importer.indexFormat = ModelImporterIndexFormat.UInt16;
                importer.animationType = ModelImporterAnimationType.None;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;

                var embedded = new List<Material>();
                foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(fbx))
                    if (obj is Material m) embedded.Add(m);

                var map = importer.GetExternalObjectMap();
                int added = 0;
                foreach (var m in embedded)
                {
                    string name = m.name;
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), name);
                    if (map.ContainsKey(id)) continue;
                    if (!palette.TryGetValue(name, out Material pal))
                    { problems.Add($"нет в палитре '{name}' ({fbx})"); continue; }
                    importer.AddRemap(id, pal);
                    added++;
                }
                Debug.Log($"[DockPad] {spec.ClassKey}: embedded={embedded.Count} remapped+={added}");
                importer.SaveAndReimport();

                // Проверка после реимпорта
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                int stillEmbedded = 0, litSlots = 0, nullSlots = 0;
                var distinct = new HashSet<string>();
                if (model != null)
                {
                    foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
                        foreach (var m in r.sharedMaterials)
                        {
                            if (m == null) { nullSlots++; continue; }
                            distinct.Add(m.name);
                            if (AssetDatabase.GetAssetPath(m) == fbx) stillEmbedded++;
                            if (m.shader != null && m.shader.name.StartsWith("Universal Render Pipeline/Lit")) litSlots++;
                        }
                }
                Debug.Log($"[DockPad] {spec.ClassKey} after: mats={distinct.Count} embedded={stillEmbedded} urpLit={litSlots} null={nullSlots}");
                if (stillEmbedded != 0) problems.Add($"embedded остались: {stillEmbedded} ({spec.ClassKey})");
                if (nullSlots != 0) problems.Add($"пустые слоты: {nullSlots} ({spec.ClassKey})");
                if (litSlots != 0) problems.Add($"URP/Lit слоты: {litSlots} ({spec.ClassKey})");
            }

            if (problems.Count == 0) Debug.Log("[DockPad] Import+Remap: OK");
            else Debug.LogError("[DockPad] Import+Remap проблем: " + string.Join(" | ", problems));
        }

        // =====================================================================
        // 2. Префабы классов
        // =====================================================================

        [MenuItem("ProjectC/Docking Pads/2. Build prefabs", false, 841)]
        public static void BuildPrefabs()
        {
            Directory.CreateDirectory(Absolute(PrefabFolder));
            var problems = new List<string>();

            foreach (var spec in Specs)
            {
                string fbx = FbxPath(spec);
                string prefabPath = PrefabPath(spec);
                var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                if (modelAsset == null) { problems.Add("нет модели: " + fbx); continue; }
                if (File.Exists(Absolute(prefabPath))) { problems.Add("префаб существует (не перезаписываю): " + prefabPath); continue; }

                Scene preview = EditorSceneManager.NewPreviewScene();
                try
                {
                    var root = new GameObject("DockPad_" + spec.ClassKey);
                    SceneManager.MoveGameObjectToScene(root, preview);

                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, preview);
                    inst.name = "DockPad_" + spec.ClassKey + "_model";
                    inst.transform.SetParent(root.transform, false);
                    inst.transform.localPosition = Vector3.zero;
                    // T-DOCKPAD05 fix: FBX экспортирован без bake_space_transform — иерархия в осях
                    // Blender (Y=длина, Z=вверх), конверсии в узлах нет. Поворачиваем модель в Y-up:
                    // Blender +Y (забор) -> Unity -Z, Blender +Z (высота) -> Unity +Y.
                    // ParkOffset мувера задаётся в пространстве родителя PlatformRoot (оси Blender) — это не трогает.
                    inst.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                    inst.transform.localScale = Vector3.one;

                    // Триггер зоны (невидимая зона по классу: центр на высоте зависания борта).
                    var box = root.AddComponent<BoxCollider>();
                    box.isTrigger = true;
                    box.size = spec.ZoneSize;
                    box.center = new Vector3(0f, spec.ZoneSize.y * 0.5f, 0f);

                    var trigger = root.AddComponent<DockingPadTriggerBox>();
                    SetPrivate(trigger, "padId", "PAD-001");
                    SetPrivate(trigger, "compatibleShipClasses", new[] { spec.FlightClass });
                    SetPrivate(trigger, "padShipClass", spec.FlightClass);
                    SetPrivate(trigger, "platformApproachSeconds", spec.ApproachSeconds);
                    SetPrivate(trigger, "platformDepartSeconds", spec.DepartSeconds);
                    SetPrivate(trigger, "contactHeightAbovePad", spec.ContactHeight);
                    SetPrivate(trigger, "snapYawOffsetDegrees", 180f);
                    SetPrivate(trigger, "snapLocalOffset", Vector3.zero);

                    root.AddComponent<PadTriggerReference>();

                    var marker = root.AddComponent<DockPadVisualMarker>();
                    ConfigureLampsAndDigits(inst, marker);

                    var mover = root.AddComponent<DockPadPlatformMover>();
                    var platformRoot = FindBySuffix(inst.transform, "PlatformRoot");
                    if (platformRoot == null) problems.Add("нет PlatformRoot в FBX: " + spec.ClassKey);
                    else
                    {
                        SetPrivate(mover, "platformRoot", platformRoot);
                        SetPrivate(mover, "parkOffset", spec.ParkOffsetBlender);
                    }

                    BuildLodGroup(root, inst);
                    SetLayerRecursive(root.transform, 0);
                    SetStaticRecursive(root.transform, false);

                    PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                    Debug.Log("[DockPad] built " + prefabPath);
                }
                catch (Exception e)
                {
                    problems.Add("ошибка сборки " + prefabPath + ": " + e.Message);
                }
                finally
                {
                    EditorSceneManager.ClosePreviewScene(preview);
                }
            }

            AssetDatabase.SaveAssets();
            if (problems.Count == 0) Debug.Log("[DockPad] Build prefabs: OK");
            else Debug.LogError("[DockPad] Build prefabs проблем: " + string.Join(" | ", problems));
        }

        // Дефолт префаба: цифры «01», лампы таблички cyan вкл/amber выкл, платформы cyan вкл/amber выкл.
        // Дальше индикацией управляет DockPadVisualMarker в рантайме; этап 06 тулзой переключает цифры по padId.
        private static void ConfigureLampsAndDigits(GameObject modelInstance, DockPadVisualMarker marker)
        {
            var renderers = modelInstance.GetComponentsInChildren<MeshRenderer>(true);
            foreach (var r in renderers)
            {
                string n = r.name;
                if (n.Contains("SIGN_Digit"))
                {
                    bool show = n.EndsWith("DigitA_0") || n.EndsWith("DigitB_1");
                    r.enabled = show;
                }
                else if (n.EndsWith("SIGN_LampAmber") || n.EndsWith("PLT_LampAmber"))
                    r.enabled = false;
                else if (n.EndsWith("SIGN_LampCyan") || n.EndsWith("PLT_LampCyan"))
                    r.enabled = true;
            }
        }

        // LODGroup: LOD0 всё; LOD1 без деталей (цифры/шланги/барабаны/шины/направляющие конусы);
        // LOD2 только силуэт (плита, нижняя рама, табличка). Рендереры разделяются между уровнями.
        private static void BuildLodGroup(GameObject root, GameObject modelInstance)
        {
            var all = new List<MeshRenderer>();
            var lod1 = new List<MeshRenderer>();
            var lod2 = new List<MeshRenderer>();
            foreach (var r in modelInstance.GetComponentsInChildren<MeshRenderer>(true))
            {
                all.Add(r);
                string n = r.name;
                bool detail = n.Contains("SIGN_Digit") || n.Contains("CBL_") || n.Contains("_Guides");
                if (!detail) lod1.Add(r);
                if (n.Contains("PLT_Deck") || n.Contains("PLT_Underframe") || n.Contains("SIGN_Plate") || n.Contains("SIGN_Frame"))
                    lod2.Add(r);
            }
            if (lod1.Count == 0 || lod2.Count == 0) return;

            var lodGroup = root.AddComponent<LODGroup>();
            lodGroup.SetLODs(new[]
            {
                new LOD(0.07f, all.ToArray()),
                new LOD(0.014f, lod1.ToArray()),
                new LOD(0.001f, lod2.ToArray()),
            });
            lodGroup.fadeMode = LODFadeMode.None;
            lodGroup.animateCrossFading = false;
        }

        // =====================================================================
        // 3. Verify
        // =====================================================================

        [MenuItem("ProjectC/Docking Pads/3. Verify prefabs", false, 842)]
        public static void Verify()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var spec in Specs)
            {
                string prefabPath = PrefabPath(spec);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                sb.AppendLine("--- " + prefabPath);
                if (prefab == null) { sb.AppendLine("  ПРЕФАБ ОТСУТСТВУЕТ"); continue; }

                // Bounds в preview-трансформе (prefab asset: корневой трансформ сбрасываем чтением локальных bounds)
                var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
                Bounds b = default; bool first = true;
                foreach (var r in renderers) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
                sb.AppendLine($"  bounds size={b.size} center={b.center} renderers={renderers.Length}");

                var trig = prefab.GetComponent<DockingPadTriggerBox>();
                sb.AppendLine($"  trigger class={trig?.PadShipClass} contactH={trig?.ContactHeightAbovePad} boxSize={prefab.GetComponent<BoxCollider>()?.size}");
                sb.AppendLine($"  mover={prefab.GetComponent<DockPadPlatformMover>() != null} marker={prefab.GetComponent<DockPadVisualMarker>() != null} lodGroup={prefab.GetComponent<LODGroup>() != null} rootScale={prefab.transform.localScale}");

                int embedded = 0, nullSlots = 0;
                foreach (var r in renderers)
                    foreach (var m in r.sharedMaterials)
                    {
                        if (m == null) nullSlots++;
                        else if (AssetDatabase.GetAssetPath(m).EndsWith(".fbx")) embedded++;
                    }
                sb.AppendLine($"  embeddedMats={embedded} nullSlots={nullSlots}");
            }
            Debug.Log(sb.ToString());
        }

        // =====================================================================
        // Утилиты
        // =====================================================================

        private static Transform FindBySuffix(Transform parent, string suffix)
        {
            if (parent.name.EndsWith(suffix)) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var found = FindBySuffix(parent.GetChild(i), suffix);
                if (found != null) return found;
            }
            return null;
        }

        private static void SetPrivate(object target, string fieldName, object value)
        {
            var f = target.GetType().GetField(fieldName,
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (f == null) throw new MissingFieldException(target.GetType().Name + "." + fieldName);
            f.SetValue(target, value);
        }

        private static void SetLayerRecursive(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayerRecursive(t.GetChild(i), layer);
        }

        private static void SetStaticRecursive(Transform t, bool isStatic)
        {
            if (isStatic) t.gameObject.isStatic = true;
            for (int i = 0; i < t.childCount; i++) SetStaticRecursive(t.GetChild(i), isStatic);
        }
    }
}
