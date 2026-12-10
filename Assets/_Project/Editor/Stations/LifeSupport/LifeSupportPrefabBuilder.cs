// LifeSupportPrefabBuilder.cs (T-LIFE50)
// Меню:
//   ProjectC/Stations/Life Support/3. Import FBX & Build Prefabs
//   ProjectC/Stations/Life Support/4. Validate Prefabs
//   ProjectC/Stations/Life Support/5. Build All (Audio + Prefabs)
//
// Шесть FBX по категориям (WSP/HTR/WAT/AIR/PWR/SHL) содержат 50 корней.
// Для каждого корня собирается префаб: процедурные M_LS_* материалы,
// универсальный привод (роторы/заслонки/поршни/створки), ближний 3D-звук,
// примитивные Shuriken-VFX из FX-анкоров и составные коллайдеры.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.World.LifeSupport;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;

namespace ProjectC.EditorTools.Stations
{
    public static class LifeSupportPrefabBuilder
    {
        private const string FbxDir = "Assets/_Project/Art/Models/Stations/LifeSupport";
        private const string PrefabDir = "Assets/_Project/Prefabs/Stations/LifeSupport";
        private const string MaterialDir = "Assets/_Project/Materials/LifeSupport";
        private const string MixerPath = "Assets/_Project/Resources/Audio/ProjectMixer.mixer";
        private const string VfxSmokeMaterial = "Assets/_Project/Materials/VeilFactory/M_VEIL_Smoke.mat";
        private const string VfxPuffMaterial = "Assets/_Project/Materials/AirPurifier/M_AIRP_VFX_AirPuff.mat";

        private const string BaseSteel = "Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat";
        private const string BaseSteelDark = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat";
        private const string BaseSafety = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Safety.mat";
        private const string BaseRust = "Assets/_Project/Materials/Iron/M_PC_IronRust.mat";
        private const string BaseCopper = "Assets/_Project/Materials/Bronze/M_PC_Bronze.mat";
        private const string BaseBrass = "Assets/_Project/Materials/Bronze/M_PC_Bronze_Brass.mat";
        private const string BaseConcrete = "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat";
        private const string BasePlate = "Assets/_Project/Materials/Plate/M_PC_Plate.mat";
        private const string BaseGlass = "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Green.mat";
        private const string BaseLampRed = "Assets/_Project/Materials/Lantern/M_PC_Lantern_Red.mat";
        private const string BaseLampGreen = "Assets/_Project/Materials/Lantern/M_PC_Lantern_Green.mat";
        private const string BaseCanvas = "Assets/_Project/Materials/Fabric/M_PC_Fabric_Canvas.mat";
        private const string BaseRubber = "Assets/_Project/Materials/Plastic/M_PC_Plastic_Rubber.mat";
        private const string BaseWood = "Assets/_Project/Materials/Wood/M_PC_Wood_Ochre.mat";

        private static readonly string[] Categories = { "WSP", "HTR", "WAT", "AIR", "PWR", "SHL" };

        private static readonly string[] ModelNames =
        {
            "WSP_WindbreakWall", "WSP_StormShutterBank", "WSP_BreakwaterTower",
            "WSP_BlastDeflector", "WSP_WindFence", "WSP_StormGate",
            "WSP_AeroSpike", "WSP_HailCanopy",
            "HTR_BoilerHouse_Small", "HTR_BoilerHouse_District", "HTR_BoilerHouse_Mega",
            "HTR_ThermalStation", "HTR_HeatAccumulator", "HTR_RadiatorBank",
            "HTR_SteamManifold", "HTR_CoalFeeder", "HTR_AshPit", "HTR_StovePyro",
            "HTR_GeothermalProbe", "HTR_HeatPipeBridge", "HTR_SteamVent",
            "HTR_BoilerFeedPump",
            "WAT_DewCollector", "WAT_CondenserBank", "WAT_WaterTower_Small",
            "WAT_WaterTower_Mega", "WAT_IceHarvester", "WAT_MistCatcher",
            "WAT_PumpStation", "WAT_SnowMelter",
            "AIR_Scrubber_Small", "AIR_Scrubber_Tower", "AIR_IntakeStack",
            "AIR_ExhaustStack", "AIR_FanBank", "AIR_PressureLock",
            "PWR_DieselGenset", "PWR_GeneratorHall", "PWR_FlywheelAccumulator",
            "PWR_Substation", "PWR_SteamTurbine", "PWR_BatteryBank", "PWR_DynamoWheel",
            "SHL_BunkerHatch", "SHL_ShelterPod", "SHL_AirlockGate",
            "SHL_GreenhouseRig", "SHL_FuelDepot", "SHL_WorkshopShed",
            "SHL_SignalBeacon",
        };

        private enum Profile { Boiler, Diesel, Fan, Pump, Turbine, Electric, Vent, Beacon, Steam, Silent }
        private enum Tier { L, D, G }

        private sealed class MaterialSpec
        {
            public string key;
            public string basePath;
            public Color tint;
            public float rust;
            public float smoothness;
            public bool tintSteelOnly;
        }

        private sealed class VfxSpec
        {
            public Color colorA;
            public Color colorB;
            public float sizeMin;
            public float sizeMax;
            public float lifeMin;
            public float lifeMax;
            public float rate;
            public float speed;
            public float gravity;
            public bool smokeMaterial;
            public float rise;
        }

        [MenuItem("ProjectC/Stations/Life Support/3. Import FBX & Build Prefabs", false, 343)]
        public static void ImportAndBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[LifeSupport] Остановите Play Mode перед сборкой префабов.");
                return;
            }

