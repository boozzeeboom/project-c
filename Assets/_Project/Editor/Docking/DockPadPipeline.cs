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

        /// <summary>T-DOCKPAD06: включить на паде цифры номера (десятки/единицы сегментами DigitA_/DigitB_).</summary>
        public static void SetPadNumber(GameObject padRoot, int number)
        {
            int tens = (number / 10) % 10;
            int units = number % 10;
            foreach (var r in padRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = r.name;
                int idxA = n.IndexOf("SIGN_DigitA_", StringComparison.Ordinal);
                int idxB = n.IndexOf("SIGN_DigitB_", StringComparison.Ordinal);
                if (idxA >= 0 && int.TryParse(n.Substring(idxA + 12), out int da))
                    r.enabled = da == tens;
                else if (idxB >= 0 && int.TryParse(n.Substring(idxB + 12), out int db))
                    r.enabled = db == units;
            }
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
        // 4. Замена падов в открытой сцене (WorldScene_0_0): инстансы префабов классов
        //    на местах старых, padId перенумерованы по станции, дубли PadStateSync убраны.
        //    Расстановку рядами пользователь доводит сам в сцене.
        // =====================================================================

        [MenuItem("ProjectC/Docking Pads/4. Replace pads in active scene", false, 843)]
        public static void ReplacePadsInActiveScene()
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
            { Debug.LogError("[DockPad] Нет активной сцены с путём — замена невозможна"); return; }
            if (EditorApplication.isPlaying)
            { Debug.LogError("[DockPad] Play Mode активен — замена запрещена"); return; }

            var prefabs = new Dictionary<ShipFlightClass, GameObject>();
            foreach (var spec in Specs)
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(spec));
                if (p == null) { Debug.LogError("[DockPad] Нет префаба: " + PrefabPath(spec)); return; }
                prefabs[spec.FlightClass] = p;
            }

            var stations = UnityEngine.Object.FindObjectsByType<ProjectC.Docking.Network.DockStationController>(FindObjectsInactive.Exclude);
            int totalReplaced = 0, totalDupSyncRemoved = 0;

            foreach (var station in stations)
            {
                // Дубли PadStateSync на одном корне (Road-станции аудита): оставляем первый.
                var syncs = station.GetComponents<PadStateSync>();
                for (int i = 1; i < syncs.Length; i++)
                {
                    Undo.DestroyObjectImmediate(syncs[i]);
                    totalDupSyncRemoved++;
                }

                var oldBoxes = new List<DockingPadTriggerBox>(
                    station.GetComponentsInChildren<DockingPadTriggerBox>(true));
                int n = 0;
                foreach (var oldBox in oldBoxes)
                {
                    if (oldBox == null) continue;
                    var go = oldBox.gameObject;
                    // Включая 5 инстансов старого Pad_01.prefab (ферма 0_0): трансформ и скейл-компенсация
                    // станции сохраняются захватом выше; оверрайды старого визуала уходят вместе с ним.

                    var parent = go.transform.parent;
                    var localPos = go.transform.localPosition;
                    var localRot = go.transform.localRotation;
                    var localScale = go.transform.localScale;
                    string goName = go.name;
                    var compat = oldBox.CompatibleShipClasses;
                    var compatCopy = compat != null && compat.Length > 0 ? (ShipFlightClass[])compat.Clone() : null;

                    var cls = ChooseClass(station.StationId, compatCopy);
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[cls], scene);
                    inst.transform.SetParent(parent, false);
                    inst.name = goName;
                    inst.transform.localPosition = localPos;
                    inst.transform.localRotation = localRot;
                    // T-DOCKPAD06 fix: старые GO имели ненормированные скейлы (Примум до ×35!) —
                    // у невидимых боксов это было безразлично, у визуальных префабов — катастрофа.
                    // Сохраняем скейл ТОЛЬКО если родитель сам масштабирован (компенсация Farm_0_0).
                    var parentLossy = parent != null ? parent.lossyScale : Vector3.one;
                    bool parentScaled = Mathf.Abs(parentLossy.x - 1f) > 0.01f
                        || Mathf.Abs(parentLossy.y - 1f) > 0.01f
                        || Mathf.Abs(parentLossy.z - 1f) > 0.01f;
                    inst.transform.localScale = parentScaled ? localScale : Vector3.one;

                    n++;
                    var trigger = inst.GetComponent<DockingPadTriggerBox>();
                    using (var so = new SerializedObject(trigger))
                    {
                        so.FindProperty("padId").stringValue = $"Pad_{n:D2}";
                        if (compatCopy != null)
                        {
                            var prop = so.FindProperty("compatibleShipClasses");
                            prop.arraySize = compatCopy.Length;
                            for (int i = 0; i < compatCopy.Length; i++)
                                prop.GetArrayElementAtIndex(i).enumValueIndex = (int)compatCopy[i];
                        }
                        so.FindProperty("padShipClass").enumValueIndex = (int)cls;
                        so.ApplyModifiedProperties();
                    }
                    SetPadNumber(inst, n);

                    Undo.DestroyObjectImmediate(go);
                    totalReplaced++;
                }
                Debug.Log($"[DockPad] station '{station.StationId}': pads replaced={n}");
            }

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);
            Debug.Log($"[DockPad] Replace done: pads={totalReplaced} dupSyncRemoved={totalDupSyncRemoved} sceneSaved={saved} scene='{scene.path}'. Следующий шаг: ребейк FO-каталога (ProjectC/World/Floating Origin/Bake Pilot Catalog → RunOneClickRebake).");
        }

        // Класс префаба для старого пада: явный список — максимальный класс списка (зона под больший борт);
        // all-class (фермы/Roads) — Medium, mega-ферма — Heavy; пустой список — Medium.
        private static ShipFlightClass ChooseClass(string stationId, ShipFlightClass[] compat)
        {
            if (compat == null || compat.Length == 0) return ShipFlightClass.Medium;
            if (compat.Length >= 4)
                return stationId != null && stationId.IndexOf("mega", StringComparison.OrdinalIgnoreCase) >= 0
                    ? ShipFlightClass.Heavy
                    : ShipFlightClass.Medium;
            var max = compat[0];
            foreach (var c in compat) if ((int)c > (int)max) max = c;
            return max;
        }

        // =====================================================================
        // 5. Ремонт после замены: скейлы, ряды Примума, фермы в Light
        //    (первые замены сохранили ненормированные скейлы старых GO Примума — до ×35)
        // =====================================================================

        [MenuItem("ProjectC/Docking Pads/5. Repair scales + Primium rows + farm Light", false, 844)]
        public static void RepairPadLayout()
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
            { Debug.LogError("[DockPad] Нет активной сцены с путём"); return; }
            if (EditorApplication.isPlaying)
            { Debug.LogError("[DockPad] Play Mode активен — ремонт запрещён"); return; }

            var lightPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/DockPad_Light.prefab");
            if (lightPrefab == null) { Debug.LogError("[DockPad] Нет DockPad_Light.prefab"); return; }

            var stations = UnityEngine.Object.FindObjectsByType<ProjectC.Docking.Network.DockStationController>(FindObjectsInactive.Exclude);
            int scaleFixed = 0, farmSwapped = 0;

            foreach (var station in stations)
            {
                bool isMega = station.StationId != null && station.StationId.IndexOf("mega", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isFarm = !isMega && station.StationId != null
                    && (station.StationId.Contains("_farm_") || station.StationId == "DockStation_Farm_0_0");
                bool isPrimium = station.StationId == "STN-PRM-001";

                var boxes = new List<DockingPadTriggerBox>(
                    station.GetComponentsInChildren<DockingPadTriggerBox>(true));

                // --- Фермы: Medium -> Light (пад на настиле, как раньше; Heavy/H2 у мега и Примума) ---
                if (isFarm)
                {
                    foreach (var box in boxes)
                    {
                        if (box == null || box.PadShipClass != ShipFlightClass.Medium) continue;
                        var go = box.gameObject;
                        var parent = go.transform.parent;
                        var lp = go.transform.localPosition;
                        var lr = go.transform.localRotation;
                        var ls = go.transform.localScale;
                        string goName = go.name;
                        string oldPadId = box.PadId;
                        int number = ParsePadNumber(oldPadId);
                        var compat = box.CompatibleShipClasses;
                        var compatCopy = compat != null ? (ShipFlightClass[])compat.Clone() : null;

                        var inst = (GameObject)PrefabUtility.InstantiatePrefab(lightPrefab, scene);
                        inst.transform.SetParent(parent, false);
                        inst.name = goName;
                        inst.transform.localPosition = lp;
                        inst.transform.localRotation = lr;
                        inst.transform.localScale = ls;

                        var trig = inst.GetComponent<DockingPadTriggerBox>();
                        using (var so = new SerializedObject(trig))
                        {
                            so.FindProperty("padId").stringValue = oldPadId;
                            so.FindProperty("padShipClass").enumValueIndex = (int)ShipFlightClass.Light;
                            if (compatCopy != null)
                            {
                                var prop = so.FindProperty("compatibleShipClasses");
                                prop.arraySize = compatCopy.Length;
                                for (int i = 0; i < compatCopy.Length; i++)
                                    prop.GetArrayElementAtIndex(i).enumValueIndex = (int)compatCopy[i];
                            }
                            so.ApplyModifiedProperties();
                        }
                        if (number > 0) SetPadNumber(inst, number);
                        Undo.DestroyObjectImmediate(go);
                        farmSwapped++;
                    }
                    boxes = new List<DockingPadTriggerBox>(
                        station.GetComponentsInChildren<DockingPadTriggerBox>(true));
                }

                // --- Скейлы: родитель не масштабирован -> единицы ---
                foreach (var box in boxes)
                {
                    if (box == null) continue;
                    var parent = box.transform.parent;
                    var lossy = parent != null ? parent.lossyScale : Vector3.one;
                    bool parentScaled = Mathf.Abs(lossy.x - 1f) > 0.01f
                        || Mathf.Abs(lossy.y - 1f) > 0.01f
                        || Mathf.Abs(lossy.z - 1f) > 0.01f;
                    if (!parentScaled && box.transform.localScale != Vector3.one)
                    {
                        box.transform.localScale = Vector3.one;
                        EditorUtility.SetDirty(box.gameObject);
                        scaleFixed++;
                    }
                }

                // --- Примум: ряды по классам с отступами вокруг старого кластера ---
                if (isPrimium && boxes.Count > 0)
                    LayoutPrimiumRows(station, boxes);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);
            Debug.Log($"[DockPad] Repair done: scaleFixed={scaleFixed} farmSwappedToLight={farmSwapped} saved={saved}. Дальше: ребейк FO-каталога.");
        }

        private static int ParsePadNumber(string padId)
        {
            if (string.IsNullOrEmpty(padId)) return 0;
            int i = padId.Length - 1;
            while (i >= 0 && char.IsDigit(padId[i])) i--;
            return int.TryParse(padId.Substring(i + 1), out int n) ? n : 0;
        }

        // Ряды Примума (локальные координаты станции, пад: забор -Z, парк за забором):
        // хвост (park back) и фронт (deck front) по классам из геометрии префабов.
        private static void LayoutPrimiumRows(
            ProjectC.Docking.Network.DockStationController station,
            List<DockingPadTriggerBox> boxes)
        {
            // Якорь — центроид старых позиций (локально).
            Vector3 centroid = Vector3.zero;
            foreach (var b in boxes) centroid += b.transform.localPosition;
            centroid /= Mathf.Max(1, boxes.Count);

            // tail = расстояние от origin до конца парка, front = до переднего края плиты
            var groups = new Dictionary<ShipFlightClass, List<DockingPadTriggerBox>>();
            foreach (var b in boxes)
            {
                if (!groups.TryGetValue(b.PadShipClass, out var list))
                    groups[b.PadShipClass] = list = new List<DockingPadTriggerBox>();
                list.Add(b);
            }

            var rowPlan = new (ShipFlightClass cls, float step, float tail, float front, int perRow)[]
            {
                (ShipFlightClass.Light,   48f,  37f,  8f,  8),
                (ShipFlightClass.Medium,  60f,  99f, 22f,  6),
                (ShipFlightClass.Heavy,  115f, 159f, 38f,  7),
                (ShipFlightClass.HeavyII,235f, 388f, 95f,  2),
            };

            // Собираем ряды в порядке классов; между рядами зазор 25м между хвостом и фронтом.
            var rows = new System.Collections.Generic.List<(List<DockingPadTriggerBox> pads, float step, float tail, float front)>();
            foreach (var plan in rowPlan)
            {
                if (!groups.TryGetValue(plan.cls, out var list) || list.Count == 0) continue;
                for (int i = 0; i < list.Count; i += plan.perRow)
                    rows.Add((list.GetRange(i, System.Math.Min(plan.perRow, list.Count - i)), plan.step, plan.tail, plan.front));
            }

            float totalDepth = 0f;
            for (int i = 0; i < rows.Count; i++)
            {
                totalDepth += rows[i].tail + rows[i].front;
                if (i + 1 < rows.Count) totalDepth += 25f;
            }

            float z = centroid.z + totalDepth * 0.5f - rows[0].front;
            foreach (var row in rows)
            {
                float rowWidth = (row.pads.Count - 1) * row.step;
                float x = centroid.x - rowWidth * 0.5f;
                foreach (var pad in row.pads)
                {
                    var t = pad.transform;
                    t.localPosition = new Vector3(x, t.localPosition.y, z);
                    t.localRotation = Quaternion.identity;
                    EditorUtility.SetDirty(pad.gameObject);
                    x += row.step;
                }
                z -= row.front + row.tail + 25f;
            }
            Debug.Log($"[DockPad] Primium rows laid out: {rows.Count} rows, centroid=({centroid.x:F0},{centroid.z:F0})");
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
