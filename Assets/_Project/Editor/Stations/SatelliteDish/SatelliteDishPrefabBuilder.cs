// SatelliteDishPrefabBuilder.cs (T-SATD01)
// Меню: ProjectC/Stations/Satellite Dish/...
//  1. Импортирует FBX (1:1, без анимации/камер/света), создаёт процедурные
//     варианты M_PC_Steel_v2, собирает префаб с отдельными подвижными узлами
//     (поворотная база, чаша, зубчатый венец, радар, вентиляторы), вешает
//     механику наведения от времени суток и ближний звук.
//  2. Пересобирает варианты материалов.
//  3. Проверяет собранный префаб (пивоты, материалы, клипы, источники).

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using ProjectC.World.Communications;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace ProjectC.EditorTools.Stations.SatelliteDish
{
    public static class SatelliteDishPrefabBuilder
    {
        private const string FbxPath = "Assets/_Project/Art/Models/Stations/SatelliteDish/SatDish_Mega.fbx";
        private const string PrefabDir = "Assets/_Project/Prefabs/Stations/SatelliteDish";
        private const string PrefabPath = PrefabDir + "/SatDish_CommMega_01.prefab";
        private const string MaterialDir = "Assets/_Project/Materials/SatelliteDish";
        private const string MixerPath = "Assets/_Project/Resources/Audio/ProjectMixer.mixer";

        private const string BaseSteel = "Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat";
        private const string BaseSteelDark = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat";
        private const string BaseSafety = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Safety.mat";
        private const string BaseRust = "Assets/_Project/Materials/Iron/M_PC_IronRust.mat";
        private const string BaseBrass = "Assets/_Project/Materials/Bronze/M_PC_Bronze_Brass.mat";
        private const string BaseCopper = "Assets/_Project/Materials/Bronze/M_PC_Bronze.mat";
        private const string BaseBronzeDark = "Assets/_Project/Materials/Bronze/M_PC_Bronze_Dark.mat";
        private const string BaseCanvas = "Assets/_Project/Materials/Fabric/M_PC_Fabric_Canvas.mat";
        private const string BaseCream = "Assets/_Project/Materials/Fabric/M_PC_Fabric_Cream.mat";
        private const string BaseGlass = "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Green.mat";
        private const string BaseLamp = "Assets/_Project/Materials/Lantern/M_PC_Lantern_Cool.mat";
        private const string BaseBeacon = "Assets/_Project/Materials/Lantern/M_PC_Lantern_Red.mat";
        private const string BaseRubber = "Assets/_Project/Materials/Plastic/M_PC_Plastic_Rubber.mat";

        private const string ClipServo = "SatelliteDish_Servo_Loop";
        private const string ClipMachinery = "SatelliteDish_Machinery_Loop";
        private const string ClipSteam = "SatelliteDish_Steam_Loop";
        private const string ClipGear = "SatelliteDish_Gear_Clank";
        private const string ClipVent = "SatelliteDish_Steam_Vent";
        private const string ClipRadio = "SatelliteDish_Radio_Static";
        private const string ClipCreak = "SatelliteDish_Structure_Creak";

        [MenuItem("ProjectC/Stations/Satellite Dish/1. Import FBX & Build Prefab", false, 340)]
        public static void ImportAndBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[SatelliteDish] Остановите Play Mode перед сборкой префаба.");
                return;
            }

            EnsureFolder(PrefabDir);
            EnsureFolder(MaterialDir);
            EnsureFolder("Assets/_Project/Resources/Audio/Machines/SatelliteDish");

            var problems = new List<string>();
            CreateMaterialVariants(problems);
            ConfigureAudioImports(problems);
            bool hasFbx = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath) != null;
            if (hasFbx)
            {
                ConfigureModelImporter(problems);
                AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate);
                AssetDatabase.Refresh();
            }
            else
            {
                Debug.Log("[SatelliteDish] FBX не найден — строю процедурную модель в Unity " +
                          "(Blender-генератор: docs/dev/T-SATD01/build_satellite_dish.py).");
            }

            GameObject prefab = BuildPrefab(problems, hasFbx);
            if (prefab != null) ValidatePrefab(prefab, problems);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (problems.Count == 0)
                Debug.Log("[SatelliteDish] Префаб собран: " + PrefabPath);
            else
                foreach (string problem in problems)
                    Debug.LogError("[SatelliteDish] " + problem);
        }

        [MenuItem("ProjectC/Stations/Satellite Dish/2. Rebuild Material Variants", false, 341)]
        public static void RebuildMaterials()
        {
            var problems = new List<string>();
            CreateMaterialVariants(problems);
            AssetDatabase.SaveAssets();
            foreach (string problem in problems)
                Debug.LogWarning("[SatelliteDish] " + problem);
            Debug.Log("[SatelliteDish] Варианты материалов обновлены.");
        }

        [MenuItem("ProjectC/Stations/Satellite Dish/3. Validate Prefab", false, 342)]
        public static void ValidateExisting()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError("[SatelliteDish] Нет префаба: " + PrefabPath);
                return;
            }

            var problems = new List<string>();
            ValidatePrefab(prefab, problems);
            if (problems.Count == 0)
                Debug.Log("[SatelliteDish] Проверка пройдена.");
            else
                foreach (string problem in problems)
                    Debug.LogError("[SatelliteDish] " + problem);
        }

        // ============================================================
        // Materials
        // ============================================================

        private static void CreateMaterialVariants(List<string> problems)
        {
            CreateVariant("M_SATD_Steel_Oxide", BaseSteel, new Color(0.20f, 0.29f, 0.26f),
                          rustAmount: 0.70f, smoothness: 0.40f, problems);
            CreateVariant("M_SATD_Steel_Painted", BaseSteel, new Color(0.19f, 0.27f, 0.35f),
                          rustAmount: 0.44f, smoothness: 0.56f, problems);
        }

        private static Material CreateVariant(string assetName, string basePath, Color steelColor,
                                              float rustAmount, float smoothness, List<string> problems)
        {
            string path = MaterialDir + "/" + assetName + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                ApplySteelLook(existing, steelColor, rustAmount, smoothness);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            var baseMaterial = AssetDatabase.LoadAssetAtPath<Material>(basePath);
            if (baseMaterial == null)
            {
                problems.Add("Не найден базовый материал: " + basePath);
                return null;
            }

            var material = new Material(baseMaterial) { name = assetName };
            ApplySteelLook(material, steelColor, rustAmount, smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void ApplySteelLook(Material material, Color steelColor, float rustAmount,
                                           float smoothness)
        {
            if (material.HasProperty("_Steel_Color")) material.SetColor("_Steel_Color", steelColor);
            if (material.HasProperty("_Rust_Amount")) material.SetFloat("_Rust_Amount", rustAmount);
            if (material.HasProperty("_Rust_Threshold")) material.SetFloat("_Rust_Threshold", 0.64f);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Wear_Amount")) material.SetFloat("_Wear_Amount", 1.18f);
        }

        // ============================================================
        // Audio import
        // ============================================================

        private static void ConfigureAudioImports(List<string> problems)
        {
            string[] names = { ClipServo, ClipMachinery, ClipSteam, ClipGear, ClipVent, ClipRadio, ClipCreak };
            foreach (string clipName in names)
            {
                string path = "Assets/_Project/Resources/Audio/Machines/SatelliteDish/" + clipName + ".wav";
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null)
                {
                    problems.Add("Нет аудиофайла: " + path + " (запустите 1. Build Procedural SFX)");
                    continue;
                }

                bool loop = clipName.EndsWith("_Loop", StringComparison.Ordinal);
                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                settings.loadType = loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = loop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.PCM;
                settings.quality = loop ? 0.72f : 1f;
                settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                settings.preloadAudioData = true;
                importer.defaultSampleSettings = settings;
                importer.forceToMono = true;
                importer.loadInBackground = loop;
                importer.SaveAndReimport();
            }
        }

        // ============================================================
        // Model importer
        // ============================================================

        private static void ConfigureModelImporter(List<string> problems)
        {
            var importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
            if (importer == null)
            {
                problems.Add("Нет ModelImporter: " + FbxPath);
                return;
            }

            importer.globalScale = 1f;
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
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.SaveAndReimport();
            importer.SearchAndRemapMaterials(ModelImporterMaterialName.BasedOnMaterialName,
                                            ModelImporterMaterialSearch.Everywhere);
        }

        // ============================================================
        // Prefab
        // ============================================================

        private static GameObject BuildPrefab(List<string> problems, bool hasFbx)
        {
            var materials = LoadMaterialMap(problems);
            GameObject model = hasFbx
                ? AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath)
                : SatelliteDishModelGenerator.BuildModel(materials, problems);
            if (model == null)
            {
                problems.Add(hasFbx ? "Не загрузилась модель: " + FbxPath
                                    : "Не собралась процедурная модель");
                return null;
            }

            var root = new GameObject("SatDish_CommMega_01");
            try
            {
                var instance = hasFbx ? UnityEngine.Object.Instantiate(model) : model;
                instance.name = "Model";
                instance.transform.SetParent(root.transform, false);

                foreach (var collider in instance.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(collider);
                foreach (var rigidbody in instance.GetComponentsInChildren<Rigidbody>(true))
                    UnityEngine.Object.DestroyImmediate(rigidbody);
                foreach (var animator in instance.GetComponentsInChildren<Animator>(true))
                    UnityEngine.Object.DestroyImmediate(animator);

                AssignMaterials(instance, materials, problems);

                Transform body = FindDeep(instance.transform, "SatDish_Mega_Body");
                Transform yawBase = FindDeep(instance.transform, "SatDish_Mega_YawBase");
                Transform bowl = FindDeep(instance.transform, "SatDish_Mega_Bowl");
                Transform aimMarker = FindDeep(instance.transform, "SatDish_Mega_AimMarker");
                Transform gearRing = FindDeep(instance.transform, "SatDish_Mega_GearRing");
                Transform radar = FindDeep(instance.transform, "SatDish_Mega_RadarDrum");
                Transform fan1 = FindDeep(instance.transform, "SatDish_Mega_Fan_01");
                Transform fan2 = FindDeep(instance.transform, "SatDish_Mega_Fan_02");
                Transform fan3 = FindDeep(instance.transform, "SatDish_Mega_Fan_03");
                Transform fan4 = FindDeep(instance.transform, "SatDish_Mega_Fan_04");
                Transform fan5 = FindDeep(instance.transform, "SatDish_Mega_Fan_05");
                Transform fan6 = FindDeep(instance.transform, "SatDish_Mega_Fan_06");

                CheckAssigned(body, "SatDish_Mega_Body", problems);
                CheckAssigned(yawBase, "SatDish_Mega_YawBase", problems);
                CheckAssigned(bowl, "SatDish_Mega_Bowl", problems);
                CheckAssigned(aimMarker, "SatDish_Mega_AimMarker", problems);
                CheckAssigned(gearRing, "SatDish_Mega_GearRing", problems);
                CheckAssigned(radar, "SatDish_Mega_RadarDrum", problems);
                CheckAssigned(fan1, "SatDish_Mega_Fan_01", problems);
                CheckAssigned(fan2, "SatDish_Mega_Fan_02", problems);
                CheckAssigned(fan3, "SatDish_Mega_Fan_03", problems);
                CheckAssigned(fan4, "SatDish_Mega_Fan_04", problems);
                CheckAssigned(fan5, "SatDish_Mega_Fan_05", problems);
                CheckAssigned(fan6, "SatDish_Mega_Fan_06", problems);

                if (yawBase != null)
                {
                    if (bowl != null) bowl.SetParent(yawBase, true);
                    if (radar != null) radar.SetParent(yawBase, true);
                }
                if (bowl != null && aimMarker != null)
                    aimMarker.SetParent(bowl, true);

                var spinners = new List<SatelliteDishMechanism.SpinUnit>
                {
                    BuildSpin(gearRing, SatelliteDishMechanism.SpinAxis.Up, 1.6f, 0.00f),
                    BuildSpin(radar, SatelliteDishMechanism.SpinAxis.Up, 18f, 0.37f),
                    BuildSpin(fan1, SatelliteDishMechanism.SpinAxis.Up, 105f, 0.00f),
                    BuildSpin(fan2, SatelliteDishMechanism.SpinAxis.Up, 125f, 0.25f),
                    BuildSpin(fan3, SatelliteDishMechanism.SpinAxis.Up, 115f, 0.50f),
                    BuildSpin(fan4, SatelliteDishMechanism.SpinAxis.Up, 135f, 0.75f),
                    BuildSpin(fan5, SatelliteDishMechanism.SpinAxis.Up, -85f, 0.15f),
                    BuildSpin(fan6, SatelliteDishMechanism.SpinAxis.Up, 92f, 0.62f),
                };

                var mechanism = root.AddComponent<SatelliteDishMechanism>();
                mechanism.Bind(yawBase, bowl, aimMarker, spinners);

                var audioSources = BuildAudio(root.transform, problems);
                var audio = root.AddComponent<SatelliteDishAudio>();
                audio.Bind(LoadClip(ClipServo), LoadClip(ClipMachinery), LoadClip(ClipSteam),
                           LoadClip(ClipGear), LoadClip(ClipVent), LoadClip(ClipRadio), LoadClip(ClipCreak),
                           audioSources.servo, audioSources.machinery, audioSources.steam,
                           audioSources.gear, audioSources.vent, audioSources.radio, audioSources.creak);

                AddBox(root, "Collider_Foundation", new Vector3(0f, 3f, 0f), new Vector3(110f, 6f, 110f));
                AddBox(root, "Collider_Boiler", new Vector3(0f, 34f, 0f), new Vector3(44f, 34f, 44f));
                AddBox(root, "Collider_MachineHall", new Vector3(0f, 89f, 0f), new Vector3(46f, 64f, 46f));
                AddBox(root, "Collider_UpperTower", new Vector3(0f, 148f, 0f), new Vector3(30f, 56f, 30f));
                AddBox(root, "Collider_Turret", new Vector3(0f, 173f, 0f), new Vector3(64f, 10f, 64f));
                AddBox(root, "Collider_Yoke", new Vector3(0f, 195f, 0f), new Vector3(96f, 40f, 18f));
                AddBox(root, "Collider_DishHub", new Vector3(0f, 206f, -12f), new Vector3(18f, 26f, 18f));

                StationLodBaker.BuildOnRoot(root.transform, "SatDish_CommMega_01", problems);
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            catch (Exception ex)
            {
                problems.Add("Ошибка сборки префаба: " + ex.Message);
                return null;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static SatelliteDishMechanism.SpinUnit BuildSpin(
            Transform target, SatelliteDishMechanism.SpinAxis axis, float rpm, float phase)
        {
            return new SatelliteDishMechanism.SpinUnit
            {
                target = target,
                axis = axis,
                rpm = rpm,
                phase = phase
            };
        }

        private static Dictionary<string, Material> LoadMaterialMap(List<string> problems)
        {
            var map = new Dictionary<string, Material>(StringComparer.Ordinal);
            AddMaterial(map, "M_SATD_Steel_Oxide", MaterialDir + "/M_SATD_Steel_Oxide.mat", problems);
            AddMaterial(map, "M_SATD_Steel_Painted", MaterialDir + "/M_SATD_Steel_Painted.mat", problems);
            AddMaterial(map, "M_SATD_Steel_Dark", BaseSteelDark, problems);
            AddMaterial(map, "M_SATD_Iron_Rust", BaseRust, problems);
            AddMaterial(map, "M_SATD_Brass", BaseBrass, problems);
            AddMaterial(map, "M_SATD_Copper", BaseCopper, problems);
            AddMaterial(map, "M_SATD_Bronze_Dark", BaseBronzeDark, problems);
            AddMaterial(map, "M_SATD_Safety", BaseSafety, problems);
            AddMaterial(map, "M_SATD_Glass", BaseGlass, problems);
            AddMaterial(map, "M_SATD_Light", BaseLamp, problems);
            AddMaterial(map, "M_SATD_Beacon", BaseBeacon, problems);
            AddMaterial(map, "M_SATD_Rubber", BaseRubber, problems);
            AddMaterial(map, "M_SATD_Canvas", BaseCanvas, problems);
            AddMaterial(map, "M_SATD_Cream", BaseCream, problems);
            return map;
        }

        private static void AddMaterial(Dictionary<string, Material> map, string key, string path,
                                        List<string> problems)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                problems.Add("Не найден материал: " + path);
                return;
            }
            map[key] = material;
        }

        private static void AssignMaterials(GameObject instance, Dictionary<string, Material> map,
                                            List<string> problems)
        {
            foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material current = materials[i];
                    if (current == null)
                    {
                        problems.Add(renderer.name + ": пустой слот материала " + i);
                        continue;
                    }
                    if (map.TryGetValue(current.name, out Material mapped))
                    {
                        materials[i] = mapped;
                        continue;
                    }
                    if (!current.name.StartsWith("M_PC_", StringComparison.Ordinal) &&
                        !current.name.StartsWith("M_SATD_", StringComparison.Ordinal))
                        problems.Add(renderer.name + ": неизвестный материал " + current.name);
                }
                renderer.sharedMaterials = materials;
            }
        }

        // ============================================================
        // Audio
        // ============================================================

        private static (AudioSource servo, AudioSource machinery, AudioSource steam, AudioSource gear,
            AudioSource vent, AudioSource radio, AudioSource creak) BuildAudio(Transform root,
            List<string> problems)
        {
            var audioRoot = new GameObject("Audio");
            audioRoot.transform.SetParent(root, false);

            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            AudioMixerGroup sfx = null;
            if (mixer != null)
            {
                AudioMixerGroup[] groups = mixer.FindMatchingGroups("Master/SFX");
                if (groups != null && groups.Length > 0) sfx = groups[0];
            }
            else
            {
                problems.Add("Не найден микшер: " + MixerPath);
            }

            return (
                CreateSource(audioRoot.transform, "Loop_Servo", new Vector3(0f, 196f, 0f), true, 10f, 150f, sfx),
                CreateSource(audioRoot.transform, "Loop_Machinery", new Vector3(0f, 88f, 0f), true, 12f, 170f, sfx),
                CreateSource(audioRoot.transform, "Loop_Steam", new Vector3(0f, 32f, 0f), true, 8f, 110f, sfx),
                CreateSource(audioRoot.transform, "OneShot_GearClank", new Vector3(0f, 186f, 0f), false, 6f, 120f, sfx),
                CreateSource(audioRoot.transform, "OneShot_SteamVent", new Vector3(0f, 36f, 0f), false, 6f, 110f, sfx),
                CreateSource(audioRoot.transform, "OneShot_Radio", new Vector3(0f, 120f, 0f), false, 4f, 80f, sfx),
                CreateSource(audioRoot.transform, "OneShot_Creak", new Vector3(0f, 214f, 0f), false, 8f, 140f, sfx));
        }

        private static AudioSource CreateSource(Transform parent, string name, Vector3 localPosition, bool loop,
                                                float minDistance, float maxDistance, AudioMixerGroup group)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            if (group != null) source.outputAudioMixerGroup = group;
            return source;
        }

        private static AudioClip LoadClip(string clipName)
        {
            return Resources.Load<AudioClip>(SatelliteDishAudio.ClipsResourceFolder + clipName);
        }

        // ============================================================
        // Validation
        // ============================================================

        private static void ValidatePrefab(GameObject prefab, List<string> problems)
        {
            var mechanism = prefab.GetComponent<SatelliteDishMechanism>();
            if (mechanism == null) problems.Add("Нет SatelliteDishMechanism");
            else
            {
                if (mechanism.SpinnerCount < 8)
                    problems.Add("Вращателей должно быть 8, сейчас " + mechanism.SpinnerCount);

                Transform yaw = mechanism.YawBase;
                if (yaw == null) problems.Add("Не привязана поворотная база");
                else
                {
                    if (Mathf.Abs(yaw.position.y - 176f) > 1.5f)
                        problems.Add("Пивот YawBase не на высоте 176 м: " + yaw.position);
                    if (Mathf.Abs(yaw.position.x) > 1.5f || Mathf.Abs(yaw.position.z) > 1.5f)
                        problems.Add("Пивот YawBase не на оси вращения: " + yaw.position);
                }

                Transform dish = mechanism.Dish;
                if (dish == null) problems.Add("Не привязана чаша");
                else
                {
                    if (Mathf.Abs(dish.position.y - 214f) > 1.5f)
                        problems.Add("Пивот чаши не на оси качания 214 м: " + dish.position);
                    if (dish.parent != yaw)
                        problems.Add("Чаша не является дочерней для YawBase");

                    var renderer = dish.GetComponent<Renderer>();
                    if (renderer != null)
                    {
                        Vector3 size = renderer.bounds.size;
                        Debug.Log($"[SatelliteDish] Габарит чаши: {size}");
                        if (size.x < 60f || size.y < 45f)
                            problems.Add("Габарит чаши подозрительно мал: " + size);
                    }
                }

                for (int i = 0; i < mechanism.SpinnerCount; i++)
                {
                    var unit = mechanism.Spinners[i];
                    if (unit?.target == null)
                    {
                        problems.Add("Вращатель " + i + " без трансформа");
                        continue;
                    }
                    var renderer = unit.target.GetComponent<Renderer>();
                    Vector3 size = renderer != null ? renderer.localBounds.size : Vector3.zero;
                    Debug.Log($"[SatelliteDish] Вращатель {i}: {unit.target.name}, axis={unit.axis}, " +
                              $"rpm={unit.rpm}, local size={size}");
                }
            }

            var meshRenderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            if (meshRenderers.Length < 8)
                problems.Add("Мешей меньше 8: " + meshRenderers.Length);

            foreach (var renderer in meshRenderers)
            {
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null)
                    {
                        problems.Add(renderer.name + ": пустой материал");
                        continue;
                    }
                    if (!material.name.StartsWith("M_SATD_", StringComparison.Ordinal) &&
                        !material.name.StartsWith("M_PC_", StringComparison.Ordinal))
                        problems.Add(renderer.name + ": чужой материал " + material.name);
                }
            }

            var audio = prefab.GetComponent<SatelliteDishAudio>();
            if (audio == null) problems.Add("Нет SatelliteDishAudio");
            else
            {
                if (!audio.HasAllClips) problems.Add("Не все аудиоклипы привязаны");
                if (!audio.HasAllSources) problems.Add("Не все AudioSource созданы");
            }

            var bounds = ComputeBounds(prefab);
            Debug.Log($"[SatelliteDish] Габарит префаба: {bounds.size}, центр {bounds.center}");
            if (bounds.size.y < 220f)
                problems.Add("Высота префаба меньше 220 м: " + bounds.size.y);
        }

        private static Bounds ComputeBounds(GameObject instance)
        {
            var renderers = instance.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(instance.transform.position, Vector3.one);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private static void AddBox(GameObject root, string name, Vector3 center, Vector3 size)
        {
            var box = root.AddComponent<BoxCollider>();
            box.name = name;
            box.center = center;
            box.size = size;
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            var all = parent.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (string.Equals(all[i].name, name, StringComparison.Ordinal))
                    return all[i];
            return null;
        }

        private static void CheckAssigned(Transform transform, string label, List<string> problems)
        {
            if (transform == null) problems.Add("Не найден объект: " + label);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent)) return;
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
#endif