            EnsureFolder(PrefabDir);
            EnsureFolder(MaterialDir);
            EnsureFolder("Assets/_Project/Resources/Audio/Machines/LifeSupport");

            var problems = new List<string>();
            CreateMaterialVariants(problems);
            ConfigureAudioImports(problems);
            ConfigureModelImporters(problems);

            var built = new List<GameObject>();
            foreach (string category in Categories)
            {
                string fbx = FbxDir + "/LS_" + category + ".fbx";
                AssetDatabase.ImportAsset(fbx, ImportAssetOptions.ForceUpdate);
                AssetDatabase.Refresh();
                if (AssetDatabase.LoadAssetAtPath<GameObject>(fbx) == null)
                {
                    problems.Add("Не импортировался FBX: " + fbx);
                    continue;
                }

                foreach (string name in ModelNames)
                {
                    if (!name.StartsWith(category + "_", StringComparison.Ordinal)) continue;
                    var prefab = BuildPrefab(fbx, name, problems);
                    if (prefab != null) built.Add(prefab);
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            int failed = 0;
            foreach (var prefab in built)
                if (!ValidatePrefab(prefab, problems)) failed++;

            if (problems.Count == 0)
                Debug.Log("[LifeSupport] Собрано " + built.Count + "/50 префабов, проверка пройдена.");
            else
            {
                foreach (string problem in problems) Debug.LogError("[LifeSupport] " + problem);
                Debug.LogError("[LifeSupport] Собрано " + built.Count + "/50, проблем: " +
                               problems.Count + ", префабов с ошибками: " + failed);
            }
        }

        [MenuItem("ProjectC/Stations/Life Support/4. Validate Prefabs", false, 344)]
        public static void ValidateExisting()
        {
            var problems = new List<string>();
            int found = 0;
            foreach (string name in ModelNames)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(name));
                if (prefab == null)
                {
                    problems.Add("Нет префаба: " + PrefabPath(name));
                    continue;
                }
                found++;
                ValidatePrefab(prefab, problems);
            }

