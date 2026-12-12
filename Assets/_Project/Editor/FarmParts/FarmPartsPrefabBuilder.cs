#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.Ship;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.FarmParts
{
    /// <summary>
    /// T-FARMPARTS01: импорт FBX набора Farm_parts и сборка префабов.
    ///
    /// Канон импорта (как у T-VEIL01/T-WTRP01):
    ///   axis_forward=-Z, axis_up=Y, FBX_SCALE_NONE, global_scale=1,
    ///   useFileUnits/useFileScale, bakeAxisConversion=false.
    /// В Unity приходит поворот X≈270° и масштаб ×100 — это норма, компенсируется useFileScale.
    ///
    /// Префабы: Assets/_Project/Prefabs/Farm_parts.
    /// Материалы: процедурные M_PC_* проекта; варианты M_FRMPT_* — в Materials/FarmParts.
    /// Двери: DoorController (HingedSingle / SlidingDouble / SlidingSingle), слои 8/10.
    ///
    /// Меню: ProjectC/World/Farm Parts/1. Import FBX + Build Prefabs
    ///       ProjectC/World/Farm Parts/2. Validate Prefabs
    /// </summary>
    public static class FarmPartsPrefabBuilder
    {
        private const string ModelDir = "Assets/_Project/Art/Models/FarmParts";
        private const string PrefabDir = "Assets/_Project/Prefabs/Farm_parts";
        private const string MaterialDir = "Assets/_Project/Materials/FarmParts";
        private const int StructureLayer = 8; // PRIMUM
        private const int DoorLayer = 10;     // PRIMUM_DOORS

        private const string BaseSteel = "Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat";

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
            // Пространственный подбор створки по точке шарнира (Unity, оси корня):
            // у новых зданий все створки в FBX под одним префиксом DoorLeaf_*.
            public Vector3 HingePos;
            public bool UseSpatialHinge;
        }

        private sealed class PartSpec
        {
            public readonly string Name;
            public readonly DoorSpec[] Doors;

            public PartSpec(string name, params DoorSpec[] doors)
            {
                Name = name;
                Doors = doors ?? Array.Empty<DoorSpec>();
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

        private static DoorSpec SpatialHinge(string zone, Vector3 center, Vector3 size, Vector3 hingePos,
            DoorController.HingeSide side = DoorController.HingeSide.Right)
        {
            return new DoorSpec
            {
                ZoneName = zone,
                Type = DoorController.DoorType.HingedSingle,
                PrefixA = "DoorLeaf",
                ZoneCenter = center,
                ZoneSize = size,
                OpenAngle = 95f,
                HingeSide = side,
                OpenDuration = 0.9f,
                HingePos = hingePos,
                UseSpatialHinge = true,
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

        private static DoorSpec SlideSingle(string zone, string prefix, Vector3 center, Vector3 size,
            float duration, DoorController.SlideSide side)
        {
            return new DoorSpec
            {
                ZoneName = zone,
                Type = DoorController.DoorType.SlidingSingle,
                PrefixA = prefix,
                ZoneCenter = center,
                ZoneSize = size,
                OpenDuration = duration,
                SlideSide = side,
            };
        }

        private static readonly PartSpec[] Parts =
        {
            new PartSpec("PM_FRM_PT_HOUSE_CNT_1F",
                Hinge("DoorZone", "DoorLeaf",
                    new Vector3(2.525f, 1.31f, 1.54f), new Vector3(1.16f, 2.20f, 0.36f))),

            new PartSpec("PM_FRM_PT_HOUSE_CNT_2F",
                Hinge("DoorZone_Lower", "DoorLower",
                    new Vector3(2.50f, 1.31f, 1.54f), new Vector3(1.16f, 2.20f, 0.36f)),
                Hinge("DoorZone_Upper", "DoorUpper",
                    new Vector3(-1.40f, 4.51f, 1.54f), new Vector3(1.16f, 2.20f, 0.36f))),

            new PartSpec("PM_FRM_PT_PLATFORM"),
            new PartSpec("PM_FRM_PT_PLATFORM_SUPPORT"),
            new PartSpec("PM_FRM_PT_PLATFORM_RECT_12X8"),
            new PartSpec("PM_FRM_PT_PLATFORM_RECT_18X12"),
            new PartSpec("PM_FRM_PT_PLATFORM_RECT_24X16"),
            new PartSpec("PM_FRM_PT_DOCKING_PAD"),

            new PartSpec("PM_FRM_PT_WAREHOUSE_2F",
                SlideDouble("DoorZone_Hangar", "HangarLeaf_R", "HangarLeaf_L",
                    new Vector3(0f, 2.86f, 6.08f), new Vector3(8.26f, 5.36f, 0.60f), 1.40f),
                Hinge("DoorZone_Personnel", "PersonDoor",
                    new Vector3(-7.00f, 1.31f, 6.04f), new Vector3(1.12f, 2.22f, 0.36f))),

            new PartSpec("PM_FRM_PT_PRODUCTION",
                SlideSingle("DoorZone_Main", "ProdDoor",
                    new Vector3(0f, 2.56f, 6.62f), new Vector3(6.22f, 4.76f, 0.60f),
                    1.60f, DoorController.SlideSide.Right),
                Hinge("DoorZone_Personnel", "ProdPersonDoor",
                    new Vector3(-6.00f, 1.31f, 6.53f), new Vector3(1.12f, 2.22f, 0.36f))),

            new PartSpec("PM_FRM_PT_BRIDGE_6M"),
            new PartSpec("PM_FRM_PT_BRIDGE_12M"),
            new PartSpec("PM_FRM_PT_STAIRS_35"),
            new PartSpec("PM_FRM_PROP_CRATE_L"),
            new PartSpec("PM_FRM_PROP_CRATE_S"),
            new PartSpec("PM_FRM_PROP_BARREL"),
            new PartSpec("PM_FRM_PROP_CONTAINER_S"),
            new PartSpec("PM_FRM_PROP_PALLET"),

            // ---- T-FARMGEN02 v2 (build_farm_parts_v2.py): здания ----
            // Зоны дверей: центр из farm_parts_v2_colliders.json (Blender->Unity (-x,z,-y)),
            // размер с запасом как у старых (+0.16/+0.10, глубина 0.36); шарниры — door_leaf(...) в скрипте.
            new PartSpec("PM_FRM_PT_WORKSHOP_8X6",
                SpatialHinge("DoorZone", new Vector3(1.50f, 1.19f, 3.06f), new Vector3(1.16f, 2.20f, 0.36f),
                    new Vector3(1.97f, 0.16f, 3.10f))),
            new PartSpec("PM_FRM_PT_GREENHOUSE_12X8",
                SpatialHinge("DoorZone", new Vector3(0f, 1.19f, 4.06f), new Vector3(1.16f, 2.20f, 0.36f),
                    new Vector3(0.48f, 0.16f, 4.08f))),
            new PartSpec("PM_FRM_PT_SAWMILL_12X8"),
            new PartSpec("PM_FRM_PT_ORCHARD_DOME",
                SpatialHinge("DoorZone", new Vector3(0f, 1.14f, 4.56f), new Vector3(1.16f, 2.10f, 0.36f),
                    new Vector3(0.50f, 0.16f, 4.46f))),
            new PartSpec("PM_FRM_PT_BARN_12X8",
                SpatialHinge("DoorZone_BigL", new Vector3(1.80f, 1.34f, 4.06f), new Vector3(1.32f, 2.50f, 0.36f),
                    new Vector3(2.38f, 0.16f, 4.10f), DoorController.HingeSide.Right),
                SpatialHinge("DoorZone_BigR", new Vector3(0.60f, 1.34f, 4.06f), new Vector3(1.32f, 2.50f, 0.36f),
                    new Vector3(0.02f, 0.16f, 4.10f), DoorController.HingeSide.Left),
                SpatialHinge("DoorZone_Personnel", new Vector3(-3.00f, 1.19f, 4.06f), new Vector3(1.11f, 2.20f, 0.36f),
                    new Vector3(-2.55f, 0.16f, 4.10f), DoorController.HingeSide.Right)),
            new PartSpec("PM_FRM_PT_COOP_6X4",
                SpatialHinge("DoorZone", new Vector3(0f, 0.94f, 2.06f), new Vector3(0.96f, 1.70f, 0.36f),
                    new Vector3(0.38f, 0.16f, 2.10f))),
            new PartSpec("PM_FRM_PT_APIARY_SHED_6X4"),
            new PartSpec("PM_FRM_PT_COOPERAGE_8X6"),

            // ---- T-FARMGEN02 v2: пропсы ----
            new PartSpec("PM_FRM_PROP_FENCE_4M"),
            new PartSpec("PM_FRM_PROP_GATE_4M"),
            new PartSpec("PM_FRM_PROP_CROPBED_2X6"),
            new PartSpec("PM_FRM_PROP_FLOWERBED_2X6"),
            new PartSpec("PM_FRM_PROP_TREE_PINE"),
            new PartSpec("PM_FRM_PROP_TREE_OAK"),
            new PartSpec("PM_FRM_PROP_TREE_FRUIT"),
            new PartSpec("PM_FRM_PROP_HIVE"),
            new PartSpec("PM_FRM_PROP_LOGPILE"),
            new PartSpec("PM_FRM_PROP_HAYBALE"),
            new PartSpec("PM_FRM_PROP_SAWMILL_FRAME"),
            new PartSpec("PM_FRM_PROP_LOOM"),
            new PartSpec("PM_FRM_PROP_BAKERY_OVEN"),
            new PartSpec("PM_FRM_PROP_DAIRY_BOXES"),
            new PartSpec("PM_FRM_PROP_WORKBENCH"),
            new PartSpec("PM_FRM_PROP_DRYING_RACK"),
            new PartSpec("PM_FRM_PROP_HONEY_CRATE"),
            new PartSpec("PM_FRM_PROP_WOOL_BALE"),
            new PartSpec("PM_FRM_PROP_FRUIT_CRATE"),
            new PartSpec("PM_FRM_PROP_TROUGH"),
            new PartSpec("PM_FRM_PROP_SMOKER"),
        };

        // ---------------------------------------------------------------- menu

        [MenuItem("ProjectC/World/Farm Parts/1. Import FBX + Build Prefabs", false, 420)]
        public static void ImportAndBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[FarmParts] Остановите Play Mode перед импортом и сборкой префабов.");
                return;
            }

            var problems = new List<string>();
            EnsureFolder(PrefabDir);
            EnsureFolder(MaterialDir);
            CreateMaterialVariants(problems);
            ConfigureImporters(problems);
            AssetDatabase.Refresh();

            int built = 0;
            foreach (var part in Parts)
            {
                if (BuildPrefab(part, problems))
                    built++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Report(problems, $"Собрано префабов: {built}/{Parts.Length}. Папка: {PrefabDir}");
        }

        [MenuItem("ProjectC/World/Farm Parts/2. Validate Prefabs", false, 421)]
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

            Report(problems, "Проверка префабов Farm_parts завершена.");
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
                // Настилы (площадки) режет генератор ферм, прорезая проёмы в перилах под мостики,
                // лестницы падов и стык двор–склад, — им нужен доступ к вершинам (Read/Write).
                // Дом 2F читаемый рад наружной лестницы: при сборке префаба её треугольники
                // разворачиваются к двери 2-го этажа (FlipHouseStair), а для чтения меша
                // из FBX нужен Read/Write.
                importer.isReadable = part.Name.StartsWith("PM_FRM_PT_PLATFORM") || part.Name == StairFlipPart;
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

        // ---------------------------------------------------------------- materials

        private static void CreateMaterialVariants(List<string> problems)
        {
            var baseSteel = AssetDatabase.LoadAssetAtPath<Material>(BaseSteel);
            if (baseSteel == null)
            {
                problems.Add("Не найден базовый материал: " + BaseSteel);
                return;
            }

            CreateVariant("M_FRMPT_Steel_Teal", baseSteel,
                new Color(0.10f, 0.30f, 0.31f), new Color(0.24f, 0.45f, 0.43f),
                0.58f, 0.66f, problems);
            CreateVariant("M_FRMPT_Steel_Ochre", baseSteel,
                new Color(0.56f, 0.38f, 0.10f), new Color(0.72f, 0.55f, 0.22f),
                0.52f, 0.64f, problems);
        }

        private static void CreateVariant(string name, Material baseMat, Color steel, Color worn,
            float rust, float threshold, List<string> problems)
        {
            string path = MaterialDir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(baseMat);
                mat.name = name;
                AssetDatabase.CreateAsset(mat, path);
            }

            SetColor(mat, "_Steel_Color", steel);
            SetColor(mat, "_Worn_Color", worn);
            SetFloat(mat, "_Rust_Amount", rust);
            SetFloat(mat, "_Rust_Threshold", threshold);
            EditorUtility.SetDirty(mat);
            problems.Add("[ok] материал " + path);
        }

        private static void SetColor(Material m, string prop, Color c)
        {
            if (m.HasProperty(prop)) m.SetColor(prop, c);
        }

        private static void SetFloat(Material m, string prop, float v)
        {
            if (m.HasProperty(prop)) m.SetFloat(prop, v);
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
                FlipHouseStair(instance, root.transform, part.Name, problems);

                foreach (var doorSpec in part.Doors)
                    BuildDoor(root.transform, instance.transform, doorSpec, problems);

                // T-FARMGEN02: семантические боксы COL + LOD1 вместо MeshCollider'ов.
                FarmPartsOptimizer.ApplyCollidersOnRoot(root.transform, part.Name, problems);
                FarmPartsOptimizer.BakeLodOnRoot(root.transform, part.Name, problems);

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
                    var leaves = spec.UseSpatialHinge
                        ? FindLeavesNear(model, spec.HingePos)
                        : FindLeaves(model, spec.PrefixA);
                    if (leaves.Count == 0)
                    {
                        problems.Add(spec.ZoneName + ": не найдена створка " + spec.PrefixA);
                        break;
                    }

                    var pivot = CreatePivot(root, leaves, "Pivot_" + spec.ZoneName);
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

                    var leftPivot = CreatePivot(root, left, "Pivot_" + spec.PrefixA);
                    var rightPivot = CreatePivot(root, right, "Pivot_" + spec.PrefixB);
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

                case DoorController.DoorType.SlidingSingle:
                {
                    var leaves = FindLeaves(model, spec.PrefixA);
                    if (leaves.Count == 0)
                    {
                        problems.Add(spec.ZoneName + ": не найдена створка " + spec.PrefixA);
                        break;
                    }

                    var pivot = CreatePivot(root, leaves, "Pivot_" + spec.PrefixA);
                    SetLayer(pivot.gameObject, DoorLayer);

                    so.FindProperty("doorType").enumValueIndex = (int)DoorController.DoorType.SlidingSingle;
                    so.FindProperty("doorModel").objectReferenceValue = pivot;
                    so.FindProperty("slideSide").enumValueIndex = (int)spec.SlideSide;
                    so.FindProperty("distanceMode").enumValueIndex =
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

        /// <summary>Створки по точке шарнира: mesh-GO створки стоят в точке петли (finish(location=hinge)).
        /// Корень билдера — identity, поэтому world-позиция GO равна координате в осях корня.</summary>
        private static List<Transform> FindLeavesNear(Transform model, Vector3 hingePos)
        {
            var result = new List<Transform>();
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("DoorLeaf", StringComparison.Ordinal)) continue;
                if (Vector3.Distance(t.position, hingePos) < 0.75f) result.Add(t);
            }
            return result;
        }

        private static Transform CreatePivot(Transform root, List<Transform> leaves, string name)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(root, false);
            pivot.position = leaves[0].position;
            pivot.rotation = Quaternion.identity;
            pivot.localScale = Vector3.one;

            foreach (var leaf in leaves)
                leaf.SetParent(pivot, true);

            return pivot;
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

                    if (map.TryGetValue(current.name, out string path))
                    {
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
                    else
                    {
                        problems.Add(renderer.name + ": нет маппинга для материала " + current.name);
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
                { "M_PC_Lantern_Green", "Assets/_Project/Materials/Lantern/M_PC_Lantern_Green.mat" },
                { "M_PC_Glass_Green", "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Green.mat" },
                { "M_PC_Plastic_Rubber", "Assets/_Project/Materials/Plastic/M_PC_Plastic_Rubber.mat" },
                { "M_PC_Concrete", "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat" },
                { "M_FRMPT_Steel_Teal", MaterialDir + "/M_FRMPT_Steel_Teal.mat" },
                { "M_FRMPT_Steel_Ochre", MaterialDir + "/M_FRMPT_Steel_Ochre.mat" },
                { "M_PC_Foliage", "Assets/_Project/Materials/Foliage/M_PC_Foliage.mat" },
                { "M_PC_Bark", "Assets/_Project/Materials/Bark/M_PC_Bark.mat" },
                { "M_PC_Fabric_Canvas", "Assets/_Project/Materials/Fabric/M_PC_Fabric_Canvas.mat" },
                { "M_PC_Fabric_Cream", "Assets/_Project/Materials/Fabric/M_PC_Fabric_Cream.mat" },
                { "M_PC_Fabric_Bordeaux", "Assets/_Project/Materials/Fabric/M_PC_Fabric_Bordeaux.mat" },
            };
        }

        // ---------------------------------------------------------------- 2F stair flip

        /// <summary>
        /// Кит собирает дом 2F с наружной лестницей «задом наперёд»: её верх уходит к торцу
        /// дома (x ≈ -5.97), а дверь 2-го этажа с площадкой стоит в другом конце фасада
        /// (площадка x -2.23..-0.44), поэтому подъём заканчивается тупиком, и на 2-й этаж
        /// попасть нельзя. При сборке префаба лестница разворачивается на 180° (отражение
        /// по X в осях префаба) — верх встаёт к площадке двери, низ уходит к торцу дома.
        /// </summary>
        private const string StairFlipPart = "PM_FRM_PT_HOUSE_CNT_2F";

        private const string StairMeshDir = PrefabDir + "/Generated/Meshes";

        // Детали лестницы в этом доме собраны только из этих материалов (стена —
        // M_PC_Steel_v2_Dark / Steel_Teal / Steel_Ochre / Glass_Green / Concrete).
        // IronRust — это косоуры лестницы (две длинные наклонные полосы extX≈3.8, extY≈3.2)
        // и лапки поручня, поэтому он разворачивается вместе с лестницей. Но в том же
        // меше лежат детали каркаса крылечка — они вырезаются по месту, см. IsFixedPorchPart.
        private static readonly string[] StairMaterials =
        {
            "M_PC_Plate",
            "M_PC_IronRust",
            "M_PC_Steel_v2",
            "M_PC_Steel_v2_Safety",
        };

        // Бокс наружной лестницы в осях префаба (замер: x -5.97..-2.13, y 0.17..4.52, z 1.34..2.65).
        private static readonly Vector3 StairRegionMin = new Vector3(-6.30f, -0.60f, 1.30f);
        private static readonly Vector3 StairRegionMax = new Vector3(-1.95f, 4.65f, 2.90f);

        // Площадка перед дверью 2-го этажа (x -2.23..-0.44, y 3.41..3.61) пересекается с
        // лестницей по X и Z — её треугольники в разворот не попадают.
        private const float LandingYMin = 3.30f;
        private const float LandingXMin = -2.35f;

        // Плоскость разворота: верх лестницы встаёт к наружному краю площадки (x = -2.225).
        private const float StairMirrorX = -4.0985f;

        /// <summary>
        /// Детали каркаса крылечка, которые лежат в боксе лестницы, но разворачиваться
        /// не должны (замеры по FBX, оси префаба):
        ///  • балка площадки 2F у двери: x -2.26..-2.14, y 2.65..3.45, z 1.50..2.65
        ///    (её двойник на x -0.52 стоит за боксом и остаётся на месте);
        ///  • торцевой кронштейн навеса: x -5.10..-5.00, y 3.15..3.45, z 1.34..2.46
        ///    (точно такой же кронштейн есть с другого конца фасада, x 3.40..3.50).
        /// Косоуры (extX≈3.8), лапки поручня и поручень разворачиваются вместе с лестницей.
        /// </summary>
        private static bool IsFixedPorchPart(Vector3 c)
        {
            if (c.x > -2.29f && c.x < -2.11f && c.y > 2.60f && c.y < 3.50f) return true;
            if (c.x > -5.14f && c.x < -4.96f && c.y > 3.05f && c.y < 3.55f) return true;
            return false;
        }

        private static bool IsStairPart(MeshFilter mf)
        {
            // Лестница — часть корпуса (Body_*), а не створки дверей (DoorUpper_* / DoorLower_*).
            if (!mf.name.StartsWith("Body_", StringComparison.Ordinal)) return false;

            var r = mf.GetComponent<MeshRenderer>();
            if (r == null || r.sharedMaterials.Length == 0 || r.sharedMaterials[0] == null) return false;

            foreach (string m in StairMaterials)
                if (r.sharedMaterials[0].name == m) return true;

            return false;
        }

        private static void FlipHouseStair(GameObject instance, Transform root, string partName, List<string> problems)
        {
            if (partName != StairFlipPart) return;

            int flippedFilters = 0;
            int flippedTris = 0;
            foreach (var mf in instance.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!IsStairPart(mf)) continue;

                var src = mf.sharedMesh;
                if (src == null) continue;
                if (src.vertexCount == 0 || src.subMeshCount == 0)
                {
                    problems.Add(partName + "/" + mf.name + ": меш не читается (нужен Read/Write в импорте FBX)");
                    continue;
                }

                Matrix4x4 toRoot = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                Matrix4x4 fromRoot = toRoot.inverse;

                // Каркас крылечка лежит только в IronRust — у поручня/ступеней в тех же
                // местах есть свои детали (напр. перекладина поручня на y 3.45), их трогать нельзя.
                bool hasFixedPorchParts = mf.GetComponent<MeshRenderer>().sharedMaterials[0].name == "M_PC_IronRust";

                Vector3[] srcVerts = src.vertices;
                Vector3[] srcNorms = src.normals;
                Vector4[] srcTang = src.tangents;
                Vector2[] srcUv = src.uv;
                Vector2[] srcUv2 = src.uv2;
                Color[] srcCol = src.colors;

                var verts = new List<Vector3>(srcVerts);
                var normals = srcNorms.Length == srcVerts.Length ? new List<Vector3>(srcNorms) : null;
                var tangents = srcTang.Length == srcVerts.Length ? new List<Vector4>(srcTang) : null;
                var uvs = srcUv.Length == srcVerts.Length ? new List<Vector2>(srcUv) : null;
                var uv2s = srcUv2.Length == srcVerts.Length ? new List<Vector2>(srcUv2) : null;
                var colors = srcCol.Length == srcVerts.Length ? new List<Color>(srcCol) : null;

                var mirrorOf = new Dictionary<int, int>();

                int Mirror(int i)
                {
                    if (mirrorOf.TryGetValue(i, out int known)) return known;

                    Vector3 p = toRoot.MultiplyPoint3x4(srcVerts[i]);
                    p.x = 2f * StairMirrorX - p.x;
                    int index = verts.Count;
                    verts.Add(fromRoot.MultiplyPoint3x4(p));

                    if (normals != null)
                    {
                        Vector3 n = toRoot.MultiplyVector(srcNorms[i]);
                        n.x = -n.x;
                        normals.Add(fromRoot.MultiplyVector(n).normalized);
                    }

                    if (tangents != null)
                    {
                        Vector4 t = srcTang[i];
                        Vector3 dir = toRoot.MultiplyVector(new Vector3(t.x, t.y, t.z));
                        dir.x = -dir.x;
                        dir = fromRoot.MultiplyVector(dir).normalized;
                        tangents.Add(new Vector4(dir.x, dir.y, dir.z, -t.w));
                    }

                    if (uvs != null) uvs.Add(srcUv[i]);
                    if (uv2s != null) uv2s.Add(srcUv2[i]);
                    if (colors != null) colors.Add(srcCol[i]);

                    mirrorOf[i] = index;
                    return index;
                }

                var newTris = new List<int>[src.subMeshCount];
                int flipped = 0;
                for (int sm = 0; sm < src.subMeshCount; sm++)
                {
                    int[] idx = src.GetTriangles(sm);
                    var outIdx = new List<int>(idx.Length);
                    for (int t = 0; t + 2 < idx.Length; t += 3)
                    {
                        int i0 = idx[t];
                        int i1 = idx[t + 1];
                        int i2 = idx[t + 2];

                        Vector3 ctr = (toRoot.MultiplyPoint3x4(srcVerts[i0]) +
                                       toRoot.MultiplyPoint3x4(srcVerts[i1]) +
                                       toRoot.MultiplyPoint3x4(srcVerts[i2])) / 3f;

                        bool inBox = ctr.x >= StairRegionMin.x && ctr.x <= StairRegionMax.x
                                  && ctr.y >= StairRegionMin.y && ctr.y <= StairRegionMax.y
                                  && ctr.z >= StairRegionMin.z && ctr.z <= StairRegionMax.z
                                  && !(ctr.y > LandingYMin && ctr.x > LandingXMin)
                                  && !(hasFixedPorchParts && IsFixedPorchPart(ctr));
                        if (!inBox)
                        {
                            outIdx.Add(i0);
                            outIdx.Add(i1);
                            outIdx.Add(i2);
                            continue;
                        }

                        outIdx.Add(Mirror(i2));
                        outIdx.Add(Mirror(i1));
                        outIdx.Add(Mirror(i0));
                        flipped++;
                    }

                    newTris[sm] = outIdx;
                }

                if (flipped == 0) continue;

                EnsureFolder(StairMeshDir);
                string label = partName + "_StairFlip_" + Sanitize(mf.name);
                string path = StairMeshDir + "/" + label + ".asset";

                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                bool created = mesh == null;
                if (created)
                {
                    mesh = new Mesh { name = label };
                }
                else
                {
                    mesh.Clear();
                }

                mesh.indexFormat = verts.Count > 65000
                    ? UnityEngine.Rendering.IndexFormat.UInt32
                    : UnityEngine.Rendering.IndexFormat.UInt16;
                mesh.SetVertices(verts);
                if (normals != null) mesh.SetNormals(normals);
                if (tangents != null) mesh.SetTangents(tangents);
                if (uvs != null) mesh.SetUVs(0, uvs);
                if (uv2s != null) mesh.SetUVs(1, uv2s);
                if (colors != null) mesh.SetColors(colors);
                mesh.subMeshCount = newTris.Length;
                for (int sm = 0; sm < newTris.Length; sm++)
                    mesh.SetTriangles(newTris[sm], sm, false);
                mesh.RecalculateBounds();

                if (created) AssetDatabase.CreateAsset(mesh, path);
                else EditorUtility.SetDirty(mesh);

                mf.sharedMesh = mesh;
                flippedFilters++;
                flippedTris += flipped;
            }

            if (flippedFilters == 0)
            {
                problems.Add(partName + ": наружная лестница 2F не найдена в ожидаемом боксе — разворот не применён");
                return;
            }

            problems.Add("[ok] " + partName + ": лестница 2F развёрнута к двери (мешей " + flippedFilters +
                         ", треугольников " + flippedTris + ")");
        }

        private static string Sanitize(string name)
        {
            var sb = new System.Text.StringBuilder(name.Length);
            foreach (char ch in name)
                sb.Append(char.IsLetterOrDigit(ch) ? ch : '_');
            return sb.ToString();
        }

        private static void SetLayer(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayer(child.gameObject, layer);
        }

        // ---------------------------------------------------------------- validate

        private static void ValidatePrefab(GameObject prefab, PartSpec spec, List<string> problems)
        {
            int renderers = 0;
            int missing = 0;

            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                // LOD1 намеренно на общем HLOD-материале, не из M_PC_*-библиотеки (как Steamworks).
                if (r.transform.name == FarmPartsOptimizer.LodChildName) continue;
                renderers++;
                foreach (var m in r.sharedMaterials)
                    if (m == null) missing++;
            }

            if (renderers == 0) problems.Add(spec.Name + ": нет рендереров");
            if (missing > 0) problems.Add(spec.Name + ": пустых слотов материалов " + missing);

            // T-FARMGEN02: MeshCollider запрещены; COL-боксы/LOD сверяет оптимизатор с таблицей.
            bool optOk = FarmPartsOptimizer.VerifyPrefab(prefab, spec.Name, problems);

            var doors = prefab.GetComponentsInChildren<DoorController>(true);
            if (doors.Length != spec.Doors.Length)
            {
                problems.Add(spec.Name + ": дверей " + doors.Length + ", ожидалось " + spec.Doors.Length);
            }

            foreach (var door in doors)
            {
                var errors = new List<string>();
                var warnings = new List<string>();
                door.GetSetupIssues(errors, warnings);
                foreach (var e in errors) problems.Add(spec.Name + "/" + door.name + ": " + e);
                foreach (var w in warnings) problems.Add("[warn] " + spec.Name + "/" + door.name + ": " + w);
            }

            if (doors.Length == spec.Doors.Length && missing == 0 && optOk)
                problems.Add("[ok] " + spec.Name + " (renderers " + renderers + ", COL-боксов " +
                             FarmPartsOptimizer.ExpectedBoxCount(spec.Name) + ")");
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
            var errors = new List<string>();
            var oks = new List<string>();
            foreach (var p in problems)
            {
                if (p.StartsWith("[ok]")) oks.Add(p);
                else if (p.StartsWith("[warn]")) oks.Add(p);
                else errors.Add(p);
            }

            Debug.Log("[FarmParts] " + headline + "\n" +
                      string.Join("\n", oks) +
                      (errors.Count > 0 ? "\n--- проблемы ---\n" + string.Join("\n", errors) : ""));
            if (errors.Count > 0)
                Debug.LogError("[FarmParts] проблем: " + errors.Count);
        }
    }
}
#endif
