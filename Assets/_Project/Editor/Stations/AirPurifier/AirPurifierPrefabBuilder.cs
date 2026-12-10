// AirPurifierPrefabBuilder.cs (T-AIRP01)
// Меню: ProjectC/Stations/Air Purifier/...
//  1. Импортирует FBX (1:1, без анимации/камер/света), создаёт процедурные
//     варианты M_PC_Steel (зелёный/синий), собирает префаб с отдельными
//     роторами и заслонками, вешает механику, ближний звук и лёгкий VFX
//     потока (зелёный газ снизу -> чистый воздух над выхлопными стояками).
//  2. Пересобирает варианты материалов.
//  3. Проверяет собранный префаб (материалы, пивоты, клипы, коллайдеры, VFX).

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.World.AirPurifier;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace ProjectC.EditorTools.Stations
{
    public static class AirPurifierPrefabBuilder
    {
        private const string FbxPath = "Assets/_Project/Art/Models/Stations/AirPurifier/AirPurifier_Mega.fbx";
        private const string PrefabDir = "Assets/_Project/Prefabs/Stations/AirPurifier";
        private const string PrefabPath = PrefabDir + "/Purifier_AirMega_01.prefab";
        private const string MaterialDir = "Assets/_Project/Materials/AirPurifier";
        private const string MixerPath = "Assets/_Project/Resources/Audio/ProjectMixer.mixer";

        private const string VfxShaderPath = "Assets/_Project/Shaders/Stations/AirPurifier/AirPurifierPuff.shader";
        private const string VfxShaderName = "ProjectC/VFX/AirPurifierPuff";
        private const string VfxTextureDir = "Assets/_Project/Textures/VFX/AirPurifier";
        private const string VfxTexturePath = VfxTextureDir + "/T_AIRP_PuffSoft.png";
        private const string VfxMaterialName = "M_AIRP_VFX_AirPuff";

        // Устья трёх выхлопных стояков (Blender Z=15.8 => Unity Y, Blender +Y => Unity -Z).
        private static readonly Vector3[] StackMouths =
        {
            new Vector3(-4.55f, 16.35f, -2.10f),
            new Vector3(0f, 16.35f, -2.10f),
            new Vector3(4.55f, 16.35f, -2.10f),
        };

        private const string BaseSteel = "Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat";
        private const string BaseSteelDark = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat";
        private const string BaseSafety = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Safety.mat";
        private const string BaseRust = "Assets/_Project/Materials/Iron/M_PC_IronRust.mat";
        private const string BaseBrass = "Assets/_Project/Materials/Bronze/M_PC_Bronze_Brass.mat";
        private const string BaseCopper = "Assets/_Project/Materials/Bronze/M_PC_Bronze.mat";
        private const string BaseCanvas = "Assets/_Project/Materials/Fabric/M_PC_Fabric_Canvas.mat";
        private const string BaseCream = "Assets/_Project/Materials/Fabric/M_PC_Fabric_Cream.mat";
        private const string BaseGlass = "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Green.mat";
        private const string BaseLamp = "Assets/_Project/Materials/Lantern/M_PC_Lantern_Green.mat";
        private const string BaseRubber = "Assets/_Project/Materials/Plastic/M_PC_Plastic_Rubber.mat";

        private const string ClipIntake = "AirPurifier_Intake_Loop";
        private const string ClipFilter = "AirPurifier_Filter_Loop";
        private const string ClipTurbine = "AirPurifier_Turbine_Loop";
        private const string ClipDamper = "AirPurifier_Damper_Clank";
        private const string ClipVent = "AirPurifier_Vent_Release";

        [MenuItem("ProjectC/Stations/Air Purifier/1. Import FBX & Build Prefab", false, 300)]
        public static void ImportAndBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[AirPurifier] Остановите Play Mode перед сборкой префаба.");
                return;
            }

            EnsureFolder(PrefabDir);
            EnsureFolder(MaterialDir);
            EnsureFolder("Assets/_Project/Resources/Audio/Machines/AirPurifier");

            var problems = new List<string>();
            CreateMaterialVariants(problems);
            EnsureVfxTexture(problems);
            CreateVfxMaterial(problems);
            ConfigureAudioImports(problems);
            ConfigureModelImporter(problems);

            AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.Refresh();

            var prefab = BuildPrefab(problems);
            if (prefab != null)
                ValidatePrefab(prefab, problems);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (problems.Count == 0)
                Debug.Log("[AirPurifier] Префаб собран: " + PrefabPath);
            else
                foreach (string problem in problems)
                    Debug.LogError("[AirPurifier] " + problem);
        }

        [MenuItem("ProjectC/Stations/Air Purifier/2. Rebuild Material Variants", false, 301)]
        public static void RebuildMaterials()
        {
            var problems = new List<string>();
            CreateMaterialVariants(problems);
            EnsureVfxTexture(problems);
            CreateVfxMaterial(problems);
            AssetDatabase.SaveAssets();
            foreach (string problem in problems)
                Debug.LogWarning("[AirPurifier] " + problem);
            Debug.Log("[AirPurifier] Варианты материалов обновлены.");
        }

        [MenuItem("ProjectC/Stations/Air Purifier/3. Validate Prefab", false, 302)]
        public static void ValidateExisting()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError("[AirPurifier] Нет префаба: " + PrefabPath);
                return;
            }

            var problems = new List<string>();
            ValidatePrefab(prefab, problems);
            if (problems.Count == 0)
                Debug.Log("[AirPurifier] Проверка пройдена.");
            else
                foreach (string problem in problems)
                    Debug.LogError("[AirPurifier] " + problem);
        }

        // ============================================================
        // Materials
        // ============================================================

        private static void CreateMaterialVariants(List<string> problems)
        {
            var green = CreateVariant("M_AIRP_Steel_Green", BaseSteel, new Color(0.20f, 0.37f, 0.33f),
                                      rustAmount: 0.62f, smoothness: 0.46f, problems);
            var blue = CreateVariant("M_AIRP_Steel_Blue", BaseSteel, new Color(0.27f, 0.42f, 0.50f),
                                     rustAmount: 0.30f, smoothness: 0.60f, problems);
            if (green == null || blue == null) return;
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
            if (material.HasProperty("_Rust_Threshold")) material.SetFloat("_Rust_Threshold", 0.66f);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Wear_Amount")) material.SetFloat("_Wear_Amount", 1.15f);
        }

        // ============================================================
        // Audio import
        // ============================================================

        private static void ConfigureAudioImports(List<string> problems)
        {
            string[] names = { ClipIntake, ClipFilter, ClipTurbine, ClipDamper, ClipVent };
            foreach (string clipName in names)
            {
                string path = "Assets/_Project/Resources/Audio/Machines/AirPurifier/" + clipName + ".mp3";
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null)
                {
                    problems.Add("Нет аудиофайла: " + path);
                    continue;
                }

                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                settings.loadType = AudioClipLoadType.CompressedInMemory;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.78f;
                settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                settings.preloadAudioData = true;
                importer.defaultSampleSettings = settings;
                importer.forceToMono = true;
                importer.loadInBackground = true;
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
            var root = new GameObject("Purifier_AirMega_01");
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

                Transform rotor1 = FindDeep(instance.transform, "AirPurifier_Mega_Rotor_01");
                Transform rotor2 = FindDeep(instance.transform, "AirPurifier_Mega_Rotor_02");
                Transform rotor3 = FindDeep(instance.transform, "AirPurifier_Mega_Rotor_03");
                Transform damperFL = FindDeep(instance.transform, "AirPurifier_Mega_Damper_Front_L");
                Transform damperFR = FindDeep(instance.transform, "AirPurifier_Mega_Damper_Front_R");
                Transform damperSL = FindDeep(instance.transform, "AirPurifier_Mega_Damper_Side_L");
                Transform damperSR = FindDeep(instance.transform, "AirPurifier_Mega_Damper_Side_R");

                CheckAssigned(rotor1, "AirPurifier_Mega_Rotor_01", problems);
                CheckAssigned(rotor2, "AirPurifier_Mega_Rotor_02", problems);
                CheckAssigned(rotor3, "AirPurifier_Mega_Rotor_03", problems);
                CheckAssigned(damperFL, "AirPurifier_Mega_Damper_Front_L", problems);
                CheckAssigned(damperFR, "AirPurifier_Mega_Damper_Front_R", problems);
                CheckAssigned(damperSL, "AirPurifier_Mega_Damper_Side_L", problems);
                CheckAssigned(damperSR, "AirPurifier_Mega_Damper_Side_R", problems);

                var rotors = new List<AirPurifierMechanism.RotorUnit>
                {
                    new AirPurifierMechanism.RotorUnit
                    {
                        rotor = rotor1, axis = AirPurifierMechanism.SpinAxis.Y,
                        rpm = 420f, spinUpSeconds = 7f, phase = 0f
                    },
                    new AirPurifierMechanism.RotorUnit
                    {
                        rotor = rotor2, axis = AirPurifierMechanism.SpinAxis.Y,
                        rpm = -385f, spinUpSeconds = 8f, phase = 0.31f
                    },
                    new AirPurifierMechanism.RotorUnit
                    {
                        rotor = rotor3, axis = AirPurifierMechanism.SpinAxis.Y,
                        rpm = 455f, spinUpSeconds = 6f, phase = 0.63f
                    },
                };

                Bounds modelBounds = ComputeBounds(instance);
                var dampers = new List<AirPurifierMechanism.DamperUnit>
                {
                    BuildDamper(damperFL, AirPurifierMechanism.SpinAxis.X, modelBounds, 22f, 0.82f),
                    BuildDamper(damperFR, AirPurifierMechanism.SpinAxis.X, modelBounds, 26f, 0.86f),
                    BuildDamper(damperSL, AirPurifierMechanism.SpinAxis.Y, modelBounds, 30f, 0.90f),
                    BuildDamper(damperSR, AirPurifierMechanism.SpinAxis.Y, modelBounds, 34f, 0.94f),
                };

                var mechanism = root.AddComponent<AirPurifierMechanism>();
                mechanism.Bind(rotors, dampers);

                var audioSources = BuildAudio(root.transform, problems);
                var audio = root.AddComponent<AirPurifierAudio>();
                audio.Bind(LoadClip(ClipIntake), LoadClip(ClipFilter), LoadClip(ClipTurbine),
                           LoadClip(ClipDamper), LoadClip(ClipVent),
                           audioSources.intake, audioSources.filter, audioSources.turbine,
                           audioSources.damper, audioSources.vent);

                var vfxMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                    MaterialDir + "/" + VfxMaterialName + ".mat");
                if (vfxMaterial == null)
                    problems.Add("Не найден материал VFX: " + VfxMaterialName);
                else
                    BuildVfx(root, mechanism, vfxMaterial);

                AddBox(root, "Collider_Body", new Vector3(0f, 5.6f, 0f), new Vector3(13.4f, 11.2f, 10.0f));
                AddBox(root, "Collider_TopDeck", new Vector3(0f, 9.9f, 0f), new Vector3(15.2f, 1.4f, 12.0f));
                AddBox(root, "Collider_Turbines", new Vector3(0f, 12.4f, 0.6f), new Vector3(14.0f, 5.6f, 5.0f));
                AddBox(root, "Collider_Catwalk", new Vector3(0f, 4.3f, 5.9f), new Vector3(15.2f, 0.4f, 1.3f));

                StationLodBaker.BuildOnRoot(root.transform, "Purifier_AirMega_01", problems);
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
            AddMaterial(map, "M_AIRP_Steel_Green", MaterialDir + "/M_AIRP_Steel_Green.mat", problems);
            AddMaterial(map, "M_AIRP_Steel_Blue", MaterialDir + "/M_AIRP_Steel_Blue.mat", problems);
            AddMaterial(map, "M_AIRP_Steel_Dark", BaseSteelDark, problems);
            AddMaterial(map, "M_AIRP_Iron_Rust", BaseRust, problems);
            AddMaterial(map, "M_AIRP_Brass", BaseBrass, problems);
            AddMaterial(map, "M_AIRP_Copper", BaseCopper, problems);
            AddMaterial(map, "M_AIRP_Filter", BaseCanvas, problems);
            AddMaterial(map, "M_AIRP_Filter_Fresh", BaseCream, problems);
            AddMaterial(map, "M_AIRP_Safety", BaseSafety, problems);
            AddMaterial(map, "M_AIRP_Glass", BaseGlass, problems);
            AddMaterial(map, "M_AIRP_Light", BaseLamp, problems);
            AddMaterial(map, "M_AIRP_Rubber", BaseRubber, problems);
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
                        !current.name.StartsWith("M_AIRP_", StringComparison.Ordinal))
                        problems.Add(renderer.name + ": неизвестный материал " + current.name);
                }
                renderer.sharedMaterials = materials;
            }
        }

        private static AirPurifierMechanism.DamperUnit BuildDamper(
            Transform damper, AirPurifierMechanism.SpinAxis axis, Bounds modelBounds,
            float cycleSeconds, float phase)
        {
            float angle = 70f;
            if (damper != null)
            {
                var renderer = damper.GetComponent<Renderer>();
                if (renderer != null)
                {
                    Vector3 outward = damper.position - modelBounds.center;
                    outward.y = 0f;
                    if (outward.sqrMagnitude > 0.0001f)
                    {
                        outward.Normalize();
                        Vector3 axisVector = Axis(axis);
                        Vector3 center = renderer.localBounds.center;
                        Vector3 scaled = Vector3.Scale(center, damper.localScale);
                        Vector3 oldWorld = damper.TransformPoint(center);
                        Quaternion trialRot = damper.localRotation * Quaternion.AngleAxis(angle, axisVector);
                        Vector3 localOffset = trialRot * scaled;
                        Vector3 worldOffset = damper.parent != null
                            ? damper.parent.TransformVector(localOffset)
                            : localOffset;
                        Vector3 trialWorld = damper.position + worldOffset;
                        if (Vector3.Dot(trialWorld - oldWorld, outward) < 0f)
                            angle = -angle;
                    }
                }
            }

            return new AirPurifierMechanism.DamperUnit
            {
                damper = damper,
                hingeAxis = axis,
                openAngle = angle,
                closedAngle = 0f,
                cycleSeconds = cycleSeconds,
                phase = phase
            };
        }

        private static Vector3 Axis(AirPurifierMechanism.SpinAxis axis)
        {
            switch (axis)
            {
                case AirPurifierMechanism.SpinAxis.X: return Vector3.right;
                case AirPurifierMechanism.SpinAxis.Y: return Vector3.up;
                default: return Vector3.forward;
            }
        }

        private static (AudioSource intake, AudioSource filter, AudioSource turbine, AudioSource damper, AudioSource vent)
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
                CreateSource(audioRoot.transform, "Loop_Intake", new Vector3(0f, 1.6f, 0f), true, 4f, 46f, sfx),
                CreateSource(audioRoot.transform, "Loop_Filters", new Vector3(0f, 6.2f, 0f), true, 3f, 40f, sfx),
                CreateSource(audioRoot.transform, "Loop_Turbines", new Vector3(0f, 12.4f, 0.6f), true, 5f, 58f, sfx),
                CreateSource(audioRoot.transform, "OneShot_Damper", new Vector3(0f, 2.3f, 5.6f), false, 2f, 32f, sfx),
                CreateSource(audioRoot.transform, "OneShot_Vent", new Vector3(0f, 15.9f, -2.1f), false, 4f, 48f, sfx));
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
            return Resources.Load<AudioClip>(AirPurifierAudio.ClipsResourceFolder + clipName);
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

        private static void ValidatePrefab(GameObject prefab, List<string> problems)
        {
            var mechanism = prefab.GetComponent<AirPurifierMechanism>();
            if (mechanism == null) problems.Add("Нет AirPurifierMechanism");
            else
            {
                if (mechanism.RotorCount != 3) problems.Add("Роторов должно быть 3, сейчас " + mechanism.RotorCount);
                if (mechanism.DamperCount != 4) problems.Add("Заслонок должно быть 4, сейчас " + mechanism.DamperCount);

                var rotors = mechanism.Rotors;
                for (int i = 0; i < rotors.Count; i++)
                {
                    var unit = rotors[i];
                    if (unit.rotor == null) continue;
                    var renderer = unit.rotor.GetComponent<Renderer>();
                    Vector3 size = renderer != null ? renderer.localBounds.size : Vector3.zero;
                    Debug.Log($"[AirPurifier] Ротор {i}: {unit.rotor.name}, axis={unit.axis}, rpm={unit.rpm}, " +
                              $"local size={size}");
                    if (size.y > size.x || size.y > size.z)
                        problems.Add(unit.rotor.name + ": ось ротора не Y (local size " + size + ")");
                }

                var dampers = mechanism.Dampers;
                for (int i = 0; i < dampers.Count; i++)
                {
                    var unit = dampers[i];
                    if (unit.damper == null) continue;
                    var renderer = unit.damper.GetComponent<Renderer>();
                    Vector3 center = renderer != null ? renderer.localBounds.center : Vector3.zero;
                    Vector3 scaledCenter = Vector3.Scale(center, unit.damper.localScale);
                    Debug.Log($"[AirPurifier] Заслонка {i}: {unit.damper.name}, axis={unit.hingeAxis}, " +
                              $"openAngle={unit.openAngle}, local center={center}, scaled={scaledCenter}");
                    if (scaledCenter.magnitude < 0.2f)
                        problems.Add(unit.damper.name + ": пивот в центре меша, не на шарнире");
                }
            }

            var audio = prefab.GetComponent<AirPurifierAudio>();
            if (audio == null) problems.Add("Нет AirPurifierAudio");
            else
            {
                if (!audio.HasAllClips) problems.Add("Не все звуковые клипы назначены");
                if (!audio.HasAllSources) problems.Add("Не все AudioSource назначены");
            }

            var boxColliders = prefab.GetComponents<BoxCollider>();
            if (boxColliders.Length < 3) problems.Add("Коллайдеров меньше 3");

            var flowVfx = prefab.GetComponent<AirPurifierFlowVfx>();
            if (flowVfx == null)
            {
                problems.Add("Нет AirPurifierFlowVfx");
            }
            else if (!flowVfx.HasAllSystems)
            {
                problems.Add("VFX: назначено систем " + flowVfx.SystemCount + "/4");
            }

            var particleSystems = prefab.GetComponentsInChildren<ParticleSystem>(true);
            int particleBudget = 0;
            foreach (var system in particleSystems)
            {
                particleBudget += system.main.maxParticles;
                var systemRenderer = system.GetComponent<ParticleSystemRenderer>();
                if (systemRenderer == null || systemRenderer.sharedMaterial == null)
                {
                    problems.Add(system.name + ": нет материала частиц");
                    continue;
                }

                Material particleMaterial = systemRenderer.sharedMaterial;
                if (!particleMaterial.name.StartsWith("M_AIRP_", StringComparison.Ordinal))
                    problems.Add(system.name + ": материал вне палитры " + particleMaterial.name);

                Debug.Log($"[AirPurifier] VFX {system.name}: local={system.transform.localPosition}, " +
                          $"max={system.main.maxParticles}, material={particleMaterial.name}");
            }

            if (particleSystems.Length != 4)
                problems.Add("VFX-систем должно быть 4, сейчас " + particleSystems.Length);
            Debug.Log($"[AirPurifier] VFX: {particleSystems.Length} систем, бюджет {particleBudget} частиц.");

            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            int tris = 0;
            foreach (var renderer in renderers)
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null)
                    tris += filter.sharedMesh.triangles.Length / 3;
                var names = new List<string>();
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null)
                        problems.Add(renderer.name + ": пустой материал");
                    else if (!material.name.StartsWith("M_AIRP_", StringComparison.Ordinal) &&
                             !material.name.StartsWith("M_PC_", StringComparison.Ordinal))
                        problems.Add(renderer.name + ": материал вне палитры " + material.name);
                    if (material != null) names.Add(material.name);
                }
                Debug.Log("[AirPurifier] Renderer " + renderer.name + ": " + string.Join(", ", names));
            }

            var model = prefab.transform.Find("Model");
            if (model != null)
                Debug.Log($"[AirPurifier] Границы модели: {ComputeBounds(model.gameObject)}");
            Debug.Log($"[AirPurifier] Проверка: {renderers.Length} рендереров, ~{tris} трис, " +
                      $"коллайдеров {boxColliders.Length}.");
        }

        // ============================================================
        // VFX: зелёный газ на всасывании и чистый воздух на выхлопе
        // ============================================================

        private static void EnsureVfxTexture(List<string> problems)
        {
            EnsureFolder(VfxTextureDir);
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(VfxTexturePath) != null) return;

            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float radius = Mathf.Sqrt(u * u + v * v);
                    float alpha = Mathf.Clamp01(1f - radius);
                    alpha = Mathf.Pow(alpha, 1.45f);
                    float noise = Mathf.PerlinNoise(x * 0.085f + 4.3f, y * 0.085f + 9.1f);
                    alpha *= Mathf.Lerp(0.55f, 1f, noise);
                    alpha = Mathf.SmoothStep(0f, 1f, alpha);
                    pixels[y * size + x] = new Color32(255, 255, 255,
                        (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            File.WriteAllBytes(Path.GetFullPath(VfxTexturePath), texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(VfxTexturePath, ImportAssetOptions.ForceUpdate);

            var importer = AssetImporter.GetAtPath(VfxTexturePath) as TextureImporter;
            if (importer == null)
            {
                problems.Add("Не импортировалась текстура VFX: " + VfxTexturePath);
                return;
            }

            importer.textureType = TextureImporterType.Default;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 128;
            importer.SaveAndReimport();
        }

        private static void CreateVfxMaterial(List<string> problems)
        {
            var shader = ResolveVfxShader(problems);
            if (shader == null) return;

            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(VfxTexturePath);
            if (texture == null)
            {
                problems.Add("Нет текстуры VFX: " + VfxTexturePath);
                return;
            }

            string path = MaterialDir + "/" + VfxMaterialName + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = VfxMaterialName };
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

            material.SetTexture("_MainTex", texture);
            material.SetColor("_Color", Color.white);
            material.SetFloat("_Intensity", 1f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
        }

        private static Shader ResolveVfxShader(List<string> problems)
        {
            var shader = Shader.Find(VfxShaderName);
            if (shader == null)
            {
                AssetDatabase.ImportAsset(VfxShaderPath, ImportAssetOptions.ForceUpdate);
                shader = Shader.Find(VfxShaderName);
            }

            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader != null)
                    Debug.LogWarning("[AirPurifier] " + VfxShaderPath +
                                     " не найден, VFX на URP Particles/Unlit.");
            }

            if (shader == null) problems.Add("Не найден шейдер VFX: " + VfxShaderName);
            return shader;
        }

        private static void BuildVfx(GameObject root, AirPurifierMechanism mechanism, Material material)
        {
            var vfxRoot = new GameObject("VFX");
            vfxRoot.transform.SetParent(root.transform, false);

            var intake = BuildIntakeVfx(vfxRoot.transform, material);
            var cleanAir = new ParticleSystem[StackMouths.Length];
            for (int i = 0; i < StackMouths.Length; i++)
                cleanAir[i] = BuildStackVfx(vfxRoot.transform, i, material);

            var flow = root.AddComponent<AirPurifierFlowVfx>();
            flow.Bind(mechanism, intake, cleanAir);
        }

        /// <summary>
        /// Зелёный газ рождается на оболочке вокруг приёмного яруса и радиальной
        /// скоростью втягивается к центру корпуса, т.е. в сетки и заслонки.
        /// </summary>
        private static ParticleSystem BuildIntakeVfx(Transform parent, Material material)
        {
            var system = CreateVfxSystem(parent, "VFX_IntakeGas", new Vector3(0f, 2.3f, 0f), material);

            var main = system.main;
            main.duration = 6f;
            main.loop = true;
            main.prewarm = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.15f, 1.85f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(1.9f, 3.6f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.42f, 0.86f, 0.30f, 0.32f),
                new Color(0.64f, 0.94f, 0.26f, 0.20f));
            main.gravityModifier = 0f;
            main.maxParticles = 90;
            main.cullingMode = ParticleSystemCullingMode.Automatic;

            var emission = system.emission;
            emission.enabled = true;
            emission.rateOverTime = new ParticleSystem.MinMaxCurve(32f, 40f);

            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.BoxShell;
            shape.scale = new Vector3(22f, 3.2f, 18f);
            shape.position = Vector3.zero;
            shape.rotation = Vector3.zero;
            shape.randomPositionAmount = 0.4f;

            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.radial = new ParticleSystem.MinMaxCurve(-5.4f, -3.6f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.1f, 0.3f);
            // T-AIRP01: у модуля должен быть один режим кривых, иначе ошибка в консоли.
            StationVfxCurveUtil.UnifyVelocityCurveModes(system);

            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.62f));

            var color = system.colorOverLifetime;
            color.enabled = true;
            color.color = new ParticleSystem.MinMaxGradient(AlphaGradient(
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.9f, 0.2f),
                new GradientAlphaKey(0.55f, 0.7f),
                new GradientAlphaKey(0f, 1f)));

            var rotation = system.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);

            return system;
        }

        /// <summary>Бледное облако чистого воздуха поднимается из устья стояка.</summary>
        private static ParticleSystem BuildStackVfx(Transform parent, int index, Material material)
        {
            var system = CreateVfxSystem(parent, "VFX_CleanAir_0" + (index + 1),
                                         StackMouths[index], material);

            var main = system.main;
            main.duration = 6f;
            main.loop = true;
            main.prewarm = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.8f, 4.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.1f, 2.1f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.76f, 0.95f, 1f, 0.24f),
                new Color(0.9f, 1f, 1f, 0.15f));
            main.gravityModifier = 0f;
            main.maxParticles = 28;
            main.cullingMode = ParticleSystemCullingMode.Automatic;

            var emission = system.emission;
            emission.enabled = true;
            emission.rateOverTime = new ParticleSystem.MinMaxCurve(4.5f, 6.5f);

            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 10f;
            shape.radius = 0.85f;
            shape.radiusThickness = 0.35f;
            shape.rotation = new Vector3(-90f, 0f, 0f); // конус Shuriken смотрит в +Z => вверх

            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.y = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            velocity.x = new ParticleSystem.MinMaxCurve(-0.18f, 0.18f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.18f, 0.18f);
            // T-AIRP01: у модуля должен быть один режим кривых, иначе ошибка в консоли.
            StationVfxCurveUtil.UnifyVelocityCurveModes(system);

            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 1.9f));

            var color = system.colorOverLifetime;
            color.enabled = true;
            color.color = new ParticleSystem.MinMaxGradient(AlphaGradient(
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.85f, 0.15f),
                new GradientAlphaKey(0.4f, 0.6f),
                new GradientAlphaKey(0f, 1f)));

            var rotation = system.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);

            return system;
        }

        private static ParticleSystem CreateVfxSystem(Transform parent, string name, Vector3 localPosition,
                                                      Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;

            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            return system;
        }

        private static Gradient AlphaGradient(params GradientAlphaKey[] alphaKeys)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                alphaKeys);
            return gradient;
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