            if (problems.Count == 0)
                Debug.Log("[LifeSupport] Проверка пройдена: " + found + "/50 префабов.");
            else
                foreach (string problem in problems) Debug.LogError("[LifeSupport] " + problem);
        }

        [MenuItem("ProjectC/Stations/Life Support/5. Build All (Audio + Prefabs)", false, 345)]
        public static void BuildAll()
        {
            Debug.Log("[LifeSupportAudio] " + LifeSupportAudioBuilder.GenerateAll());
            ImportAndBuild();
        }

        // ============================================================ materials

        private static void CreateMaterialVariants(List<string> problems)
        {
            var specs = new[]
            {
                new MaterialSpec { key = "M_LS_Steel", basePath = BaseSteel,
                    tint = new Color(0.27f, 0.29f, 0.22f), rust = 0.55f, smoothness = 0.48f,
                    tintSteelOnly = true },
                new MaterialSpec { key = "M_LS_SteelDark", basePath = BaseSteelDark,
                    tint = new Color(0.11f, 0.12f, 0.11f), rust = 0.45f, smoothness = 0.58f,
                    tintSteelOnly = true },
                new MaterialSpec { key = "M_LS_Boiler", basePath = BaseSteel,
                    tint = new Color(0.36f, 0.22f, 0.12f), rust = 0.82f, smoothness = 0.42f,
                    tintSteelOnly = true },
                new MaterialSpec { key = "M_LS_Teal", basePath = BaseSteel,
                    tint = new Color(0.16f, 0.33f, 0.34f), rust = 0.48f, smoothness = 0.46f,
                    tintSteelOnly = true },
                new MaterialSpec { key = "M_LS_Safety", basePath = BaseSafety,
                    tint = new Color(0.68f, 0.28f, 0.07f), rust = 0.35f, smoothness = 0.5f,
                    tintSteelOnly = true },
                new MaterialSpec { key = "M_LS_Rust", basePath = BaseRust },
                new MaterialSpec { key = "M_LS_Copper", basePath = BaseCopper },
                new MaterialSpec { key = "M_LS_Brass", basePath = BaseBrass },
                new MaterialSpec { key = "M_LS_Concrete", basePath = BaseConcrete },
                new MaterialSpec { key = "M_LS_Brick", basePath = BaseConcrete,
                    tint = new Color(0.46f, 0.24f, 0.16f) },
                new MaterialSpec { key = "M_LS_Ash", basePath = BaseConcrete,
                    tint = new Color(0.24f, 0.23f, 0.22f) },
                new MaterialSpec { key = "M_LS_Plate", basePath = BasePlate },
                new MaterialSpec { key = "M_LS_Glass", basePath = BaseGlass },
                new MaterialSpec { key = "M_LS_LampRed", basePath = BaseLampRed },
                new MaterialSpec { key = "M_LS_LampGreen", basePath = BaseLampGreen },
                new MaterialSpec { key = "M_LS_Canvas", basePath = BaseCanvas },
                new MaterialSpec { key = "M_LS_Rubber", basePath = BaseRubber },
                new MaterialSpec { key = "M_LS_Wood", basePath = BaseWood },
            };

            foreach (var spec in specs) EnsureVariant(spec, problems);
        }

        private static Material EnsureVariant(MaterialSpec spec, List<string> problems)
        {
            string path = MaterialDir + "/" + spec.key + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            var baseMaterial = AssetDatabase.LoadAssetAtPath<Material>(spec.basePath);
            if (baseMaterial == null)
            {
                problems.Add("Не найден базовый материал: " + spec.basePath);
                return null;
            }

            if (existing == null)
            {
                existing = new Material(baseMaterial) { name = spec.key };
                AssetDatabase.CreateAsset(existing, path);
            }

            if (spec.tintSteelOnly)
            {
                if (existing.HasProperty("_Steel_Color")) existing.SetColor("_Steel_Color", spec.tint);
                if (existing.HasProperty("_Rust_Amount")) existing.SetFloat("_Rust_Amount", spec.rust);
                if (existing.HasProperty("_Rust_Threshold")) existing.SetFloat("_Rust_Threshold", 0.62f);
                if (existing.HasProperty("_Smoothness")) existing.SetFloat("_Smoothness", spec.smoothness);
                if (existing.HasProperty("_Wear_Amount")) existing.SetFloat("_Wear_Amount", 1.05f);
            }
            else if (spec.tint.a > 0.001f)
            {
                if (existing.HasProperty("_BaseColor")) existing.SetColor("_BaseColor", spec.tint);
                if (existing.HasProperty("_Color")) existing.SetColor("_Color", spec.tint);
            }

            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static void AssignMaterials(GameObject instance, List<string> problems)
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
                    string key = current.name;
                    if (!key.StartsWith("M_LS_", StringComparison.Ordinal) &&
                        !key.StartsWith("M_PC_", StringComparison.Ordinal))
                    {
                        problems.Add(renderer.name + ": неизвестный материал " + key);
                        continue;
                    }
                    if (key.StartsWith("M_LS_", StringComparison.Ordinal))
                    {
                        var mapped = AssetDatabase.LoadAssetAtPath<Material>(
                            MaterialDir + "/" + key + ".mat");
                        if (mapped == null)
                        {
                            problems.Add("Нет варианта материала: " + key);
                            continue;
                        }
                        materials[i] = mapped;
                    }
                }
                renderer.sharedMaterials = materials;
            }
        }

        // ============================================================ import

        private static void ConfigureAudioImports(List<string> problems)
        {
            foreach (string clip in LifeSupportAudioBuilder.LoopClips)
                ConfigureAudioClip(clip, true, problems);
            foreach (string clip in LifeSupportAudioBuilder.AccentClips)
                ConfigureAudioClip(clip, false, problems);
        }

        private static void ConfigureAudioClip(string name, bool isLoop, List<string> problems)
        {
            string path = "Assets/_Project/Resources/Audio/Machines/LifeSupport/" + name + ".wav";
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null)
            {
                problems.Add("Нет аудиофайла: " + path + " (запустите Generate Procedural Audio)");
                return;
            }

            var settings = importer.defaultSampleSettings;
            settings.loadType = isLoop ? AudioClipLoadType.CompressedInMemory
                                       : AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = isLoop ? AudioCompressionFormat.Vorbis
                                                : AudioCompressionFormat.PCM;
            settings.quality = isLoop ? 0.70f : 1f;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            settings.preloadAudioData = true;
            importer.defaultSampleSettings = settings;
            importer.forceToMono = true;
            importer.loadInBackground = isLoop;
            importer.SaveAndReimport();
        }

        private static void ConfigureModelImporters(List<string> problems)
        {
            foreach (string category in Categories)
            {
                string path = FbxDir + "/LS_" + category + ".fbx";
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null)
                {
                    problems.Add("Нет ModelImporter: " + path);
                    continue;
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
        }

        // ============================================================ prefab

        private static GameObject BuildPrefab(string fbxPath, string modelName, List<string> problems)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (asset == null)
            {
                problems.Add("Не загрузился FBX: " + fbxPath);
                return null;
            }

            GameObject container = null;
            GameObject root = null;
            try
            {
                container = UnityEngine.Object.Instantiate(asset);
                Transform modelRoot = FindDeep(container.transform, modelName);
                if (modelRoot == null)
                {
                    problems.Add("Нет корня " + modelName + " в " + fbxPath);
                    return null;
                }

                root = new GameObject(modelName + "_01");
                var model = new GameObject("Model");
                model.transform.SetParent(root.transform, false);
                modelRoot.SetParent(model.transform, true);
                UnityEngine.Object.DestroyImmediate(container);
                container = null;

                foreach (var collider in modelRoot.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(collider);
                foreach (var body in modelRoot.GetComponentsInChildren<Rigidbody>(true))
                    UnityEngine.Object.DestroyImmediate(body);
                foreach (var animator in modelRoot.GetComponentsInChildren<Animator>(true))
                    UnityEngine.Object.DestroyImmediate(animator);

                AssignMaterials(modelRoot.gameObject, problems);

                Bounds bounds = ComputeBounds(modelRoot.gameObject);
                Tier tier = TierOf(modelName);
                int fxCount = CountFx(modelRoot);
                BuildMechanism(root, modelRoot, bounds);
                BuildAudio(root, modelName, tier, bounds, problems);
                BuildVfx(root, modelRoot, tier, bounds, problems);
                BuildColliders(root, modelRoot);

                StationLodBaker.BuildOnRoot(root.transform, modelName + "_01", problems);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(modelName));
                Debug.Log("[LifeSupport] " + modelName + ": bounds=" + bounds.size +
                          " movers=" + CountMovers(modelRoot) + " fx=" + fxCount);
                return prefab;
            }
            catch (Exception ex)
            {
                problems.Add("Ошибка сборки " + modelName + ": " + ex.Message);
                return null;
            }
            finally
            {
                if (container != null) UnityEngine.Object.DestroyImmediate(container);
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void BuildMechanism(GameObject root, Transform modelRoot, Bounds bounds)
        {
            var rotors = new List<LifeSupportMechanism.RotorUnit>();
            var dampers = new List<LifeSupportMechanism.DamperUnit>();
            var pistons = new List<LifeSupportMechanism.PistonUnit>();
            var slides = new List<LifeSupportMechanism.SlideUnit>();

            var all = modelRoot.GetComponentsInChildren<Transform>(true);
            int rotorIndex = 0;
            int damperIndex = 0;
            int pistonIndex = 0;
            int slideIndex = 0;
            foreach (var t in all)
            {
                if (t.name.Contains("_Rotor_"))
                {
                    var renderer = t.GetComponent<Renderer>();
                    float radius = renderer != null
                        ? Mathf.Max(0.15f, renderer.bounds.extents.magnitude * 0.5f)
                        : 1f;
                    float rpm = Mathf.Clamp(95f / Mathf.Max(0.35f, radius), 8f, 320f);
                    rotors.Add(new LifeSupportMechanism.RotorUnit
                    {
                        rotor = t,
                        axis = LifeSupportMechanism.SpinAxis.Z,
                        rpm = rpm * (rotorIndex % 2 == 0 ? 1f : 0.94f),
                        spinUpSeconds = Mathf.Lerp(5f, 14f, Mathf.Clamp01(radius / 4f)),
                        phase = Mathf.Repeat(rotorIndex * 0.37f, 1f),
                    });
                    rotorIndex++;
                }
                else if (t.name.Contains("_Damper_"))
                {
                    dampers.Add(new LifeSupportMechanism.DamperUnit
                    {
                        damper = t,
                        hingeAxis = LifeSupportMechanism.SpinAxis.X,
                        openAngle = ResolveDamperAngle(t, bounds.center),
                        closedAngle = 0f,
                        cycleSeconds = 24f + (damperIndex % 4) * 5f,
                        phase = Mathf.Repeat(damperIndex * 0.23f, 1f),
                    });
                    damperIndex++;
                }
                else if (t.name.Contains("_Piston_"))
                {
                    var renderer = t.GetComponent<Renderer>();
                    float size = renderer != null ? renderer.bounds.size.magnitude : 1f;
                    pistons.Add(new LifeSupportMechanism.PistonUnit
                    {
                        piston = t,
                        axis = LifeSupportMechanism.SpinAxis.Z,
                        travel = Mathf.Clamp(size * 0.10f, 0.05f, 0.65f),
                        cycleSeconds = 6f + (pistonIndex % 3) * 1.6f,
                        phase = Mathf.Repeat(pistonIndex * 0.31f, 1f),
                    });
                    pistonIndex++;
                }
                else if (t.name.Contains("_Slide_"))
                {
                    var renderer = t.GetComponent<Renderer>();
                    float height = renderer != null ? renderer.bounds.size.y : 3f;
                    slides.Add(new LifeSupportMechanism.SlideUnit
                    {
                        slide = t,
                        axis = LifeSupportMechanism.SpinAxis.Z,
                        travel = Mathf.Clamp(height * 0.62f, 0.4f, 7f),
                        cycleSeconds = 30f + (slideIndex % 3) * 6f,
                        phase = Mathf.Repeat(slideIndex * 0.41f, 1f),
                    });
                    slideIndex++;
                }
            }

            if (rotors.Count + dampers.Count + pistons.Count + slides.Count == 0) return;
            var mechanism = root.AddComponent<LifeSupportMechanism>();
            mechanism.Configure(rotors, dampers, pistons, slides);
        }

        private static float ResolveDamperAngle(Transform damper, Vector3 modelCenter)
        {
            const float angle = 64f;
            var renderer = damper.GetComponent<Renderer>();
            if (renderer == null) return angle;

            Vector3 center = renderer.localBounds.center;
            Vector3 scaled = Vector3.Scale(center, damper.localScale);
            Vector3 oldWorld = damper.TransformPoint(center);
            Quaternion trialRot = damper.localRotation * Quaternion.AngleAxis(angle, Vector3.right);
            Vector3 localOffset = trialRot * scaled;
            Vector3 worldOffset = damper.parent != null
                ? damper.parent.TransformVector(localOffset)
                : localOffset;
            Vector3 trialWorld = damper.position + worldOffset;
            Vector3 outward = damper.position - modelCenter;
            outward.y = 0f;
            if (Vector3.Dot(trialWorld - oldWorld, outward) < 0f) return -angle;
            return angle;
        }

        // ============================================================ audio

        private static void BuildAudio(GameObject root, string modelName, Tier tier,
                                       Bounds bounds, List<string> problems)
        {
            Profile profile = ProfileOf(modelName);
            string[] primaries;
            string[] secondaries;
            string[] accents;
            Vector2 interval;
            float primaryVolume;
            float secondaryVolume;
            float accentVolume;
            GetProfile(profile, out primaries, out secondaries, out accents,
                       out interval, out primaryVolume, out secondaryVolume, out accentVolume);

            float minDistance = tier == Tier.L ? 1.5f : (tier == Tier.D ? 2.2f : 3.6f);
            float maxDistance = tier == Tier.L ? 18f : (tier == Tier.D ? 28f : 42f);

            var audioRoot = new GameObject("Audio");
            audioRoot.transform.SetParent(root.transform, false);
            Vector3 center = bounds.center;
            var primary = CreateSource(audioRoot.transform, "Audio_Loop_Primary",
                                       center, minDistance, maxDistance, true, problems);
            var secondary = CreateSource(audioRoot.transform, "Audio_Loop_Secondary",
                                         center + new Vector3(bounds.extents.x * 0.45f, 0f,
                                                              bounds.extents.z * 0.35f),
                                         minDistance, maxDistance, true, problems);
            var accent = CreateSource(audioRoot.transform, "Audio_Accent",
                                      center + Vector3.up * 1.2f,
                                      minDistance, maxDistance, false, problems);

            primary.clip = LoadClip(Pick(primaries, modelName), problems);
            secondary.clip = LoadClip(Pick(secondaries, modelName), problems);
            var accentClips = new List<AudioClip>();
            foreach (string clipName in accents)
            {
                var clip = LoadClip(clipName, problems);
                if (clip != null) accentClips.Add(clip);
            }

            var audio = root.AddComponent<LifeSupportAudio>();
            audio.Bind(primary.clip, secondary.clip, accentClips.ToArray(),
                       primary, secondary, accent, primaryVolume, secondaryVolume,
                       accentVolume, interval, maxDistance * 0.8f);
        }

        private static string Pick(string[] clips, string modelName)
        {
            if (clips == null || clips.Length == 0) return null;
            int hash = modelName.GetHashCode() & 0x7fffffff;
            return clips[hash % clips.Length];
        }

        private static AudioSource CreateSource(Transform parent, string name, Vector3 worldPos,
                                                float minDistance, float maxDistance,
                                                bool loop, List<string> problems)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.outputAudioMixerGroup = SfxGroup(problems);
            return source;
        }

        private static AudioMixerGroup _sfxGroup;
        private static bool _sfxGroupResolved;

        private static AudioMixerGroup SfxGroup(List<string> problems)
        {
            if (_sfxGroupResolved) return _sfxGroup;
            _sfxGroupResolved = true;
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            if (mixer == null)
            {
                problems.Add("Не найден микшер: " + MixerPath);
                return null;
            }
            var groups = mixer.FindMatchingGroups("Master/SFX");
            if (groups != null && groups.Length > 0) _sfxGroup = groups[0];
            return _sfxGroup;
        }

        private static AudioClip LoadClip(string name, List<string> problems)
        {
            if (string.IsNullOrEmpty(name)) return null;
            var clip = Resources.Load<AudioClip>("Audio/Machines/LifeSupport/" + name);
            if (clip == null) problems.Add("Не найден клип: " + name);
            return clip;
        }

        private static void GetProfile(Profile profile, out string[] primaries,
            out string[] secondaries, out string[] accents, out Vector2 interval,
            out float primaryVolume, out float secondaryVolume, out float accentVolume)
        {
            string boiler = LifeSupportAudioBuilder.BoilerLoop;
            string diesel = LifeSupportAudioBuilder.DieselLoop;
            string fan = LifeSupportAudioBuilder.FanLoop;
            string turbine = LifeSupportAudioBuilder.TurbineLoop;
            string pump = LifeSupportAudioBuilder.PumpLoop;
            string steam = LifeSupportAudioBuilder.SteamLoop;
            string water = LifeSupportAudioBuilder.WaterLoop;
            string electric = LifeSupportAudioBuilder.ElectricLoop;
            string vent = LifeSupportAudioBuilder.VentLoop;

            var valve = new[] { LifeSupportAudioBuilder.ValveClankA, LifeSupportAudioBuilder.ValveClankB };
            var creak = new[] { LifeSupportAudioBuilder.MetalCreak, LifeSupportAudioBuilder.Ratchet };

            switch (profile)
            {
                case Profile.Boiler:
                    primaries = new[] { boiler, diesel };
                    secondaries = new[] { steam, fan };
                    accents = new[] { valve[0], valve[1], LifeSupportAudioBuilder.SteamRelease,
                                      LifeSupportAudioBuilder.CoalShovel };
                    interval = new Vector2(12f, 26f);
                    primaryVolume = 0.48f; secondaryVolume = 0.24f; accentVolume = 0.34f;
                    break;
                case Profile.Diesel:
                    primaries = new[] { diesel };
                    secondaries = new[] { fan };
                    accents = new[] { LifeSupportAudioBuilder.Ignition,
                                      LifeSupportAudioBuilder.Ratchet,
                                      LifeSupportAudioBuilder.SparkCrackle };
                    interval = new Vector2(16f, 32f);
                    primaryVolume = 0.46f; secondaryVolume = 0.20f; accentVolume = 0.32f;
                    break;
                case Profile.Fan:
                    primaries = new[] { fan };
                    secondaries = new[] { vent };
                    accents = creak;
                    interval = new Vector2(16f, 34f);
                    primaryVolume = 0.38f; secondaryVolume = 0.22f; accentVolume = 0.24f;
                    break;
                case Profile.Pump:
                    primaries = new[] { pump };
                    secondaries = new[] { water };
                    accents = new[] { valve[0], LifeSupportAudioBuilder.SteamRelease };
                    interval = new Vector2(12f, 26f);
                    primaryVolume = 0.42f; secondaryVolume = 0.26f; accentVolume = 0.30f;
                    break;
                case Profile.Turbine:
                    primaries = new[] { turbine };
                    secondaries = new[] { steam };
                    accents = new[] { LifeSupportAudioBuilder.SteamRelease, valve[1] };
                    interval = new Vector2(18f, 34f);
                    primaryVolume = 0.44f; secondaryVolume = 0.24f; accentVolume = 0.30f;
                    break;
                case Profile.Electric:
                    primaries = new[] { electric };
                    secondaries = new[] { vent };
                    accents = new[] { LifeSupportAudioBuilder.SparkCrackle,
                                      LifeSupportAudioBuilder.Ratchet };
                    interval = new Vector2(14f, 30f);
                    primaryVolume = 0.34f; secondaryVolume = 0.16f; accentVolume = 0.28f;
                    break;
                case Profile.Beacon:
                    primaries = new[] { electric };
                    secondaries = new[] { vent };
                    accents = new[] { LifeSupportAudioBuilder.Siren,
                                      LifeSupportAudioBuilder.SparkCrackle };
                    interval = new Vector2(24f, 46f);
                    primaryVolume = 0.30f; secondaryVolume = 0.20f; accentVolume = 0.38f;
                    break;
                case Profile.Steam:
                    primaries = new[] { steam };
                    secondaries = new[] { water };
                    accents = new[] { LifeSupportAudioBuilder.SteamRelease, valve[0], valve[1] };
                    interval = new Vector2(14f, 28f);
                    primaryVolume = 0.34f; secondaryVolume = 0.20f; accentVolume = 0.30f;
                    break;
                case Profile.Silent:
                    primaries = new[] { vent };
                    secondaries = new[] { steam };
                    accents = creak;
                    interval = new Vector2(20f, 40f);
                    primaryVolume = 0.16f; secondaryVolume = 0.10f; accentVolume = 0.22f;
                    break;
                default:
                    primaries = new[] { vent };
                    secondaries = new[] { steam };
                    accents = creak;
                    interval = new Vector2(16f, 30f);
                    primaryVolume = 0.30f; secondaryVolume = 0.18f; accentVolume = 0.26f;
                    break;
            }
        }

        private static Profile ProfileOf(string name)
        {
            if (name.StartsWith("WSP_", StringComparison.Ordinal)) return Profile.Vent;
            if (name.StartsWith("HTR_BoilerHouse", StringComparison.Ordinal)) return Profile.Boiler;
            if (name == "HTR_CoalFeeder" || name == "HTR_AshPit") return Profile.Boiler;
            if (name == "HTR_BoilerFeedPump") return Profile.Pump;
            if (name == "HTR_SteamVent") return Profile.Vent;
            if (name.StartsWith("HTR_", StringComparison.Ordinal)) return Profile.Steam;
            if (name == "WAT_IceHarvester") return Profile.Fan;
            if (name == "WAT_MistCatcher") return Profile.Vent;
            if (name == "WAT_SnowMelter") return Profile.Pump;
            if (name.StartsWith("WAT_", StringComparison.Ordinal)) return Profile.Pump;
            if (name == "AIR_ExhaustStack") return Profile.Vent;
            if (name == "AIR_PressureLock") return Profile.Steam;
            if (name.StartsWith("AIR_", StringComparison.Ordinal)) return Profile.Fan;
            if (name == "PWR_DieselGenset" || name == "PWR_GeneratorHall") return Profile.Diesel;
            if (name == "PWR_FlywheelAccumulator" || name == "PWR_Substation" ||
                name == "PWR_BatteryBank") return Profile.Electric;
            if (name == "PWR_SteamTurbine") return Profile.Turbine;
            if (name == "PWR_DynamoWheel") return Profile.Pump;
            if (name == "SHL_SignalBeacon") return Profile.Beacon;
            if (name == "SHL_BunkerHatch") return Profile.Silent;
            if (name == "SHL_WorkshopShed") return Profile.Diesel;
            if (name == "SHL_AirlockGate") return Profile.Steam;
            if (name == "SHL_ShelterPod") return Profile.Fan;
            return Profile.Pump;
        }

        // ============================================================ vfx

        private static void BuildVfx(GameObject root, Transform modelRoot, Tier tier,
                                     Bounds bounds, List<string> problems)
        {
            var materialSmoke = AssetDatabase.LoadAssetAtPath<Material>(VfxSmokeMaterial);
            var materialPuff = AssetDatabase.LoadAssetAtPath<Material>(VfxPuffMaterial);
            if (materialSmoke == null) problems.Add("Нет VFX-материала: " + VfxSmokeMaterial);
            if (materialPuff == null) problems.Add("Нет VFX-материала: " + VfxPuffMaterial);

            var anchors = new List<Transform>();
            foreach (var t in modelRoot.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("FX_", StringComparison.Ordinal)) anchors.Add(t);

            var vfxRoot = new GameObject("VFX");
            vfxRoot.transform.SetParent(root.transform, false);
            float scale = tier == Tier.G ? 1.7f : (tier == Tier.D ? 1.25f : 1f);

            foreach (var anchor in anchors)
            {
                string kind = ParseFxKind(anchor.name);
                Vector3 position = anchor.position;
                var system = CreateVfxSystem(vfxRoot.transform, anchor.name, position,
                                             kind, materialSmoke, materialPuff, scale, problems);
                if (system != null) system.Play();
            }

            foreach (var anchor in anchors)
                UnityEngine.Object.DestroyImmediate(anchor.gameObject);
        }

        private static string ParseFxKind(string name)
        {
            string trimmed = name.Substring(3);
            int underscore = trimmed.LastIndexOf('_');
            if (underscore > 0) trimmed = trimmed.Substring(0, underscore);
            return trimmed.ToLowerInvariant();
        }

        private static ParticleSystem CreateVfxSystem(Transform parent, string name, Vector3 position,
            string kind, Material smoke, Material puff, float scale, List<string> problems)
        {
            VfxSpec spec = SpecFor(kind);
            Material material = spec.smokeMaterial ? smoke : puff;
            if (material == null)
            {
                problems.Add("VFX " + name + ": нет материала для " + kind);
                return null;
            }

            var go = new GameObject("VFX_" + kind);
            go.transform.SetParent(parent, false);
            go.transform.position = position;

            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = system.main;
            main.duration = 5f;
            main.loop = true;
            main.prewarm = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(
                spec.lifeMin * scale, spec.lifeMax * scale);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, spec.speed * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(
                spec.sizeMin * scale, spec.sizeMax * scale);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(spec.colorA, spec.colorB);
            main.gravityModifier = spec.gravity;
            main.maxParticles = Mathf.CeilToInt(120 * scale);
            main.cullingMode = ParticleSystemCullingMode.Automatic;

            var emission = system.emission;
            emission.enabled = true;
            emission.rateOverTime = new ParticleSystem.MinMaxCurve(spec.rate * scale);

            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = spec.rise > 0f ? 16f : 32f;
            shape.radius = 0.25f * scale;
            shape.rotation = spec.rise > 0f
                ? new Vector3(-90f, 0f, 0f)
                : new Vector3(90f, 0f, 0f);

            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.25f * scale, 0.25f * scale);
            velocity.y = new ParticleSystem.MinMaxCurve(
                spec.rise * 0.6f * scale, spec.rise * scale);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.25f * scale, 0.25f * scale);
            StationVfxCurveUtil.UnifyVelocityCurveModes(system);

            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f,
                AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.5f));

            var color = system.colorOverLifetime;
            color.enabled = true;
            color.color = new ParticleSystem.MinMaxGradient(AlphaGradient(
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.85f, 0.18f),
                new GradientAlphaKey(0.45f, 0.65f),
                new GradientAlphaKey(0f, 1f)));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return system;
        }

        private static VfxSpec SpecFor(string kind)
        {
            switch (kind)
            {
                case "steam":
                    return new VfxSpec
                    {
                        colorA = new Color(0.88f, 0.90f, 0.90f, 0.28f),
                        colorB = new Color(0.96f, 0.96f, 0.94f, 0.16f),
                        sizeMin = 1.1f, sizeMax = 2.4f, lifeMin = 2.2f, lifeMax = 4.0f,
                        rate = 7f, speed = 1.2f, gravity = -0.02f, smokeMaterial = true,
                        rise = 1.6f,
                    };
                case "smoke":
                    return new VfxSpec
                    {
                        colorA = new Color(0.34f, 0.32f, 0.30f, 0.30f),
                        colorB = new Color(0.50f, 0.48f, 0.45f, 0.16f),
                        sizeMin = 2.0f, sizeMax = 4.2f, lifeMin = 4.0f, lifeMax = 7.0f,
                        rate = 4.5f, speed = 1.0f, gravity = -0.03f, smokeMaterial = true,
                        rise = 1.2f,
                    };
                case "heat":
                    return new VfxSpec
                    {
                        colorA = new Color(1f, 0.52f, 0.18f, 0.14f),
                        colorB = new Color(1f, 0.72f, 0.30f, 0.06f),
                        sizeMin = 1.4f, sizeMax = 3.0f, lifeMin = 1.0f, lifeMax = 2.0f,
                        rate = 4f, speed = 0.5f, gravity = -0.06f, smokeMaterial = false,
                        rise = 1.8f,
                    };
                case "spark":
                    return new VfxSpec
                    {
                        colorA = new Color(1f, 0.78f, 0.28f, 0.95f),
                        colorB = new Color(1f, 0.42f, 0.10f, 0.85f),
                        sizeMin = 0.05f, sizeMax = 0.16f, lifeMin = 0.35f, lifeMax = 0.9f,
                        rate = 8f, speed = 4.0f, gravity = 0.9f, smokeMaterial = false,
                        rise = 0.6f,
                    };
                case "dust":
                    return new VfxSpec
                    {
                        colorA = new Color(0.56f, 0.52f, 0.42f, 0.20f),
                        colorB = new Color(0.66f, 0.62f, 0.50f, 0.10f),
                        sizeMin = 0.9f, sizeMax = 2.2f, lifeMin = 2.0f, lifeMax = 4.0f,
                        rate = 3.5f, speed = 0.8f, gravity = -0.02f, smokeMaterial = false,
                        rise = 0.6f,
                    };
                case "water":
                    return new VfxSpec
                    {
                        colorA = new Color(0.62f, 0.80f, 0.88f, 0.42f),
                        colorB = new Color(0.78f, 0.92f, 0.96f, 0.22f),
                        sizeMin = 0.18f, sizeMax = 0.55f, lifeMin = 0.8f, lifeMax = 1.8f,
                        rate = 9f, speed = 1.8f, gravity = 0.7f, smokeMaterial = false,
                        rise = -1.8f,
                    };
                case "ember":
                    return new VfxSpec
                    {
                        colorA = new Color(1f, 0.42f, 0.10f, 0.85f),
                        colorB = new Color(1f, 0.18f, 0.05f, 0.65f),
                        sizeMin = 0.05f, sizeMax = 0.14f, lifeMin = 1.2f, lifeMax = 2.6f,
                        rate = 5f, speed = 1.2f, gravity = -0.02f, smokeMaterial = false,
                        rise = 2.4f,
                    };
                default:
                    return new VfxSpec
                    {
                        colorA = new Color(0.8f, 0.8f, 0.8f, 0.2f),
                        colorB = new Color(0.9f, 0.9f, 0.9f, 0.1f),
                        sizeMin = 0.8f, sizeMax = 1.8f, lifeMin = 1.5f, lifeMax = 3.0f,
                        rate = 3f, speed = 0.7f, gravity = 0f, smokeMaterial = true,
                        rise = 1.0f,
                    };
            }
        }

        private static Gradient AlphaGradient(params GradientAlphaKey[] alphaKeys)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                alphaKeys);
            return gradient;
        }

        // ============================================================ colliders

        private static void BuildColliders(GameObject root, Transform modelRoot)
        {
            var added = new List<Bounds>();
            foreach (var renderer in modelRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.name.Contains("_Rotor_") || renderer.name.Contains("_Damper_") ||
                    renderer.name.Contains("_Piston_") || renderer.name.Contains("_Slide_"))
                    continue;
                if (!renderer.name.Contains("_Structure_") &&
                    !renderer.name.Contains("_Foundation_"))
                    continue;

                Bounds b = renderer.bounds;
                bool duplicate = false;
                foreach (var other in added)
                    if (Vector3.Distance(other.center, b.center) < 0.35f &&
                        Vector3.Distance(other.size, b.size) < 0.35f)
                    {
                        duplicate = true;
                        break;
                    }
                if (duplicate) continue;

                var box = root.AddComponent<BoxCollider>();
                box.name = "Collider_" + added.Count;
                box.center = b.center;
                box.size = b.size;
                added.Add(b);
                if (added.Count >= 10) break;
            }

            if (added.Count == 0)
            {
                Bounds b = ComputeBounds(modelRoot.gameObject);
                var box = root.AddComponent<BoxCollider>();
                box.name = "Collider_Bounds";
                box.center = b.center;
                box.size = b.size;
            }
        }

        // ============================================================ validation

        private static bool ValidatePrefab(GameObject prefab, List<string> problems)
        {
            int before = problems.Count;
            string label = prefab.name;

            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers.Length < 3) problems.Add(label + ": мало рендереров (" + renderers.Length + ")");

            int movers = 0;
            foreach (var r in renderers)
            {
                if (r.name.Contains("_Rotor_") || r.name.Contains("_Damper_") ||
                    r.name.Contains("_Piston_") || r.name.Contains("_Slide_")) movers++;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) problems.Add(label + "/" + r.name + ": пустой материал");
                    else if (!m.name.StartsWith("M_LS_", StringComparison.Ordinal) &&
                             !m.name.StartsWith("M_PC_", StringComparison.Ordinal))
                        problems.Add(label + "/" + r.name + ": материал вне палитры " + m.name);
                }
            }

            var mechanism = prefab.GetComponent<LifeSupportMechanism>();
            if (movers > 0)
            {
                if (mechanism == null) problems.Add(label + ": нет LifeSupportMechanism");
                else
                {
                    int bound = mechanism.RotorCount + mechanism.DamperCount +
                                mechanism.PistonCount + mechanism.SlideCount;
                    if (bound != movers)
                        problems.Add(label + ": движимых " + movers + ", привязано " + bound);
                }
            }

            var audio = prefab.GetComponent<LifeSupportAudio>();
            if (audio == null) problems.Add(label + ": нет LifeSupportAudio");
            else
            {
                if (!audio.HasAllClips) problems.Add(label + ": не все клипы назначены");
                if (!audio.HasAllSources) problems.Add(label + ": не все источники назначены");
            }

            var systems = prefab.GetComponentsInChildren<ParticleSystem>(true);
            if (systems.Length == 0) problems.Add(label + ": нет VFX");
            foreach (var system in systems)
            {
                var renderer = system.GetComponent<ParticleSystemRenderer>();
                if (renderer == null || renderer.sharedMaterial == null)
                    problems.Add(label + ": VFX без материала (" + system.name + ")");
            }

            var colliders = prefab.GetComponents<BoxCollider>();
            if (colliders.Length == 0) problems.Add(label + ": нет коллайдеров");

            var model = prefab.transform.Find("Model");
            if (model == null) problems.Add(label + ": нет узла Model");
            else
            {
                var bounds = ComputeBounds(model.gameObject);
                if (bounds.size.magnitude < 1f) problems.Add(label + ": нулевые границы");
            }

            return problems.Count == before;
        }

        // ============================================================ helpers

        private static string PrefabPath(string modelName)
        {
            return PrefabDir + "/" + modelName + "_01.prefab";
        }

        private static Tier TierOf(string name)
        {
            if (name == "WSP_AeroSpike" || name == "HTR_BoilerHouse_Mega" ||
                name == "WAT_WaterTower_Mega" || name == "AIR_Scrubber_Tower" ||
                name == "PWR_SteamTurbine" || name == "SHL_SignalBeacon") return Tier.G;
            if (name.StartsWith("HTR_BoilerHouse_District") || name == "WSP_BreakwaterTower" ||
                name == "WSP_StormGate" || name == "HTR_ThermalStation" ||
                name == "HTR_GeothermalProbe" || name == "WAT_CondenserBank" ||
                name == "WAT_IceHarvester" || name == "WAT_MistCatcher" ||
                name == "AIR_IntakeStack" || name == "AIR_ExhaustStack" ||
                name == "PWR_GeneratorHall" || name == "PWR_FlywheelAccumulator" ||
                name == "PWR_Substation" || name == "SHL_GreenhouseRig" ||
                name == "SHL_FuelDepot") return Tier.D;
            return Tier.L;
        }

        private static Bounds ComputeBounds(GameObject instance)
        {
            var renderers = instance.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(instance.transform.position, Vector3.one);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            foreach (var t in parent.GetComponentsInChildren<Transform>(true))
                if (string.Equals(t.name, name, StringComparison.Ordinal)) return t;
            return null;
        }

        private static int CountMovers(Transform modelRoot)
        {
            int count = 0;
            foreach (var t in modelRoot.GetComponentsInChildren<Transform>(true))
                if (t.name.Contains("_Rotor_") || t.name.Contains("_Damper_") ||
                    t.name.Contains("_Piston_") || t.name.Contains("_Slide_")) count++;
            return count;
        }

        private static int CountFx(Transform modelRoot)
        {
            int count = 0;
            foreach (var t in modelRoot.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("FX_", StringComparison.Ordinal)) count++;
            return count;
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
