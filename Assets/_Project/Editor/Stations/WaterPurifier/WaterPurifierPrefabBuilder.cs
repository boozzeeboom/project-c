// WaterPurifierPrefabBuilder.cs (T-WTRP01)
// Меню:
//   ProjectC/Stations/Water Purifier/3. Import FBX & Build Prefab
//   ProjectC/Stations/Water Purifier/4. Validate Prefab
//   ProjectC/Stations/Water Purifier/5. Build All (Audio + Prefab)
//
// Импортирует WaterPurifier_Mega.fbx (1:1, без камер/света/анимации),
// создаёт процедурные варианты M_WTRP_Steel_*, собирает префаб с отдельными
// роторами и заслонками, вешает механику и ближний пространственный звук.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.World.WaterPurifier;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;

namespace ProjectC.EditorTools.Stations
{
    public static class WaterPurifierPrefabBuilder
    {
        private const string FbxPath = "Assets/_Project/Art/Models/Stations/WaterPurifier/WaterPurifier_Mega.fbx";
        private const string PrefabDir = "Assets/_Project/Prefabs/Stations/WaterPurifier";
        private const string PrefabPath = PrefabDir + "/Purifier_WaterMega_01.prefab";
        private const string MaterialDir = "Assets/_Project/Materials/WaterPurifier";
        private const string MixerPath = "Assets/_Project/Resources/Audio/ProjectMixer.mixer";
        private const string WaterMaterialPath = MaterialDir + "/M_WTRP_WaterRibbon.mat";
        private const string WaterShaderName = "ProjectC/WaterRibbon";
        private const string RibbonMeshDir = "Assets/_Project/Generated/WaterPurifier";

        private const string BaseSteel = "Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat";
        private const string BaseSteelDark = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat";
        private const string BaseSafety = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Safety.mat";
        private const string BaseConcrete = "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat";
        private const string BaseRust = "Assets/_Project/Materials/Iron/M_PC_IronRust.mat";
        private const string BaseBrass = "Assets/_Project/Materials/Bronze/M_PC_Bronze_Brass.mat";
        private const string BasePlate = "Assets/_Project/Materials/Plate/M_PC_Plate.mat";
        private const string BaseCanvas = "Assets/_Project/Materials/Fabric/M_PC_Fabric_Canvas.mat";
        private const string BaseGlass = "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Green.mat";
        private const string BaseWet = "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Dark.mat";
        private const string BaseLamp = "Assets/_Project/Materials/Lantern/M_PC_Lantern_Cool.mat";

        private const string ClipWater = "WaterPurifier_Water_Loop";
        private const string ClipFilter = "WaterPurifier_Filter_Loop";
        private const string ClipTurbine = "WaterPurifier_Turbine_Loop";
        private const string ClipSteam = "WaterPurifier_Steam_Loop";
        private const string ClipValveA = "WaterPurifier_Valve_Clank_01";
        private const string ClipValveB = "WaterPurifier_Valve_Clank_02";
        private const string ClipSteamRelease = "WaterPurifier_Steam_Release";
        private const string ClipDamper = "WaterPurifier_Damper_Slap";

        [MenuItem("ProjectC/Stations/Water Purifier/3. Import FBX & Build Prefab", false, 320)]
        public static void ImportAndBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[WaterPurifier] Остановите Play Mode перед сборкой префаба.");
                return;
            }

            EnsureFolder(PrefabDir);
            EnsureFolder(MaterialDir);
            EnsureFolder("Assets/_Project/Resources/Audio/Machines/WaterPurifier");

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

