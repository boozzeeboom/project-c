// WaterStoragePrefabBuilder.cs (T-WST01)
// Меню: ProjectC/Stations/Water Storage/...
//  2. Импортирует FBX (1:1, без анимации/камер/света), создаёт процедурные
//     варианты M_PC_Steel_v2 (бирюзовые резервуары и патиновые трубы), собирает
//     префаб с шестью отдельными заслонками, механикой и ближним звуком.
//  3. Проверяет собранный префаб (материалы, пивоты, клипы, коллайдеры).
//  4. Пересобирает варианты материалов.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.World.WaterStorage;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace ProjectC.EditorTools.Stations.WaterStorage
{
    public static class WaterStoragePrefabBuilder
    {
        private const string FbxPath = "Assets/_Project/Art/Models/Stations/WaterStorage/WST_Reservoir.fbx";
        private const string PrefabDir = "Assets/_Project/Prefabs/Stations/WaterStorage";
        private const string PrefabPath = PrefabDir + "/WaterStorage_Reservoir_01.prefab";
        private const string MaterialDir = "Assets/_Project/Materials/WaterStorage";
        private const string ClipsFolder = "Assets/_Project/Resources/Audio/Machines/WaterStorage";
        private const string MixerPath = "Assets/_Project/Resources/Audio/ProjectMixer.mixer";

        private const string BaseSteel = "Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat";
        private const string BaseSteelDark = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat";
        private const string BaseSafety = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Safety.mat";
        private const string BaseRust = "Assets/_Project/Materials/Iron/M_PC_IronRust.mat";
        private const string BaseCopper = "Assets/_Project/Materials/Bronze/M_PC_Bronze.mat";
        private const string BaseBrass = "Assets/_Project/Materials/Bronze/M_PC_Bronze_Brass.mat";
        private const string BaseConcrete = "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat";
        private const string BasePlate = "Assets/_Project/Materials/Plate/M_PC_Plate.mat";
        private const string BaseGlass = "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Green.mat";
        private const string BaseLampGreen = "Assets/_Project/Materials/Lantern/M_PC_Lantern_Green.mat";
        private const string BaseLampRed = "Assets/_Project/Materials/Lantern/M_PC_Lantern_Red.mat";
        private const string BaseRubber = "Assets/_Project/Materials/Plastic/M_PC_Plastic_Rubber.mat";

        private const string ClipPump = "WaterStorage_Pump_Hum_Loop";
        private const string ClipWater = "WaterStorage_Water_Trickle_Loop";
        private const string ClipRumble = "WaterStorage_Reservoir_Rumble_Loop";
        private const string ClipHiss = "WaterStorage_Valve_Hiss";
        private const string ClipKnock = "WaterStorage_Pipe_Knock";
        private const string ClipCreak = "WaterStorage_Damper_Creak";
        private const string ClipClank = "WaterStorage_Damper_Clank";

        private static readonly string[] DamperNames =
        {
            "WST_Damper_Front_01", "WST_Damper_Front_02", "WST_Damper_Front_03", "WST_Damper_Front_04",
            "WST_Damper_Back_01", "WST_Damper_Back_02",
        };

        [MenuItem("ProjectC/Stations/Water Storage/2. Import FBX & Build Prefab", false, 322)]
        public static void ImportAndBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[WaterStorage] Остановите Play Mode перед сборкой префаба.");
                return;
            }

            EnsureFolder(PrefabDir);
            EnsureFolder(MaterialDir);

            var problems = new List<string>();
            CreateMaterialVariants(problems);
            ConfigureAudioImports(problems);
            ConfigureModelImporter(problems);

            AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.Refresh();

            GameObject prefab = BuildPrefab(problems);
            if (prefab != null) ValidatePrefab(prefab, problems);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (problems.Count == 0)
                Debug.Log("[WaterStorage] Префаб собран: " + PrefabPath);
            else
                foreach (string problem in problems)
                    Debug.LogError("[WaterStorage] " + problem);
        }

        [MenuItem("ProjectC/Stations/Water Storage/3. Validate Prefab", false, 323)]
        public static void ValidateExisting()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError("[WaterStorage] Нет префаба: " + PrefabPath);
                return;
            }

            var problems = new List<string>();
            ValidatePrefab(prefab, problems);
            if (problems.Count == 0)
                Debug.Log("[WaterStorage] Проверка пройдена.");
            else
                foreach (string problem in problems)
                    Debug.LogError("[WaterStorage] " + problem);
        }

        [MenuItem("ProjectC/Stations/Water Storage/4. Rebuild Material Variants", false, 324)]
        public static void RebuildMaterials()
        {
            var problems = new List<string>();
            CreateMaterialVariants(problems);
            AssetDatabase.SaveAssets();
            foreach (string problem in problems)
                Debug.LogWarning("[WaterStorage] " + problem);
            Debug.Log("[WaterStorage] Варианты материалов обновлены.");
        }

        // ============================================================
        // Materials
        // ============================================================

        private static void CreateMaterialVariants(List<string> problems)
        {
            CreateVariant("M_WST_Tank_Teal", BaseSteel, new Color(0.17f, 0.30f, 0.33f),
                          rustAmount: 0.58f, smoothness: 0.50f, metallic: 0.62f, problems);
            CreateVariant("M_WST_Pipe_Patina", BaseSteel, new Color(0.20f, 0.44f, 0.40f),
                          rustAmount: 0.80f, smoothness: 0.34f, metallic: 0.42f, problems);
        }

        private static Material CreateVariant(string assetName, string basePath, Color steelColor,
                                              float rustAmount, float smoothness, float metallic,
                                              List<string> problems)
        {
            string path = MaterialDir + "/" + assetName + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                ApplySteelLook(existing, steelColor, rustAmount, smoothness, metallic);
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
            ApplySteelLook(material, steelColor, rustAmount, smoothness, metallic);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void ApplySteelLook(Material material, Color steelColor, float rustAmount,
                                           float smoothness, float metallic)
        {
            if (material.HasProperty("_Steel_Color")) material.SetColor("_Steel_Color", steelColor);
            if (material.HasProperty("_Rust_Amount")) material.SetFloat("_Rust_Amount", rustAmount);
            if (material.HasProperty("_Rust_Threshold")) material.SetFloat("_Rust_Threshold", 0.64f);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Wear_Amount")) material.SetFloat("_Wear_Amount", 1.2f);
        }

        // ============================================================
        // Audio import
        // ============================================================

        private static void ConfigureAudioImports(List<string> problems)
        {
            string[] clips = { ClipPump, ClipWater, ClipRumble, ClipHiss, ClipKnock, ClipCreak, ClipClank };
            foreach (string clip in clips)
            {
                string path = ClipsFolder + "/" + clip + ".wav";
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null)
                {
                    problems.Add("Нет аудиофайла: " + path + " (сначала 1. Build Procedural SFX)");
                    continue;
                }

                bool loop = clip.EndsWith("_Loop", StringComparison.Ordinal);
                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                settings.loadType = loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = loop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.PCM;
                settings.quality = loop ? 0.70f : 1f;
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

        private static GameObject BuildPrefab(List<string> problems)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (model == null)
            {
                problems.Add("Не загрузилась модель: " + FbxPath);
                return null;
            }

            var materials = LoadMaterialMap(problems);
            var root = new GameObject("WaterStorage_Reservoir_01");
            try
            {
                var instance = UnityEngine.Object.Instantiate(model);
                instance.name = "Model";
                instance.transform.SetParent(root.transform, false);

                foreach (var collider in instance.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(collider);
                foreach (var body in instance.GetComponentsInChildren<Rigidbody>(true))
                    UnityEngine.Object.DestroyImmediate(body);
                foreach (var animator in instance.GetComponentsInChildren<Animator>(true))
                    UnityEngine.Object.DestroyImmediate(animator);

                AssignMaterials(instance, materials, problems);

                var dampers = new List<WaterStorageMechanism.DamperUnit>();
                float[] cycles = { 36f, 42f, 39f, 45f, 47f, 50f };
                float[] phases = { 0.02f, 0.29f, 0.55f, 0.78f, 0.14f, 0.66f };
                for (int i = 0; i < DamperNames.Length; i++)
                {
                    Transform damper = FindDeep(instance.transform, DamperNames[i]);
                    CheckAssigned(damper, DamperNames[i], problems);
                    if (damper == null) continue;
                    dampers.Add(new WaterStorageMechanism.DamperUnit
                    {
                        damper = damper,
                        hingeAxis = WaterStorageMechanism.HingeAxis.X,
                        openAngle = i < 4 ? 52f : 46f,
                        closedAngle = 0f,
                        cycleSeconds = cycles[i],
                        phase = phases[i],
                    });
                }

                var mechanism = root.AddComponent<WaterStorageMechanism>();
                mechanism.Bind(dampers);

                var sources = BuildAudio(root.transform, problems);
                var audio = root.AddComponent<WaterStorageAudio>();
                audio.Bind(LoadClip(ClipPump), LoadClip(ClipWater), LoadClip(ClipRumble),
                           LoadClip(ClipHiss), LoadClip(ClipKnock), LoadClip(ClipCreak), LoadClip(ClipClank),
                           sources.pump, sources.water, sources.rumble, sources.hiss,
                           sources.knock, sources.creak, sources.clank);

                AddBox(root, "Collider_Base", new Vector3(0f, 2.7f, 0f), new Vector3(19.8f, 5.4f, 19.8f));
                AddBox(root, "Collider_Deck", new Vector3(0f, 6.82f, 0f), new Vector3(19.3f, 0.36f, 19.3f));
                AddBox(root, "Collider_Tank_FL", new Vector3(-4.3f, 11.5f, 4.3f), new Vector3(6.4f, 8.2f, 6.4f));
                AddBox(root, "Collider_Tank_FR", new Vector3(4.3f, 11.5f, 4.3f), new Vector3(6.4f, 8.2f, 6.4f));
                AddBox(root, "Collider_Tank_BL", new Vector3(-4.3f, 11.5f, -4.3f), new Vector3(6.4f, 8.2f, 6.4f));
                AddBox(root, "Collider_Tank_BR", new Vector3(4.3f, 11.5f, -4.3f), new Vector3(6.4f, 8.2f, 6.4f));
                AddBox(root, "Collider_Cabin", new Vector3(12.8f, 8.9f, -4.9f), new Vector3(5.2f, 4.8f, 5.2f));

                StationLodBaker.BuildOnRoot(root.transform, "WaterStorage_Reservoir_01", problems);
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

        private static Dictionary<string, Material> LoadMaterialMap(List<string> problems)
        {
            var map = new Dictionary<string, Material>(StringComparer.Ordinal);
            AddMaterial(map, "WST_Tank_Teal", MaterialDir + "/M_WST_Tank_Teal.mat", problems);
            AddMaterial(map, "WST_Pipe_Patina", MaterialDir + "/M_WST_Pipe_Patina.mat", problems);
            AddMaterial(map, "WST_Steel", BaseSteel, problems);
            AddMaterial(map, "WST_Steel_Dark", BaseSteelDark, problems);
            AddMaterial(map, "WST_Safety", BaseSafety, problems);
            AddMaterial(map, "WST_Pipe_Rust", BaseRust, problems);
            AddMaterial(map, "WST_Copper", BaseCopper, problems);
            AddMaterial(map, "WST_Brass", BaseBrass, problems);
            AddMaterial(map, "WST_Concrete", BaseConcrete, problems);
            AddMaterial(map, "WST_Deck", BasePlate, problems);
            AddMaterial(map, "WST_Glass", BaseGlass, problems);
            AddMaterial(map, "WST_Lamp_Green", BaseLampGreen, problems);
            AddMaterial(map, "WST_Lamp_Red", BaseLampRed, problems);
            AddMaterial(map, "WST_Rubber", BaseRubber, problems);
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
                        !current.name.StartsWith("M_WST_", StringComparison.Ordinal))
                        problems.Add(renderer.name + ": неизвестный материал " + current.name);
                }
                renderer.sharedMaterials = materials;
            }
        }

        private static (AudioSource pump, AudioSource water, AudioSource rumble, AudioSource hiss,
            AudioSource knock, AudioSource creak, AudioSource clank) BuildAudio(Transform root,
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
                CreateSource(audioRoot.transform, "Loop_Pumps", new Vector3(0f, 2.2f, -3.5f), true, 4f, 46f, sfx),
                CreateSource(audioRoot.transform, "Loop_Water", new Vector3(-2.5f, 7.8f, -2.5f), true, 3f, 40f, sfx),
                CreateSource(audioRoot.transform, "Loop_Reservoirs", new Vector3(4.3f, 6.9f, 4.3f), true, 5f, 55f, sfx),
                CreateSource(audioRoot.transform, "OneShot_ValveHiss", new Vector3(0f, 5.0f, 8.4f), false, 3f, 38f, sfx),
                CreateSource(audioRoot.transform, "OneShot_PipeKnock", new Vector3(0f, 2.6f, -3.0f), false, 2f, 32f, sfx),
                CreateSource(audioRoot.transform, "OneShot_DamperCreak", new Vector3(0f, 2.9f, 8.8f), false, 2f, 34f, sfx),
                CreateSource(audioRoot.transform, "OneShot_DamperClank", new Vector3(0f, 4.4f, 8.8f), false, 2f, 36f, sfx));
        }

        private static AudioSource CreateSource(Transform parent, string name, Vector3 localPosition,
                                                bool loop, float minDistance, float maxDistance,
                                                AudioMixerGroup group)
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
            => Resources.Load<AudioClip>(WaterStorageAudio.ClipsResourceFolder + clipName);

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

        private static void ValidatePrefab(GameObject prefab, List<string> problems)
        {
            var mechanism = prefab.GetComponent<WaterStorageMechanism>();
            if (mechanism == null) problems.Add("Нет WaterStorageMechanism");
            else
            {
                if (mechanism.DamperCount != DamperNames.Length)
                    problems.Add("Заслонок должно быть " + DamperNames.Length + ", сейчас " + mechanism.DamperCount);

                var dampers = mechanism.Dampers;
                for (int i = 0; i < dampers.Count; i++)
                {
                    var unit = dampers[i];
                    if (unit.damper == null) continue;
                    var renderer = unit.damper.GetComponent<Renderer>();
                    Vector3 center = renderer != null ? renderer.localBounds.center : Vector3.zero;
                    Debug.Log($"[WaterStorage] Заслонка {i}: {unit.damper.name}, axis={unit.hingeAxis}, " +
                              $"openAngle={unit.openAngle}, local center={center}");
                    if (center.magnitude < 0.2f)
                        problems.Add(unit.damper.name + ": пивот в центре меша, не на шарнире");
                }
            }

            var audio = prefab.GetComponent<WaterStorageAudio>();
            if (audio == null) problems.Add("Нет WaterStorageAudio");
            else
            {
                if (!audio.HasAllClips) problems.Add("Не все звуковые клипы назначены");
                if (!audio.HasAllSources) problems.Add("Не все AudioSource назначены");
            }

            var boxColliders = prefab.GetComponents<BoxCollider>();
            if (boxColliders.Length < 3) problems.Add("Коллайдеров меньше 3");

            int rendererCount = 0;
            int tris = 0;
            foreach (var renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                rendererCount++;
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null)
                    tris += filter.sharedMesh.triangles.Length / 3;

                var names = new List<string>();
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null)
                        problems.Add(renderer.name + ": пустой материал");
                    else if (!material.name.StartsWith("M_PC_", StringComparison.Ordinal) &&
                             !material.name.StartsWith("M_WST_", StringComparison.Ordinal))
                        problems.Add(renderer.name + ": материал вне палитры " + material.name);
                    if (material != null) names.Add(material.name);
                }
                Debug.Log("[WaterStorage] Renderer " + renderer.name + ": " + string.Join(", ", names));
            }

            var model = prefab.transform.Find("Model");
            if (model != null)
            {
                Debug.Log($"[WaterStorage] Model localScale={model.localScale}, rotation={model.localEulerAngles}, " +
                          $"bounds={ComputeBounds(model.gameObject)}");
            }

            var importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
            if (importer != null)
                Debug.Log($"[WaterStorage] fileScale={importer.fileScale}, globalScale={importer.globalScale}");

            Debug.Log($"[WaterStorage] Проверка: {rendererCount} рендереров, ~{tris} трис, " +
                      $"коллайдеров {boxColliders.Length}.");
        }

        // ============================================================
        // Folders
        // ============================================================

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
