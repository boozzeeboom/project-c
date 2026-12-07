// VeilFactoryPrefabBuilder.cs (T-VEIL01)
// Меню:
//   ProjectC/Stations/Veil Factory/3. Import FBX & Build Prefab
//   ProjectC/Stations/Veil Factory/4. Validate Prefab
//   ProjectC/Stations/Veil Factory/5. Build All (Audio + Prefab)
//
// Импортирует VeilFactory_Mega.fbx (1:1, без камер/света/анимации), создаёт
// процедурные варианты M_VEIL_Steel_*, собирает префаб с отдельными роторами,
// вешает вращение, ближний пространственный звук и дешёвый LOD-дым из труб.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.World.VeilFactory;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;

namespace ProjectC.EditorTools.Stations
{
    public static partial class VeilFactoryPrefabBuilder
    {
        private const string FbxPath = "Assets/_Project/Art/Models/Stations/VeilFactory/VeilFactory_Mega.fbx";
        private const string PrefabDir = "Assets/_Project/Prefabs/Stations/VeilFactory";
        // T-VEIL01: все префабы заводов лежат в отдельном подкаталоге Factories.
        private const string FactoriesDir = PrefabDir + "/Factories";
        private const string PrefabPath = FactoriesDir + "/VeilFactory_Mega_01.prefab";
        private const string MaterialDir = "Assets/_Project/Materials/VeilFactory";
        private const string MixerPath = "Assets/_Project/Resources/Audio/ProjectMixer.mixer";

        private const string VfxShaderPath = "Assets/_Project/Shaders/Stations/VeilFactory/VeilSmokePuff.shader";
        private const string VfxShaderName = "ProjectC/VFX/VeilSmokePuff";
        private const string VfxTextureDir = "Assets/_Project/Textures/VFX/VeilFactory";
        private const string VfxTexturePath = VfxTextureDir + "/T_VEIL_SmokeSoft.png";
        private const string VfxMaterialName = "M_VEIL_Smoke";

        private const string BaseSteel = "Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat";
        private const string BaseSteelDark = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat";
        private const string BaseSafety = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Safety.mat";
        private const string BaseConcrete = "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat";
        private const string BaseRust = "Assets/_Project/Materials/Iron/M_PC_IronRust.mat";
        private const string BaseBrass = "Assets/_Project/Materials/Bronze/M_PC_Bronze_Brass.mat";
        private const string BasePlate = "Assets/_Project/Materials/Plate/M_PC_Plate.mat";
        private const string BaseGlass = "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Green.mat";
        private const string BaseLamp = "Assets/_Project/Materials/Lantern/M_PC_Lantern_Green.mat";
        private const string BaseRubber = "Assets/_Project/Materials/Plastic/M_PC_Plastic_Rubber.mat";

        private static readonly string[] AudioClips =
        {
            VeilFactoryAudioBuilder.GeneratorLoop,
            VeilFactoryAudioBuilder.TurbineLoop,
            VeilFactoryAudioBuilder.PipesLoop,
            VeilFactoryAudioBuilder.CoolingLoop,
            VeilFactoryAudioBuilder.StacksLoop,
            VeilFactoryAudioBuilder.ElectricalLoop,
            VeilFactoryAudioBuilder.ValveClankA,
            VeilFactoryAudioBuilder.ValveClankB,
            VeilFactoryAudioBuilder.ValveClankC,
            VeilFactoryAudioBuilder.RelayClickA,
            VeilFactoryAudioBuilder.RelayClickB,
            VeilFactoryAudioBuilder.MetalGroanA,
            VeilFactoryAudioBuilder.MetalGroanB,
            VeilFactoryAudioBuilder.SteamRelease,
        };

        [MenuItem("ProjectC/Stations/Veil Factory/3. Import FBX & Build Prefab", false, 332)]
        public static void ImportAndBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[VeilFactory] Остановите Play Mode перед сборкой префаба.");
                return;
            }

