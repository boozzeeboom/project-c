// DockCranePrefabBuilder.cs (T-DOCKCRANE01)
// Меню:
//   ProjectC/Stations/Dock Crane/3. Import FBX & Build Prefab
//   ProjectC/Stations/Dock Crane/4. Validate Prefab
//   ProjectC/Stations/Dock Crane/5. Build All (Audio + Prefab)
//
// Импортирует DockCrane_SteamDiesel.fbx (1:1, без камер/света/анимации),
// создаёт процедурные варианты M_DOCK_*, собирает префаб с отдельными
// пивотами (рельсовая база, поворот, стрела, телескоп, тележка, трос, крюк),
// вешает механику, ближний пространственный звук и коллайдеры.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using ProjectC.World.DockCrane;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Stations
{
    public static class DockCranePrefabBuilder
    {
        private const string FbxPath = "Assets/_Project/Art/Models/Stations/DockCrane/DockCrane_SteamDiesel.fbx";
        private const string PrefabDir = "Assets/_Project/Prefabs/Stations/DockCrane";
        private const string PrefabPath = PrefabDir + "/DockCrane_SteamDiesel_01.prefab";
        private const string MaterialDir = "Assets/_Project/Materials/DockCrane";
        private const string AudioDir = "Assets/_Project/Resources/Audio/Machines/DockCrane";

        private const string BaseSteel = "Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat";
        private const string BaseSteelDark = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat";
        private const string BaseSafety = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Safety.mat";
        private const string BaseRust = "Assets/_Project/Materials/Iron/M_PC_IronRust.mat";
        private const string BaseBrass = "Assets/_Project/Materials/Bronze/M_PC_Bronze_Brass.mat";
        private const string BaseCopper = "Assets/_Project/Materials/Bronze/M_PC_Bronze.mat";
        private const string BasePlate = "Assets/_Project/Materials/Plate/M_PC_Plate.mat";
        private const string BaseGlass = "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Green.mat";
        private const string BaseLamp = "Assets/_Project/Materials/Lantern/M_PC_Lantern.mat";
        private const string BaseCanvas = "Assets/_Project/Materials/Fabric/M_PC_Fabric_Canvas.mat";
        private const string BaseWood = "Assets/_Project/Materials/Wood/M_PC_Wood_Ochre.mat";
        private const string BaseWoodDark = "Assets/_Project/Materials/Wood/M_PC_Wood_Dark.mat";

        private const string ClipDiesel = "DockCrane_Diesel_Loop";
        private const string ClipWinch = "DockCrane_Winch_Loop";
        private const string ClipHydraulic = "DockCrane_Hydraulic_Loop";
        private const string ClipSteam = "DockCrane_Steam_Loop";
        private const string ClipRail = "DockCrane_Rail_Loop";
        private const string ClipHorn = "DockCrane_Horn";
        private const string ClipBrake = "DockCrane_Brake_Clank";
        private const string ClipImpact = "DockCrane_Crate_Impact";
        private const string ClipChain = "DockCrane_Chain_Rattle";
        private const string ClipSteamRelease = "DockCrane_Steam_Release";
        private const string ClipBell = "DockCrane_Bell";

        private const float HookBlockHeight = 0.8f;
        private const float CrateHalfHeight = 0.75f;

        private sealed class AudioSources
        {
            public AudioSource diesel;
            public AudioSource winch;
            public AudioSource hydraulic;
            public AudioSource steam;
            public AudioSource rail;
            public AudioSource horn;
            public AudioSource brake;
            public AudioSource impact;
            public AudioSource chain;
            public AudioSource steamRelease;
            public AudioSource bell;
        }

        [MenuItem("ProjectC/Stations/Dock Crane/3. Import FBX & Build Prefab", false, 332)]
        public static void ImportAndBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[DockCrane] Остановите Play Mode перед сборкой префаба.");
                return;
            }

            EnsureFolder(PrefabDir);
            EnsureFolder(MaterialDir);
            EnsureFolder(AudioDir);

            var problems = new List<string>();
            CreateMaterials(problems);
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

        [MenuItem("ProjectC/Stations/Dock Crane/4. Validate Prefab", false, 333)]
        public static void ValidateExisting()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError("[DockCrane] Нет префаба: " + PrefabPath);
                return;
            }

            var problems = new List<string>();
            ValidatePrefab(prefab, problems);
            Report(problems, "Проверка пройдена.");
        }

        [MenuItem("ProjectC/Stations/Dock Crane/5. Build All (Audio + Prefab)", false, 334)]
        public static void BuildAll()
        {
            Debug.Log("[DockCraneAudio] " + DockCraneAudioBuilder.GenerateAll());
            ImportAndBuild();
        }

        // ============================================================
        // Materials
        // ============================================================

        private static void CreateMaterials(List<string> problems)
        {
            CreateCopy("M_DOCK_Steel_Iron", BaseSteel, problems,
                new Color(0.155f, 0.185f, 0.200f), 0.50f, 0.44f);
            CreateCopy("M_DOCK_Steel_Deep", BaseSteelDark, problems,
                new Color(0.065f, 0.075f, 0.085f), 0.38f, 0.34f);
            CreateCopy("M_DOCK_Steel_Rust", BaseRust, problems, null, 0.62f, 0.56f);
            CreateCopy("M_DOCK_Brass", BaseBrass, problems, null, 0f, 0.30f);
            CreateCopy("M_DOCK_Copper", BaseCopper, problems, null, 0f, 0.34f);
            CreateCopy("M_DOCK_Deck", BasePlate, problems, null, 0f, 0.56f);
            CreateCopy("M_DOCK_Safety", BaseSafety, problems, null, 0f, 0.52f);
            CreateCopy("M_DOCK_Glass", BaseGlass, problems, null, 0f, 0.08f);
            CreateCopy("M_DOCK_Light", BaseLamp, problems, null, 0f, 0.25f);
            CreateCopy("M_DOCK_Rope", BaseCanvas, problems, null, 0f, 0.90f);
            CreateCopy("M_DOCK_Crate", BaseWood, problems, null, 0f, 0.85f);
            CreateCopy("M_DOCK_Crate_Dark", BaseWoodDark, problems, null, 0f, 0.88f);
        }

        private static Material CreateCopy(string assetName, string basePath, List<string> problems,
            Color? steelColor, float rustAmount, float smoothness)
        {
            string path = MaterialDir + "/" + assetName + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                ApplyLook(existing, steelColor, rustAmount, smoothness);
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
            ApplyLook(material, steelColor, rustAmount, smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void ApplyLook(Material material, Color? steelColor, float rustAmount,
            float smoothness)
        {
            if (steelColor.HasValue)
            {
                if (material.HasProperty("_Steel_Color"))
                    material.SetColor("_Steel_Color", steelColor.Value);
                if (material.HasProperty("_BaseColor"))
                    material.SetColor("_BaseColor", steelColor.Value);
                if (material.HasProperty("_Color"))
                    material.SetColor("_Color", steelColor.Value);
            }
            if (rustAmount > 0f)
            {
                if (material.HasProperty("_Rust_Amount")) material.SetFloat("_Rust_Amount", rustAmount);
                if (material.HasProperty("_Rust_Threshold")) material.SetFloat("_Rust_Threshold", 0.64f);
                if (material.HasProperty("_Wear_Amount")) material.SetFloat("_Wear_Amount", 1.10f);
            }
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", smoothness);
        }

        private static Dictionary<string, Material> LoadMaterialMap(List<string> problems)
        {
            var map = new Dictionary<string, Material>(StringComparer.Ordinal);
            AddMaterial(map, "M_DOCK_Steel_Iron", MaterialDir + "/M_DOCK_Steel_Iron.mat", problems);
            AddMaterial(map, "M_DOCK_Steel_Deep", MaterialDir + "/M_DOCK_Steel_Deep.mat", problems);
            AddMaterial(map, "M_DOCK_Steel_Rust", MaterialDir + "/M_DOCK_Steel_Rust.mat", problems);
            AddMaterial(map, "M_DOCK_Brass", MaterialDir + "/M_DOCK_Brass.mat", problems);
            AddMaterial(map, "M_DOCK_Copper", MaterialDir + "/M_DOCK_Copper.mat", problems);
            AddMaterial(map, "M_DOCK_Deck", MaterialDir + "/M_DOCK_Deck.mat", problems);
            AddMaterial(map, "M_DOCK_Safety", MaterialDir + "/M_DOCK_Safety.mat", problems);
            AddMaterial(map, "M_DOCK_Glass", MaterialDir + "/M_DOCK_Glass.mat", problems);
            AddMaterial(map, "M_DOCK_Light", MaterialDir + "/M_DOCK_Light.mat", problems);
            AddMaterial(map, "M_DOCK_Rope", MaterialDir + "/M_DOCK_Rope.mat", problems);
            AddMaterial(map, "M_DOCK_Crate", MaterialDir + "/M_DOCK_Crate.mat", problems);
            AddMaterial(map, "M_DOCK_Crate_Dark", MaterialDir + "/M_DOCK_Crate_Dark.mat", problems);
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
                    if (map.TryGetValue(StripSuffix(current.name), out Material mappedStripped))
                    {
                        materials[i] = mappedStripped;
                        continue;
                    }
                    if (!current.name.StartsWith("M_PC_", StringComparison.Ordinal) &&
                        !current.name.StartsWith("M_DOCK_", StringComparison.Ordinal))
                        problems.Add(renderer.name + ": неизвестный материал " + current.name);
                }
                renderer.sharedMaterials = materials;
            }
        }

        private static string StripSuffix(string name)
        {
            int dot = name.IndexOf('.');
            return dot > 0 ? name.Substring(0, dot) : name;
        }

        // ============================================================
        // Audio import
        // ============================================================

        private static void ConfigureAudioImports(List<string> problems)
        {
            string[] names =
            {
                ClipDiesel, ClipWinch, ClipHydraulic, ClipSteam, ClipRail,
                ClipHorn, ClipBrake, ClipImpact, ClipChain, ClipSteamRelease, ClipBell,
            };
            foreach (string clipName in names)
            {
                string path = AudioDir + "/" + clipName + ".wav";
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
            var root = new GameObject("DockCrane_SteamDiesel_01");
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

                Transform carriageMesh = FindDeep(instance.transform, "DockCrane_Carriage");
                Transform slewMesh = FindDeep(instance.transform, "DockCrane_Slew");
                Transform boomMesh = FindDeep(instance.transform, "DockCrane_Boom");
                Transform telescopeMesh = FindDeep(instance.transform, "DockCrane_Telescope");
                Transform trolleyMesh = FindDeep(instance.transform, "DockCrane_Trolley");
                Transform cableMesh = FindDeep(instance.transform, "DockCrane_HoistLine");
                Transform hookMesh = FindDeep(instance.transform, "DockCrane_HookBlock");
                Transform dockTopMesh = FindDeep(instance.transform, "DockCrane_Crate_DockTop");
                Transform carryMesh = FindDeep(instance.transform, "DockCrane_Crate_Carry");

                Transform markerCarriage = FindDeep(instance.transform, "PIVOT_Carriage");
                Transform markerSlew = FindDeep(instance.transform, "PIVOT_Slew");
                Transform markerBoom = FindDeep(instance.transform, "PIVOT_Boom");
                Transform markerTelescope = FindDeep(instance.transform, "PIVOT_Telescope");
                Transform markerTrolley = FindDeep(instance.transform, "PIVOT_Trolley");
                Transform markerCable = FindDeep(instance.transform, "PIVOT_CableTop");
                Transform markerHook = FindDeep(instance.transform, "PIVOT_Hook");

                CheckAssigned(carriageMesh, "DockCrane_Carriage", problems);
                CheckAssigned(slewMesh, "DockCrane_Slew", problems);
                CheckAssigned(boomMesh, "DockCrane_Boom", problems);
                CheckAssigned(telescopeMesh, "DockCrane_Telescope", problems);
                CheckAssigned(trolleyMesh, "DockCrane_Trolley", problems);
                CheckAssigned(cableMesh, "DockCrane_HoistLine", problems);
                CheckAssigned(hookMesh, "DockCrane_HookBlock", problems);
                CheckAssigned(dockTopMesh, "DockCrane_Crate_DockTop", problems);
                CheckAssigned(carryMesh, "DockCrane_Crate_Carry", problems);
                CheckAssigned(markerCarriage, "PIVOT_Carriage", problems);
                CheckAssigned(markerSlew, "PIVOT_Slew", problems);
                CheckAssigned(markerBoom, "PIVOT_Boom", problems);
                CheckAssigned(markerTelescope, "PIVOT_Telescope", problems);
                CheckAssigned(markerTrolley, "PIVOT_Trolley", problems);
                CheckAssigned(markerCable, "PIVOT_CableTop", problems);
                CheckAssigned(markerHook, "PIVOT_Hook", problems);

                Transform carriageRoot = CreatePivot("CarriageRoot", markerCarriage.position, root.transform);
                Transform slewRoot = CreatePivot("SlewRoot", markerSlew.position, carriageRoot);
                Transform boomRoot = CreatePivot("BoomRoot", markerBoom.position, slewRoot);
                Transform telescopeRoot = CreatePivot("TelescopeRoot", markerTelescope.position, boomRoot);
                Transform trolleyRoot = CreatePivot("TrolleyRoot", markerTrolley.position, telescopeRoot);
                Transform cableRoot = CreatePivot("CableRoot", markerCable.position, trolleyRoot);
                Transform hookRoot = CreatePivot("HookRoot", markerHook.position, trolleyRoot);

                Reparent(carriageMesh, carriageRoot);
                Reparent(slewMesh, slewRoot);
                Reparent(boomMesh, boomRoot);
                Reparent(telescopeMesh, telescopeRoot);
                Reparent(trolleyMesh, trolleyRoot);
                Reparent(cableMesh, cableRoot);
                Reparent(hookMesh, hookRoot);

                if (carryMesh != null)
                {
                    Reparent(carryMesh, hookRoot);
                    carryMesh.localPosition = new Vector3(0f, -(HookBlockHeight + CrateHalfHeight), 0f);
                }

                foreach (Transform marker in new[]
                         {
                             markerCarriage, markerSlew, markerBoom, markerTelescope,
                             markerTrolley, markerCable, markerHook,
                         })
                {
                    if (marker != null)
                        UnityEngine.Object.DestroyImmediate(marker.gameObject);
                }

                var mechanism = root.AddComponent<DockCraneMechanism>();
                mechanism.Bind(carriageRoot, slewRoot, boomRoot, telescopeRoot, trolleyRoot,
                    cableRoot, hookRoot, dockTopMesh, carryMesh);

                var audioSources = BuildAudioSources(root.transform, problems);
                var audio = root.AddComponent<DockCraneAudio>();
                audio.Bind(LoadClip(ClipDiesel), LoadClip(ClipWinch), LoadClip(ClipHydraulic),
                    LoadClip(ClipSteam), LoadClip(ClipRail), LoadClip(ClipHorn),
                    LoadClip(ClipBrake), LoadClip(ClipImpact), LoadClip(ClipChain),
                    LoadClip(ClipSteamRelease), LoadClip(ClipBell),
                    audioSources.diesel, audioSources.winch, audioSources.hydraulic,
                    audioSources.steam, audioSources.rail, audioSources.horn,
                    audioSources.brake, audioSources.impact, audioSources.chain,
                    audioSources.steamRelease, audioSources.bell);

                AddBox(root, "Collider_Rails", new Vector3(0f, 0.30f, 0f),
                    new Vector3(32.0f, 0.60f, 8.3f));
                AddBox(carriageRoot.gameObject, "Collider_Carriage", new Vector3(0f, 0.95f, 0f),
                    new Vector3(9.9f, 2.0f, 7.5f));
                AddBox(slewRoot.gameObject, "Collider_Slew", new Vector3(0f, 1.65f, 0.55f),
                    new Vector3(3.3f, 3.7f, 4.5f));
                AddBox(slewRoot.gameObject, "Collider_Cab", new Vector3(2.15f, 2.10f, -1.35f),
                    new Vector3(2.5f, 2.7f, 2.7f));
                AddBox(slewRoot.gameObject, "Collider_Counterweight", new Vector3(0f, 1.45f, 3.35f),
                    new Vector3(3.5f, 2.4f, 1.9f));
                AddBox(boomRoot.gameObject, "Collider_BoomBase", new Vector3(0f, 0.55f, 0.15f),
                    new Vector3(1.9f, 2.2f, 1.5f));
                AddBox(root, "Collider_CrateStack", new Vector3(0f, 1.5f, -8.5f),
                    new Vector3(4.6f, 3.0f, 4.2f));

                StationLodBaker.BuildOnRoot(root.transform, "DockCrane_SteamDiesel_01", problems);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Bounds bounds = ComputeBounds(root);
                int rendererCount = root.GetComponentsInChildren<MeshRenderer>(true).Length;
                Debug.Log($"[DockCrane] Модель: {bounds.size} м, " +
                          $"рендереров {rendererCount}, " +
                          $"механика {(mechanism.HasBindings ? "OK" : "НЕТ")}, " +
                          $"звук {(audio.HasAllClips ? "OK" : "НЕТ")}.");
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

        private static Transform CreatePivot(string name, Vector3 worldPosition, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPosition;
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            return go.transform;
        }

        private static void Reparent(Transform child, Transform parent)
        {
            if (child == null || parent == null) return;
            child.SetParent(parent, true);
        }

        private static AudioSources BuildAudioSources(Transform root, List<string> problems)
        {
            return new AudioSources
            {
                diesel = CreateSource(root, "Loop_Diesel", new Vector3(-2.3f, 3.4f, 0f), true, 5f, 62f),
                winch = CreateSource(root, "Loop_Winch", new Vector3(0f, 7.4f, 0f), true, 4f, 44f),
                hydraulic = CreateSource(root, "Loop_Hydraulic", new Vector3(2.7f, 3.4f, 1.7f), true, 3f, 38f),
                steam = CreateSource(root, "Loop_Steam", new Vector3(-3.4f, 5.3f, 0.9f), true, 4f, 48f),
                rail = CreateSource(root, "Loop_Rail", new Vector3(0f, 1.1f, 0f), true, 4f, 54f),
                horn = CreateSource(root, "OneShot_Horn", new Vector3(0f, 6.8f, 0.3f), false, 6f, 110f),
                brake = CreateSource(root, "OneShot_Brake", new Vector3(-3f, 1.4f, 3f), false, 3f, 42f),
                impact = CreateSource(root, "OneShot_Crate", new Vector3(0f, 2f, -4f), false, 3f, 46f),
                chain = CreateSource(root, "OneShot_Chain", new Vector3(0f, 7f, 0f), false, 3f, 40f),
                steamRelease = CreateSource(root, "OneShot_Steam", new Vector3(-3.4f, 5.2f, 0.9f), false, 4f, 56f),
                bell = CreateSource(root, "OneShot_Bell", new Vector3(0f, 6.2f, 0.6f), false, 5f, 72f),
            };
        }

        private static AudioSource CreateSource(Transform root, string sourceName, Vector3 localPosition,
            bool loop, float minDistance, float maxDistance)
        {
            var go = new GameObject(sourceName);
            go.transform.SetParent(root, false);
            go.transform.localPosition = localPosition;
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = Mathf.Max(1f, minDistance);
            source.maxDistance = Mathf.Max(source.minDistance + 1f, maxDistance);
            return source;
        }

        private static AudioClip LoadClip(string name)
        {
            return AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + "/" + name + ".wav");
        }

        private static void AddBox(GameObject owner, string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(owner.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            var box = go.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            if (parent == null) return null;
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform found = FindDeep(parent.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        private static void CheckAssigned(Transform t, string name, List<string> problems)
        {
            if (t == null) problems.Add("Не найден узел: " + name);
        }

        private static Bounds ComputeBounds(GameObject instance)
        {
            var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers.Length == 0)
                return new Bounds(instance.transform.position, Vector3.zero);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        // ============================================================
        // Validate
        // ============================================================

        private static void ValidatePrefab(GameObject prefab, List<string> problems)
        {
            if (prefab == null)
            {
                problems.Add("Префаб не загружен.");
                return;
            }

            var instance = prefab.transform;
            var mechanism = prefab.GetComponent<DockCraneMechanism>();
            var audio = prefab.GetComponent<DockCraneAudio>();
            if (mechanism == null) problems.Add("Нет DockCraneMechanism на корне.");
            else if (!mechanism.HasBindings) problems.Add("Механика не связана с узлами.");
            if (audio == null) problems.Add("Нет DockCraneAudio на корне.");
            else
            {
                if (!audio.HasAllClips) problems.Add("Не все 11 клипов назначены.");
                if (!audio.HasAllSources) problems.Add("Не все 11 AudioSource созданы.");
            }

            string[] pivots =
            {
                "CarriageRoot", "SlewRoot", "BoomRoot", "TelescopeRoot",
                "TrolleyRoot", "CableRoot", "HookRoot",
            };
            foreach (string pivot in pivots)
            {
                if (FindDeep(instance, pivot) == null)
                    problems.Add("Нет пивота: " + pivot);
            }

            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers.Length < 8)
                problems.Add("Мало рендереров: " + renderers.Length + " (ожидалось 10).");

            int emptyMaterials = 0;
            foreach (var renderer in renderers)
            {
                foreach (var material in renderer.sharedMaterials)
                    if (material == null) emptyMaterials++;
            }
            if (emptyMaterials > 0)
                problems.Add("Пустых слотов материалов: " + emptyMaterials);
        }

        private static void Report(List<string> problems, string success)
        {
            if (problems.Count == 0)
            {
                Debug.Log("[DockCrane] " + success);
                return;
            }
            Debug.LogError("[DockCrane] Проблемы (" + problems.Count + "):\n - " +
                           string.Join("\n - ", problems));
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
