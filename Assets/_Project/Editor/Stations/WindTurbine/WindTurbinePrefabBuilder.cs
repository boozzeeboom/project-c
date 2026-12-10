// WindTurbinePrefabBuilder.cs (T-WINDMILL01)
// Меню:
//   ProjectC/Stations/Wind Turbine/3. Import FBX & Build Prefab
//   ProjectC/Stations/Wind Turbine/4. Validate Prefab
//   ProjectC/Stations/Wind Turbine/5. Build All (Audio + Prefab)
//
// Импортирует WindMill_Mega.fbx, создаёт процедурные варианты M_WIND_*,
// собирает префаб с отдельными ротором и анемометром, вешает механику
// вращения, ближний пространственный звук и статическую коллизию.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.World.WindTurbine;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace ProjectC.EditorTools.Stations
{
    public static class WindTurbinePrefabBuilder
    {
        private const string FbxPath = "Assets/_Project/Art/Models/Stations/WindTurbine/WindMill_Mega.fbx";
        private const string PrefabDir = "Assets/_Project/Prefabs/Stations/WindTurbine";
        private const string PrefabPath = PrefabDir + "/WindMill_Mega_01.prefab";
        private const string MaterialDir = "Assets/_Project/Materials/WindTurbine";
        private const string MixerPath = "Assets/_Project/Resources/Audio/ProjectMixer.mixer";
        private const string ClipsFolder = WindTurbineAudioBuilder.ClipsFolder;

        private const string BaseSteel = "Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat";
        private const string BaseSteelDark = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat";
        private const string BaseSafety = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Safety.mat";
        private const string BaseConcrete = "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat";
        private const string BaseRust = "Assets/_Project/Materials/Iron/M_PC_IronRust.mat";
        private const string BaseBrass = "Assets/_Project/Materials/Bronze/M_PC_Bronze_Brass.mat";
        private const string BaseCopper = "Assets/_Project/Materials/Bronze/M_PC_Bronze.mat";
        private const string BaseBrickRed = "Assets/_Project/Materials/Brick/M_PC_Brick_Red.mat";
        private const string BaseWoodDark = "Assets/_Project/Materials/Wood/M_PC_Wood_Dark.mat";
        private const string BaseWoodOchre = "Assets/_Project/Materials/Wood/M_PC_Wood_Ochre.mat";
        private const string BaseGlassGreen = "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Green.mat";
        private const string BaseGlassAmber = "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Amber.mat";
        private const string BaseLampGreen = "Assets/_Project/Materials/Lantern/M_PC_Lantern_Green.mat";
        private const string BaseLampWarm = "Assets/_Project/Materials/Lantern/M_PC_Lantern.mat";
        private const string BaseRubber = "Assets/_Project/Materials/Plastic/M_PC_Plastic_Rubber.mat";

        private const string ClipRotor = WindTurbineAudioBuilder.RotorLoop;
        private const string ClipGenerator = WindTurbineAudioBuilder.GeneratorLoop;
        private const string ClipElectrical = WindTurbineAudioBuilder.ElectricalLoop;
        private const string ClipGearA = WindTurbineAudioBuilder.GearCreakA;
        private const string ClipGearB = WindTurbineAudioBuilder.GearCreakB;
        private const string ClipGearC = WindTurbineAudioBuilder.GearCreakC;
        private const string ClipGroanA = WindTurbineAudioBuilder.MetalGroanA;
        private const string ClipGroanB = WindTurbineAudioBuilder.MetalGroanB;
        private const string ClipRelayA = WindTurbineAudioBuilder.RelayClickA;
        private const string ClipRelayB = WindTurbineAudioBuilder.RelayClickB;

        [MenuItem("ProjectC/Stations/Wind Turbine/3. Import FBX & Build Prefab", false, 332)]
        public static void ImportAndBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[WindTurbine] Остановите Play Mode перед сборкой префаба.");
                return;
            }

            EnsureFolder(PrefabDir);
            EnsureFolder(MaterialDir);
            EnsureFolder(ClipsFolder);

            var problems = new List<string>();
            CreateMaterialVariants(problems);
            ConfigureAudioImports(problems);
            ConfigureModelImporter(problems);

            AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.Refresh();

            var prefab = BuildPrefab(problems);
            if (prefab != null)
                ValidatePrefab(prefab, problems);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Report(problems, "Префаб собран: " + PrefabPath);
        }

        [MenuItem("ProjectC/Stations/Wind Turbine/4. Validate Prefab", false, 333)]
        public static void ValidateExisting()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError("[WindTurbine] Нет префаба: " + PrefabPath);
                return;
            }

            var problems = new List<string>();
            ValidatePrefab(prefab, problems);
            Report(problems, "Проверка пройдена.");
        }

        [MenuItem("ProjectC/Stations/Wind Turbine/5. Build All (Audio + Prefab)", false, 334)]
        public static void BuildAll()
        {
            Debug.Log("[WindTurbineAudio] " + WindTurbineAudioBuilder.GenerateAll());
            ImportAndBuild();
        }

        // ============================================================
        // Materials
        // ============================================================

        private static void CreateMaterialVariants(List<string> problems)
        {
            CreateSteelVariant("M_WIND_Steel_Patina", BaseSteel,
                new Color(0.32f, 0.44f, 0.41f), 0.58f, 0.48f, 1.20f, problems);
            CreateSteelVariant("M_WIND_Steel_Warm", BaseSteel,
                new Color(0.47f, 0.43f, 0.34f), 0.72f, 0.42f, 1.25f, problems);

            var brick = LoadOrCreate("M_WIND_Brick_Soot", BaseBrickRed, problems);
            if (brick != null)
            {
                SetColor(brick, "_Brick_Color", new Color(0.30f, 0.20f, 0.17f));
                SetColor(brick, "_Brick_Light_Color", new Color(0.43f, 0.29f, 0.23f));
                EditorUtility.SetDirty(brick);
            }

            var wood = LoadOrCreate("M_WIND_Wood_Tar", BaseWoodDark, problems);
            if (wood != null)
            {
                SetColor(wood, "_Wood_Color", new Color(0.13f, 0.09f, 0.06f));
                SetColor(wood, "_Grain_Color", new Color(0.09f, 0.06f, 0.04f));
                SetColor(wood, "_LateWood_Color", new Color(0.06f, 0.04f, 0.03f));
                SetColor(wood, "_Wear_Color", new Color(0.22f, 0.17f, 0.12f));
                EditorUtility.SetDirty(wood);
            }

            var ceramic = LoadOrCreate("M_WIND_Ceramic", BaseConcrete, problems);
            if (ceramic != null)
            {
                SetColor(ceramic, "_Concrete_Color", new Color(0.83f, 0.81f, 0.75f));
                SetColor(ceramic, "_Mottle_Color", new Color(0.72f, 0.70f, 0.66f));
                SetFloat(ceramic, "_Smoothness", 0.30f);
                EditorUtility.SetDirty(ceramic);
            }

            CreateLightningMaterial("M_WIND_Lightning_Core", new Color(4.0f, 5.2f, 8.0f, 1f), 1.2f, problems);
            CreateLightningMaterial("M_WIND_Lightning_Glow", new Color(0.45f, 0.75f, 2.0f, 1f), 0.9f, problems);
        }

        private static void CreateSteelVariant(string assetName, string basePath, Color steelColor,
            float rustAmount, float smoothness, float wearAmount, List<string> problems)
        {
            var material = LoadOrCreate(assetName, basePath, problems);
            if (material == null) return;
            SetColor(material, "_Steel_Color", steelColor);
            SetFloat(material, "_Rust_Amount", rustAmount);
            SetFloat(material, "_Rust_Threshold", 0.68f);
            SetFloat(material, "_Smoothness", smoothness);
            SetFloat(material, "_Wear_Amount", wearAmount);
            EditorUtility.SetDirty(material);
        }

        private static Material LoadOrCreate(string assetName, string basePath, List<string> problems)
        {
            string path = MaterialDir + "/" + assetName + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            var baseMaterial = AssetDatabase.LoadAssetAtPath<Material>(basePath);
            if (baseMaterial == null)
            {
                problems.Add("Не найден базовый материал: " + basePath);
                return null;
            }

            var material = new Material(baseMaterial) { name = assetName };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static Material CreateLightningMaterial(string assetName, Color tint, float intensity,
            List<string> problems)
        {
            string path = MaterialDir + "/" + assetName + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find("ProjectC/StormLightning");
                if (shader == null)
                {
                    problems.Add("Не найден шейдер ProjectC/StormLightning");
                    return null;
                }
                material = new Material(shader) { name = assetName };
                AssetDatabase.CreateAsset(material, path);
            }
            SetColor(material, "_Tint", tint);
            SetFloat(material, "_Intensity", intensity);
            SetFloat(material, "_Softness", 0.35f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void SetColor(Material material, string property, Color value)
        {
            if (material.HasProperty(property)) material.SetColor(property, value);
        }

        private static void SetFloat(Material material, string property, float value)
        {
            if (material.HasProperty(property)) material.SetFloat(property, value);
        }

        private static Dictionary<string, Material> LoadMaterialMap(List<string> problems)
        {
            var map = new Dictionary<string, Material>(StringComparer.Ordinal);
            AddMaterial(map, "M_WIND_Steel_Patina", MaterialDir + "/M_WIND_Steel_Patina.mat", problems);
            AddMaterial(map, "M_WIND_Steel_Warm", MaterialDir + "/M_WIND_Steel_Warm.mat", problems);
            AddMaterial(map, "M_WIND_Brick_Soot", MaterialDir + "/M_WIND_Brick_Soot.mat", problems);
            AddMaterial(map, "M_WIND_Wood_Tar", MaterialDir + "/M_WIND_Wood_Tar.mat", problems);
            AddMaterial(map, "M_WIND_Ceramic", MaterialDir + "/M_WIND_Ceramic.mat", problems);
            AddMaterial(map, "M_WIND_Brick_Red", BaseBrickRed, problems);
            AddMaterial(map, "M_WIND_Wood_Ochre", BaseWoodOchre, problems);
            AddMaterial(map, "M_WIND_Steel_Dark", BaseSteelDark, problems);
            AddMaterial(map, "M_WIND_Iron_Rust", BaseRust, problems);
            AddMaterial(map, "M_WIND_Brass", BaseBrass, problems);
            AddMaterial(map, "M_WIND_Copper", BaseCopper, problems);
            AddMaterial(map, "M_WIND_Concrete", BaseConcrete, problems);
            AddMaterial(map, "M_WIND_Safety", BaseSafety, problems);
            AddMaterial(map, "M_WIND_Glass", BaseGlassGreen, problems);
            AddMaterial(map, "M_WIND_Glass_Amber", BaseGlassAmber, problems);
            AddMaterial(map, "M_WIND_Light", BaseLampGreen, problems);
            AddMaterial(map, "M_WIND_Light_Warm", BaseLampWarm, problems);
            AddMaterial(map, "M_WIND_Rubber", BaseRubber, problems);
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
                        !current.name.StartsWith("M_WIND_", StringComparison.Ordinal))
                        problems.Add(renderer.name + ": неизвестный материал " + current.name);
                }
                renderer.sharedMaterials = materials;
            }
        }

        // ============================================================
        // Audio import
        // ============================================================

        private static void ConfigureAudioImports(List<string> problems)
        {
            string[] names =
            {
                ClipRotor, ClipGenerator, ClipElectrical,
                ClipGearA, ClipGearB, ClipGearC,
                ClipGroanA, ClipGroanB, ClipRelayA, ClipRelayB,
            };
            foreach (string clipName in names)
            {
                string path = ClipsFolder + "/" + clipName + ".wav";
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null)
                {
                    problems.Add("Нет аудиофайла: " + path);
                    continue;
                }

                bool isLoop = clipName.EndsWith("_Loop", StringComparison.Ordinal);
                var settings = importer.defaultSampleSettings;
                settings.loadType = isLoop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = isLoop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.PCM;
                settings.quality = isLoop ? 0.78f : 1f;
                settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                settings.preloadAudioData = true;
                importer.defaultSampleSettings = settings;
                importer.forceToMono = true;
                importer.loadInBackground = isLoop;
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

        private static GameObject BuildPrefab(List<string> problems)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (model == null)
            {
                problems.Add("Не загрузилась модель: " + FbxPath);
                return null;
            }

            var materials = LoadMaterialMap(problems);
            var root = new GameObject("WindMill_Mega_01");
            try
            {
                var instance = UnityEngine.Object.Instantiate(model);
                instance.name = "Model";
                instance.transform.SetParent(root.transform, false);

                foreach (var collider in instance.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(collider);
                foreach (var rigidbody in instance.GetComponentsInChildren<Rigidbody>(true))
                    UnityEngine.Object.DestroyImmediate(rigidbody);
                foreach (var animator in instance.GetComponentsInChildren<Animator>(true))
                    UnityEngine.Object.DestroyImmediate(animator);

                AssignMaterials(instance, materials, problems);

                Transform rotor = FindDeep(instance.transform, "WindMill_Rotor");
                Transform anemometer = FindDeep(instance.transform, "WindMill_Anemometer");
                CheckAssigned(rotor, "WindMill_Rotor", problems);
                CheckAssigned(anemometer, "WindMill_Anemometer", problems);

                var mechanism = root.AddComponent<WindTurbineMechanism>();
                mechanism.Bind(
                    new WindTurbineMechanism.RotorUnit
                    {
                        rotor = rotor,
                        axis = WindTurbineMechanism.SpinAxis.Y,
                        rpm = 8.5f,
                        spinUpSeconds = 14f,
                        phase = 0f
                    },
                    new WindTurbineMechanism.AnemometerUnit
                    {
                        spinner = anemometer,
                        axis = WindTurbineMechanism.SpinAxis.Z,
                        rpm = 120f,
                        phase = 0.35f
                    });

                var sources = BuildAudio(root.transform, problems);
                var audio = root.AddComponent<WindTurbineAudio>();
                audio.Bind(
                    LoadClip(ClipRotor, problems), LoadClip(ClipGenerator, problems),
                    LoadClip(ClipElectrical, problems),
                    new[] { LoadClip(ClipGearA, problems), LoadClip(ClipGearB, problems), LoadClip(ClipGearC, problems) },
                    new[] { LoadClip(ClipGroanA, problems), LoadClip(ClipGroanB, problems) },
                    new[] { LoadClip(ClipRelayA, problems), LoadClip(ClipRelayB, problems) },
                    sources.rotor, sources.generator, sources.electrical,
                    sources.gear, sources.groan, sources.relay);

                var lightning = root.AddComponent<WindTurbineLightningVfx>();
                lightning.Bind(
                    AssetDatabase.LoadAssetAtPath<Material>(MaterialDir + "/M_WIND_Lightning_Core.mat"),
                    AssetDatabase.LoadAssetAtPath<Material>(MaterialDir + "/M_WIND_Lightning_Glow.mat"));
                lightning.ApplyDefaultAnchors();

                AddStaticColliders(root);

                StationLodBaker.BuildOnRoot(root.transform, "WindMill_Mega_01", problems);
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

        private static (AudioSource rotor, AudioSource generator, AudioSource electrical,
            AudioSource gear, AudioSource groan, AudioSource relay)
            BuildAudio(Transform root, List<string> problems)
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
                rotor: CreateSource(audioRoot.transform, "Loop_Rotor", new Vector3(0f, 26.6f, 8.2f),
                    true, 8f, 95f, sfx),
                generator: CreateSource(audioRoot.transform, "Loop_Generator", new Vector3(0f, 4.6f, -7.3f),
                    true, 6f, 55f, sfx),
                electrical: CreateSource(audioRoot.transform, "Loop_Electrical", new Vector3(6.9f, 2.2f, -4.4f),
                    true, 3f, 35f, sfx),
                gear: CreateSource(audioRoot.transform, "OneShot_Gear", new Vector3(0f, 25.2f, 1.0f),
                    false, 5f, 45f, sfx),
                groan: CreateSource(audioRoot.transform, "OneShot_Groan", new Vector3(0f, 12f, 0f),
                    false, 6f, 45f, sfx),
                relay: CreateSource(audioRoot.transform, "OneShot_Relay", new Vector3(6.9f, 2.0f, -4.4f),
                    false, 2f, 26f, sfx));
        }

        private static AudioSource CreateSource(Transform parent, string name, Vector3 localPosition,
            bool loop, float minDistance, float maxDistance, AudioMixerGroup group)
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

        private static AudioClip LoadClip(string clipName, List<string> problems)
        {
            string path = ClipsFolder + "/" + clipName + ".wav";
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null) problems.Add("Не загрузился клип: " + path);
            return clip;
        }

        private static void AddStaticColliders(GameObject root)
        {
            AddBox(root, "Collider_Plinth", new Vector3(0f, 1.1f, 0f), new Vector3(16.0f, 1.6f, 16.0f));
            AddBox(root, "Collider_Tower_Low", new Vector3(0f, 5.1f, 0f), new Vector3(13.6f, 6.6f, 13.6f));
            AddBox(root, "Collider_Tower_Mid", new Vector3(0f, 11.1f, 0f), new Vector3(12.2f, 6.2f, 12.2f));
            AddBox(root, "Collider_Tower_High", new Vector3(0f, 19.0f, 0f), new Vector3(10.2f, 10.0f, 10.2f));
            AddBox(root, "Collider_Catwalk", new Vector3(0f, 14.0f, 0f), new Vector3(13.4f, 0.55f, 13.4f));
            AddBox(root, "Collider_Annex", new Vector3(0f, 4.7f, -7.3f), new Vector3(9.6f, 8.6f, 5.0f));
            AddBox(root, "Collider_Cap", new Vector3(0f, 26.3f, 0.1f), new Vector3(6.2f, 5.0f, 10.2f));
            AddBox(root, "Collider_Bearing", new Vector3(0f, 26.6f, 5.4f), new Vector3(3.8f, 3.8f, 2.6f));
            AddBox(root, "Collider_Transformer", new Vector3(7.0f, 2.15f, -4.4f), new Vector3(2.9f, 3.9f, 2.1f));
            AddBox(root, "Collider_Generator", new Vector3(5.65f, 3.4f, -7.3f), new Vector3(2.8f, 2.4f, 2.4f));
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

        // ============================================================
        // Validation
        // ============================================================

        private static void ValidatePrefab(GameObject prefab, List<string> problems)
        {
            var mechanism = prefab.GetComponent<WindTurbineMechanism>();
            if (mechanism == null) problems.Add("Нет WindTurbineMechanism");
            else
            {
                if (mechanism.Rotor == null) problems.Add("Не назначен ротор");
                else
                {
                    var renderer = mechanism.Rotor.GetComponent<Renderer>();
                    Vector3 size = renderer != null ? renderer.localBounds.size : Vector3.zero;
                    Debug.Log($"[WindTurbine] Ротор: {mechanism.Rotor.name}, local size={size}");
                    if (renderer == null) problems.Add("У ротора нет Renderer");
                    else if (!(size.y < size.x && size.y < size.z))
                        problems.Add(mechanism.Rotor.name + ": ось ротора не Y (local size " + size + ")");
                    else
                    {
                        Vector3 worldSize = renderer.bounds.size;
                        Debug.Log($"[WindTurbine] Ротор world size={worldSize}");
                        if (Mathf.Max(worldSize.x, worldSize.z) < 28f)
                            problems.Add("Ротор меньше 28 м по диаметру: " + worldSize);
                    }
                }

                if (mechanism.Anemometer == null) problems.Add("Не назначен анемометр");
            }

            var audio = prefab.GetComponent<WindTurbineAudio>();
            if (audio == null) problems.Add("Нет WindTurbineAudio");
            else
            {
                if (!audio.HasAllClips) problems.Add("Не все звуковые клипы назначены");
                if (!audio.HasAllSources) problems.Add("Не все AudioSource назначены");
            }

            var lightning = prefab.GetComponent<WindTurbineLightningVfx>();
            if (lightning == null) problems.Add("Нет WindTurbineLightningVfx");
            else if (lightning.AnchorCount == 0) problems.Add("У VFX разрядов нет точек");

            var boxColliders = prefab.GetComponents<BoxCollider>();
            if (boxColliders.Length < 10) problems.Add("Коллайдеров меньше 10, сейчас " + boxColliders.Length);

            int tris = 0;
            int rendererCount = 0;
            foreach (var renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                rendererCount++;
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null)
                    for (int sub = 0; sub < filter.sharedMesh.subMeshCount; sub++)
                        tris += (int)(filter.sharedMesh.GetIndexCount(sub) / 3);

                var names = new List<string>();
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null) problems.Add(renderer.name + ": пустой материал");
                    else if (!material.name.StartsWith("M_WIND_", StringComparison.Ordinal) &&
                             !material.name.StartsWith("M_PC_", StringComparison.Ordinal))
                        problems.Add(renderer.name + ": материал вне палитры " + material.name);
                    if (material != null) names.Add(material.name);
                }
                Debug.Log("[WindTurbine] Renderer " + renderer.name + ": " + string.Join(", ", names));
            }

            var model = prefab.transform.Find("Model");
            if (model == null) problems.Add("Нет дочернего Model");
            if (rendererCount != 3) problems.Add("Ожидалось 3 рендерера (корпус, ротор, анемометр), сейчас " + rendererCount);

            Debug.Log($"[WindTurbine] Итог: renderers={rendererCount}, tris={tris}, " +
                      $"colliders={boxColliders.Length}, model={(model != null ? "OK" : "нет")}");
            if (tris > 60000) problems.Add("Слишком много треугольников: " + tris);
        }

        private static void Report(List<string> problems, string success)
        {
            if (problems.Count == 0)
            {
                Debug.Log("[WindTurbine] " + success);
                return;
            }
            foreach (string problem in problems)
                Debug.LogError("[WindTurbine] " + problem);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent)) return;
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
#endif