            EnsureFolder(FactoriesDir);
            EnsureFolder(MaterialDir);
            EnsureFolder("Assets/_Project/Resources/Audio/Machines/VeilFactory");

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
            Report(problems, "Префаб собран: " + PrefabPath);
        }

        [MenuItem("ProjectC/Stations/Veil Factory/4. Validate Prefab", false, 333)]
        public static void ValidateExisting()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError("[VeilFactory] Нет префаба: " + PrefabPath);
                return;
            }

            var problems = new List<string>();
            ValidatePrefab(prefab, problems);
            Report(problems, "Проверка пройдена.");
        }

        [MenuItem("ProjectC/Stations/Veil Factory/5. Build All (Audio + Prefab)", false, 334)]
        public static void BuildAll()
        {
            Debug.Log("[VeilFactoryAudio] " + VeilFactoryAudioBuilder.GenerateAll());
            ImportAndBuild();
        }

        // ============================================================
        // Materials
        // ============================================================

        private static void CreateMaterialVariants(List<string> problems)
        {
            CreateVariant("M_VEIL_Steel_Soot", BaseSteelDark,
                new Color(0.055f, 0.065f, 0.070f), 0.58f, 0.40f, problems);
            CreateVariant("M_VEIL_Steel_Teal", BaseSteel,
                new Color(0.160f, 0.300f, 0.310f), 0.38f, 0.52f, problems);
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

        private static void ApplySteelLook(Material material, Color steelColor,
            float rustAmount, float smoothness)
        {
            if (material.HasProperty("_Steel_Color")) material.SetColor("_Steel_Color", steelColor);
            if (material.HasProperty("_Rust_Amount")) material.SetFloat("_Rust_Amount", rustAmount);
            if (material.HasProperty("_Rust_Threshold")) material.SetFloat("_Rust_Threshold", 0.64f);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Wear_Amount")) material.SetFloat("_Wear_Amount", 1.18f);
        }

        private static Dictionary<string, Material> LoadMaterialMap(List<string> problems)
        {
            var map = new Dictionary<string, Material>(StringComparer.Ordinal);
            AddMaterial(map, "M_VEIL_Steel_Soot", MaterialDir + "/M_VEIL_Steel_Soot.mat", problems);
            AddMaterial(map, "M_VEIL_Steel_Teal", MaterialDir + "/M_VEIL_Steel_Teal.mat", problems);
            AddMaterial(map, "M_VEIL_Concrete", BaseConcrete, problems);
            AddMaterial(map, "M_VEIL_Pipe_Rust", BaseRust, problems);
            AddMaterial(map, "M_VEIL_Brass", BaseBrass, problems);
            AddMaterial(map, "M_VEIL_Deck", BasePlate, problems);
            AddMaterial(map, "M_VEIL_Safety", BaseSafety, problems);
            AddMaterial(map, "M_VEIL_Glass", BaseGlass, problems);
            AddMaterial(map, "M_VEIL_Glow", BaseLamp, problems);
            AddMaterial(map, "M_VEIL_Black", BaseRubber, problems);
            return map;
        }

        private static void AddMaterial(Dictionary<string, Material> map, string key,
            string path, List<string> problems)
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
                        !current.name.StartsWith("M_VEIL_", StringComparison.Ordinal))
                        problems.Add(renderer.name + ": неизвестный материал " + current.name);
                }
                renderer.sharedMaterials = materials;
            }
        }

        // ============================================================
        // VFX: чёрный дым труб (дешёвые Shuriken-системы)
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
                    alpha = Mathf.Pow(alpha, 1.25f);
                    float noise = Mathf.PerlinNoise(x * 0.095f + 2.7f, y * 0.095f + 8.3f);
                    alpha *= Mathf.Lerp(0.50f, 1f, noise);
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
            importer.mipmapEnabled = true;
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
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.renderQueue = (int)RenderQueue.Transparent;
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
            if (shader == null) problems.Add("Не найден шейдер VFX: " + VfxShaderName);
            return shader;
        }

        private static void BuildSmoke(GameObject root, Material material, List<string> problems,
            Vector3 localCenter)
        {
            var smokeRoot = new GameObject("Smoke");
            smokeRoot.transform.SetParent(root.transform, false);

            var markers = new List<Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("FX_Smoke_", StringComparison.Ordinal))
                    markers.Add(t);
            }
            if (markers.Count == 0)
            {
                problems.Add("Не найдены маркеры FX_Smoke_*");
                return;
            }

            var systems = new List<ParticleSystem>(markers.Count);
            foreach (Transform marker in markers)
            {
                bool vent = marker.name.IndexOf("Vent", StringComparison.Ordinal) >= 0;
                bool cool = marker.name.IndexOf("Cool", StringComparison.Ordinal) >= 0;
                bool process = marker.name.IndexOf("Process", StringComparison.Ordinal) >= 0;
                Vector3 local = root.transform.InverseTransformPoint(marker.position);
                string name = "VFX_" + marker.name.Replace("FX_", string.Empty);
                systems.Add(BuildSmokeSystem(smokeRoot.transform, name, local, vent, cool, process, material));
                marker.gameObject.SetActive(false);
            }

            var lod = smokeRoot.AddComponent<VeilFactorySmokeLod>();
            lod.Bind(systems.ToArray(), localCenter);
            Debug.Log("[VeilFactory] Дым: " + systems.Count + " систем, LOD 190/165 м.");
        }

        private static ParticleSystem BuildSmokeSystem(Transform parent, string name,
            Vector3 localPosition, bool vent, bool cool, bool process, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;

            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            float size = vent ? 2.4f : cool ? 5.6f : process ? 4.2f : 6.4f;
            float lifetime = vent ? 8.5f : cool ? 12f : process ? 10f : 15f;
            float rate = vent ? 2.6f : cool ? 4.2f : process ? 3.2f : 7.0f;
            int maxParticles = vent ? 28 : cool ? 46 : process ? 36 : 64;

            var main = system.main;
            main.duration = 10f;
            main.loop = true;
            main.prewarm = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.72f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.0f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.72f, size);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.035f, 0.035f, 0.040f, 0.58f),
                new Color(0.085f, 0.085f, 0.092f, 0.34f));
            main.gravityModifier = -0.018f;
            main.maxParticles = maxParticles;
            main.cullingMode = ParticleSystemCullingMode.Automatic;

            var emission = system.emission;
            emission.enabled = true;
            emission.rateOverTime = new ParticleSystem.MinMaxCurve(rate * 0.85f, rate);

            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 7f;
            shape.radius = vent ? 0.55f : 1.05f;
            shape.radiusThickness = 0.30f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.y = new ParticleSystem.MinMaxCurve(0.30f, 0.75f);
            velocity.x = new ParticleSystem.MinMaxCurve(0.06f, 0.28f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
            // T-VEIL01: у модуля должен быть один режим кривых, иначе ошибка в консоли.
            StationVfxCurveUtil.UnifyVelocityCurveModes(system);

            var noise = system.noise;
            noise.enabled = true;
            noise.strength = 1.55f;
            noise.frequency = 0.17f;
            noise.scrollSpeed = 0.28f;
            noise.damping = true;
            noise.octaveCount = 2;
            noise.quality = ParticleSystemNoiseQuality.Low;

            var sizeOverLife = system.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f,
                new AnimationCurve(
                    new Keyframe(0f, 0.55f),
                    new Keyframe(0.35f, 1.25f),
                    new Keyframe(1f, 2.70f)));

            var color = system.colorOverLifetime;
            color.enabled = true;
            color.color = new ParticleSystem.MinMaxGradient(AlphaGradient(
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.85f, 0.12f),
                new GradientAlphaKey(0.50f, 0.58f),
                new GradientAlphaKey(0f, 1f)));

            var rotation = system.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-0.18f, 0.18f);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return system;
        }

        private static Gradient AlphaGradient(params GradientAlphaKey[] alphaKeys)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f),
                },
                alphaKeys);
            return gradient;
        }

        // ============================================================
        // Audio import
        // ============================================================

        private static void ConfigureAudioImports(List<string> problems)
        {
            foreach (string clipName in AudioClips)
            {
                string path = "Assets/_Project/Resources/Audio/Machines/VeilFactory/" + clipName + ".wav";
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null)
                {
                    problems.Add("Нет аудиофайла: " + path + " (запустите Generate Procedural Audio)");
                    continue;
                }

                bool isLoop = clipName.EndsWith("_Loop", StringComparison.Ordinal);
                var settings = importer.defaultSampleSettings;
                settings.loadType = isLoop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = isLoop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.PCM;
                settings.quality = isLoop ? 0.70f : 1f;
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
            var smokeMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                MaterialDir + "/" + VfxMaterialName + ".mat");
            if (smokeMaterial == null) problems.Add("Нет материала дыма: " + VfxMaterialName);

            var root = new GameObject("VeilFactory_Mega_01");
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

                Transform turbineA = FindDeep(instance.transform, "VeilFactory_Mega_Turbine_Rotor_A");
                Transform turbineB = FindDeep(instance.transform, "VeilFactory_Mega_Turbine_Rotor_B");
                Transform turbineC = FindDeep(instance.transform, "VeilFactory_Mega_Turbine_Rotor_C");
                Transform coolL = FindDeep(instance.transform, "VeilFactory_Mega_CoolFan_Rotor_L");
                Transform coolR = FindDeep(instance.transform, "VeilFactory_Mega_CoolFan_Rotor_R");
                Transform processL = FindDeep(instance.transform, "VeilFactory_Mega_ProcessFan_Rotor_L");
                Transform processR = FindDeep(instance.transform, "VeilFactory_Mega_ProcessFan_Rotor_R");

                CheckAssigned(turbineA, "VeilFactory_Mega_Turbine_Rotor_A", problems);
                CheckAssigned(turbineB, "VeilFactory_Mega_Turbine_Rotor_B", problems);
                CheckAssigned(turbineC, "VeilFactory_Mega_Turbine_Rotor_C", problems);
                CheckAssigned(coolL, "VeilFactory_Mega_CoolFan_Rotor_L", problems);
                CheckAssigned(coolR, "VeilFactory_Mega_CoolFan_Rotor_R", problems);
                CheckAssigned(processL, "VeilFactory_Mega_ProcessFan_Rotor_L", problems);
                CheckAssigned(processR, "VeilFactory_Mega_ProcessFan_Rotor_R", problems);

                var rotors = new List<VeilFactoryMechanism.RotorUnit>
                {
                    Rotor(turbineA, VeilFactoryMechanism.SpinAxis.Z, 14f, 18f, 0.00f),
                    Rotor(turbineB, VeilFactoryMechanism.SpinAxis.Z, -12f, 20f, 0.37f),
                    Rotor(turbineC, VeilFactoryMechanism.SpinAxis.Z, 16f, 16f, 0.71f),
                    Rotor(coolL, VeilFactoryMechanism.SpinAxis.Z, 45f, 12f, 0.21f),
                    Rotor(coolR, VeilFactoryMechanism.SpinAxis.Z, -42f, 12f, 0.64f),
                    Rotor(processL, VeilFactoryMechanism.SpinAxis.Z, 95f, 8f, 0.12f),
                    Rotor(processR, VeilFactoryMechanism.SpinAxis.Z, -88f, 8f, 0.53f),
                };

                var mechanism = root.AddComponent<VeilFactoryMechanism>();
                mechanism.Bind(rotors);

                BuildAudio(root.transform, problems);
                if (smokeMaterial != null)
                    BuildSmoke(root, smokeMaterial, problems, new Vector3(0f, 44f, 0f));

                AddColliders(root);

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Bounds bounds = ComputeBounds(instance);
                Debug.Log($"[VeilFactory] Модель: {bounds.size} м, рендереров " +
                          $"{instance.GetComponentsInChildren<MeshRenderer>(true).Length}.");
                return prefab;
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

        private static VeilFactoryMechanism.RotorUnit Rotor(Transform rotor,
            VeilFactoryMechanism.SpinAxis axis, float rpm, float spinUp, float phase)
        {
            return new VeilFactoryMechanism.RotorUnit
            {
                rotor = rotor,
                axis = axis,
                rpm = rpm,
                spinUpSeconds = spinUp,
                phase = phase,
            };
        }

        private static void BuildAudio(Transform root, List<string> problems)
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

            AudioSource generator = CreateSource(audioRoot.transform, "Loop_Generators",
                new Vector3(0f, 7f, -2f), true, 10f, 95f, sfx);
            AudioSource turbine = CreateSource(audioRoot.transform, "Loop_Turbines",
                new Vector3(0f, 60f, 0f), true, 14f, 120f, sfx);
            AudioSource pipes = CreateSource(audioRoot.transform, "Loop_PipeYard",
                new Vector3(0f, 7f, 17f), true, 6f, 58f, sfx);
            AudioSource cooling = CreateSource(audioRoot.transform, "Loop_Cooling",
                new Vector3(0f, 24f, -14f), true, 10f, 88f, sfx);
            AudioSource stacks = CreateSource(audioRoot.transform, "Loop_Stacks",
                new Vector3(0f, 38f, -11f), true, 10f, 82f, sfx);
            AudioSource electrical = CreateSource(audioRoot.transform, "Loop_Electrical",
                new Vector3(-24.5f, 3f, 6f), true, 3f, 42f, sfx);
            AudioSource valve = CreateSource(audioRoot.transform, "OneShot_Valve",
                new Vector3(-14f, 3f, 16f), false, 2f, 40f, sfx);
            AudioSource relay = CreateSource(audioRoot.transform, "OneShot_Relay",
                new Vector3(-24.5f, 3f, 6f), false, 2f, 34f, sfx);
            AudioSource groan = CreateSource(audioRoot.transform, "OneShot_MetalGroan",
                new Vector3(0f, 24f, 0f), false, 5f, 60f, sfx);
            AudioSource steam = CreateSource(audioRoot.transform, "OneShot_Steam",
                new Vector3(-20f, 46f, -14f), false, 4f, 62f, sfx);

            generator.clip = LoadClip(VeilFactoryAudioBuilder.GeneratorLoop);
            turbine.clip = LoadClip(VeilFactoryAudioBuilder.TurbineLoop);
            pipes.clip = LoadClip(VeilFactoryAudioBuilder.PipesLoop);
            cooling.clip = LoadClip(VeilFactoryAudioBuilder.CoolingLoop);
            stacks.clip = LoadClip(VeilFactoryAudioBuilder.StacksLoop);
            electrical.clip = LoadClip(VeilFactoryAudioBuilder.ElectricalLoop);
            valve.clip = LoadClip(VeilFactoryAudioBuilder.ValveClankA);
            relay.clip = LoadClip(VeilFactoryAudioBuilder.RelayClickA);
            groan.clip = LoadClip(VeilFactoryAudioBuilder.MetalGroanA);
            steam.clip = LoadClip(VeilFactoryAudioBuilder.SteamRelease);

            var audio = root.gameObject.AddComponent<VeilFactoryAudio>();
            audio.Bind(
                LoadClip(VeilFactoryAudioBuilder.GeneratorLoop),
                LoadClip(VeilFactoryAudioBuilder.TurbineLoop),
                LoadClip(VeilFactoryAudioBuilder.PipesLoop),
                LoadClip(VeilFactoryAudioBuilder.CoolingLoop),
                LoadClip(VeilFactoryAudioBuilder.StacksLoop),
                LoadClip(VeilFactoryAudioBuilder.ElectricalLoop),
                new[]
                {
                    LoadClip(VeilFactoryAudioBuilder.ValveClankA),
                    LoadClip(VeilFactoryAudioBuilder.ValveClankB),
                    LoadClip(VeilFactoryAudioBuilder.ValveClankC),
                },
                new[]
                {
                    LoadClip(VeilFactoryAudioBuilder.RelayClickA),
                    LoadClip(VeilFactoryAudioBuilder.RelayClickB),
                },
                new[]
                {
                    LoadClip(VeilFactoryAudioBuilder.MetalGroanA),
                    LoadClip(VeilFactoryAudioBuilder.MetalGroanB),
                },
                LoadClip(VeilFactoryAudioBuilder.SteamRelease),
                generator, turbine, pipes, cooling, stacks, electrical,
                valve, relay, groan, steam);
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

        private static AudioClip LoadClip(string clipName)
        {
            return Resources.Load<AudioClip>(VeilFactoryAudio.ClipsResourceFolder + clipName);
        }

        // ============================================================
        // Colliders (main hall hollow, interior kept walkable)
        // ============================================================

        private static void AddColliders(GameObject root)
        {
            // Blender (x, y, z) -> Unity (-x, z, -y); sizes swap Y/Z.
            AddBox(root, "Collider_BasePad", P(0f, 0f, 0.35f), S(60f, 44f, 0.9f));
            AddBox(root, "Collider_HallGround", P(0f, 0f, 0.8f), S(24.6f, 18.6f, 0.5f));

            AddBox(root, "Collider_HallFrontL", P(-7.4f, -9.25f, 6.5f), S(9.2f, 0.5f, 11f));
            AddBox(root, "Collider_HallFrontR", P(7.4f, -9.25f, 6.5f), S(9.2f, 0.5f, 11f));
            AddBox(root, "Collider_HallFrontHeader", P(0f, -9.25f, 9.75f), S(5.6f, 0.5f, 4.5f));
            AddBox(root, "Collider_HallBackL", P(-7f, 9.25f, 6.5f), S(10f, 0.5f, 11f));
            AddBox(root, "Collider_HallBackR", P(7f, 9.25f, 6.5f), S(10f, 0.5f, 11f));
            AddBox(root, "Collider_HallBackHeader", P(0f, 9.25f, 8.8f), S(4f, 0.5f, 6.4f));
            AddBox(root, "Collider_HallSideL_A", P(-12.25f, -5.25f, 6.5f), S(0.5f, 7.5f, 11f));
            AddBox(root, "Collider_HallSideL_B", P(-12.25f, 5.25f, 6.5f), S(0.5f, 7.5f, 11f));
            AddBox(root, "Collider_HallSideR_A", P(12.25f, -5.25f, 6.5f), S(0.5f, 7.5f, 11f));
            AddBox(root, "Collider_HallSideR_B", P(12.25f, 5.25f, 6.5f), S(0.5f, 7.5f, 11f));
            AddBox(root, "Collider_HallSideL_Header", P(-12.25f, 0f, 8.55f), S(0.5f, 3f, 6.9f));
            AddBox(root, "Collider_HallSideR_Header", P(12.25f, 0f, 8.55f), S(0.5f, 3f, 6.9f));

            AddBox(root, "Collider_HallUpperFront", P(0f, -9.25f, 33f), S(24.5f, 0.5f, 42f));
            AddBox(root, "Collider_HallUpperBack", P(0f, 9.25f, 33f), S(24.5f, 0.5f, 42f));
            AddBox(root, "Collider_HallUpperL", P(-12.25f, 0f, 33f), S(0.5f, 18.5f, 42f));
            AddBox(root, "Collider_HallUpperR", P(12.25f, 0f, 33f), S(0.5f, 18.5f, 42f));
            AddBox(root, "Collider_CornerFL", P(-12f, -9f, 27.5f), S(0.85f, 0.85f, 53f));
            AddBox(root, "Collider_CornerFR", P(12f, -9f, 27.5f), S(0.85f, 0.85f, 53f));
            AddBox(root, "Collider_CornerBL", P(-12f, 9f, 27.5f), S(0.85f, 0.85f, 53f));
            AddBox(root, "Collider_CornerBR", P(12f, 9f, 27.5f), S(0.85f, 0.85f, 53f));

            int[] floorLevels = { 12, 23, 34, 45 };
            foreach (int level in floorLevels)
            {
                AddBox(root, "Collider_FloorL_" + level, P(-4.5f, 0f, level), S(15f, 18f, 0.36f));
                AddBox(root, "Collider_FloorR_" + level, P(11f, 0f, level), S(2f, 18f, 0.36f));
                AddBox(root, "Collider_FloorF_" + level, P(6.5f, -5.75f, level), S(7f, 6.5f, 0.36f));
                AddBox(root, "Collider_FloorB_" + level, P(6.5f, 5.75f, level), S(7f, 6.5f, 0.36f));
            }

            AddBox(root, "Collider_Roof", P(0f, 0f, 54.25f), S(24.8f, 18.8f, 0.5f));

            AddBox(root, "Collider_ProcessL", P(-17f, -10f, 17.5f), S(7.6f, 7.6f, 33f));
            AddBox(root, "Collider_ProcessR", P(17f, -10f, 17.5f), S(7.6f, 7.6f, 33f));
            AddBox(root, "Collider_CoolingL", P(-20f, 14f, 27.5f), S(14.9f, 14.9f, 55f));
            AddBox(root, "Collider_CoolingR", P(20f, 14f, 27.5f), S(14.9f, 14.9f, 55f));

            AddBox(root, "Collider_RackLow", P(0f, -16.8f, 4.8f), S(58f, 3.4f, 0.6f));
            AddBox(root, "Collider_RackMid", P(0f, -16.8f, 8.0f), S(58f, 3.4f, 0.6f));
            AddBox(root, "Collider_RackHigh", P(0f, -16.8f, 11.2f), S(58f, 3.4f, 0.6f));
            AddBox(root, "Collider_RackTop", P(0f, -16.8f, 13.0f), S(58f, 3.4f, 0.8f));
            AddBox(root, "Collider_SideRackL", P(-15.5f, 0f, 6.4f), S(0.5f, 11.4f, 0.5f));
            AddBox(root, "Collider_SideRackR", P(15.5f, 0f, 6.4f), S(0.5f, 11.4f, 0.5f));

            AddBox(root, "Collider_TankA", P(-24.5f, -6f, 4.2f), S(4.4f, 4.4f, 6.4f));
            AddBox(root, "Collider_TankB", P(-24.5f, -1f, 4.2f), S(4.4f, 4.4f, 6.4f));
            AddBox(root, "Collider_TankC", P(-24.5f, 4f, 4.2f), S(4.4f, 4.4f, 6.4f));
            AddBox(root, "Collider_TransformerA", P(24.5f, -6f, 2.3f), S(3.6f, 2.4f, 3.2f));
            AddBox(root, "Collider_TransformerB", P(24.5f, -1f, 2.3f), S(3.6f, 2.4f, 3.2f));

            AddBox(root, "Collider_Stack1", P(-9f, 11.2f, 31.5f), S(2.1f, 2.1f, 31f));
            AddBox(root, "Collider_Stack2", P(9f, 11.2f, 31.5f), S(2.1f, 2.1f, 31f));
            AddBox(root, "Collider_Stack3", P(-27f, -2f, 18f), S(1.8f, 1.8f, 34f));
            AddBox(root, "Collider_Stack4", P(27f, -2f, 18f), S(1.8f, 1.8f, 34f));

            for (int i = 0; i < 3; i++)
            {
                float bx = -10f + i * 10f;
                AddBox(root, "Collider_TurbinePylonL_" + i, P(bx - 2f, 0f, 56.9f), S(0.7f, 1.6f, 5.8f));
                AddBox(root, "Collider_TurbinePylonR_" + i, P(bx + 2f, 0f, 56.9f), S(0.7f, 1.6f, 5.8f));
                AddBox(root, "Collider_TurbineNacelle_" + i, P(bx, 0f, 60f), S(5.5f, 7.4f, 5.5f));
                AddBox(root, "Collider_TurbineExhaust_" + i, P(bx, 4.4f, 62.1f), S(1.7f, 1.7f, 4.6f));
            }

            AddBox(root, "Collider_EntranceCanopy", P(0f, -10.4f, 8f), S(7f, 2.4f, 0.3f));
            AddBox(root, "Collider_EntranceSteps", P(0f, -9.7f, 1.0f), S(6.2f, 1.0f, 0.5f));
            AddBox(root, "Collider_RoofDuctL", P(-9f, 7f, 55.6f), S(3f, 2.6f, 1.4f));
            AddBox(root, "Collider_RoofDuctR", P(9f, 7f, 55.6f), S(3f, 2.6f, 1.4f));
        }

        private static Vector3 P(float bx, float by, float bz) => new Vector3(-bx, bz, -by);
        private static Vector3 S(float sx, float sy, float sz) => new Vector3(sx, sz, sy);

        private static void AddBox(GameObject root, string name, Vector3 center, Vector3 size)
        {
            var box = root.AddComponent<BoxCollider>();
            box.name = name;
            box.center = center;
            box.size = size;
        }

        // ============================================================
        // Validation
        // ============================================================

        private static void ValidatePrefab(GameObject prefab, List<string> problems)
        {
            var mechanism = prefab.GetComponent<VeilFactoryMechanism>();
            if (mechanism == null)
            {
                problems.Add("Нет VeilFactoryMechanism");
            }
            else
            {
                if (mechanism.RotorCount != 7)
                    problems.Add("Роторов должно быть 7, сейчас " + mechanism.RotorCount);

                var rotors = mechanism.Rotors;
                for (int i = 0; i < rotors.Count; i++)
                {
                    var unit = rotors[i];
                    if (unit.rotor == null) continue;
                    var renderer = unit.rotor.GetComponent<Renderer>();
                    Vector3 size = renderer != null ? renderer.localBounds.size : Vector3.zero;
                    string thin = "?";
                    if (size.x > 0f)
                    {
                        if (size.x <= size.y && size.x <= size.z) thin = "X";
                        else if (size.y <= size.x && size.y <= size.z) thin = "Y";
                        else thin = "Z";
                    }
                    Debug.Log($"[VeilFactory] Ротор {i}: {unit.rotor.name}, rpm={unit.rpm}, " +
                              $"local size={size}, тонкая ось={thin}");
                    if (size == Vector3.zero)
                        problems.Add(unit.rotor.name + ": нет Renderer для авто-оси");
                    if (!unit.rotor.name.StartsWith("VeilFactory_Mega_", StringComparison.Ordinal))
                        problems.Add(unit.rotor.name + ": неожиданное имя ротора");
                }
            }

            var audio = prefab.GetComponent<VeilFactoryAudio>();
            if (audio == null) problems.Add("Нет VeilFactoryAudio");
            else
            {
                if (!audio.HasAllClips) problems.Add("Не все звуковые клипы назначены");
                if (!audio.HasAllSources) problems.Add("Не все AudioSource назначены");
            }

            var smoke = prefab.GetComponentInChildren<VeilFactorySmokeLod>(true);
            if (smoke == null) problems.Add("Нет VeilFactorySmokeLod");
            else if (!smoke.HasSystems) problems.Add("SmokeLod без ParticleSystem");
            else Debug.Log("[VeilFactory] Дымовых систем: " + smoke.SystemCount);

            var boxColliders = prefab.GetComponents<BoxCollider>();
            if (boxColliders.Length < 50)
                problems.Add("Коллайдеров меньше 50, сейчас " + boxColliders.Length);

            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            foreach (var renderer in renderers)
            {
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null)
                        problems.Add(renderer.name + ": пустой материал");
                    else if (!material.name.StartsWith("M_VEIL_", StringComparison.Ordinal) &&
                             !material.name.StartsWith("M_PC_", StringComparison.Ordinal))
                        problems.Add(renderer.name + ": материал вне палитры " + material.name);
                }
            }

            var animators = prefab.GetComponentsInChildren<Animator>(true);
            if (animators.Length > 0)
                problems.Add("В префабе остались Animator-компоненты: " + animators.Length);

            var model = prefab.transform.Find("Model");
            if (model != null)
                Debug.Log($"[VeilFactory] Границы модели: {ComputeBounds(model.gameObject)}");
            Debug.Log($"[VeilFactory] Проверка: {renderers.Length} рендереров, " +
                      $"коллайдеров {boxColliders.Length}, дымовых систем " +
                      $"{(smoke != null ? smoke.SystemCount : 0)}.");
        }

        // ============================================================
        // Helpers
        // ============================================================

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

        private static void Report(List<string> problems, string success)
        {
            if (problems.Count == 0)
            {
                Debug.Log("[VeilFactory] " + success);
                return;
            }
            foreach (string problem in problems)
                Debug.LogError("[VeilFactory] " + problem);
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
