#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.Ship;
using ProjectC.World.Mining;
using ProjectC.World.VoxelMine;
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
        private const string GeneratedDir = "Assets/_Project/Generated/MiningParts";
        private const int StructureLayer = 8; // PRIMUM
        private const int DoorLayer = 10;     // PRIMUM_DOORS

        /// <summary>Канон масштаба Mining_parts: модели импортируются ×1.07 (под героя 1.96 м).</summary>
        public const float ModelScale = 1.07f;

        private const float ShaftFloorHeight = 4f * ModelScale;
        private const int ShaftDefaultFloors = 3;
        private const int ShaftMinFloors = 2;
        private const int ShaftMaxFloors = 6;
        private const int ShaftVariantCount = ShaftMaxFloors - ShaftMinFloors; // 2F..6F без 3F (он же PM_MINE_SHAFT)

        // Габариты комнаты-грота в базовых (до ×1.07) единицах.
        public const float GrottoRoomWidth = 9f;
        public const float GrottoRoomDepth = 9f;
        public const float GrottoRoomHeight = 4.5f;
        public const float GrottoWallThickness = 0.25f;
        public const float GrottoEntranceWidth = 2.2f;
        public const float GrottoEntranceHeight = 2.6f;
        public const float LandingFrontZBase = 3.23f; // z-max AABB PM_MINE_ELEVATOR_LANDING (до ×1.07)

        // T-MINE-GEN02a: в модели PM_MINE_SHAFT_SEGMENT_4M торец ствола — замкнутая
        // коробка: порог y≈0.04..0.21 и перекладина y≈2.05..2.23 (просвет всего 1.84 м).
        // CharacterController (height 1.8 + skin 0.08, stepOffset 0.30) шагает на порог
        // и упирается в перекладину. Вырезаем центральную часть коробки только из
        // коллайдера; боковые стойки, верхний пояс и визуальная геометрия остаются.
        // Координаты локальные, уже с масштабом ×1.07.
        private static readonly Bounds ShaftDoorwayColliderCarve =
            ScaledBounds(0f, 1.17f, 1.485f, 2.24f, 2.34f, 0.34f);

        public static float ScaleValue(float value) => value * ModelScale;
        public static Vector3 ScaleValue(Vector3 value) => value * ModelScale;
        public static float LandingFrontZ => LandingFrontZBase * ModelScale;
        public static float GrottoHalfOuterDepth => (GrottoRoomDepth * 0.5f + GrottoWallThickness) * ModelScale;

        private static Bounds ScaledBounds(float cx, float cy, float cz, float sx, float sy, float sz)
        {
            return new Bounds(new Vector3(cx, cy, cz) * ModelScale, new Vector3(sx, sy, sz) * ModelScale);
        }

        /// <summary>Имя префаба шахты на N этажей; 3 этажа — исторический PM_MINE_SHAFT.</summary>
        public static string ShaftPrefabName(int floors)
        {
            return floors == ShaftDefaultFloors ? "PM_MINE_SHAFT" : "PM_MINE_SHAFT_" + floors + "F";
        }

        /// <summary>
        /// Вернуть имя префаба шахты на N этажей, собрав его при необходимости.
        /// Нужно генератору сайтов, чтобы не зависеть от ручного запуска сборщика.
        /// </summary>
        public static string EnsureShaftVariant(int floors)
        {
            floors = Mathf.Clamp(floors, ShaftMinFloors, ShaftMaxFloors);
            string name = ShaftPrefabName(floors);
            string path = PrefabDir + "/" + name + ".prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null)
                return name;

            var problems = new List<string>();
            if (BuildShaftVariant(floors, name, problems))
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            Report(problems, "Достроена шахта " + name);
            return name;
        }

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

        /// <summary>
        /// Эталонные габариты префаба (renderers, локальное пространство корня).
        /// Ловят регрессии вида «модель уехала на +9 м» или «ось перевернулась»:
        /// проверяются и размер, и центр AABB.
        /// </summary>
        private static readonly Dictionary<string, Bounds> ExpectedBounds =
            new Dictionary<string, Bounds>(StringComparer.Ordinal)
            {
                { "PM_MINE_HOUSE_CNT_1F",     ScaledBounds(0f, 1.53f, 0.34f, 6.30f, 3.06f, 3.68f) },
                { "PM_MINE_TUNNEL_SEGMENT_4M", ScaledBounds(2f, 1.46f, 0f, 4.24f, 2.92f, 4.00f) },
                { "PM_MINE_TUNNEL_ENTRANCE",   ScaledBounds(-0.5f, 2.04f, 0f, 2.40f, 4.07f, 5.40f) },
                { "PM_MINE_TUNNEL_END",        ScaledBounds(-0.42f, 1.71f, 0f, 1.40f, 3.58f, 4.30f) },
                { "PM_MINE_RAIL_STRAIGHT_4M",  ScaledBounds(2f, 0.15f, 0f, 4.24f, 0.29f, 1.90f) },
                { "PM_MINE_RAIL_BUMPER",       ScaledBounds(0.15f, 0.49f, 0f, 0.56f, 0.97f, 1.60f) },
                { "PM_MINE_CART",              ScaledBounds(0f, 0.96f, 0f, 1.70f, 1.34f, 1.44f) },
                { "PM_MINE_SHAFT_SEGMENT_4M",  ScaledBounds(0f, 2f, -0.01f, 3.21f, 4.00f, 3.21f) },
                { "PM_MINE_SHAFT_BASE",        ScaledBounds(0f, -0.18f, 0f, 4.40f, 0.85f, 4.40f) },
                { "PM_MINE_SHAFT_HEAD",        ScaledBounds(0f, 1.01f, 0f, 3.95f, 2.01f, 3.95f) },
                { "PM_MINE_ELEVATOR_LANDING",  ScaledBounds(0f, 0.80f, 2.39f, 3.63f, 3.08f, 1.68f) },
                { "PM_MINE_ELEVATOR_CAR",      ScaledBounds(0f, 1.29f, 0.18f, 2.42f, 2.59f, 2.81f) },
                { "PM_MINE_PROP_BARREL",       ScaledBounds(0f, 0.50f, 0f, 0.72f, 1.00f, 0.71f) },
                { "PM_MINE_PROP_CHEST",        ScaledBounds(0f, 0.39f, -0.01f, 1.30f, 0.79f, 0.69f) },
                { "PM_MINE_PROP_CRATE",        ScaledBounds(0f, 0.47f, 0f, 0.90f, 0.90f, 0.94f) },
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

            if (BuildGrottoRoom(problems)) built++;
            if (BuildShaftVariant(ShaftDefaultFloors, "PM_MINE_SHAFT", problems)) built++;
            for (int floors = ShaftMinFloors; floors <= ShaftMaxFloors; floors++)
            {
                if (floors == ShaftDefaultFloors) continue; // 3F уже собран как PM_MINE_SHAFT
                if (BuildShaftVariant(floors, ShaftPrefabName(floors), problems)) built++;
            }
            if (BuildRailRun(problems)) built++;
            if (BuildTunnelRun(problems)) built++;

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Report(problems, $"Собрано префабов: {built}/{Parts.Length + 4 + ShaftVariantCount}. Папка: {PrefabDir}");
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
            ValidateGrotto(problems);
            for (int floors = ShaftMinFloors; floors <= ShaftMaxFloors; floors++)
            {
                if (floors == ShaftDefaultFloors) continue;
                ValidateComposed(ShaftPrefabName(floors), problems);
            }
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

                importer.globalScale = ModelScale;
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

                // Коллайдеры собираются последними: к этому моменту подвижные узлы
                // (створки, крышка, колёса, шкив) уже вынесены на свои пивоты.
                BuildColliders(root, part.Name, problems);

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
            so.FindProperty("wheelRadius").floatValue = 0.22f * ModelScale;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(mover);
        }

        private static void BuildElevatorCar(GameObject root, List<string> problems)
        {
            AddRigidbody(root, false);
            var car = root.AddComponent<MiningElevatorCar>();
            var so = new SerializedObject(car);
            so.FindProperty("moveSpeed").floatValue = 8f;
            so.FindProperty("smoothTime").floatValue = 0.55f;
            so.FindProperty("doorCloseDelay").floatValue = 0.9f;
            so.FindProperty("openStartFloorDoors").boolValue = true;
            so.FindProperty("interactionRadius").floatValue = 3.6f * ModelScale;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(car);
        }

        private static void BuildCallPanel(GameObject root)
        {
            var go = new GameObject("CallPanel");
            go.layer = DoorLayer;
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = new Vector3(1.36f, 1.55f, 1.96f) * ModelScale;
            var panel = go.AddComponent<MiningElevatorCallPanel>();
            var so = new SerializedObject(panel);
            so.FindProperty("interactionRadius").floatValue = 2.6f * ModelScale;
            so.ApplyModifiedPropertiesWithoutUndo();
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
            zone.transform.localPosition = spec.ZoneCenter * ModelScale;
            zone.transform.localRotation = Quaternion.identity;

            var collider = zone.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.center = Vector3.zero;
            collider.size = spec.ZoneSize * ModelScale;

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

        // --- Коллайдеры ------------------------------------------------------

        /// <summary>
        /// Один статический MeshCollider на всю неподвижную геометрию префаба
        /// (вместо коллайдера на каждом меше) + отдельные коллайдеры на подвижные
        /// узлы, которые крутятся/сдвигаются на своих пивотах.
        ///
        /// Зачем: CharacterController не любит десятки соседних non-convex мешей
        /// (лишние sweep-тесты на стыках), а шахта из 9-12 мешей на этаж давала
        /// до 60 коллайдеров на один префаб.
        /// </summary>
        private static void BuildColliders(GameObject root, string partName, List<string> problems)
        {
            EnsureFolder(GeneratedDir);

            var allPivots = new List<Transform>();
            var movingPivots = new List<Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root.transform) continue;
                if (IsUnderNestedPrefabInstance(t, root.transform)) continue;
                if (!t.name.StartsWith("Pivot_", StringComparison.Ordinal)) continue;
                allPivots.Add(t);
                if (IsDecorativePivot(t.name)) continue;
                movingPivots.Add(t);
            }

            // 1) Статика: всё, что не лежит под подвижным пивотом.
            var staticFilters = new List<MeshFilter>();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                if (IsUnderNestedPrefabInstance(mf.transform, root.transform)) continue;
                if (IsUnderAny(mf.transform, allPivots)) continue;
                staticFilters.Add(mf);
            }

            if (staticFilters.Count == 0)
            {
                problems.Add(partName + ": нет статических мешей для коллайдера");
            }
            else
            {
                var go = new GameObject("StaticCollider");
                go.layer = StructureLayer;
                go.transform.SetParent(root.transform, false);
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = CombineToAsset(root.transform, staticFilters,
                    partName + "_StaticCollider", problems,
                    partName == "PM_MINE_SHAFT_SEGMENT_4M" ? ShaftDoorwayColliderCarve : (Bounds?)null);
                mc.convex = false;
                mc.cookingOptions = MeshColliderCookingOptions.CookForFasterSimulation
                                    | MeshColliderCookingOptions.EnableMeshCleaning
                                    | MeshColliderCookingOptions.WeldColocatedVertices
                                    | MeshColliderCookingOptions.UseFastMidphase;
            }

            // 2) Подвижные узлы: один коллайдер на пивот, чтобы он ехал/вращался вместе с ним.
            foreach (var pivot in movingPivots)
            {
                var filters = new List<MeshFilter>();
                foreach (var mf in pivot.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh != null) filters.Add(mf);
                if (filters.Count == 0) continue;

                var mc = pivot.gameObject.AddComponent<MeshCollider>();
                // Меш считаем В ПРОСТРАНСТВЕ ПИВОТА: иначе Transform пивота
                // применится к нему повторно и коллайдер уедет от створки.
                Mesh mesh = CombineToAsset(pivot, filters,
                    partName + "_" + pivot.name + "_Collider", problems);
                mc.sharedMesh = mesh;
                // Створки/крышка — тонкие панели: выпуклая оболочка дешевле и стабильнее.
                mc.convex = mesh != null && mesh.vertexCount <= 255;
            }
        }

        private static bool IsUnderAny(Transform t, List<Transform> roots)
        {
            for (Transform cur = t; cur != null; cur = cur.parent)
                if (roots.Contains(cur)) return true;
            return false;
        }

        private static bool IsUnderNestedPrefabInstance(Transform t, Transform root)
        {
            for (Transform cur = t; cur != null && cur != root; cur = cur.parent)
                if (PrefabUtility.IsAnyPrefabInstanceRoot(cur.gameObject))
                    return true;
            return false;
        }

        /// <summary>Колёса и шкив — декор: собственный коллайдер им не нужен.</summary>
        private static bool IsDecorativePivot(string pivotName)
        {
            return pivotName.StartsWith("Pivot_HeadSheave", StringComparison.Ordinal)
                   || pivotName.StartsWith("Pivot_Wheel_", StringComparison.Ordinal);
        }

        /// <summary>
        /// Склеить меши в локальное пространство корня и сохранить как Mesh-ассет
        /// (ассет переживает перезапуск редактора, в отличие от рантайм-меша).
        /// </summary>
        private static Mesh CombineToAsset(Transform root, List<MeshFilter> filters,
            string assetName, List<string> problems, Bounds? removeTrianglesIn = null)
        {
            var vertices = new List<Vector3>(1024);
            var triangles = new List<int>(2048);
            Matrix4x4 toRoot = root.worldToLocalMatrix;

            foreach (var mf in filters)
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null) continue;

                Vector3[] verts = mesh.vertices;
                Matrix4x4 matrix = toRoot * mf.transform.localToWorldMatrix;
                int offset = vertices.Count;
                for (int i = 0; i < verts.Length; i++)
                    vertices.Add(matrix.MultiplyPoint3x4(verts[i]));

                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    int[] indices = mesh.GetTriangles(sub);
                    for (int i = 0; i + 2 < indices.Length; i += 3)
                    {
                        int a = offset + indices[i];
                        int b = offset + indices[i + 1];
                        int c = offset + indices[i + 2];
                        if (removeTrianglesIn.HasValue)
                        {
                            Vector3 centroid = (vertices[a] + vertices[b] + vertices[c]) / 3f;
                            if (removeTrianglesIn.Value.Contains(centroid))
                                continue;
                        }
                        triangles.Add(a);
                        triangles.Add(b);
                        triangles.Add(c);
                    }
                }
            }

            if (triangles.Count == 0)
            {
                problems.Add(assetName + ": не удалось собрать треугольники");
                return null;
            }

            string path = GeneratedDir + "/" + assetName + ".asset";
            Mesh asset = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (asset == null)
            {
                asset = new Mesh { name = assetName };
                AssetDatabase.CreateAsset(asset, path);
            }

            asset.Clear();
            asset.indexFormat = vertices.Count > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            asset.SetVertices(vertices);
            asset.SetTriangles(triangles, 0, true);
            asset.RecalculateBounds();
            EditorUtility.SetDirty(asset);
            return asset;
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

        /// <summary>
        /// Собрать шахту процедурного лифта на заданное число этажей.
        /// Этажи идут шагом 4 м, площадка каждого этажа — своя (пивот на полу этажа).
        /// </summary>
        private static bool BuildShaftVariant(int floors, string prefabName, List<string> problems)
        {
            floors = Mathf.Clamp(floors, ShaftMinFloors, ShaftMaxFloors);
            var root = new GameObject(prefabName);
            root.layer = StructureLayer;
            try
            {
                var landings = new Transform[floors];

                InstantiatePart("PM_MINE_SHAFT_BASE", root.transform, Vector3.zero, "Base", problems);

                var floorsRoot = new GameObject("Floors").transform;
                floorsRoot.SetParent(root.transform, false);
                var landingsRoot = new GameObject("Landings").transform;
                landingsRoot.SetParent(root.transform, false);

                var car = InstantiatePart("PM_MINE_ELEVATOR_CAR", root.transform,
                    Vector3.zero, "Car", problems);
                var carComponent = car != null ? car.GetComponent<MiningElevatorCar>() : null;

                for (int i = 0; i < floors; i++)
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
                    new Vector3(0f, floors * ShaftFloorHeight, 0f), "Head", problems);

                var shaft = root.AddComponent<MiningElevatorShaft>();
                var so = new SerializedObject(shaft);
                so.FindProperty("floorHeight").floatValue = ShaftFloorHeight;
                so.FindProperty("floorCount").intValue = floors;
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

                string path = PrefabDir + "/" + prefabName + ".prefab";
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
                problems.Add("Ошибка сборки " + prefabName + ": " + ex.Message);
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
                        new Vector3(i * 4f * ModelScale, 0f, 0f), "Rail_" + i, problems);
                }

                MiningRailPath path = AddRailPath(root, 0.9f * ModelScale, 11.1f * ModelScale, problems);
                var cart = InstantiatePart("PM_MINE_CART", root.transform,
                    new Vector3(0.9f * ModelScale, 0f, 0f), "Cart", problems);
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
                        new Vector3(i * 4f * ModelScale, 0f, 0f), "Segment_" + i, problems);
                }
                InstantiatePart("PM_MINE_TUNNEL_END", root.transform,
                    new Vector3(12f * ModelScale, 0f, 0f), "End", problems);

                InstantiatePart("PM_MINE_PROP_BARREL", root.transform,
                    new Vector3(2.4f, 0f, -1.02f) * ModelScale, "Prop_Barrel", problems);
                InstantiatePart("PM_MINE_PROP_CHEST", root.transform,
                    new Vector3(6.6f, 0f, 1.05f) * ModelScale, "Prop_Chest", problems);
                InstantiatePart("PM_MINE_PROP_CRATE", root.transform,
                    new Vector3(9.4f, 0f, -0.92f) * ModelScale, "Prop_Crate", problems);

                MiningRailPath path = AddRailPath(root, 1.3f * ModelScale, 10.4f * ModelScale, problems);
                var cart = InstantiatePart("PM_MINE_CART", root.transform,
                    new Vector3(1.3f * ModelScale, 0f, 0f), "Cart", problems);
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

        // ---------------------------------------------------------------- grotto

        private const string MaterialConcrete = "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat";
        private const string MaterialSteelDark = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat";
        private const string MaterialSteelSafety = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Safety.mat";
        private const string MaterialIronRust = "Assets/_Project/Materials/Iron/M_PC_IronRust.mat";
        private const string MaterialLantern = "Assets/_Project/Materials/Lantern/M_PC_Lantern.mat";

        /// <summary>
        /// Закрытая комната-грот под шахтой: пол, стены, потолок, проём под площадку
        /// лифта на -Z, свет, пропсы и якорь портала. Собирается из примитивов с
        /// материалами проекта + вложенных префабов пропсов.
        /// </summary>
        private static bool BuildGrottoRoom(List<string> problems)
        {
            const string prefabName = "PM_MINE_GROTTO_ROOM";
            var root = new GameObject(prefabName);
            root.layer = StructureLayer;
            try
            {
                float w = GrottoRoomWidth * ModelScale;
                float d = GrottoRoomDepth * ModelScale;
                float h = GrottoRoomHeight * ModelScale;
                float wallT = GrottoWallThickness * ModelScale;
                float doorW = GrottoEntranceWidth * ModelScale;
                float doorH = GrottoEntranceHeight * ModelScale;
                float slabT = 0.30f * ModelScale;

                Material concrete = LoadRequiredMaterial(MaterialConcrete, problems);
                Material steelDark = LoadRequiredMaterial(MaterialSteelDark, problems);
                Material steelSafety = LoadRequiredMaterial(MaterialSteelSafety, problems);
                Material ironRust = LoadRequiredMaterial(MaterialIronRust, problems);
                Material lantern = LoadRequiredMaterial(MaterialLantern, problems);

                Transform shell = CreateGroup(root.transform, "Shell");

                AddBox(shell, "Floor", new Vector3(0f, -slabT * 0.5f, 0f),
                    new Vector3(w + wallT * 2f, slabT, d + wallT * 2f), concrete);
                AddBox(shell, "Ceiling", new Vector3(0f, h + slabT * 0.5f, 0f),
                    new Vector3(w + wallT * 2f, slabT, d + wallT * 2f), steelDark);
                AddBox(shell, "Wall_Left", new Vector3(-(w * 0.5f + wallT * 0.5f), h * 0.5f, 0f),
                    new Vector3(wallT, h, d), concrete);
                AddBox(shell, "Wall_Right", new Vector3(w * 0.5f + wallT * 0.5f, h * 0.5f, 0f),
                    new Vector3(wallT, h, d), concrete);
                AddBox(shell, "Wall_Back", new Vector3(0f, h * 0.5f, d * 0.5f + wallT * 0.5f),
                    new Vector3(w + wallT * 2f, h, wallT), concrete);

                float sideW = Mathf.Max(0.2f, (w - doorW) * 0.5f);
                float frontZ = -(d * 0.5f + wallT * 0.5f);
                AddBox(shell, "Wall_Front_L",
                    new Vector3(-(doorW * 0.5f + sideW * 0.5f), h * 0.5f, frontZ),
                    new Vector3(sideW, h, wallT), concrete);
                AddBox(shell, "Wall_Front_R",
                    new Vector3(doorW * 0.5f + sideW * 0.5f, h * 0.5f, frontZ),
                    new Vector3(sideW, h, wallT), concrete);
                if (h > doorH)
                {
                    AddBox(shell, "Wall_Front_Top",
                        new Vector3(0f, doorH + (h - doorH) * 0.5f, frontZ),
                        new Vector3(doorW, h - doorH, wallT), concrete);
                }

                // Стальная обвязка проёма и рёбра комнаты.
                float trim = 0.16f * ModelScale;
                float trimZ = -(d * 0.5f + wallT * 0.5f);
                AddBox(shell, "DoorFrame_L",
                    new Vector3(-(doorW * 0.5f + trim * 0.5f), doorH * 0.5f, trimZ),
                    new Vector3(trim, doorH, wallT * 1.12f), steelSafety);
                AddBox(shell, "DoorFrame_R",
                    new Vector3(doorW * 0.5f + trim * 0.5f, doorH * 0.5f, trimZ),
                    new Vector3(trim, doorH, wallT * 1.12f), steelSafety);
                AddBox(shell, "DoorFrame_Top",
                    new Vector3(0f, doorH + trim * 0.5f, trimZ),
                    new Vector3(doorW + trim * 2f, trim, wallT * 1.12f), steelSafety);

                float pillar = 0.28f * ModelScale;
                float pillarX = w * 0.5f - pillar * 0.5f;
                float pillarZ = d * 0.5f - pillar * 0.5f;
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        AddBox(shell, "Rib_" + (sx < 0 ? "L" : "R") + (sz < 0 ? "F" : "B"),
                            new Vector3(sx * pillarX, h * 0.5f, sz * pillarZ),
                            new Vector3(pillar, h, pillar), steelDark);
                    }
                }

                float beamY = h - 0.18f * ModelScale;
                for (int i = -1; i <= 1; i++)
                {
                    AddBox(shell, "CeilingBeam_" + (i + 1),
                        new Vector3(0f, beamY, i * 2.6f * ModelScale),
                        new Vector3(w, 0.18f * ModelScale, 0.18f * ModelScale), steelDark);
                }

                Transform props = CreateGroup(root.transform, "Props");
                var chest = InstantiatePart("PM_MINE_PROP_CHEST", props,
                    new Vector3(-2.9f, 0f, 2.7f) * ModelScale, "Prop_Chest", problems);
                if (chest != null) chest.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                InstantiatePart("PM_MINE_PROP_CRATE", props,
                    new Vector3(3.0f, 0f, 2.6f) * ModelScale, "Prop_Crate_1", problems);
                InstantiatePart("PM_MINE_PROP_CRATE", props,
                    new Vector3(-3.25f, 0f, 0.35f) * ModelScale, "Prop_Crate_2", problems);
                var barrel1 = InstantiatePart("PM_MINE_PROP_BARREL", props,
                    new Vector3(3.35f, 0f, -0.9f) * ModelScale, "Prop_Barrel_1", problems);
                if (barrel1 != null) barrel1.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                InstantiatePart("PM_MINE_PROP_BARREL", props,
                    new Vector3(2.75f, 0f, -3.05f) * ModelScale, "Prop_Barrel_2", problems);

                // Тёплые потолочные светильники + точечный свет.
                Transform lights = CreateGroup(root.transform, "Lights");
                float lampY = h - 0.10f * ModelScale;
                AddLightFixture(lights, "Lamp_1", new Vector3(-2.3f * ModelScale, lampY, 0.4f * ModelScale),
                    new Vector3(0.85f, 0.12f, 0.34f) * ModelScale, lantern);
                AddLightFixture(lights, "Lamp_2", new Vector3(2.3f * ModelScale, lampY, 0.4f * ModelScale),
                    new Vector3(0.85f, 0.12f, 0.34f) * ModelScale, lantern);

                // Площадка под будущий портал в воксельную шахту.
                Vector3 portalLocal = new Vector3(0f, 0f, 2.35f) * ModelScale;
                AddBox(shell, "PortalPad", portalLocal + Vector3.up * (0.02f * ModelScale),
                    new Vector3(1.55f, 0.04f, 1.55f) * ModelScale, steelSafety);
                var anchorGo = new GameObject("PortalAnchor");
                anchorGo.layer = StructureLayer;
                anchorGo.transform.SetParent(root.transform, false);
                anchorGo.transform.localPosition = portalLocal;
                anchorGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                var anchor = anchorGo.AddComponent<MinePortalAnchor>();
                var anchorSo = new SerializedObject(anchor);
                anchorSo.FindProperty("_pairId").stringValue = "";
                anchorSo.FindProperty("_anchorId").stringValue = "";
                anchorSo.FindProperty("_side").enumValueIndex = (int)PortalSide.Surface;
                anchorSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(anchor);

                BuildColliders(root, prefabName, problems);

                string prefabPath = PrefabDir + "/" + prefabName + ".prefab";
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
                problems.Add("Ошибка сборки " + prefabName + ": " + ex.Message);
                return false;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static Material LoadRequiredMaterial(string path, List<string> problems)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
                problems.Add("Нет материала: " + path);
            return mat;
        }

        private static Transform CreateGroup(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.layer = StructureLayer;
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static GameObject AddBox(Transform parent, string name, Vector3 localPosition,
            Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = StructureLayer;
            var collider = go.GetComponent<Collider>();
            if (collider != null)
                UnityEngine.Object.DestroyImmediate(collider);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = size;
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null && material != null)
                renderer.sharedMaterial = material;
            return go;
        }

        private static void AddLightFixture(Transform parent, string name, Vector3 localPosition,
            Vector3 size, Material material)
        {
            AddBox(parent, name, localPosition, size, material);
            var lightGo = new GameObject(name + "_Light");
            lightGo.layer = StructureLayer;
            lightGo.transform.SetParent(parent, false);
            lightGo.transform.localPosition = localPosition + Vector3.down * (0.20f * ModelScale);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.80f, 0.58f, 1f);
            light.intensity = 2.6f;
            light.range = 12f * ModelScale;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.Auto;
        }

        // ---------------------------------------------------------------- validate

        private static void ValidatePrefab(GameObject prefab, PartSpec spec, List<string> problems)
        {
            int renderers = 0;
            int missing = 0;

            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                renderers++;
                foreach (var m in r.sharedMaterials)
                    if (m == null) missing++;
            }

            var meshColliders = prefab.GetComponentsInChildren<MeshCollider>(true);
            int colliders = meshColliders.Length;
            int emptyColliders = 0;
            int colliderTriangles = 0;
            foreach (var mc in meshColliders)
            {
                if (mc.sharedMesh == null)
                {
                    emptyColliders++;
                    continue;
                }

                colliderTriangles += mc.sharedMesh.triangles.Length / 3;
            }

            var staticCollider = prefab.transform.Find("StaticCollider");
            bool hasStatic = staticCollider != null && staticCollider.GetComponent<MeshCollider>() != null;

            // Подвижные узлы: пивоты створок/крышки/колёс должны иметь собственный коллайдер.
            int movingPivots = 0;
            int missingMoving = 0;
            foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("Pivot_", StringComparison.Ordinal)) continue;
                if (IsDecorativePivot(t.name)) continue;
                if (t.GetComponentsInChildren<MeshFilter>(true).Length == 0) continue;
                movingPivots++;
                if (t.GetComponent<MeshCollider>() == null) missingMoving++;
            }

            var doors = prefab.GetComponentsInChildren<DoorController>(true);
            var arrow = prefab.GetComponentInChildren<MiningCartMover>(true);
            var car = prefab.GetComponentInChildren<MiningElevatorCar>(true);
            var spin = prefab.GetComponentInChildren<MiningSheaveSpin>(true);
            var callPanel = prefab.GetComponentInChildren<MiningElevatorCallPanel>(true);

            if (renderers == 0) problems.Add(spec.Name + ": нет рендереров");
            if (missing > 0) problems.Add(spec.Name + ": пустых слотов материалов " + missing);
            if (!hasStatic) problems.Add(spec.Name + ": нет StaticCollider (общий статический меш-коллайдер)");
            if (emptyColliders > 0) problems.Add(spec.Name + ": пустых MeshCollider " + emptyColliders);
            if (missingMoving > 0)
                problems.Add(spec.Name + ": без коллайдера подвижных пивотов " + missingMoving + "/" + movingPivots);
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

            Bounds bounds = ComputeBounds(prefab);
            if (ExpectedBounds.TryGetValue(spec.Name, out Bounds expected))
                CheckBounds(spec.Name, bounds, expected, problems);

            MiningPartsColliderValidator.ValidateColliderSetup(prefab, spec.Name, problems, true);

            if (renderers > 0 && missing == 0 && hasStatic)
            {
                problems.Add("[ok] " + spec.Name + " (renderers " + renderers +
                             ", colliders " + colliders + " (" + colliderTriangles + " tris)" +
                             ", bounds " + bounds.size.x.ToString("F2") + "x" +
                             bounds.size.y.ToString("F2") + "x" + bounds.size.z.ToString("F2") + ")");
            }
        }

        private static void CheckBounds(string name, Bounds actual, Bounds expected, List<string> problems)
        {
            Vector3 dc = actual.center - expected.center;
            Vector3 ds = actual.size - expected.size;
            bool badCenter = Mathf.Abs(dc.x) > 0.15f || Mathf.Abs(dc.y) > 0.25f || Mathf.Abs(dc.z) > 0.15f;
            bool badSize = Mathf.Abs(ds.x) > 0.2f || Mathf.Abs(ds.y) > 0.2f || Mathf.Abs(ds.z) > 0.2f;
            if (!badCenter && !badSize) return;

            problems.Add(name + ": AABB не совпадает с эталоном — центр " + Fmt(actual.center) +
                         " (ожидался " + Fmt(expected.center) + "), размер " + Fmt(actual.size) +
                         " (ожидался " + Fmt(expected.size) + "). Проверьте пивот/оси модели.");
        }

        private static string Fmt(Vector3 v)
        {
            return "(" + v.x.ToString("F2") + "," + v.y.ToString("F2") + "," + v.z.ToString("F2") + ")";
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

            if (name.StartsWith("PM_MINE_SHAFT", StringComparison.Ordinal))
            {
                var shaft = prefab.GetComponent<MiningElevatorShaft>();
                var car = prefab.GetComponentInChildren<MiningElevatorCar>(true);
                int landings = 0;
                foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("Landing_")) landings++;
                int doors = prefab.GetComponentsInChildren<DoorController>(true).Length;
                int expectedFloors = shaft != null ? shaft.FloorCount : 0;

                if (shaft == null) problems.Add(name + ": нет MiningElevatorShaft");
                if (car == null) problems.Add(name + ": нет MiningElevatorCar");
                if (landings != expectedFloors)
                    problems.Add(name + ": площадок " + landings + ", этажей " + expectedFloors);
                if (doors != expectedFloors)
                    problems.Add(name + ": ворот " + doors + ", этажей " + expectedFloors);
                problems.Add("[ok] " + name + " (nested " + nestedPrefabs + ", landings " +
                             landings + ", doors " + doors + ", floors " + expectedFloors + ")");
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

        private static void ValidateGrotto(List<string> problems)
        {
            const string name = "PM_MINE_GROTTO_ROOM";
            string path = PrefabDir + "/" + name + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                problems.Add("Нет префаба: " + path);
                return;
            }

            int renderers = 0;
            int missingMaterials = 0;
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                renderers++;
                foreach (var m in r.sharedMaterials)
                    if (m == null) missingMaterials++;
            }

            int lights = prefab.GetComponentsInChildren<Light>(true).Length;
            int nested = 0;
            foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
                if (t != prefab.transform && PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject))
                    nested++;
            Transform staticChild = prefab.transform.Find("StaticCollider");
            bool hasStatic = staticChild != null && staticChild.GetComponent<MeshCollider>() != null;
            bool hasAnchor = prefab.GetComponentInChildren<MinePortalAnchor>(true) != null;

            if (renderers == 0) problems.Add(name + ": нет рендереров");
            if (missingMaterials > 0) problems.Add(name + ": пустых слотов материалов " + missingMaterials);
            if (lights < 2) problems.Add(name + ": потолочных светильников " + lights + ", ожидалось 2");
            if (nested < 4) problems.Add(name + ": вложенных пропсов " + nested + ", ожидалось ≥4");
            if (!hasAnchor) problems.Add(name + ": нет MinePortalAnchor");

            Bounds bounds = ComputeBounds(prefab);
            if (bounds.size.x < GrottoRoomWidth * ModelScale ||
                bounds.size.y < GrottoRoomHeight * ModelScale ||
                bounds.size.z < GrottoRoomDepth * ModelScale)
            {
                problems.Add(name + ": габарит комнаты меньше проектного — " +
                             Fmt(bounds.size) + ", ожидался не меньше " +
                             Fmt(new Vector3(GrottoRoomWidth, GrottoRoomHeight, GrottoRoomDepth) * ModelScale));
            }

            MiningPartsColliderValidator.ValidateColliderSetup(prefab, name, problems, true);
            if (renderers > 0 && missingMaterials == 0 && hasStatic && hasAnchor && lights >= 2)
            {
                problems.Add("[ok] " + name + " (renderers " + renderers + ", props " + nested +
                             ", lights " + lights + ", bounds " + bounds.size.x.ToString("F2") + "x" +
                             bounds.size.y.ToString("F2") + "x" + bounds.size.z.ToString("F2") + ")");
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
