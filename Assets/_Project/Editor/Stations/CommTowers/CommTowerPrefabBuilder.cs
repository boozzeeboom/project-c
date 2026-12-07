// CommTowerPrefabBuilder.cs (T-COMMT10)
// Меню: ProjectC/Stations/Comm Towers/...
//  0. Build All (Audio + Prefabs + Resources)
//  1. Import FBX & Build Prefabs
//  2. Build Procedural SFX (в CommTowerAudioBuilder)
//  3. Sync Resources
//  4. Validate Prefabs
//  5. Preview Spawn Sites / 5b. Clear Site Preview
//
// Импортирует 10 FBX, создаёт процедурные варианты M_COMMT_*, собирает префабы
// с LODGroup (LOD0/LOD1/LOD2/cull), отдельными вращающимися узлами, ближним
// звуком, лампами и простой статической коллизией.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.World.CommTowers;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace ProjectC.EditorTools.Stations.CommTowers
{
    public static class CommTowerPrefabBuilder
    {
        public const int TowerCount = 10;
        private const string ModelDir = "Assets/_Project/Art/Models/Stations/CommTowers/FBX";
        private const string PrefabDir = "Assets/_Project/Prefabs/Stations/CommTowers";
        private const string MaterialDir = "Assets/_Project/Materials/CommTowers";
        private const string ResourcesDir = "Assets/_Project/Resources/World/CommTowers";
        private const string ConfigPath = ResourcesDir + "/CommTowerWorldConfig.asset";
        private const string MixerPath = "Assets/_Project/Resources/Audio/ProjectMixer.mixer";

        private const string BaseSteel = "Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat";
        private const string BaseSteelDark = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat";
        private const string BaseSafety = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Safety.mat";
        private const string BaseConcrete = "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat";
        private const string BaseRust = "Assets/_Project/Materials/Iron/M_PC_IronRust.mat";
        private const string BaseBrass = "Assets/_Project/Materials/Bronze/M_PC_Bronze_Brass.mat";
        private const string BaseCopper = "Assets/_Project/Materials/Bronze/M_PC_Bronze.mat";
        private const string BaseBronzeDark = "Assets/_Project/Materials/Bronze/M_PC_Bronze_Dark.mat";
        private const string BaseGlass = "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Green.mat";
        private const string BaseGlassAmber = "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Amber.mat";
        private const string BaseLampRed = "Assets/_Project/Materials/Lantern/M_PC_Lantern_Red.mat";
        private const string BaseLampAmber = "Assets/_Project/Materials/Lantern/M_PC_Lantern.mat";
        private const string BaseLampGreen = "Assets/_Project/Materials/Lantern/M_PC_Lantern_Green.mat";
        private const string BaseLampCyan = "Assets/_Project/Materials/Lantern/M_PC_Lantern_Cool.mat";
        private const string BaseRubber = "Assets/_Project/Materials/Plastic/M_PC_Plastic_Rubber.mat";
        private const string BaseCanvas = "Assets/_Project/Materials/Fabric/M_PC_Fabric_Canvas.mat";

        public static string Name(int index) => "CTW_CommTower_" + index.ToString("00");
        public static string ModelPath(int index) => ModelDir + "/" + Name(index) + ".fbx";
        public static string PrefabPath(int index) => PrefabDir + "/" + Name(index) + ".prefab";
        public static string ResourceName(int index) => Name(index);

        [MenuItem("ProjectC/Stations/Comm Towers/0. Build All (Audio + Prefabs + Resources)", false, 349)]
        public static void BuildAll()
        {
            Debug.Log("[CommTowerAudio] " + CommTowerAudioBuilder.ExecuteBuildAll());
            ImportAndBuild();
        }

        [MenuItem("ProjectC/Stations/Comm Towers/1. Import FBX & Build Prefabs", false, 350)]
        public static void ImportAndBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[CommTowers] Остановите Play Mode перед сборкой префабов.");
                return;
            }

            EnsureFolder(PrefabDir);
            EnsureFolder(MaterialDir);
            EnsureFolder(ResourcesDir);

            var problems = new List<string>();
            CreateMaterialVariants(problems);
            var materials = LoadMaterialMap(problems);

            for (int i = 1; i <= TowerCount; i++)
            {
                string path = ModelPath(i);
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
                {
                    problems.Add("Нет FBX: " + path);
                    continue;
                }

                ConfigureModelImporter(path, problems);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
            AssetDatabase.Refresh();

            for (int i = 1; i <= TowerCount; i++)
            {
                if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath(i)) == null) continue;
                BuildPrefab(i, materials, problems);
            }

            SyncResources(problems);
            ValidateAll(problems);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Report(problems, "Собраны префабы башен связи: " + PrefabDir);
        }

        [MenuItem("ProjectC/Stations/Comm Towers/1b. Rebuild Material Variants", false, 351)]
        public static void RebuildMaterials()
        {
            var problems = new List<string>();
            CreateMaterialVariants(problems);
            AssetDatabase.SaveAssets();
            foreach (string problem in problems) Debug.LogWarning("[CommTowers] " + problem);
            Debug.Log("[CommTowers] Варианты материалов обновлены.");
        }

        [MenuItem("ProjectC/Stations/Comm Towers/3. Sync Resources", false, 354)]
        public static void SyncResourcesMenu()
        {
            var problems = new List<string>();
            SyncResources(problems);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Report(problems, "Префабы и конфиг синхронизированы в Resources.");
        }

        [MenuItem("ProjectC/Stations/Comm Towers/4. Validate Prefabs", false, 355)]
        public static void ValidateMenu()
        {
            var problems = new List<string>();
            ValidateAll(problems);
            Report(problems, "Проверка префабов пройдена.");
        }

        // ============================================================
        // Materials
        // ============================================================

        private static void CreateMaterialVariants(List<string> problems)
        {
            CreateSteelVariant("M_COMMT_Steel_Oxide",
                new Color(0.20f, 0.29f, 0.26f), 0.70f, 0.40f, problems);
            CreateSteelVariant("M_COMMT_Steel_Painted",
                new Color(0.19f, 0.27f, 0.35f), 0.46f, 0.56f, problems);
        }

        private static void CreateSteelVariant(string assetName, Color color, float rust,
                                               float smoothness, List<string> problems)
        {
            string path = MaterialDir + "/" + assetName + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                ApplySteelLook(existing, color, rust, smoothness);
                EditorUtility.SetDirty(existing);
                return;
            }

            var baseMaterial = AssetDatabase.LoadAssetAtPath<Material>(BaseSteel);
            if (baseMaterial == null)
            {
                problems.Add("Не найден базовый материал: " + BaseSteel);
                return;
            }

            var material = new Material(baseMaterial) { name = assetName };
            ApplySteelLook(material, color, rust, smoothness);
            AssetDatabase.CreateAsset(material, path);
        }

        private static void ApplySteelLook(Material material, Color color, float rust,
                                           float smoothness)
        {
            if (material.HasProperty("_Steel_Color")) material.SetColor("_Steel_Color", color);
            if (material.HasProperty("_Rust_Amount")) material.SetFloat("_Rust_Amount", rust);
            if (material.HasProperty("_Rust_Threshold")) material.SetFloat("_Rust_Threshold", 0.64f);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Wear_Amount")) material.SetFloat("_Wear_Amount", 1.18f);
        }

        private static Dictionary<string, Material> LoadMaterialMap(List<string> problems)
        {
            var map = new Dictionary<string, Material>(StringComparer.Ordinal);
            AddMaterial(map, "M_COMMT_Concrete", BaseConcrete, problems);
            AddMaterial(map, "M_COMMT_Steel_Oxide", MaterialDir + "/M_COMMT_Steel_Oxide.mat", problems);
            AddMaterial(map, "M_COMMT_Steel_Painted", MaterialDir + "/M_COMMT_Steel_Painted.mat", problems);
            AddMaterial(map, "M_COMMT_Steel_Dark", BaseSteelDark, problems);
            AddMaterial(map, "M_COMMT_Iron_Rust", BaseRust, problems);
            AddMaterial(map, "M_COMMT_Brass", BaseBrass, problems);
            AddMaterial(map, "M_COMMT_Copper", BaseCopper, problems);
            AddMaterial(map, "M_COMMT_Bronze_Dark", BaseBronzeDark, problems);
            AddMaterial(map, "M_COMMT_Safety", BaseSafety, problems);
            AddMaterial(map, "M_COMMT_Glass", BaseGlass, problems);
            AddMaterial(map, "M_COMMT_Glass_Amber", BaseGlassAmber, problems);
            AddMaterial(map, "M_COMMT_Lamp_Red", BaseLampRed, problems);
            AddMaterial(map, "M_COMMT_Lamp_Amber", BaseLampAmber, problems);
            AddMaterial(map, "M_COMMT_Lamp_Green", BaseLampGreen, problems);
            AddMaterial(map, "M_COMMT_Lamp_Cyan", BaseLampCyan, problems);
            AddMaterial(map, "M_COMMT_Rubber", BaseRubber, problems);
            AddMaterial(map, "M_COMMT_Canvas", BaseCanvas, problems);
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
            foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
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
                    string key = CleanMaterialName(current.name);
                    if (map.TryGetValue(key, out Material mapped))
                    {
                        materials[i] = mapped;
                        continue;
                    }
                    if (!key.StartsWith("M_PC_", StringComparison.Ordinal) &&
                        !key.StartsWith("M_COMMT_", StringComparison.Ordinal))
                        problems.Add(renderer.name + ": неизвестный материал " + current.name);
                }
                renderer.sharedMaterials = materials;
            }
        }

        // ============================================================
        // Model importer
        // ============================================================

        private static void ConfigureModelImporter(string path, List<string> problems)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
            {
                problems.Add("Нет ModelImporter: " + path);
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

        private static void BuildPrefab(int index, Dictionary<string, Material> materials,
                                        List<string> problems)
        {
            string name = Name(index);
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath(index));
            if (model == null)
            {
                problems.Add("Не загрузилась модель: " + ModelPath(index));
                return;
            }

            var root = new GameObject(name);
            try
            {
                GameObject instance = UnityEngine.Object.Instantiate(model);
                instance.name = "Model";
                instance.transform.SetParent(root.transform, false);

                foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(collider);
                foreach (Rigidbody rigidbody in instance.GetComponentsInChildren<Rigidbody>(true))
                    UnityEngine.Object.DestroyImmediate(rigidbody);
                foreach (Animator animator in instance.GetComponentsInChildren<Animator>(true))
                    UnityEngine.Object.DestroyImmediate(animator);

                AssignMaterials(instance, materials, problems);

                Transform body = FindDeep(instance.transform, name + "_Body");
                Transform lod1 = FindDeep(instance.transform, name + "_ProxyMid");
                Transform lod2 = FindDeep(instance.transform, name + "_ProxyFar");
                var rotors = FindRotors(instance.transform, name);

                if (body == null) problems.Add(name + ": не найден Body");
                if (lod1 == null) problems.Add(name + ": не найден LOD1");
                if (lod2 == null) problems.Add(name + ": не найден LOD2");
                if (rotors.Count == 0) problems.Add(name + ": нет подвижных узлов");
                if (body == null || lod1 == null || lod2 == null) return;

                var lod0 = new List<Renderer>(body.GetComponentsInChildren<Renderer>(true));
                for (int i = 0; i < rotors.Count; i++)
                    lod0.AddRange(rotors[i].GetComponentsInChildren<Renderer>(true));

                var group = root.AddComponent<LODGroup>();
                group.SetLODs(new[]
                {
                    new LOD(0.160f, lod0.ToArray()),
                    new LOD(0.052f, lod1.GetComponentsInChildren<Renderer>(true)),
                    new LOD(0.018f, lod2.GetComponentsInChildren<Renderer>(true)),
                    new LOD(0.006f, new Renderer[0]),
                });
                group.RecalculateBounds();

                var towerAnimator = root.AddComponent<CommTowerAnimator>();
                towerAnimator.Bind(BuildSpinUnits(rotors, index));

                Bounds bounds = ComputeBounds(instance);
                BuildAudio(root, bounds.max.y, index, problems);
                BuildLights(root, instance, problems);
                float footprintRadius = FootprintRadiusFor(index);
                var footprint = root.AddComponent<CommTowerFootprint>();
                footprint.SetRadius(footprintRadius);
                AddColliders(root, bounds, footprintRadius);

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(index));
                if (prefab == null) problems.Add(name + ": не сохранился префаб");
                else
                    Debug.Log($"[CommTowers] {name}: LOD0 {lod0.Count} рендереров, " +
                              $"узлов {rotors.Count}, габарит {bounds.size}, " +
                              $"трис LOD2 {CountTris(lod2.gameObject)}");
            }
            catch (Exception ex)
            {
                problems.Add(name + ": ошибка сборки: " + ex.Message);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static List<Transform> FindRotors(Transform root, string towerName)
        {
            var result = new List<Transform>();
            string prefix = towerName + "_Rotor";
            foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
            {
                if (transform.name.StartsWith(prefix, StringComparison.Ordinal))
                    result.Add(transform);
            }
            return result;
        }

        private static List<CommTowerAnimator.SpinUnit> BuildSpinUnits(
            List<Transform> rotors, int towerIndex)
        {
            var units = new List<CommTowerAnimator.SpinUnit>(rotors.Count);
            for (int i = 0; i < rotors.Count; i++)
            {
                string rotorName = rotors[i].name;
                units.Add(new CommTowerAnimator.SpinUnit
                {
                    target = rotors[i],
                    axis = CommTowerAnimator.SpinAxis.Up,
                    rpm = RpmFor(rotorName, towerIndex),
                    phase = Mathf.Repeat(i * 0.37f + towerIndex * 0.11f, 1f),
                });
            }
            return units;
        }

        private static float RpmFor(string rotorName, int towerIndex)
        {
            if (rotorName.Contains("Fan")) return 88f + (towerIndex % 3) * 14f;
            if (rotorName.Contains("Anemo")) return 34f;
            if (rotorName.Contains("Dish")) return 1.6f;
            if (rotorName.Contains("AntennaStack")) return 5.0f;
            if (rotorName.Contains("Ring")) return 3.2f;
            if (rotorName.Contains("Cross")) return 9.0f;
            if (rotorName.Contains("Top")) return 8.0f;
            if (rotorName.Contains("Yoke")) return 4.0f;
            if (rotorName.Contains("Drum")) return 8.0f;
            return 6.0f;
        }

        private static Bounds ComputeBounds(GameObject instance)
        {
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            bool has = false;
            Bounds bounds = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r.name.Contains("_ProxyMid") || r.name.Contains("_ProxyFar")) continue;
                if (!has)
                {
                    bounds = r.bounds;
                    has = true;
                }
                else bounds.Encapsulate(r.bounds);
            }
            return bounds;
        }

        private static int CountTris(GameObject go)
        {
            int count = 0;
            foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh != null) count += filter.sharedMesh.triangles.Length / 3;
            }
            return count;
        }

        private static float FootprintRadiusFor(int index)
        {
            switch (index)
            {
                case 1: return 24f;
                case 2: return 24f;
                case 3: return 15.5f;
                case 4: return 28f;
                case 5: return 17f;
                case 6: return 22f;
                case 7: return 26f;
                case 8: return 21f;
                case 9: return 12f;
                case 10: return 17f;
                default: return 20f;
            }
        }

        private static void AddColliders(GameObject root, Bounds bounds, float footprintRadius)
        {
            float height = Mathf.Max(20f, bounds.max.y);
            var baseCollider = root.AddComponent<BoxCollider>();
            baseCollider.center = new Vector3(bounds.center.x, 6f, bounds.center.z);
            baseCollider.size = new Vector3(footprintRadius * 1.8f, 12f, footprintRadius * 1.8f);

            var mast = root.AddComponent<BoxCollider>();
            float mastWidth = Mathf.Clamp(height * 0.04f, 4f, 10f);
            mast.center = new Vector3(bounds.center.x, height * 0.43f, bounds.center.z);
            mast.size = new Vector3(mastWidth, height * 0.80f, mastWidth);

            var top = root.AddComponent<BoxCollider>();
            float topWidth = Mathf.Clamp(height * 0.06f, 6f, 14f);
            top.center = new Vector3(bounds.center.x, height * 0.88f, bounds.center.z);
            top.size = new Vector3(topWidth, height * 0.20f, topWidth);
        }

        // ============================================================
        // Audio
        // ============================================================

        private static void BuildAudio(GameObject root, float height, int index,
                                        List<string> problems)
        {
            var audioRoot = new GameObject("Audio");
            audioRoot.transform.SetParent(root.transform, false);

            AudioMixerGroup sfx = null;
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            if (mixer != null)
            {
                AudioMixerGroup[] groups = mixer.FindMatchingGroups("Master/SFX");
                if (groups != null && groups.Length > 0) sfx = groups[0];
            }
            else problems.Add("Не найден микшер: " + MixerPath);

            AudioClip hum = LoadClip(CommTowerAudioBuilder.HumLoop);
            AudioClip servo = LoadClip(CommTowerAudioBuilder.ServoLoop);
            AudioClip diesel = (index == 2 || index == 6 || index == 10)
                ? LoadClip(CommTowerAudioBuilder.DieselLoop) : null;
            AudioClip relay = LoadClip(CommTowerAudioBuilder.RelayClack);
            AudioClip horn = LoadClip(CommTowerAudioBuilder.HornPing);
            AudioClip steam = LoadClip(CommTowerAudioBuilder.SteamHiss);
            AudioClip creak = LoadClip(CommTowerAudioBuilder.MastCreak);
            AudioClip radio = LoadClip(CommTowerAudioBuilder.RadioStatic);

            AudioSource humSource = CreateSource(audioRoot.transform, "Loop_Hum",
                new Vector3(0f, 10f, 0f), true, 8f, 120f, sfx);
            AudioSource dieselSource = CreateSource(audioRoot.transform, "Loop_Diesel",
                new Vector3(0f, 14f, 0f), true, 10f, 110f, sfx);
            AudioSource servoSource = CreateSource(audioRoot.transform, "Loop_Servo",
                new Vector3(0f, height * 0.55f, 0f), true, 8f, 100f, sfx);
            AudioSource relaySource = CreateSource(audioRoot.transform, "OneShot_Relay",
                new Vector3(0f, 9f, 0f), false, 5f, 70f, sfx);
            AudioSource hornSource = CreateSource(audioRoot.transform, "OneShot_Horn",
                new Vector3(0f, height * 0.45f, 0f), false, 8f, 130f, sfx);
            AudioSource steamSource = CreateSource(audioRoot.transform, "OneShot_Steam",
                new Vector3(0f, height * 0.25f, 0f), false, 6f, 90f, sfx);
            AudioSource creakSource = CreateSource(audioRoot.transform, "OneShot_Creak",
                new Vector3(0f, height * 0.80f, 0f), false, 8f, 110f, sfx);
            AudioSource radioSource = CreateSource(audioRoot.transform, "OneShot_Radio",
                new Vector3(0f, height * 0.70f, 0f), false, 6f, 100f, sfx);

            var audio = root.AddComponent<CommTowerAudio>();
            audio.Bind(hum, diesel, servo, relay, horn, steam, creak, radio,
                humSource, dieselSource, servoSource, relaySource, hornSource,
                steamSource, creakSource, radioSource);
            AssignSourceClip(humSource, hum, true);
            AssignSourceClip(dieselSource, diesel, true);
            AssignSourceClip(servoSource, servo, true);
            AssignSourceClip(relaySource, relay, false);
            AssignSourceClip(hornSource, horn, false);
            AssignSourceClip(steamSource, steam, false);
            AssignSourceClip(creakSource, creak, false);
            AssignSourceClip(radioSource, radio, false);
        }

        private static void AssignSourceClip(AudioSource source, AudioClip clip, bool loop)
        {
            if (source == null) return;
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = false;
        }

        private static AudioSource CreateSource(Transform parent, string name,
            Vector3 localPosition, bool loop, float minDistance, float maxDistance,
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
        {
            return Resources.Load<AudioClip>(CommTowerAudio.ClipsResourceFolder + clipName);
        }

        // ============================================================
        // Lights
        // ============================================================

        private static void BuildLights(GameObject root, GameObject instance, List<string> problems)
        {
            var red = new List<Renderer>();
            var amber = new List<Renderer>();
            var green = new List<Renderer>();
            var cyan = new List<Renderer>();

            foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material material = materials[i];
                    if (material == null) continue;
                    string materialName = material.name;

                    if (materialName == "M_PC_Lantern" ||
                        materialName.IndexOf("Lamp_Amber", StringComparison.Ordinal) >= 0)
                        amber.Add(renderer);
                    else if (materialName.IndexOf("Lantern_Red", StringComparison.Ordinal) >= 0 ||
                             materialName.IndexOf("Lamp_Red", StringComparison.Ordinal) >= 0)
                        red.Add(renderer);
                    else if (materialName.IndexOf("Lantern_Green", StringComparison.Ordinal) >= 0 ||
                             materialName.IndexOf("Lamp_Green", StringComparison.Ordinal) >= 0)
                        green.Add(renderer);
                    else if (materialName.IndexOf("Lantern_Cool", StringComparison.Ordinal) >= 0 ||
                             materialName.IndexOf("Lamp_Cyan", StringComparison.Ordinal) >= 0)
                        cyan.Add(renderer);
                    else continue;
                    break;
                }
            }

            var lights = root.AddComponent<CommTowerLights>();
            lights.Bind(red.ToArray(), amber.ToArray(), green.ToArray(), cyan.ToArray());
            if (red.Count + amber.Count + green.Count + cyan.Count == 0)
                problems.Add(root.name + ": не найдено ни одной лампы");
        }

        // ============================================================
        // Resources
        // ============================================================

        private static void SyncResources(List<string> problems)
        {
            EnsureFolder(ResourcesDir);
            for (int i = 1; i <= TowerCount; i++)
            {
                string source = PrefabPath(i);
                if (AssetDatabase.LoadAssetAtPath<GameObject>(source) == null)
                {
                    problems.Add("Нет префаба для Resources: " + source);
                    continue;
                }
                string destination = ResourcesDir + "/" + Name(i) + ".prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(destination) != null)
                    AssetDatabase.DeleteAsset(destination);
                AssetDatabase.CopyAsset(source, destination);
            }

            var config = AssetDatabase.LoadAssetAtPath<CommTowerWorldConfig>(ConfigPath);
            if (config == null || config.configVersion != CommTowerWorldConfig.CurrentConfigVersion)
            {
                if (config == null)
                {
                    config = ScriptableObject.CreateInstance<CommTowerWorldConfig>();
                    AssetDatabase.CreateAsset(config, ConfigPath);
                    ApplyDefaults(config);
                    EditorUtility.SetDirty(config);
                }
                else
                {
                    ApplyDefaults(config);
                    EditorUtility.SetDirty(config);
                }
            }
        }

        private static void ApplyDefaults(CommTowerWorldConfig config)
        {
            config.configVersion = CommTowerWorldConfig.CurrentConfigVersion;
            config.seed = 20261207;
            config.scanCellSize = 700f;
            config.maxTowers = 24;
            config.minSiteSpacing = 3200f;
            config.siteChance = 0.78f;
            config.minPeakY = 900f;
            config.minProminence = 80f;
            config.peakWindow = 2;
            config.prominenceRadiusCells = 3;
            config.siteRadius = 34f;
            config.maxSlope = 0.30f;
            config.sink = 1.4f;
            config.foundationSkirt = true;
            config.resourceFolder = "World/CommTowers";
            config.prefabNames = new string[TowerCount];
            for (int i = 0; i < TowerCount; i++) config.prefabNames[i] = Name(i + 1);
            config.checkInterval = 0.5f;
            config.verbose = false;
        }

        // ============================================================
        // Validation
        // ============================================================

        private static void ValidateAll(List<string> problems)
        {
            for (int i = 1; i <= TowerCount; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(i));
                if (prefab == null)
                {
                    problems.Add("Нет префаба: " + PrefabPath(i));
                    continue;
                }
                ValidatePrefab(prefab, problems);
            }
        }

        private static void ValidatePrefab(GameObject prefab, List<string> problems)
        {
            string name = prefab.name;
            var group = prefab.GetComponent<LODGroup>();
            if (group == null) problems.Add(name + ": нет LODGroup");
            else
            {
                LOD[] lods = group.GetLODs();
                if (lods.Length != 4) problems.Add(name + ": LOD-уровней " + lods.Length + ", нужно 4");
                else
                {
                    if (lods[0].renderers.Length == 0) problems.Add(name + ": LOD0 без рендереров");
                    if (lods[1].renderers.Length == 0) problems.Add(name + ": LOD1 без рендереров");
                    if (lods[2].renderers.Length == 0) problems.Add(name + ": LOD2 без рендереров");
                    if (lods[3].renderers.Length != 0) problems.Add(name + ": cull-уровень не пуст");
                }
            }

            var animator = prefab.GetComponent<CommTowerAnimator>();
            if (animator == null) problems.Add(name + ": нет CommTowerAnimator");
            else if (animator.SpinnerCount == 0) problems.Add(name + ": 0 вращающихся узлов");

            var audio = prefab.GetComponent<CommTowerAudio>();
            if (audio == null) problems.Add(name + ": нет CommTowerAudio");
            else
            {
                if (audio.HasAllClips == false) problems.Add(name + ": не все клипы привязаны");
                if (!audio.HasAllSources) problems.Add(name + ": не все AudioSource созданы");
            }

            var lights = prefab.GetComponent<CommTowerLights>();
            if (lights == null) problems.Add(name + ": нет CommTowerLights");
            else if (lights.LampCount == 0) problems.Add(name + ": 0 ламп");

            foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null)
                    {
                        problems.Add(renderer.name + ": пустой материал");
                        continue;
                    }
                    string key = CleanMaterialName(material.name);
                    if (!key.StartsWith("M_PC_", StringComparison.Ordinal) &&
                        !key.StartsWith("M_COMMT_", StringComparison.Ordinal))
                        problems.Add(renderer.name + ": чужой материал " + material.name);
                }
            }

            var bounds = ComputeBounds(prefab);
            Debug.Log($"[CommTowers] {name}: габарит {bounds.size}, LOD0 " +
                      $"{(group != null ? group.GetLODs()[0].renderers.Length : 0)} рендереров.");
        }

        // ============================================================
        // Helpers
        // ============================================================

        private static Transform FindDeep(Transform parent, string name)
        {
            Transform[] all = parent.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (string.Equals(all[i].name, name, StringComparison.Ordinal))
                    return all[i];
            return null;
        }

        /// <summary>
        /// FBX создаёт копии материалов с суффиксом ".001". Ключ карты — имя без него.
        /// </summary>
        private static string CleanMaterialName(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            int dot = name.IndexOf(".", StringComparison.Ordinal);
            if (dot > 0 && dot + 1 < name.Length && char.IsDigit(name[dot + 1]))
                return name.Substring(0, dot);
            int instance = name.IndexOf(" (Instance)", StringComparison.Ordinal);
            if (instance > 0) return name.Substring(0, instance);
            return name;
        }

        private static void Report(List<string> problems, string success)
        {
            if (problems.Count == 0) Debug.Log("[CommTowers] " + success);
            else foreach (string problem in problems) Debug.LogError("[CommTowers] " + problem);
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
