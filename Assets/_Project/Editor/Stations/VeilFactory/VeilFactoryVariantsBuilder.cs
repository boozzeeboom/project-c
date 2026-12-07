// VeilFactoryVariantsBuilder.cs (T-VEIL01)
// Меню:
//   ProjectC/Stations/Veil Factory/6. Import Variants & Build Prefabs
//   ProjectC/Stations/Veil Factory/7. Validate Variant Prefabs
//
// Стилевые варианты VEIL-завода (B «трубный собор», C «широкая рафинерия»,
// D «двойной шпиль»). Звук и дым переиспользуются от базового завода,
// роторы собираются по именам *_Rotor_*, коллайдеры приходят из CSV,
// который пишет Blender-генератор (build_veil_variants.py).

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ProjectC.World.VeilFactory;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace ProjectC.EditorTools.Stations
{
    public static partial class VeilFactoryPrefabBuilder
    {
        private const string VariantsModelDir = "Assets/_Project/Art/Models/Stations/VeilFactory";

        private sealed class VariantSpec
        {
            public string Letter;
            public string FbxPath;
            public string ColliderCsv;
            public string PrefabName;
            public string PrefabPath;
            public string AccentMaterial;
            public int MinRotors;
        }

        private static readonly VariantSpec[] VariantSpecs =
        {
            new VariantSpec
            {
                Letter = "B",
                FbxPath = VariantsModelDir + "/VeilFactory_B.fbx",
                ColliderCsv = VariantsModelDir + "/VeilFactory_B_Colliders.csv",
                PrefabName = "VeilFactory_B_01",
                PrefabPath = FactoriesDir + "/VeilFactory_B_01.prefab",
                AccentMaterial = "M_VEIL_Steel_Copper",
                MinRotors = 7,
            },
            new VariantSpec
            {
                Letter = "C",
                FbxPath = VariantsModelDir + "/VeilFactory_C.fbx",
                ColliderCsv = VariantsModelDir + "/VeilFactory_C_Colliders.csv",
                PrefabName = "VeilFactory_C_01",
                PrefabPath = FactoriesDir + "/VeilFactory_C_01.prefab",
                AccentMaterial = "M_VEIL_Steel_Cold",
                MinRotors = 8,
            },
            new VariantSpec
            {
                Letter = "D",
                FbxPath = VariantsModelDir + "/VeilFactory_D.fbx",
                ColliderCsv = VariantsModelDir + "/VeilFactory_D_Colliders.csv",
                PrefabName = "VeilFactory_D_01",
                PrefabPath = FactoriesDir + "/VeilFactory_D_01.prefab",
                AccentMaterial = "M_VEIL_Steel_Pale",
                MinRotors = 7,
            },
        };

        [MenuItem("ProjectC/Stations/Veil Factory/6. Import Variants & Build Prefabs", false, 335)]
        public static void ImportAndBuildVariants()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[VeilFactory] Остановите Play Mode перед сборкой префабов.");
                return;
            }

            EnsureFolder(FactoriesDir);
            EnsureFolder(MaterialDir);
            EnsureFolder("Assets/_Project/Resources/Audio/Machines/VeilFactory");

            var problems = new List<string>();
            CreateMaterialVariants(problems);
            CreateAccentMaterials(problems);
            EnsureVfxTexture(problems);
            CreateVfxMaterial(problems);
            ConfigureAudioImports(problems);

            MoveLegacyPrefabs(problems);

            foreach (VariantSpec spec in VariantSpecs)
            {
                if (!File.Exists(Path.GetFullPath(spec.FbxPath)))
                {
                    problems.Add("Нет FBX: " + spec.FbxPath);
                    continue;
                }
                ConfigureModelImporter(spec.FbxPath, problems);
                AssetDatabase.ImportAsset(spec.FbxPath, ImportAssetOptions.ForceUpdate);
            }
            AssetDatabase.Refresh();

            var materials = LoadMaterialMap(problems);
            AddMaterial(materials, "M_VEIL_Steel_Copper", MaterialDir + "/M_VEIL_Steel_Copper.mat", problems);
            AddMaterial(materials, "M_VEIL_Steel_Cold", MaterialDir + "/M_VEIL_Steel_Cold.mat", problems);
            AddMaterial(materials, "M_VEIL_Steel_Pale", MaterialDir + "/M_VEIL_Steel_Pale.mat", problems);

            var smokeMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                MaterialDir + "/" + VfxMaterialName + ".mat");
            if (smokeMaterial == null) problems.Add("Нет материала дыма: " + VfxMaterialName);

            foreach (VariantSpec spec in VariantSpecs)
            {
                if (!File.Exists(Path.GetFullPath(spec.FbxPath))) continue;
                var prefab = BuildVariantPrefab(spec, materials, smokeMaterial, problems);
                if (prefab != null) ValidateVariantPrefab(prefab, spec, problems);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Report(problems, "Варианты собраны: " + FactoriesDir);
        }

        [MenuItem("ProjectC/Stations/Veil Factory/7. Validate Variant Prefabs", false, 336)]
        public static void ValidateVariantPrefabs()
        {
            var problems = new List<string>();
            foreach (VariantSpec spec in VariantSpecs)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(spec.PrefabPath);
                if (prefab == null)
                {
                    problems.Add("Нет префаба: " + spec.PrefabPath);
                    continue;
                }
                ValidateVariantPrefab(prefab, spec, problems);
            }
            Report(problems, "Проверка вариантов пройдена.");
        }

        /// <summary>T-VEIL01: все префабы заводов — в Prefabs/Stations/VeilFactory/Factories.</summary>
        private static void MoveLegacyPrefabs(List<string> problems)
        {
            const string legacy = PrefabDir + "/VeilFactory_Mega_01.prefab";
            if (!File.Exists(Path.GetFullPath(legacy))) return;
            string error = AssetDatabase.MoveAsset(legacy, PrefabPath);
            if (!string.IsNullOrEmpty(error))
                problems.Add("Не перенесён базовый префаб: " + error);
            else
                Debug.Log("[VeilFactory] Базовый префаб перенесён в " + PrefabPath);
        }

        private static void CreateAccentMaterials(List<string> problems)
        {
            CreateVariant("M_VEIL_Steel_Copper", BaseSteel,
                new Color(0.420f, 0.240f, 0.130f), 0.62f, 0.42f, problems);
            CreateVariant("M_VEIL_Steel_Cold", BaseSteel,
                new Color(0.170f, 0.240f, 0.285f), 0.30f, 0.56f, problems);
            CreateVariant("M_VEIL_Steel_Pale", BaseSteel,
                new Color(0.420f, 0.440f, 0.400f), 0.46f, 0.38f, problems);
        }

        private static void ConfigureModelImporter(string fbxPath, List<string> problems)
        {
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                problems.Add("Нет ModelImporter: " + fbxPath);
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

        private static GameObject BuildVariantPrefab(VariantSpec spec,
            Dictionary<string, Material> materials, Material smokeMaterial, List<string> problems)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(spec.FbxPath);
            if (model == null)
            {
                problems.Add("Не загрузилась модель: " + spec.FbxPath);
                return null;
            }

            var root = new GameObject(spec.PrefabName);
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

                var rotors = CollectRotors(instance.transform, problems);
                if (rotors.Count < spec.MinRotors)
                    problems.Add(spec.Letter + ": роторов " + rotors.Count +
                                 ", ожидалось не меньше " + spec.MinRotors);

                var mechanism = root.AddComponent<VeilFactoryMechanism>();
                mechanism.Bind(rotors);

                BuildVariantAudio(root.transform, spec.Letter, problems);

                Bounds bounds = ComputeBounds(instance);
                if (smokeMaterial != null)
                    BuildSmoke(root, smokeMaterial, problems, bounds.center);

                AddCollidersFromCsv(root, spec.ColliderCsv, problems);

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, spec.PrefabPath);
                Debug.Log($"[VeilFactory] {spec.Letter}: {bounds.size} м, роторов {rotors.Count}, " +
                          $"рендереров {instance.GetComponentsInChildren<MeshRenderer>(true).Length}.");
                return prefab;
            }
            catch (Exception ex)
            {
                problems.Add(spec.Letter + ": ошибка сборки префаба: " + ex.Message);
                return null;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static List<VeilFactoryMechanism.RotorUnit> CollectRotors(
            Transform model, List<string> problems)
        {
            var units = new List<VeilFactoryMechanism.RotorUnit>();
            var transforms = model.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform rotor = transforms[i];
                if (rotor.name.IndexOf("_Rotor_", StringComparison.Ordinal) < 0) continue;

                var renderer = rotor.GetComponent<Renderer>();
                if (renderer == null)
                {
                    problems.Add(rotor.name + ": у ротора нет Renderer");
                    continue;
                }

                float spinUp;
                float rpm = RpmFor(rotor.name, out spinUp);
                units.Add(new VeilFactoryMechanism.RotorUnit
                {
                    rotor = rotor,
                    axis = VeilFactoryMechanism.SpinAxis.Z,
                    rpm = rpm,
                    spinUpSeconds = spinUp,
                    phase = 0.13f * (units.Count % 7),
                });
            }
            return units;
        }

        /// <summary>Обороты по имени ротора; ось механизм определяет по bounds.</summary>
        private static float RpmFor(string name, out float spinUp)
        {
            string tag = name.Substring(name.Length - 1);
            bool right = tag == "R" || tag == "B";

            if (name.IndexOf("Turbine", StringComparison.Ordinal) >= 0)
            {
                spinUp = 18f;
                if (tag == "B") return -12f;
                if (tag == "C") return 16f;
                return 14f;
            }
            if (name.IndexOf("CoolFan", StringComparison.Ordinal) >= 0)
            {
                spinUp = 12f;
                return right ? -42f : 45f;
            }
            if (name.IndexOf("ProcessFan", StringComparison.Ordinal) >= 0)
            {
                spinUp = 8f;
                return right ? -88f : 95f;
            }
            if (name.IndexOf("PipeFan", StringComparison.Ordinal) >= 0)
            {
                spinUp = 14f;
                return 70f;
            }
            if (name.IndexOf("SpireFan", StringComparison.Ordinal) >= 0)
            {
                spinUp = 10f;
                return right ? -28f : 26f;
            }
            spinUp = 12f;
            return 30f;
        }

        // ============================================================
        // Audio (переиспользуем клипы базового завода)
        // ============================================================

        private static void BuildVariantAudio(Transform root, string letter, List<string> problems)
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

            Vector3 generator, turbine, pipes, cooling, stacks, electrical, valve, relay, groan, steam;
            switch (letter)
            {
                case "B":
                    generator = new Vector3(0f, 8f, -2f);
                    turbine = new Vector3(0f, 70f, 0f);
                    pipes = new Vector3(0f, 8f, 10.5f);
                    cooling = new Vector3(8f, 48f, 9.5f);
                    stacks = new Vector3(0f, 68f, -10f);
                    electrical = new Vector3(-14f, 3f, 8f);
                    valve = new Vector3(9f, 3f, 10f);
                    relay = electrical;
                    groan = new Vector3(0f, 40f, 0f);
                    steam = new Vector3(8f, 52f, 9.5f);
                    break;
                case "C":
                    generator = new Vector3(0f, 7f, 0f);
                    turbine = new Vector3(0f, 44f, 0f);
                    pipes = new Vector3(0f, 7f, 16f);
                    cooling = new Vector3(18f, 46f, -18f);
                    stacks = new Vector3(0f, 40f, -12f);
                    electrical = new Vector3(24f, 3f, 0f);
                    valve = new Vector3(-10f, 3f, 16f);
                    relay = electrical;
                    groan = new Vector3(0f, 22f, 0f);
                    steam = new Vector3(18f, 48f, -18f);
                    break;
                default:
                    generator = new Vector3(0f, 8f, 0f);
                    turbine = new Vector3(0f, 64f, -4f);
                    pipes = new Vector3(0f, 6f, 14f);
                    cooling = new Vector3(0f, 47f, -15f);
                    stacks = new Vector3(-10f, 40f, -15f);
                    electrical = new Vector3(14f, 3f, -6f);
                    valve = new Vector3(0f, 3f, 14f);
                    relay = electrical;
                    groan = new Vector3(0f, 35f, 0f);
                    steam = new Vector3(0f, 50f, -15f);
                    break;
            }

            AudioSource srcGenerator = CreateSource(audioRoot.transform, "Loop_Generators", generator, true, 10f, 95f, sfx);
            AudioSource srcTurbine = CreateSource(audioRoot.transform, "Loop_Turbines", turbine, true, 14f, 120f, sfx);
            AudioSource srcPipes = CreateSource(audioRoot.transform, "Loop_PipeYard", pipes, true, 6f, 58f, sfx);
            AudioSource srcCooling = CreateSource(audioRoot.transform, "Loop_Cooling", cooling, true, 10f, 88f, sfx);
            AudioSource srcStacks = CreateSource(audioRoot.transform, "Loop_Stacks", stacks, true, 10f, 82f, sfx);
            AudioSource srcElectrical = CreateSource(audioRoot.transform, "Loop_Electrical", electrical, true, 3f, 42f, sfx);
            AudioSource srcValve = CreateSource(audioRoot.transform, "OneShot_Valve", valve, false, 2f, 40f, sfx);
            AudioSource srcRelay = CreateSource(audioRoot.transform, "OneShot_Relay", relay, false, 2f, 34f, sfx);
            AudioSource srcGroan = CreateSource(audioRoot.transform, "OneShot_MetalGroan", groan, false, 5f, 60f, sfx);
            AudioSource srcSteam = CreateSource(audioRoot.transform, "OneShot_Steam", steam, false, 4f, 62f, sfx);

            srcGenerator.clip = LoadClip(VeilFactoryAudioBuilder.GeneratorLoop);
            srcTurbine.clip = LoadClip(VeilFactoryAudioBuilder.TurbineLoop);
            srcPipes.clip = LoadClip(VeilFactoryAudioBuilder.PipesLoop);
            srcCooling.clip = LoadClip(VeilFactoryAudioBuilder.CoolingLoop);
            srcStacks.clip = LoadClip(VeilFactoryAudioBuilder.StacksLoop);
            srcElectrical.clip = LoadClip(VeilFactoryAudioBuilder.ElectricalLoop);
            srcValve.clip = LoadClip(VeilFactoryAudioBuilder.ValveClankA);
            srcRelay.clip = LoadClip(VeilFactoryAudioBuilder.RelayClickA);
            srcGroan.clip = LoadClip(VeilFactoryAudioBuilder.MetalGroanA);
            srcSteam.clip = LoadClip(VeilFactoryAudioBuilder.SteamRelease);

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
                srcGenerator, srcTurbine, srcPipes, srcCooling, srcStacks, srcElectrical,
                srcValve, srcRelay, srcGroan, srcSteam);
        }

        // ============================================================
        // Colliders из CSV (Blender -> Unity)
        // ============================================================

        private static void AddCollidersFromCsv(GameObject root, string csvPath, List<string> problems)
        {
            string full = Path.GetFullPath(csvPath);
            if (!File.Exists(full))
            {
                problems.Add("Нет CSV коллайдеров: " + csvPath);
                return;
            }

            int count = 0;
            foreach (string line in File.ReadAllLines(full))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] parts = line.Split('|');
                if (parts.Length < 7)
                {
                    problems.Add("Кривая строка CSV: " + line);
                    continue;
                }

                float bx, by, bz, sx, sy, sz;
                if (!TryFloat(parts[1], out bx) || !TryFloat(parts[2], out by) ||
                    !TryFloat(parts[3], out bz) || !TryFloat(parts[4], out sx) ||
                    !TryFloat(parts[5], out sy) || !TryFloat(parts[6], out sz))
                {
                    problems.Add("Не разобрать числа CSV: " + line);
                    continue;
                }

                // Blender (x, y, z) -> Unity (-x, z, -y); размеры меняют Y/Z.
                var box = root.AddComponent<BoxCollider>();
                box.name = "Collider_" + parts[0];
                box.center = new Vector3(-bx, bz, -by);
                box.size = new Vector3(sx, sz, sy);
                count++;
            }

            if (count < 40) problems.Add("Коллайдеров меньше 40, сейчас " + count);
            else Debug.Log("[VeilFactory] Коллайдеров из CSV: " + count + " (" + csvPath + ")");
        }

        private static bool TryFloat(string text, out float value)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        // ============================================================
        // Validation
        // ============================================================

        private static void ValidateVariantPrefab(GameObject prefab, VariantSpec spec,
            List<string> problems)
        {
            var mechanism = prefab.GetComponent<VeilFactoryMechanism>();
            if (mechanism == null)
            {
                problems.Add(spec.Letter + ": нет VeilFactoryMechanism");
            }
            else
            {
                if (mechanism.RotorCount < spec.MinRotors)
                    problems.Add(spec.Letter + ": роторов " + mechanism.RotorCount +
                                 ", ожидалось не меньше " + spec.MinRotors);

                var rotors = mechanism.Rotors;
                for (int i = 0; i < rotors.Count; i++)
                {
                    var unit = rotors[i];
                    if (unit.rotor == null)
                    {
                        problems.Add(spec.Letter + ": пустая ссылка ротора " + i);
                        continue;
                    }
                    var renderer = unit.rotor.GetComponent<Renderer>();
                    Vector3 size = renderer != null ? renderer.localBounds.size : Vector3.zero;
                    if (size == Vector3.zero)
                        problems.Add(spec.Letter + ": " + unit.rotor.name + " без Renderer для авто-оси");
                    if (Mathf.Abs(unit.rpm) < 1f)
                        problems.Add(spec.Letter + ": " + unit.rotor.name + " с нулевыми оборотами");
                }
            }

            var audio = prefab.GetComponent<VeilFactoryAudio>();
            if (audio == null) problems.Add(spec.Letter + ": нет VeilFactoryAudio");
            else
            {
                if (!audio.HasAllClips) problems.Add(spec.Letter + ": не все звуковые клипы назначены");
                if (!audio.HasAllSources) problems.Add(spec.Letter + ": не все AudioSource назначены");
            }

            var smoke = prefab.GetComponentInChildren<VeilFactorySmokeLod>(true);
            if (smoke == null) problems.Add(spec.Letter + ": нет VeilFactorySmokeLod");
            else if (!smoke.HasSystems) problems.Add(spec.Letter + ": SmokeLod без ParticleSystem");
            else Debug.Log("[VeilFactory] " + spec.Letter + ": дымовых систем " + smoke.SystemCount);

            var boxColliders = prefab.GetComponents<BoxCollider>();
            if (boxColliders.Length < 40)
                problems.Add(spec.Letter + ": коллайдеров меньше 40, сейчас " + boxColliders.Length);

            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            foreach (var renderer in renderers)
            {
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null)
                        problems.Add(spec.Letter + ": " + renderer.name + " пустой материал");
                    else if (!material.name.StartsWith("M_VEIL_", StringComparison.Ordinal) &&
                             !material.name.StartsWith("M_PC_", StringComparison.Ordinal))
                        problems.Add(spec.Letter + ": " + renderer.name + " материал вне палитры " + material.name);
                }
            }

            if (prefab.GetComponentsInChildren<Animator>(true).Length > 0)
                problems.Add(spec.Letter + ": в префабе остались Animator-компоненты");

            var model = prefab.transform.Find("Model");
            if (model != null)
                Debug.Log("[VeilFactory] " + spec.Letter + ": границы модели " + ComputeBounds(model.gameObject).size);
            Debug.Log($"[VeilFactory] {spec.Letter}: {renderers.Length} рендереров, " +
                      $"коллайдеров {boxColliders.Length}, дым " +
                      $"{(smoke != null ? smoke.SystemCount : 0)}.");
        }
    }
}
#endif
