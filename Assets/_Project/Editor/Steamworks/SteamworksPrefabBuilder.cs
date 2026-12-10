// SteamworksPrefabBuilder.cs (T-STEAM50)
// Импорт 50 FBX, назначение процедурных материалов M_PC_*/M_LS_*,
// сборка префабов: статические MeshCollider, распашные двери на DoorController,
// движимые части на SteamworksMover, ближний звук SteamworksAmbientAudio.
//
// Меню:
//   ProjectC/Steamworks/3. Import FBX & Build Prefabs
//   ProjectC/Steamworks/4. Validate Prefabs
//   ProjectC/Steamworks/5. Build All (Audio + Prefabs)

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.Ship;
using ProjectC.World.Steamworks;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Steamworks
{
    public static class SteamworksPrefabBuilder
    {
        private const string FbxDir = "Assets/_Project/Art/Models/Steamworks/FBX";
        private const string CatalogPath = "Assets/_Project/Art/Models/Steamworks/steamworks_build_catalog.json";
        private const string PrefabRoot = "Assets/_Project/Prefabs/Steamworks";
        private const string MaterialRoot = "Assets/_Project/Materials";
        private const string ClipsFolder = SteamworksAudioBuilder.ClipsFolder;

        [Serializable]
        public sealed class Catalog
        {
            public Entry[] items;
        }

        [Serializable]
        public sealed class Entry
        {
            public string id;
            public string name;
            public string kind;
            public float w;
            public float d;
            public int floors;
            public string roof;
            public string roof_mat;
            public string wall_mat;
            public string audio;
            public float floor_height;
            public float base_height;
            public DoorSpec[] doors;
            public MoveSpec[] moves;
        }

        [Serializable]
        public sealed class DoorSpec
        {
            public string name;
            public string object_name;
            public string axis;
            public float[] position;
            public float[] outward;
            public float width;
            public float height;
        }

        [Serializable]
        public sealed class MoveSpec
        {
            public string object_name;
            public string mode;
            public float[] axis;
            public float speed;
            public float amplitude;
            public float frequency;
            public float phase;
        }

        private static readonly Dictionary<string, Material> MaterialMap = new Dictionary<string, Material>();
        private static readonly Dictionary<string, AudioClip> ClipMap = new Dictionary<string, AudioClip>();
        private static int _doorLayer = -1;

        [MenuItem("ProjectC/Steamworks/3. Import FBX & Build Prefabs", false, 402)]
        public static void ImportAndBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[Steamworks] Остановите Play Mode перед сборкой префабов.");
                return;
            }

            var catalog = LoadCatalog();
            if (catalog == null || catalog.items == null || catalog.items.Length == 0)
            {
                Debug.LogError("[Steamworks] Не прочитан каталог: " + CatalogPath);
                return;
            }

            BuildMaterialMap();
            BuildClipMap();
            _doorLayer = LayerMask.NameToLayer("PRIMUM_DOORS");
            if (_doorLayer < 0)
                Debug.LogWarning("[Steamworks] Слой PRIMUM_DOORS не найден — двери останутся на Default.");

            var problems = new List<string>();
            ConfigureAllImporters(catalog, problems);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            int built = 0;
            foreach (var entry in catalog.items)
            {
                if (BuildOne(entry, problems)) built++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Report(problems, "Собрано префабов: " + built + "/" + catalog.items.Length);
        }

        [MenuItem("ProjectC/Steamworks/4. Validate Prefabs", false, 403)]
        public static void ValidateAll()
        {
            var catalog = LoadCatalog();
            if (catalog == null || catalog.items == null) return;
            BuildMaterialMap();
            var problems = new List<string>();
            int ok = 0;
            foreach (var entry in catalog.items)
            {
                if (ValidateOne(entry, problems)) ok++;
            }
            Report(problems, "Проверено: " + ok + "/" + catalog.items.Length);
        }

        [MenuItem("ProjectC/Steamworks/5. Build All (Audio + Prefabs)", false, 404)]
        public static void BuildAll()
        {
            Debug.Log("[SteamworksAudio] " + SteamworksAudioBuilder.GenerateAll());
            ImportAndBuild();
        }

        [MenuItem("ProjectC/Steamworks/6. Rebind Audio (All)", false, 405)]
        public static void RebindAudioAll()
        {
            var catalog = LoadCatalog();
            if (catalog == null || catalog.items == null) return;
            var problems = new List<string>();
            BuildClipMap();
            int ok = 0;
            foreach (var entry in catalog.items)
            {
                string path = PrefabRoot + "/" + CategoryFolder(entry.kind) + "/" + entry.id + ".prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                {
                    problems.Add("Нет префаба: " + path);
                    continue;
                }
                var instance = UnityEngine.Object.Instantiate(prefab);
                try
                {
                    AddAudio(entry, instance.transform, problems);
                    PrefabUtility.SaveAsPrefabAsset(instance, path);
                    ok++;
                }
                catch (Exception ex)
                {
                    problems.Add(entry.id + ": " + ex.Message);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(instance);
                }
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Report(problems, "Звук перевязан: " + ok + " префабов");
        }

        // =================================================================
        // Catalog / importers
        // =================================================================

        internal static Catalog LoadCatalog()
        {
            if (!File.Exists(CatalogPath))
            {
                Debug.LogError("[Steamworks] Нет каталога: " + CatalogPath);
                return null;
            }
            string json = File.ReadAllText(CatalogPath);
            return JsonUtility.FromJson<Catalog>("{\"items\":" + json + "}");
        }

        private static void ConfigureAllImporters(Catalog catalog, List<string> problems)
        {
            foreach (var entry in catalog.items)
            {
                string path = FbxDir + "/" + entry.id + ".fbx";
                if (!File.Exists(path))
                {
                    problems.Add("Нет FBX: " + path);
                    continue;
                }
                ConfigureImporter(path);
            }
        }

        private static void ConfigureImporter(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) return;

            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
            importer.importVisibility = false;
            importer.importBlendShapes = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = false;
            importer.weldVertices = true;
            importer.generateSecondaryUV = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.materialName = ModelImporterMaterialName.BasedOnMaterialName;
            importer.materialSearch = ModelImporterMaterialSearch.Everywhere;
            importer.SaveAndReimport();
            importer.SearchAndRemapMaterials(ModelImporterMaterialName.BasedOnMaterialName,
                                            ModelImporterMaterialSearch.Everywhere);
        }

        // =================================================================
        // Build
        // =================================================================

        private static bool BuildOne(Entry entry, List<string> problems)
        {
            string fbxPath = FbxDir + "/" + entry.id + ".fbx";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (model == null)
            {
                problems.Add("Не загрузился FBX: " + fbxPath);
                return false;
            }

            GameObject root = null;
            try
            {
                root = new GameObject(entry.id);
                var instance = UnityEngine.Object.Instantiate(model);
                instance.name = "Model";
                instance.transform.SetParent(root.transform, false);

                foreach (var collider in instance.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(collider);
                foreach (var body in instance.GetComponentsInChildren<Rigidbody>(true))
                    UnityEngine.Object.DestroyImmediate(body);
                foreach (var animator in instance.GetComponentsInChildren<Animator>(true))
                    UnityEngine.Object.DestroyImmediate(animator);

                SteamworksLayerTool.ApplyToPrefab(root, problems);
                AssignMaterials(entry, instance, problems);
                AddMovers(entry, instance, problems);
                AddDoors(entry, root.transform, instance, problems);
                SteamworksColliderBuilder.BuildOnRoot(root.transform, entry, problems);
                SteamworksLodBaker.BuildOnRoot(root.transform, entry, problems);
                AddAudio(entry, root.transform, problems);
                AddMarker(entry, root);

                string prefabDir = PrefabRoot + "/" + CategoryFolder(entry.kind);
                EnsureFolder(prefabDir);
                string prefabPath = prefabDir + "/" + entry.id + ".prefab";
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return true;
            }
            catch (Exception ex)
            {
                problems.Add(entry.id + ": " + ex.Message);
                return false;
            }
            finally
            {
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void AssignMaterials(Entry entry, GameObject instance, List<string> problems)
        {
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    var material = materials[i];
                    if (material == null)
                    {
                        problems.Add(entry.id + " / " + renderer.name + ": пустой слот материала");
                        continue;
                    }
                    if (MaterialMap.TryGetValue(material.name, out var projectMaterial))
                    {
                        materials[i] = projectMaterial;
                        changed = true;
                    }
                    else if (!material.name.StartsWith("M_"))
                    {
                        problems.Add(entry.id + " / " + renderer.name + ": слот без M_* имени: " + material.name);
                    }
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }

        private static void AddMovers(Entry entry, GameObject instance, List<string> problems)
        {
            if (entry.moves == null) return;
            foreach (var move in entry.moves)
            {
                var target = FindDeep(instance.transform, move.object_name);
                if (target == null)
                {
                    problems.Add(entry.id + ": нет движимой части " + move.object_name);
                    continue;
                }
                var mover = target.gameObject.AddComponent<SteamworksMover>();
                Vector3 axisBlender = ToVector(move.axis);
                Vector3 axisUnity = BlenderAxisToUnity(axisBlender);
                Vector3 localAxis = target.InverseTransformDirection(axisUnity);
                var mode = ParseMode(move.mode);
                float amplitude = move.amplitude;

                // Вертикальный ход не должен уходить под пол: иначе груз/крюк
                // на нижней точке проваливается сквозь плиту.
                if (mode == SteamworksMover.MotionMode.Slide)
                {
                    float vertical = Mathf.Abs(target.TransformDirection(localAxis).y);
                    float absAmp = Mathf.Abs(amplitude);
                    if (vertical > 0.5f && absAmp > 0.01f && TryGetBounds(target, out Bounds bounds))
                    {
                        float maxAmp = (bounds.min.y - 0.25f) / vertical;
                        if (maxAmp < absAmp)
                        {
                            amplitude = Mathf.Sign(amplitude) * Mathf.Max(0.1f, maxAmp);
                            Debug.Log("[Steamworks] " + entry.id + ": " + move.object_name +
                                      " ход урезан до " + Mathf.Abs(amplitude).ToString("F2") +
                                      " м (пол).");
                        }
                    }
                }

                mover.Bind(mode, localAxis, move.speed, amplitude, move.frequency, move.phase);
            }
        }

        private static bool TryGetBounds(Transform target, out Bounds bounds)
        {
            bounds = new Bounds(target.position, Vector3.zero);
            var renderers = target.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return false;
            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return true;
        }

        private static void AddDoors(Entry entry, Transform root, GameObject instance, List<string> problems)
        {
            if (entry.doors == null) return;
            foreach (var door in entry.doors)
            {
                var leaf = FindDeep(instance.transform, door.object_name);
                if (leaf == null)
                {
                    problems.Add(entry.id + ": нет створки " + door.object_name);
                    continue;
                }
                var leafRenderer = leaf.GetComponentInChildren<Renderer>();
                if (leafRenderer == null)
                {
                    problems.Add(entry.id + ": у створки нет Renderer " + door.object_name);
                    continue;
                }

                Bounds leafBounds = leafRenderer.bounds;
                Vector3 outward = BlenderAxisToUnity(ToVector(door.outward)).normalized;
                if (outward.sqrMagnitude < 0.001f) outward = Vector3.forward;

                Vector3 widthAxis = leafBounds.size.x >= leafBounds.size.z ? Vector3.right : Vector3.forward;
                float width = widthAxis == Vector3.right ? leafBounds.size.x : leafBounds.size.z;
                Vector3 left = -Vector3.Cross(Vector3.up, outward).normalized;
                Vector3 hingePos = leafBounds.center + left * (width * 0.5f);

                var doorRoot = new GameObject("DOOR_" + door.name);
                doorRoot.transform.SetParent(root, false);
                doorRoot.transform.position = leafBounds.center;
                doorRoot.transform.rotation = Quaternion.LookRotation(outward, Vector3.up);

                var hinge = new GameObject("Hinge").transform;
                hinge.SetParent(doorRoot.transform, true);
                hinge.position = hingePos;
                hinge.rotation = Quaternion.identity;

                leaf.SetParent(hinge, true);

                Vector3 offset = leafBounds.center - hingePos;
                Vector3 plus = Quaternion.AngleAxis(95f, Vector3.up) * offset;
                Vector3 minus = Quaternion.AngleAxis(-95f, Vector3.up) * offset;
                float sign = Vector3.Dot(plus, outward) >= Vector3.Dot(minus, outward) ? 1f : -1f;
                float openAngle = sign * 95f;

                AddLeafCollider(leaf, leafRenderer);
                var trigger = doorRoot.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                trigger.size = new Vector3(door.width + 0.30f, door.height + 0.30f, 0.55f);
                trigger.center = Vector3.zero;

                var controller = doorRoot.AddComponent<DoorController>();
                ConfigureDoorController(controller, hinge, leaf, openAngle);

                if (_doorLayer >= 0)
                {
                    doorRoot.layer = _doorLayer;
                    foreach (var t in doorRoot.GetComponentsInChildren<Transform>(true))
                        t.gameObject.layer = _doorLayer;
                }

            }
        }

        private static void AddLeafCollider(Transform leaf, Renderer leafRenderer)
        {
            // Коллайдер сажаем на объект с мешем: его localBounds — в его же
            // пространстве, поэтому box не уезжает при повороте створки.
            var host = leafRenderer != null ? leafRenderer.gameObject : leaf.gameObject;
            var box = host.GetComponent<BoxCollider>();
            if (box == null) box = host.AddComponent<BoxCollider>();
            var local = leafRenderer.localBounds;
            box.center = local.center;
            box.size = local.size;
        }

        private static void ConfigureDoorController(DoorController controller, Transform hinge,
            Transform leaf, float openAngle)
        {
            var so = new SerializedObject(controller);
            so.FindProperty("doorType").enumValueIndex = (int)DoorController.DoorType.HingedSingle;
            so.FindProperty("startOpen").boolValue = false;
            so.FindProperty("openDuration").floatValue = 0.9f;
            so.FindProperty("autoCloseDelay").floatValue = 2.5f;
            so.FindProperty("hingePivot").objectReferenceValue = hinge;
            so.FindProperty("hingePanel").objectReferenceValue = leaf;
            so.FindProperty("hingeSide").enumValueIndex = (int)DoorController.HingeSide.Right;
            so.FindProperty("openAngle").floatValue = openAngle;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AddAudio(Entry entry, Transform root, List<string> problems)
        {
            var existing = root.Find("Audio");
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
            }
            else
            {
                go = new GameObject("Audio");
                go.transform.SetParent(root, false);
                go.transform.localPosition = new Vector3(0f, 1.8f, 0f);
            }
            go.layer = root.gameObject.layer;
            var audio = go.GetComponent<SteamworksAmbientAudio>();
            if (audio == null) audio = go.AddComponent<SteamworksAmbientAudio>();

            AudioClip loop = LoadClip(AudioClipName(entry.audio), problems);
            var accents = new List<AudioClip>();
            foreach (string clipName in AccentNames(entry.kind))
            {
                var clip = LoadClip(clipName, problems);
                if (clip != null) accents.Add(clip);
            }

            // Район плотный (2069 домов через 8-12 м): широкий радиус давал десятки
            // наложенных петель. Держим слышимость в пределах 1-2 соседей.
            float span = Mathf.Max(entry.w, entry.d);
            bool house = entry.kind == "house";
            float minDistance = Mathf.Clamp(span * 0.16f, 1.5f, 3.0f);
            float maxDistance = Mathf.Clamp(span * 1.55f, 9f, house ? 14f : 20f);
            float loopVolume = house ? 0.20f : 0.28f;
            float accentVolume = entry.kind == "factory" || entry.kind == "forge" ? 0.32f : 0.22f;
            audio.Bind(loop, accents.ToArray(), minDistance, maxDistance, loopVolume, accentVolume);
        }

        private static void AddMarker(Entry entry, GameObject root)
        {
            var marker = root.AddComponent<SteamworksBuilding>();
            marker.buildingId = entry.id;
            marker.displayName = entry.name;
            marker.kind = entry.kind;
            marker.audioKey = entry.audio;
            marker.floors = entry.floors;
            marker.width = entry.w;
            marker.depth = entry.d;
        }

        // =================================================================
        // Validation
        // =================================================================

        private static bool ValidateOne(Entry entry, List<string> problems)
        {
            string prefabPath = PrefabRoot + "/" + CategoryFolder(entry.kind) + "/" + entry.id + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                problems.Add("Нет префаба: " + prefabPath);
                return false;
            }

            var building = prefab.GetComponent<SteamworksBuilding>();
            if (building == null) problems.Add(entry.id + ": нет SteamworksBuilding");

            int meshColliders = prefab.GetComponentsInChildren<MeshCollider>(true).Length;
            if (meshColliders > 0)
                problems.Add(entry.id + ": остались MeshCollider " + meshColliders + " (нужны только боксы COL)");

            var col = prefab.transform.Find(SteamworksColliderBuilder.ColliderRootName);
            int boxCount = col != null ? col.GetComponentsInChildren<BoxCollider>(true).Length : 0;
            if (boxCount < 5)
                problems.Add(entry.id + ": коллайдеров COL " + boxCount + " (ожидалось >= 5)");

            if (prefab.GetComponent<LODGroup>() == null)
                problems.Add(entry.id + ": нет LODGroup");

            int movers = prefab.GetComponentsInChildren<SteamworksMover>(true).Length;
            int expectedMoves = entry.moves != null ? entry.moves.Length : 0;
            if (movers != expectedMoves)
                problems.Add(entry.id + ": движимых " + movers + ", ожидалось " + expectedMoves);

            var doors = prefab.GetComponentsInChildren<DoorController>(true);
            int expectedDoors = entry.doors != null ? entry.doors.Length : 0;
            if (doors.Length != expectedDoors)
                problems.Add(entry.id + ": дверей " + doors.Length + ", ожидалось " + expectedDoors);

            foreach (var door in doors)
            {
                var errors = new List<string>();
                var warnings = new List<string>();
                door.GetSetupIssues(errors, warnings);
                foreach (string error in errors) problems.Add(entry.id + " / дверь: " + error);
            }

            var audio = prefab.GetComponentInChildren<SteamworksAmbientAudio>(true);
            if (audio == null) problems.Add(entry.id + ": нет SteamworksAmbientAudio");
            else if (!audio.HasLoop) problems.Add(entry.id + ": нет петли звука");

            foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
            {
                // LOD1 намеренно на общем HLOD-материале, не из M_*-библиотеки.
                if (IsUnderLod1(renderer.transform, prefab.transform)) continue;
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null) problems.Add(entry.id + ": пустой материал у " + renderer.name);
                    else if (!MaterialMap.ContainsKey(material.name))
                        problems.Add(entry.id + ": материал не из библиотеки: " + material.name);
                }
            }
            return true;
        }

        private static bool IsUnderLod1(Transform transform, Transform root)
        {
            for (var t = transform; t != null && t != root; t = t.parent)
            {
                if (t.name == SteamworksLodBaker.LodChildName) return true;
            }
            return false;
        }

        // =================================================================
        // Helpers
        // =================================================================

        private static void BuildMaterialMap()
        {
            MaterialMap.Clear();
            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { MaterialRoot });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null) continue;
                MaterialMap[material.name] = material;
            }
        }

        private static void BuildClipMap()
        {
            ClipMap.Clear();
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { ClipsFolder });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null) ClipMap[clip.name] = clip;
            }
        }

        private static AudioClip LoadClip(string clipName, List<string> problems)
        {
            if (string.IsNullOrEmpty(clipName)) return null;
            if (ClipMap.Count == 0) BuildClipMap();
            if (ClipMap.TryGetValue(clipName, out var clip)) return clip;
            problems.Add("Нет аудиоклипа: " + clipName);
            return null;
        }

        private static string AudioClipName(string key)
        {
            switch (key)
            {
                case "gears": return SteamworksAudioBuilder.GearsLoop;
                case "diesel": return SteamworksAudioBuilder.DieselLoop;
                case "saw": return SteamworksAudioBuilder.SawLoop;
                case "lathe": return SteamworksAudioBuilder.LatheLoop;
                case "press": return SteamworksAudioBuilder.PressLoop;
                case "conveyor": return SteamworksAudioBuilder.ConveyorLoop;
                case "vent": return SteamworksAudioBuilder.VentLoop;
                case "electrical": return SteamworksAudioBuilder.ElectricalLoop;
                case "clock": return SteamworksAudioBuilder.ClockLoop;
                case "waterwheel": return SteamworksAudioBuilder.WaterwheelLoop;
                case "pump": return SteamworksAudioBuilder.PumpLoop;
                case "forge": return SteamworksAudioBuilder.ForgeLoop;
                case "loom": return SteamworksAudioBuilder.LoomLoop;
                case "printing": return SteamworksAudioBuilder.PrintingLoop;
                case "crane": return SteamworksAudioBuilder.CraneLoop;
                case "market": return SteamworksAudioBuilder.MarketLoop;
                case "school": return SteamworksAudioBuilder.SchoolLoop;
                case "library": return SteamworksAudioBuilder.LibraryLoop;
                case "oven": return SteamworksAudioBuilder.OvenLoop;
                default: return SteamworksAudioBuilder.BoilerLoop;
            }
        }

        private static string[] AccentNames(string kind)
        {
            switch (kind)
            {
                case "factory":
                case "workshop":
                    return new[] { SteamworksAudioBuilder.SteamRelease, SteamworksAudioBuilder.Ratchet };
                case "forge":
                case "metal":
                    return new[] { SteamworksAudioBuilder.Hammer, SteamworksAudioBuilder.GearClank };
                case "civic":
                case "school":
                case "library":
                    return new[] { SteamworksAudioBuilder.BellToll, SteamworksAudioBuilder.GearClank };
                case "trade":
                    return new[] { SteamworksAudioBuilder.BellToll, SteamworksAudioBuilder.DoorSlam };
                case "utility":
                    return new[] { SteamworksAudioBuilder.SteamRelease, SteamworksAudioBuilder.WaterDrip };
                default:
                    return new[] { SteamworksAudioBuilder.ValveSqueak, SteamworksAudioBuilder.MetalGroan };
            }
        }

        private static SteamworksMover.MotionMode ParseMode(string mode)
        {
            if (mode == "swing") return SteamworksMover.MotionMode.Swing;
            if (mode == "slide") return SteamworksMover.MotionMode.Slide;
            return SteamworksMover.MotionMode.Spin;
        }

        private static Vector3 ToVector(float[] values)
        {
            if (values == null || values.Length < 3) return Vector3.zero;
            return new Vector3(values[0], values[1], values[2]);
        }

        /// <summary>Blender (X,Y,Z) → Unity (-X, Z, -Y).</summary>
        private static Vector3 BlenderAxisToUnity(Vector3 blender)
        {
            return new Vector3(-blender.x, blender.z, -blender.y);
        }

        internal static string CategoryFolder(string kind)
        {
            switch (kind)
            {
                case "house": return "Residential";
                case "workshop":
                case "factory":
                case "warehouse": return "Production";
                case "forge":
                case "metal": return "Metalworks";
                case "civic":
                case "school":
                case "library": return "Civic";
                case "utility": return "Infrastructure";
                case "trade": return "Trade";
                default: return "Misc";
            }
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            if (parent == null) return null;
            if (parent.name == name) return parent;
            foreach (var child in parent.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == name) return child;
            }
            return null;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent)) return;
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static void Report(List<string> problems, string message)
        {
            if (problems.Count == 0)
            {
                Debug.Log("[Steamworks] " + message + " | проблем нет.");
                return;
            }
            Debug.LogWarning("[Steamworks] " + message + " | проблем: " + problems.Count);
            int limit = Mathf.Min(problems.Count, 80);
            for (int i = 0; i < limit; i++) Debug.LogWarning("[Steamworks] " + problems[i]);
        }
    }
}
#endif
