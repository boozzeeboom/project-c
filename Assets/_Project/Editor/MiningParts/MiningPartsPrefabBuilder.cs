#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.Ship;
using ProjectC.World.Mining;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.MiningParts
{
    /// <summary>
    /// T-MINE-GEN01: импорт FBX набора MiningParts и сборка префабов.
    ///
    /// Канон импорта (как у T-FARMPARTS01/T-VEIL01/T-WTRP01):
    ///   axis_forward=-Z, axis_up=Y, FBX_SCALE_NONE, global_scale=1,
    ///   useFileUnits/useFileScale, bakeAxisConversion=false.
    ///
    /// Префабы: Assets/_Project/Prefabs/Mining_parts.
    /// Модели:  Assets/_Project/Art/Models/MiningParts.
    /// Материалы: процедурные M_PC_* проекта (Steel/Iron/Plate/Wood/Lantern/Glass/Concrete/Terrain/Plastic).
    /// Двери: DoorController (HingedSingle / SlidingDouble), слои 8/10.
    ///
    /// Меню: ProjectC/World/Mining Parts/1. Import FBX + Build Prefabs
    ///       ProjectC/World/Mining Parts/2. Validate Prefabs
    /// </summary>
    public static class MiningPartsPrefabBuilder
    {
        private const string ModelDir = "Assets/_Project/Art/Models/MiningParts";
        private const string PrefabDir = "Assets/_Project/Prefabs/Mining_parts";
        private const int StructureLayer = 8; // PRIMUM
        private const int DoorLayer = 10;     // PRIMUM_DOORS

        private const float ShaftFloorHeight = 4f;
        private const int ShaftDefaultFloors = 3;

        // ---------------------------------------------------------------- spec

        private sealed class DoorSpec
        {
            public string ZoneName;
            public DoorController.DoorType Type;
            public string PrefixA;
            public string PrefixB;
            public Vector3 ZoneCenter;
            public Vector3 ZoneSize;
            public float OpenAngle = 95f;
            public DoorController.HingeSide HingeSide = DoorController.HingeSide.Right;
            public DoorController.SlideSide SlideSide = DoorController.SlideSide.Right;
            public float OpenDuration = 0.9f;
        }

        private sealed class PartSpec
        {
            public readonly string Name;
            public readonly DoorSpec[] Doors;
            public readonly bool Cart;
            public readonly bool Car;
            public readonly bool Sheave;
            public readonly bool CallPanel;

            public PartSpec(string name, DoorSpec[] doors = null, bool cart = false,
                bool car = false, bool sheave = false, bool callPanel = false)
            {
                Name = name;
                Doors = doors ?? Array.Empty<DoorSpec>();
                Cart = cart;
                Car = car;
                Sheave = sheave;
                CallPanel = callPanel;
            }
        }

        private static DoorSpec Hinge(string zone, string prefix, Vector3 center, Vector3 size,
            float angle = 95f, DoorController.HingeSide side = DoorController.HingeSide.Right)
        {
            return new DoorSpec
            {
                ZoneName = zone,
                Type = DoorController.DoorType.HingedSingle,
                PrefixA = prefix,
                ZoneCenter = center,
                ZoneSize = size,
                OpenAngle = angle,
                HingeSide = side,
                OpenDuration = 0.9f,
            };
        }

        private static DoorSpec SlideDouble(string zone, string left, string right,
            Vector3 center, Vector3 size, float duration)
        {
            return new DoorSpec
            {
                ZoneName = zone,
                Type = DoorController.DoorType.SlidingDouble,
                PrefixA = left,
                PrefixB = right,
                ZoneCenter = center,
                ZoneSize = size,
                OpenDuration = duration,
            };
        }

        private static readonly PartSpec[] Parts =
        {
            new PartSpec("PM_MINE_HOUSE_CNT_1F", new[]
            {
                Hinge("DoorZone", "DoorLeaf",
                    new Vector3(1.15f, 1.25f, 1.47f), new Vector3(1.40f, 2.20f, 0.50f)),
            }),

            new PartSpec("PM_MINE_TUNNEL_SEGMENT_4M"),
            new PartSpec("PM_MINE_TUNNEL_ENTRANCE"),
            new PartSpec("PM_MINE_TUNNEL_END"),
            new PartSpec("PM_MINE_RAIL_STRAIGHT_4M"),
            new PartSpec("PM_MINE_RAIL_BUMPER"),
            new PartSpec("PM_MINE_CART", cart: true),

            new PartSpec("PM_MINE_SHAFT_SEGMENT_4M"),
            new PartSpec("PM_MINE_SHAFT_BASE"),
            new PartSpec("PM_MINE_SHAFT_HEAD", sheave: true),

            new PartSpec("PM_MINE_ELEVATOR_LANDING", new[]
            {
                SlideDouble("GateZone", "GateLeaf_L", "GateLeaf_R",
                    new Vector3(0f, 1.14f, 1.64f), new Vector3(2.20f, 2.30f, 0.40f), 0.9f),
            }, callPanel: true),

            new PartSpec("PM_MINE_ELEVATOR_CAR", car: true),

            new PartSpec("PM_MINE_PROP_BARREL"),
            new PartSpec("PM_MINE_PROP_CHEST", new[]
            {
                Hinge("ChestZone", "Lid",
                    new Vector3(0f, 0.40f, 0f), new Vector3(1.40f, 0.90f, 0.90f),
                    -105f, DoorController.HingeSide.Top),
            }),
            new PartSpec("PM_MINE_PROP_CRATE"),
        };

        private static readonly string[] WheelNames =
        {
            "Wheel_FL", "Wheel_FR", "Wheel_BL", "Wheel_BR",
        };

        // ---------------------------------------------------------------- menu

        [MenuItem("ProjectC/World/Mining Parts/1. Import FBX + Build Prefabs", false, 430)]
        public static void ImportAndBuild()
        {
            ConfigureImportsOnly();
            BuildOnly();
        }

        /// <summary>Только настройка импорта FBX (триггерит переимпорт/domain reload).</summary>
        [MenuItem("ProjectC/World/Mining Parts/0. Configure Import Only", false, 429)]
        public static void ConfigureImportsOnly()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[MiningParts] Остановите Play Mode перед импортом FBX.");
                return;
            }

            var problems = new List<string>();
            ConfigureImporters(problems);
            AssetDatabase.Refresh();
            Report(problems, "Настройки импорта FBX применены.");
        }

        /// <summary>Только сборка префабов (без переимпорта FBX).</summary>
        public static void BuildOnly()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[MiningParts] Остановите Play Mode перед сборкой префабов.");
                return;
            }

            var problems = new List<string>();
            EnsureFolder(PrefabDir);

            int built = 0;
            foreach (var part in Parts)
            {
                if (BuildPrefab(part, problems))
                    built++;
            }

            if (BuildShaft(problems)) built++;
            if (BuildRailRun(problems)) built++;
            if (BuildTunnelRun(problems)) built++;

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Report(problems, $"Собрано префабов: {built}/{Parts.Length + 3}. Папка: {PrefabDir}");
        }

        [MenuItem("ProjectC/World/Mining Parts/2. Validate Prefabs", false, 431)]
        public static void ValidateAll()
        {
            var problems = new List<string>();
            foreach (var part in Parts)
            {
                string path = PrefabDir + "/" + part.Name + ".prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                {
                    problems.Add("Нет префаба: " + path);
                    continue;
                }

                ValidatePrefab(prefab, part, problems);
            }

            ValidateComposed("PM_MINE_SHAFT", problems);
            ValidateComposed("PM_MINE_RAIL_RUN_12M", problems);
            ValidateComposed("PM_MINE_TUNNEL_RUN_12M", problems);

            Report(problems, "Проверка префабов Mining_parts завершена.");
        }

        // ---------------------------------------------------------------- import

        private static void ConfigureImporters(List<string> problems)
        {
            foreach (var part in Parts)
            {
                string fbxPath = ModelDir + "/" + part.Name + ".fbx";
                var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (importer == null)
                {
                    problems.Add("Нет ModelImporter: " + fbxPath);
                    continue;
                }

                importer.globalScale = 1f;
                importer.useFileUnits = true;
                importer.useFileScale = true;
                importer.bakeAxisConversion = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.importAnimation = false;
                importer.animationType = ModelImporterAnimationType.None;
                importer.importVisibility = false;
                importer.importBlendShapes = false;
                importer.meshCompression = ModelImporterMeshCompression.Off;
                importer.isReadable = false;
                importer.weldVertices = true;
                importer.generateSecondaryUV = false;
                importer.addCollider = false;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
                importer.SaveAndReimport();

                importer.SearchAndRemapMaterials(ModelImporterMaterialName.BasedOnMaterialName,
                                                ModelImporterMaterialSearch.Everywhere);
                importer.SaveAndReimport();
            }
        }

        // ---------------------------------------------------------------- prefab

        private static bool BuildPrefab(PartSpec part, List<string> problems)
        {
            string fbxPath = ModelDir + "/" + part.Name + ".fbx";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (model == null)
            {
                problems.Add("Не загрузилась модель: " + fbxPath);
                return false;
            }

            var root = new GameObject(part.Name);
            root.layer = StructureLayer;
            try
            {
                var instance = UnityEngine.Object.Instantiate(model);
                instance.name = "Model";
                instance.layer = StructureLayer;
                instance.transform.SetParent(root.transform, false);

                foreach (var c in instance.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(c);
                foreach (var rb in instance.GetComponentsInChildren<Rigidbody>(true))
                    UnityEngine.Object.DestroyImmediate(rb);
                foreach (var an in instance.GetComponentsInChildren<Animator>(true))
                    UnityEngine.Object.DestroyImmediate(an);

                SetLayer(instance, StructureLayer);
                AssignMaterials(instance, problems);
                AddMeshColliders(instance);

                foreach (var doorSpec in part.Doors)
                    BuildDoor(root.transform, instance.transform, doorSpec, problems);

                if (part.Cart)
                    BuildCart(root, instance, problems);
                if (part.Car)
                    BuildElevatorCar(root, problems);
                if (part.Sheave)
                    BuildSheave(root, instance, problems);
                if (part.CallPanel)
                    BuildCallPanel(root);

                string prefabPath = PrefabDir + "/" + part.Name + ".prefab";
                var saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                if (saved == null)
                {
                    problems.Add("Не сохранился префаб: " + prefabPath);
                    return false;
                }

                problems.Add("[ok] " + prefabPath);
                return true;
            }
            catch (Exception ex)
            {
                problems.Add("Ошибка сборки " + part.Name + ": " + ex.Message);
                return false;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void BuildCart(GameObject root, GameObject instance, List<string> problems)
        {
            AddRigidbody(root, true);
            var mover = root.AddComponent<MiningCartMover>();

            var pivots = new List<Transform>(WheelNames.Length);
            foreach (string wheelName in WheelNames)
            {
                Transform wheel = FindDeep(instance.transform, wheelName);
                if (wheel == null)
                {
                    problems.Add("Вагонетка: не найдено колесо " + wheelName);
                    continue;
                }

                Transform pivot = CreatePivot(root.transform, wheel, "Pivot_" + wheelName);
                wheel.SetParent(pivot, true);
                SetLayer(pivot.gameObject, StructureLayer);
                pivots.Add(pivot);
            }

            var so = new SerializedObject(mover);
            SerializedProperty wheels = so.FindProperty("wheelPivots");
            wheels.arraySize = pivots.Count;
            for (int i = 0; i < pivots.Count; i++)
                wheels.GetArrayElementAtIndex(i).objectReferenceValue = pivots[i];
            so.FindProperty("speed").floatValue = 1.8f;
            so.FindProperty("wheelRadius").floatValue = 0.22f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(mover);
        }

        private static void BuildElevatorCar(GameObject root, List<string> problems)
        {
            AddRigidbody(root, false);
            var car = root.AddComponent<MiningElevatorCar>();
            EditorUtility.SetDirty(car);
        }

        private static void BuildCallPanel(GameObject root)
        {
            var go = new GameObject("CallPanel");
            go.layer = DoorLayer;
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = new Vector3(1.36f, 1.55f, 1.96f);
            var panel = go.AddComponent<MiningElevatorCallPanel>();
            EditorUtility.SetDirty(panel);
        }

        private static void BuildSheave(GameObject root, GameObject instance, List<string> problems)
        {
            Transform sheave = FindDeep(instance.transform, "HeadSheave");
            if (sheave == null)
            {
                problems.Add("Оголовок: не найден HeadSheave");
                return;
            }

            Transform pivot = CreatePivot(root.transform, sheave, "Pivot_HeadSheave");
            SetLayer(pivot.gameObject, StructureLayer);
            var spin = pivot.gameObject.AddComponent<MiningSheaveSpin>();
            var so = new SerializedObject(spin);
            so.FindProperty("degreesPerSecond").floatValue = 40f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(spin);
        }

        private static void BuildDoor(Transform root, Transform model, DoorSpec spec, List<string> problems)
        {
            var zone = new GameObject(spec.ZoneName);
            zone.layer = DoorLayer;
            zone.transform.SetParent(root, false);
            zone.transform.localPosition = spec.ZoneCenter;
            zone.transform.localRotation = Quaternion.identity;

            var collider = zone.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.center = Vector3.zero;
            collider.size = spec.ZoneSize;

            var door = zone.AddComponent<DoorController>();
            var so = new SerializedObject(door);

            switch (spec.Type)
            {
                case DoorController.DoorType.HingedSingle:
                {
                    var leaves = FindLeaves(model, spec.PrefixA);
                    if (leaves.Count == 0)
                    {
                        problems.Add(spec.ZoneName + ": не найдена створка " + spec.PrefixA);
                        break;
                    }

                    var pivot = CreatePivot(root, leaves[0], "Pivot_" + spec.ZoneName);
                    foreach (var leaf in leaves)
                        leaf.SetParent(pivot, true);
                    SetLayer(pivot.gameObject, DoorLayer);

                    so.FindProperty("doorType").enumValueIndex = (int)DoorController.DoorType.HingedSingle;
                    so.FindProperty("hingePivot").objectReferenceValue = pivot;
                    so.FindProperty("hingePanel").objectReferenceValue = leaves[0];
                    so.FindProperty("hingeSide").enumValueIndex = (int)spec.HingeSide;
                    so.FindProperty("openAngle").floatValue = spec.OpenAngle;
                    break;
                }

                case DoorController.DoorType.SlidingDouble:
                {
                    var left = FindLeaves(model, spec.PrefixA);
                    var right = FindLeaves(model, spec.PrefixB);
                    if (left.Count == 0 || right.Count == 0)
                    {
                        problems.Add(spec.ZoneName + ": не найдены створки " + spec.PrefixA + "/" + spec.PrefixB);
                        break;
                    }

                    var leftPivot = CreatePivot(root, left[0], "Pivot_" + spec.PrefixA);
                    foreach (var leaf in left)
                        leaf.SetParent(leftPivot, true);

                    var rightPivot = CreatePivot(root, right[0], "Pivot_" + spec.PrefixB);
                    foreach (var leaf in right)
                        leaf.SetParent(rightPivot, true);

                    SetLayer(leftPivot.gameObject, DoorLayer);
                    SetLayer(rightPivot.gameObject, DoorLayer);

                    so.FindProperty("doorType").enumValueIndex = (int)DoorController.DoorType.SlidingDouble;
                    so.FindProperty("leftPanel").objectReferenceValue = leftPivot;
                    so.FindProperty("rightPanel").objectReferenceValue = rightPivot;
                    so.FindProperty("doubleAxis").enumValueIndex =
                        (int)DoorController.DoubleSlideAxis.X_Horizontal;
                    so.FindProperty("doubleDistanceMode").enumValueIndex =
                        (int)DoorController.OpenDistanceMode.AutoBySize;
                    break;
                }
            }

            so.FindProperty("openDuration").floatValue = spec.OpenDuration;
            so.FindProperty("autoCloseDelay").floatValue = 0f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(door);
        }

        private static List<Transform> FindLeaves(Transform model, string prefix)
        {
            var result = new List<Transform>();
            if (string.IsNullOrEmpty(prefix)) return result;
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == prefix || t.name.StartsWith(prefix + "_", StringComparison.Ordinal))
                    result.Add(t);
            }
            return result;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name)
                    return t;
            }
            return null;
        }

        private static Transform CreatePivot(Transform root, Transform panel, string name)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(root, false);
            pivot.position = panel.position;
            pivot.rotation = Quaternion.identity;
            pivot.localScale = Vector3.one;
            return pivot;
        }

        private static void AddRigidbody(GameObject root, bool allowYaw)
        {
            var rb = root.GetComponent<Rigidbody>();
            if (rb == null)
                rb = root.AddComponent<Rigidbody>();

            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.None;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.constraints = allowYaw
                ? RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ
                : RigidbodyConstraints.FreezeRotation;
            EditorUtility.SetDirty(rb);
        }

        private static void AssignMaterials(GameObject instance, List<string> problems)
        {
            var map = BuildMaterialMap();
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                var mats = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var current = mats[i];
                    if (current == null)
                    {
                        problems.Add(renderer.name + ": пустой слот материала " + i);
                        continue;
                    }

                    if (!map.TryGetValue(current.name, out string path))
                    {
                        string key = current.name;
                        int space = key.IndexOf(' ');
                        if (space > 0) key = key.Substring(0, space);
                        if (!map.TryGetValue(key, out path))
                        {
                            problems.Add(renderer.name + ": нет маппинга для материала " + current.name);
                            continue;
                        }
                    }

                    var target = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (target == null)
                    {
                        problems.Add("Нет целевого материала: " + path);
                        continue;
                    }

                    if (mats[i] != target)
                    {
                        mats[i] = target;
                        changed = true;
                    }
                }

                if (changed) renderer.sharedMaterials = mats;
            }
        }

        private static Dictionary<string, string> BuildMaterialMap()
        {
            return new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "M_PC_Steel_v2", "Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat" },
                { "M_PC_Steel_v2_Dark", "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat" },
                { "M_PC_Steel_v2_Safety", "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Safety.mat" },
                { "M_PC_IronRust", "Assets/_Project/Materials/Iron/M_PC_IronRust.mat" },
                { "M_PC_Plate", "Assets/_Project/Materials/Plate/M_PC_Plate.mat" },
                { "M_PC_Wood_Dark", "Assets/_Project/Materials/Wood/M_PC_Wood_Dark.mat" },
                { "M_PC_Wood_Ochre", "Assets/_Project/Materials/Wood/M_PC_Wood_Ochre.mat" },
                { "M_PC_Lantern", "Assets/_Project/Materials/Lantern/M_PC_Lantern.mat" },
                { "M_PC_Glass_Green", "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Green.mat" },
                { "M_PC_Concrete", "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat" },
                { "M_PC_Terrain", "Assets/_Project/Materials/Terrain/M_PC_Terrain.mat" },
                { "M_PC_Plastic_Rubber", "Assets/_Project/Materials/Plastic/M_PC_Plastic_Rubber.mat" },
            };
        }

        private static void AddMeshColliders(GameObject instance)
        {
            foreach (var mf in instance.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                if (mf.GetComponent<Collider>() != null) continue;
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;
            }
        }

        private static void SetLayer(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayer(child.gameObject, layer);
        }

        // ---------------------------------------------------------------- composed

        private static GameObject LoadPart(string name)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + name + ".prefab");
        }

        private static GameObject InstantiatePart(string name, Transform parent, Vector3 localPos,
            string instanceName, List<string> problems)
        {
            var asset = LoadPart(name);
            if (asset == null)
            {
                problems.Add("Нет префаба для сборки: " + name);
                return null;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.name = instanceName;
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            return go;
        }

        private static bool BuildShaft(List<string> problems)
        {
            var root = new GameObject("PM_MINE_SHAFT");
            root.layer = StructureLayer;
            try
            {
                var landings = new Transform[ShaftDefaultFloors];

                InstantiatePart("PM_MINE_SHAFT_BASE", root.transform, Vector3.zero, "Base", problems);

                var floorsRoot = new GameObject("Floors").transform;
                floorsRoot.SetParent(root.transform, false);
                var landingsRoot = new GameObject("Landings").transform;
                landingsRoot.SetParent(root.transform, false);

                var car = InstantiatePart("PM_MINE_ELEVATOR_CAR", root.transform,
                    Vector3.zero, "Car", problems);
                var carComponent = car != null ? car.GetComponent<MiningElevatorCar>() : null;

                for (int i = 0; i < ShaftDefaultFloors; i++)
                {
                    float y = i * ShaftFloorHeight;
                    InstantiatePart("PM_MINE_SHAFT_SEGMENT_4M", floorsRoot,
                        new Vector3(0f, y, 0f), "Segment_" + i, problems);
                    var landing = InstantiatePart("PM_MINE_ELEVATOR_LANDING", landingsRoot,
                        new Vector3(0f, y, 0f), "Landing_" + i, problems);
                    landings[i] = landing != null ? landing.transform : null;

                    if (landing != null)
                    {
                        var panel = landing.GetComponentInChildren<MiningElevatorCallPanel>(true);
                        if (panel != null)
                        {
                            var panelSo = new SerializedObject(panel);
                            panelSo.FindProperty("car").objectReferenceValue = carComponent;
                            panelSo.FindProperty("floorIndex").intValue = i;
                            panelSo.ApplyModifiedPropertiesWithoutUndo();
                            EditorUtility.SetDirty(panel);
                        }
                    }
                }

                var head = InstantiatePart("PM_MINE_SHAFT_HEAD", root.transform,
                    new Vector3(0f, ShaftDefaultFloors * ShaftFloorHeight, 0f), "Head", problems);

                var shaft = root.AddComponent<MiningElevatorShaft>();
                var so = new SerializedObject(shaft);
                so.FindProperty("floorHeight").floatValue = ShaftFloorHeight;
                so.FindProperty("floorCount").intValue = ShaftDefaultFloors;
                so.FindProperty("startFloor").intValue = 0;
                so.FindProperty("car").objectReferenceValue = carComponent;
                so.FindProperty("floorRoot").objectReferenceValue = floorsRoot;
                so.FindProperty("headAnchor").objectReferenceValue = head != null ? head.transform : null;
                so.FindProperty("segmentPrefab").objectReferenceValue = LoadPart("PM_MINE_SHAFT_SEGMENT_4M");
                so.FindProperty("landingPrefab").objectReferenceValue = LoadPart("PM_MINE_ELEVATOR_LANDING");

                SerializedProperty arr = so.FindProperty("landings");
                arr.arraySize = landings.Length;
                for (int i = 0; i < landings.Length; i++)
                    arr.GetArrayElementAtIndex(i).objectReferenceValue = landings[i];

                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(shaft);

                if (carComponent != null)
                {
                    var carSo = new SerializedObject(carComponent);
                    carSo.FindProperty("shaft").objectReferenceValue = shaft;
                    carSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(carComponent);
                }

                string path = PrefabDir + "/PM_MINE_SHAFT.prefab";
                if (PrefabUtility.SaveAsPrefabAsset(root, path) == null)
                {
                    problems.Add("Не сохранился префаб: " + path);
                    return false;
                }

                problems.Add("[ok] " + path);
                return true;
            }
            catch (Exception ex)
            {
                problems.Add("Ошибка сборки PM_MINE_SHAFT: " + ex.Message);
                return false;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static MiningRailPath AddRailPath(GameObject root, float fromX, float toX, List<string> problems)
        {
            var path = root.AddComponent<MiningRailPath>();
            var a = new GameObject("Waypoint_A");
            a.transform.SetParent(root.transform, false);
            a.transform.localPosition = new Vector3(fromX, 0f, 0f);
            var b = new GameObject("Waypoint_B");
            b.transform.SetParent(root.transform, false);
            b.transform.localPosition = new Vector3(toX, 0f, 0f);

            var so = new SerializedObject(path);
            SerializedProperty arr = so.FindProperty("waypoints");
            arr.arraySize = 2;
            arr.GetArrayElementAtIndex(0).objectReferenceValue = a.transform;
            arr.GetArrayElementAtIndex(1).objectReferenceValue = b.transform;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(path);
            return path;
        }

        private static void WireCart(GameObject cart, MiningRailPath path, float startOffset)
        {
            if (cart == null) return;
            var mover = cart.GetComponent<MiningCartMover>();
            if (mover == null) return;

            var so = new SerializedObject(mover);
            so.FindProperty("path").objectReferenceValue = path;
            so.FindProperty("startOffset").floatValue = startOffset;
            so.FindProperty("mode").enumValueIndex = (int)MiningCartMover.TravelMode.PingPong;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(mover);
        }

        private static bool BuildRailRun(List<string> problems)
        {
            var root = new GameObject("PM_MINE_RAIL_RUN_12M");
            root.layer = StructureLayer;
            try
            {
                for (int i = 0; i < 3; i++)
                {
                    InstantiatePart("PM_MINE_RAIL_STRAIGHT_4M", root.transform,
                        new Vector3(i * 4f, 0f, 0f), "Rail_" + i, problems);
                }

                MiningRailPath path = AddRailPath(root, 0.9f, 11.1f, problems);
                var cart = InstantiatePart("PM_MINE_CART", root.transform,
                    new Vector3(0.9f, 0f, 0f), "Cart", problems);
                WireCart(cart, path, 0f);

                string prefabPath = PrefabDir + "/PM_MINE_RAIL_RUN_12M.prefab";
                if (PrefabUtility.SaveAsPrefabAsset(root, prefabPath) == null)
                {
                    problems.Add("Не сохранился префаб: " + prefabPath);
                    return false;
                }

                problems.Add("[ok] " + prefabPath);
                return true;
            }
            catch (Exception ex)
            {
                problems.Add("Ошибка сборки PM_MINE_RAIL_RUN_12M: " + ex.Message);
                return false;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static bool BuildTunnelRun(List<string> problems)
        {
            var root = new GameObject("PM_MINE_TUNNEL_RUN_12M");
            root.layer = StructureLayer;
            try
            {
                InstantiatePart("PM_MINE_TUNNEL_ENTRANCE", root.transform, Vector3.zero, "Entrance", problems);
                for (int i = 0; i < 3; i++)
                {
                    InstantiatePart("PM_MINE_TUNNEL_SEGMENT_4M", root.transform,
                        new Vector3(i * 4f, 0f, 0f), "Segment_" + i, problems);
                }
                InstantiatePart("PM_MINE_TUNNEL_END", root.transform,
                    new Vector3(12f, 0f, 0f), "End", problems);

                InstantiatePart("PM_MINE_PROP_BARREL", root.transform,
                    new Vector3(2.4f, 0f, -1.02f), "Prop_Barrel", problems);
                InstantiatePart("PM_MINE_PROP_CHEST", root.transform,
                    new Vector3(6.6f, 0f, 1.05f), "Prop_Chest", problems);
                InstantiatePart("PM_MINE_PROP_CRATE", root.transform,
                    new Vector3(9.4f, 0f, -0.92f), "Prop_Crate", problems);

                MiningRailPath path = AddRailPath(root, 1.3f, 10.4f, problems);
                var cart = InstantiatePart("PM_MINE_CART", root.transform,
                    new Vector3(1.3f, 0f, 0f), "Cart", problems);
                WireCart(cart, path, 0f);

                string prefabPath = PrefabDir + "/PM_MINE_TUNNEL_RUN_12M.prefab";
                if (PrefabUtility.SaveAsPrefabAsset(root, prefabPath) == null)
                {
                    problems.Add("Не сохранился префаб: " + prefabPath);
                    return false;
                }

                problems.Add("[ok] " + prefabPath);
                return true;
            }
            catch (Exception ex)
            {
                problems.Add("Ошибка сборки PM_MINE_TUNNEL_RUN_12M: " + ex.Message);
                return false;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        // ---------------------------------------------------------------- validate

        private static void ValidatePrefab(GameObject prefab, PartSpec spec, List<string> problems)
        {
            int renderers = 0;
            int missing = 0;
            int colliders = 0;

            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                renderers++;
                foreach (var m in r.sharedMaterials)
                    if (m == null) missing++;
            }

            foreach (var c in prefab.GetComponentsInChildren<MeshCollider>(true))
                colliders++;

            var doors = prefab.GetComponentsInChildren<DoorController>(true);
            var arrow = prefab.GetComponentInChildren<MiningCartMover>(true);
            var car = prefab.GetComponentInChildren<MiningElevatorCar>(true);
            var spin = prefab.GetComponentInChildren<MiningSheaveSpin>(true);
            var callPanel = prefab.GetComponentInChildren<MiningElevatorCallPanel>(true);

            if (renderers == 0) problems.Add(spec.Name + ": нет рендереров");
            if (missing > 0) problems.Add(spec.Name + ": пустых слотов материалов " + missing);
            if (colliders == 0) problems.Add(spec.Name + ": нет MeshCollider");
            if (doors.Length != spec.Doors.Length)
                problems.Add(spec.Name + ": дверей " + doors.Length + ", ожидалось " + spec.Doors.Length);
            if (spec.Cart && arrow == null) problems.Add(spec.Name + ": нет MiningCartMover");
            if (spec.Car && car == null) problems.Add(spec.Name + ": нет MiningElevatorCar");
            if (spec.Sheave && spin == null) problems.Add(spec.Name + ": нет MiningSheaveSpin");
            if (spec.CallPanel && callPanel == null) problems.Add(spec.Name + ": нет MiningElevatorCallPanel");

            foreach (var door in doors)
            {
                var errors = new List<string>();
                var warnings = new List<string>();
                door.GetSetupIssues(errors, warnings);
                foreach (var e in errors) problems.Add(spec.Name + "/" + door.name + ": " + e);
                foreach (var w in warnings) problems.Add("[warn] " + spec.Name + "/" + door.name + ": " + w);
            }

            if (renderers > 0 && missing == 0 && colliders > 0)
            {
                Bounds b = ComputeBounds(prefab);
                problems.Add("[ok] " + spec.Name + " (renderers " + renderers +
                             ", colliders " + colliders + ", bounds " +
                             b.size.x.ToString("F2") + "x" + b.size.y.ToString("F2") + "x" +
                             b.size.z.ToString("F2") + ")");
            }
        }

        private static void ValidateComposed(string name, List<string> problems)
        {
            string path = PrefabDir + "/" + name + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                problems.Add("Нет префаба: " + path);
                return;
            }

            int nestedPrefabs = 0;
            foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
            {
                if (PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject))
                    nestedPrefabs++;
            }

            if (name == "PM_MINE_SHAFT")
            {
                var shaft = prefab.GetComponent<MiningElevatorShaft>();
                var car = prefab.GetComponentInChildren<MiningElevatorCar>(true);
                int landings = 0;
                foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("Landing_")) landings++;
                int doors = prefab.GetComponentsInChildren<DoorController>(true).Length;

                if (shaft == null) problems.Add(name + ": нет MiningElevatorShaft");
                if (car == null) problems.Add(name + ": нет MiningElevatorCar");
                if (landings < ShaftDefaultFloors) problems.Add(name + ": площадок " + landings);
                if (doors < ShaftDefaultFloors) problems.Add(name + ": ворот " + doors);
                problems.Add("[ok] " + name + " (nested " + nestedPrefabs + ", landings " +
                             landings + ", doors " + doors + ")");
            }
            else
            {
                var railPath = prefab.GetComponent<MiningRailPath>();
                var mover = prefab.GetComponentInChildren<MiningCartMover>(true);
                if (railPath == null) problems.Add(name + ": нет MiningRailPath");
                if (mover == null) problems.Add(name + ": нет MiningCartMover");
                problems.Add("[ok] " + name + " (nested " + nestedPrefabs + ", waypoints " +
                             (railPath != null ? railPath.Waypoints.Length : 0) + ")");
            }
        }

        private static Bounds ComputeBounds(GameObject prefab)
        {
            var renderers = prefab.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(Vector3.zero, Vector3.zero);

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        // ---------------------------------------------------------------- util

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string name = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        private static void Report(List<string> problems, string headline)
        {
            var oks = new List<string>();
            var errors = new List<string>();
            foreach (var p in problems)
            {
                if (p.StartsWith("[ok]") || p.StartsWith("[warn]")) oks.Add(p);
                else errors.Add(p);
            }

            Debug.Log("[MiningParts] " + headline + "\n" + string.Join("\n", oks) +
                      (errors.Count > 0 ? "\n--- проблемы ---\n" + string.Join("\n", errors) : ""));
            if (errors.Count > 0)
                Debug.LogError("[MiningParts] проблем: " + errors.Count);
        }
    }
}
#endif