        [MenuItem("ProjectC/Stations/Water Purifier/4. Validate Prefab", false, 321)]
        public static void ValidateExisting()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError("[WaterPurifier] Нет префаба: " + PrefabPath);
                return;
            }

            var problems = new List<string>();
            ValidatePrefab(prefab, problems);
            Report(problems, "Проверка пройдена.");
        }

        [MenuItem("ProjectC/Stations/Water Purifier/5. Build All (Audio + Prefab)", false, 322)]
        public static void BuildAll()
        {
            Debug.Log("[WaterPurifierAudio] " + WaterPurifierAudioBuilder.GenerateAll());
            ImportAndBuild();
        }

        // ============================================================
        // Materials
        // ============================================================

        private static void CreateMaterialVariants(List<string> problems)
        {
            CreateVariant("M_WTRP_Steel_Teal", BaseSteel,
                new Color(0.20f, 0.35f, 0.36f), 0.58f, 0.46f, problems);
            CreateVariant("M_WTRP_Steel_Deep", BaseSteelDark,
                new Color(0.10f, 0.16f, 0.18f), 0.38f, 0.52f, problems);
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
            if (material.HasProperty("_Rust_Threshold")) material.SetFloat("_Rust_Threshold", 0.66f);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Wear_Amount")) material.SetFloat("_Wear_Amount", 1.15f);
        }

        private static Dictionary<string, Material> LoadMaterialMap(List<string> problems)
        {
            var map = new Dictionary<string, Material>(StringComparer.Ordinal);
            AddMaterial(map, "M_WTRP_Steel_Teal", MaterialDir + "/M_WTRP_Steel_Teal.mat", problems);
            AddMaterial(map, "M_WTRP_Steel_Deep", MaterialDir + "/M_WTRP_Steel_Deep.mat", problems);
            AddMaterial(map, "M_WTRP_Concrete", BaseConcrete, problems);
            AddMaterial(map, "M_WTRP_Pipe_Rust", BaseRust, problems);
            AddMaterial(map, "M_WTRP_Brass", BaseBrass, problems);
            AddMaterial(map, "M_WTRP_Deck", BasePlate, problems);
            AddMaterial(map, "M_WTRP_Safety", BaseSafety, problems);
            AddMaterial(map, "M_WTRP_Glass", BaseGlass, problems);
            AddMaterial(map, "M_WTRP_Light", BaseLamp, problems);
            AddMaterial(map, "M_WTRP_Filter", BaseCanvas, problems);
            AddMaterial(map, "M_WTRP_Wet", BaseWet, problems);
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
                        !current.name.StartsWith("M_WTRP_", StringComparison.Ordinal))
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
                ClipWater, ClipFilter, ClipTurbine, ClipSteam,
                ClipValveA, ClipValveB, ClipSteamRelease, ClipDamper,
            };
            foreach (string clipName in names)
            {
                string path = "Assets/_Project/Resources/Audio/Machines/WaterPurifier/" + clipName + ".wav";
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
                settings.quality = isLoop ? 0.72f : 1f;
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
            var root = new GameObject("Purifier_WaterMega_01");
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

                Transform rotorMain = FindDeep(instance.transform, "WaterPurifier_Mega_Rotor_Main");
                Transform rotorAuxL = FindDeep(instance.transform, "WaterPurifier_Mega_Rotor_Aux_L");
                Transform rotorAuxR = FindDeep(instance.transform, "WaterPurifier_Mega_Rotor_Aux_R");
                Transform damperFL = FindDeep(instance.transform, "WaterPurifier_Mega_Damper_Front_L");
                Transform damperFR = FindDeep(instance.transform, "WaterPurifier_Mega_Damper_Front_R");
                Transform damperSLF = FindDeep(instance.transform, "WaterPurifier_Mega_Damper_Side_L_Front");
                Transform damperSLB = FindDeep(instance.transform, "WaterPurifier_Mega_Damper_Side_L_Back");

                CheckAssigned(rotorMain, "WaterPurifier_Mega_Rotor_Main", problems);
                CheckAssigned(rotorAuxL, "WaterPurifier_Mega_Rotor_Aux_L", problems);
                CheckAssigned(rotorAuxR, "WaterPurifier_Mega_Rotor_Aux_R", problems);
                CheckAssigned(damperFL, "WaterPurifier_Mega_Damper_Front_L", problems);
                CheckAssigned(damperFR, "WaterPurifier_Mega_Damper_Front_R", problems);
                CheckAssigned(damperSLF, "WaterPurifier_Mega_Damper_Side_L_Front", problems);
                CheckAssigned(damperSLB, "WaterPurifier_Mega_Damper_Side_L_Back", problems);

                var rotors = new List<WaterPurifierMechanism.RotorUnit>
                {
                    new WaterPurifierMechanism.RotorUnit
                    {
                        rotor = rotorMain, axis = WaterPurifierMechanism.SpinAxis.Z,
                        rpm = 42f, spinUpSeconds = 14f, phase = 0f
                    },
                    new WaterPurifierMechanism.RotorUnit
                    {
                        rotor = rotorAuxL, axis = WaterPurifierMechanism.SpinAxis.Z,
                        rpm = 330f, spinUpSeconds = 8f, phase = 0.31f
                    },
                    new WaterPurifierMechanism.RotorUnit
                    {
                        rotor = rotorAuxR, axis = WaterPurifierMechanism.SpinAxis.Z,
                        rpm = -285f, spinUpSeconds = 9f, phase = 0.67f
                    },
                };

                Bounds modelBounds = ComputeBounds(instance);
                var dampers = new List<WaterPurifierMechanism.DamperUnit>
                {
                    BuildDamper(damperFL, WaterPurifierMechanism.SpinAxis.X, modelBounds, 28f, 0.82f),
                    BuildDamper(damperFR, WaterPurifierMechanism.SpinAxis.X, modelBounds, 33f, 0.86f),
                    BuildDamper(damperSLF, WaterPurifierMechanism.SpinAxis.Y, modelBounds, 31f, 0.44f),
                    BuildDamper(damperSLB, WaterPurifierMechanism.SpinAxis.Y, modelBounds, 37f, 0.58f),
                };

                var mechanism = root.AddComponent<WaterPurifierMechanism>();
                mechanism.Bind(rotors, dampers);

                var audioSources = BuildAudio(root.transform, problems);
                var audio = root.AddComponent<WaterPurifierAudio>();
                audio.Bind(LoadClip(ClipWater), LoadClip(ClipFilter), LoadClip(ClipTurbine),
                    LoadClip(ClipSteam),
                    new[] { LoadClip(ClipValveA), LoadClip(ClipValveB) },
                    LoadClip(ClipSteamRelease), LoadClip(ClipDamper),
                    audioSources.water, audioSources.filter, audioSources.turbine,
                    audioSources.steam, audioSources.valve, audioSources.steamRelease,
                    audioSources.damper);

                AddBox(root, "Collider_Base", new Vector3(0f, 0.26f, 0f), new Vector3(21.0f, 0.52f, 17.0f));
                AddBox(root, "Collider_PipeGallery", new Vector3(7.2f, 2.6f, 0f), new Vector3(4.6f, 4.2f, 12.8f));
                AddBox(root, "Collider_FilterWing", new Vector3(-7.2f, 2.6f, 0f), new Vector3(4.6f, 4.2f, 12.8f));
                AddBox(root, "Collider_Hall", new Vector3(0f, 7.3f, 5.7f), new Vector3(9.8f, 5.6f, 5.2f));
                AddBox(root, "Collider_Tower", new Vector3(0f, 10.8f, -1.5f), new Vector3(8.4f, 14.4f, 8.4f));
                AddBox(root, "Collider_TowerTop", new Vector3(0f, 18.4f, -1.5f), new Vector3(5.2f, 4.4f, 5.2f));
                AddBox(root, "Collider_BackBlock", new Vector3(0f, 3.05f, -7.2f), new Vector3(9.6f, 4.9f, 2.0f));
                AddBox(root, "Collider_AuxTower", new Vector3(7.2f, 8.3f, -2.6f), new Vector3(4.2f, 7.2f, 4.2f));
                AddBox(root, "Collider_Catwalk", new Vector3(0f, 4.63f, 8.72f), new Vector3(10.4f, 0.18f, 1.25f));

                BuildWaterRibbons(root, instance, problems);

                StationLodBaker.BuildOnRoot(root.transform, "Purifier_WaterMega_01", problems);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log($"[WaterPurifier] Модель: {modelBounds.size} м, " +
                          $"рендереров {instance.GetComponentsInChildren<MeshRenderer>(true).Length}.");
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

        private static WaterPurifierMechanism.DamperUnit BuildDamper(
            Transform damper, WaterPurifierMechanism.SpinAxis axis, Bounds bounds,
            float cycleSeconds, float phase)
        {
            float angle = 65f;
            if (damper != null)
            {
                var renderer = damper.GetComponent<Renderer>();
                if (renderer != null)
                {
                    Vector3 outward = damper.position - bounds.center;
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

            return new WaterPurifierMechanism.DamperUnit
            {
                damper = damper,
                hingeAxis = axis,
                openAngle = angle,
                closedAngle = 0f,
                cycleSeconds = cycleSeconds,
                phase = phase
            };
        }

        // ============================================================
        // Visual-only water ribbons
        // ============================================================

        private static void BuildWaterRibbons(GameObject root, GameObject model, List<string> problems)
        {
            var material = CreateWaterMaterial(problems);
            if (material == null) return;

            Transform outlet05 = FindDeep(model.transform, "FX_Outlet_Dirty_05");
            Transform outlet06 = FindDeep(model.transform, "FX_Outlet_Dirty_06");
            if (outlet05 == null || outlet06 == null)
            {
                problems.Add("Нет маркеров FX_Outlet_Dirty_05/06 для водяных лент");
                return;
            }

            EnsureFolder(RibbonMeshDir);
            var waterRoot = new GameObject("WaterRibbons");
            waterRoot.transform.SetParent(root.transform, false);

            AddRibbon(waterRoot.transform, root.transform, outlet05, "WaterRibbon_05",
                1f, 0.28f, 0.44f, material);
            AddRibbon(waterRoot.transform, root.transform, outlet06, "WaterRibbon_06",
                -1f, 0.28f, 0.44f, material);
        }

        private static void AddRibbon(Transform parent, Transform root, Transform outlet,
            string name, float outwardSign, float widthTop, float widthBottom, Material material)
        {
            Vector3 top = root.InverseTransformPoint(outlet.position);
            Vector3 bottom = new Vector3(top.x + outwardSign * 0.10f, 0.64f, top.z);
            Mesh mesh = CreateRibbonMesh(name, top, bottom, outwardSign, widthTop, widthBottom);

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private static Mesh CreateRibbonMesh(string name, Vector3 top, Vector3 bottom,
            float outwardSign, float widthTop, float widthBottom)
        {
            const int segments = 8;
            var vertices = new Vector3[(segments + 1) * 2];
            var uvs = new Vector2[(segments + 1) * 2];
            var triangles = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 point = Vector3.Lerp(top, bottom, t);
                point.x += outwardSign * Mathf.Sin(t * Mathf.PI) * 0.08f;
                float halfWidth = Mathf.Lerp(widthTop, widthBottom, t) * 0.5f;
                int v = i * 2;
                vertices[v] = point - Vector3.right * halfWidth;
                vertices[v + 1] = point + Vector3.right * halfWidth;
                uvs[v] = new Vector2(0f, t);
                uvs[v + 1] = new Vector2(1f, t);
            }

            for (int i = 0; i < segments; i++)
            {
                int v = i * 2;
                int n = (i + 1) * 2;
                int k = i * 6;
                triangles[k] = v;
                triangles[k + 1] = n;
                triangles[k + 2] = v + 1;
                triangles[k + 3] = v + 1;
                triangles[k + 4] = n;
                triangles[k + 5] = n + 1;
            }

            string path = RibbonMeshDir + "/" + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh { name = name };
                AssetDatabase.CreateAsset(mesh, path);
            }
            else
            {
                mesh.Clear();
                mesh.name = name;
            }
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static Material CreateWaterMaterial(List<string> problems)
        {
            var shader = Shader.Find(WaterShaderName);
            if (shader == null)
            {
                problems.Add("Не найден шейдер " + WaterShaderName + " (Assets/_Project/Shaders/WaterRibbon.shader)");
                return null;
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(WaterMaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, WaterMaterialPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

            material.SetColor("_Color", new Color(0.42f, 0.68f, 0.66f, 1f));
            material.SetColor("_FoamColor", new Color(0.86f, 0.96f, 0.94f, 1f));
            material.SetFloat("_Alpha", 0.72f);
            material.SetFloat("_FlowSpeed", 2.4f);
            material.SetFloat("_StreakScale", 9f);
            material.SetFloat("_EdgeSoftness", 0.18f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Vector3 Axis(WaterPurifierMechanism.SpinAxis axis)
        {
            switch (axis)
            {
                case WaterPurifierMechanism.SpinAxis.X: return Vector3.right;
                case WaterPurifierMechanism.SpinAxis.Y: return Vector3.up;
                default: return Vector3.forward;
            }
        }

        private static (AudioSource water, AudioSource filter, AudioSource turbine,
            AudioSource steam, AudioSource valve, AudioSource steamRelease, AudioSource damper)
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

            var sources = (
                water: CreateSource(audioRoot.transform, "Loop_Water", new Vector3(-9.0f, 1.2f, 0f), true, 5f, 44f, sfx),
                filter: CreateSource(audioRoot.transform, "Loop_Filters", new Vector3(-7.2f, 3.2f, 0f), true, 4f, 38f, sfx),
                turbine: CreateSource(audioRoot.transform, "Loop_Turbines", new Vector3(0f, 19.2f, -1.5f), true, 8f, 70f, sfx),
                steam: CreateSource(audioRoot.transform, "Loop_Steam", new Vector3(0f, 16.4f, -1.5f), true, 5f, 55f, sfx),
                valve: CreateSource(audioRoot.transform, "OneShot_Valve", new Vector3(-8.8f, 2.0f, 0f), false, 2f, 32f, sfx),
                steamRelease: CreateSource(audioRoot.transform, "OneShot_Steam", new Vector3(7.2f, 11.2f, -2.6f), false, 4f, 48f, sfx),
                damper: CreateSource(audioRoot.transform, "OneShot_Damper", new Vector3(0f, 7.8f, 8.3f), false, 3f, 36f, sfx));

            sources.water.clip = LoadClip(ClipWater);
            sources.filter.clip = LoadClip(ClipFilter);
            sources.turbine.clip = LoadClip(ClipTurbine);
            sources.steam.clip = LoadClip(ClipSteam);
            sources.valve.clip = LoadClip(ClipValveA);
            sources.steamRelease.clip = LoadClip(ClipSteamRelease);
            sources.damper.clip = LoadClip(ClipDamper);
            return sources;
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
            return Resources.Load<AudioClip>(WaterPurifierAudio.ClipsResourceFolder + clipName);
        }

        // ============================================================
        // Validation
        // ============================================================

        private static void ValidatePrefab(GameObject prefab, List<string> problems)
        {
            var mechanism = prefab.GetComponent<WaterPurifierMechanism>();
            if (mechanism == null)
            {
                problems.Add("Нет WaterPurifierMechanism");
            }
            else
            {
                if (mechanism.RotorCount != 3)
                    problems.Add("Роторов должно быть 3, сейчас " + mechanism.RotorCount);
                if (mechanism.DamperCount != 4)
                    problems.Add("Заслонок должно быть 4, сейчас " + mechanism.DamperCount);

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
                    Debug.Log($"[WaterPurifier] Ротор {i}: {unit.rotor.name}, rpm={unit.rpm}, " +
                              $"local size={size}, тонкая ось={thin}");
                    if (size == Vector3.zero)
                        problems.Add(unit.rotor.name + ": нет Renderer для авто-оси");
                }

                var dampers = mechanism.Dampers;
                for (int i = 0; i < dampers.Count; i++)
                {
                    var unit = dampers[i];
                    if (unit.damper == null) continue;
                    var renderer = unit.damper.GetComponent<Renderer>();
                    Vector3 center = renderer != null ? renderer.localBounds.center : Vector3.zero;
                    Vector3 size = renderer != null ? renderer.localBounds.size : Vector3.zero;
                    Debug.Log($"[WaterPurifier] Заслонка {i}: {unit.damper.name}, axis={unit.hingeAxis}, " +
                              $"openAngle={unit.openAngle:F0}, центр меша={center}, size={size}");
                    float ratio = Mathf.Max(
                        Mathf.Abs(center.x) / Mathf.Max(0.000001f, size.x),
                        Mathf.Max(Mathf.Abs(center.y) / Mathf.Max(0.000001f, size.y),
                                  Mathf.Abs(center.z) / Mathf.Max(0.000001f, size.z)));
                    if (ratio < 0.20f)
                        problems.Add(unit.damper.name + ": пивот в центре меша, не на шарнире");
                }
            }

            var audio = prefab.GetComponent<WaterPurifierAudio>();
            if (audio == null)
            {
                problems.Add("Нет WaterPurifierAudio");
            }
            else
            {
                if (!audio.HasAllClips) problems.Add("Не все звуковые клипы назначены");
                if (!audio.HasAllSources) problems.Add("Не все AudioSource назначены");
            }

            var boxColliders = prefab.GetComponents<BoxCollider>();
            if (boxColliders.Length < 8)
                problems.Add("Коллайдеров меньше 8, сейчас " + boxColliders.Length);

            Transform waterRoot = prefab.transform.Find("WaterRibbons");
            if (waterRoot == null)
            {
                problems.Add("Нет WaterRibbons");
            }
            else
            {
                var ribbons = waterRoot.GetComponentsInChildren<MeshRenderer>(true);
                if (ribbons.Length != 2)
                    problems.Add("Водяных лент должно быть 2, сейчас " + ribbons.Length);
                foreach (var ribbon in ribbons)
                {
                    var ribbonFilter = ribbon.GetComponent<MeshFilter>();
                    if (ribbonFilter == null || ribbonFilter.sharedMesh == null)
                        problems.Add(ribbon.name + ": нет меша ленты");
                    if (ribbon.sharedMaterial == null || ribbon.sharedMaterial.shader == null ||
                        ribbon.sharedMaterial.shader.name != WaterShaderName)
                        problems.Add(ribbon.name + ": материал не WaterRibbon");
                    Debug.Log($"[WaterPurifier] Вода {ribbon.name}: bounds={ribbon.bounds.size}, " +
                              $"material={(ribbon.sharedMaterial != null ? ribbon.sharedMaterial.name : "NULL")}");
                }
            }

            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            int tris = 0;
            foreach (var renderer in renderers)
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null)
                    tris += filter.sharedMesh.triangles.Length / 3;
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null)
                        problems.Add(renderer.name + ": пустой материал");
                    else if (!material.name.StartsWith("M_WTRP_", StringComparison.Ordinal) &&
                             !material.name.StartsWith("M_PC_", StringComparison.Ordinal))
                        problems.Add(renderer.name + ": материал вне палитры " + material.name);
                }
            }

            var model = prefab.transform.Find("Model");
            if (model != null)
                Debug.Log($"[WaterPurifier] Границы модели: {ComputeBounds(model.gameObject)}");
            Debug.Log($"[WaterPurifier] Проверка: {renderers.Length} рендереров, ~{tris} трис, " +
                      $"коллайдеров {boxColliders.Length}.");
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

        private static void Report(List<string> problems, string success)
        {
            if (problems.Count == 0)
            {
                Debug.Log("[WaterPurifier] " + success);
                return;
            }
            foreach (string problem in problems)
                Debug.LogError("[WaterPurifier] " + problem);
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
