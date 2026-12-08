// T-COMP02: сборка 20 компаньонов из Blender-FBX в префабы, предметы,
// пикапы и реестр. Меню: ProjectC/Companions/Roster/1. Build 20 Companions

#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ProjectC.Companions;
using ProjectC.Items;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectC.EditorTools.Companions
{
    public static class CompanionRosterBuilder
    {
        public static string LastError;

        private const string MaterialDir = "Assets/_Project/Materials/Companions";
        private const string TextureDir = "Assets/_Project/Textures/Companions";

        private static Material _hull;
        private static Material _accent;
        private static Material _rubber;
        private static Material _glass;
        private static Material _eye;
        private static Material _thrustMat;
        private static Material _dustMat;

        [MenuItem("ProjectC/Companions/Roster/1. Build 20 Companions", false, 601)]
        public static void BuildAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[CompanionRoster] Остановите Play Mode.");
                return;
            }

            Directory.CreateDirectory(CompanionRosterDefs.PrefabRoot);
            Directory.CreateDirectory(CompanionRosterDefs.ItemRoot);
            EnsureMaterials();
            EnsureVfxMaterials();
            CompanionAudioBuilder.GenerateAll();

            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(CompanionRosterDefs.RegistryPath);
            if (registry == null)
            {
                Debug.LogError("[CompanionRoster] ItemRegistry не найден.");
                return;
            }

            int built = 0;
            LastError = null;
            foreach (var entry in CompanionRosterDefs.All)
            {
                if (BuildOne(entry, registry)) built++;
            }

            EditorUtility.SetDirty(registry);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[CompanionRoster] Собрано {built}/{CompanionRosterDefs.All.Length} компаньонов.");
        }

        public static bool PrepareShared()
        {
            EnsureMaterials();
            EnsureVfxMaterials();
            CompanionAudioBuilder.GenerateAll(false);
            return true;
        }

        public static bool BuildOne(CompanionRosterEntry e, ItemRegistry registry)
        {
            ConfigureModel(e.ModelPath);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(e.ModelPath);
            if (model == null)
            {
                Debug.LogError($"[CompanionRoster] Нет модели: {e.ModelPath}");
                return false;
            }

            Scene previous = SceneManager.GetActiveScene();
            Scene temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(temp);
            GameObject root = null;

            try
            {
                root = new GameObject("Companion_" + e.ShortName);
                SceneManager.MoveGameObjectToScene(root, temp);

                CompanionAgent agent = e.Kind == CompanionKind.Flying
                    ? (CompanionAgent)root.AddComponent<FlyingCompanionAgent>()
                    : root.AddComponent<GroundCompanionAgent>();

                Set(agent, "_followDistance", e.FollowDistance);
                Set(agent, "_sideOffset", e.SideOffset);
                Set(agent, "_stopDistance", e.StopDistance);
                Set(agent, "_maxSpeed", e.MaxSpeed);
                Set(agent, "_acceleration", e.Acceleration);
                Set(agent, "_teleportDistance", 45f);
                Set(agent, "_turnSpeed", e.Kind == CompanionKind.Flying ? 10f : 8f);
                Set(agent, "_heightOffset", e.HeightOffset);
                Set(agent, "_groundClearance", 0.85f);
                Set(agent, "_bodyRadius", 0.4f);
                Set(agent, "_bankAmount", 22f);
                Set(agent, "_pitchAmount", 10f);
                Set(agent, "_maxSlopeAngle", 45f);
                Set(agent, "_stepHeight", 0.45f);
                Set(agent, "_groundOffset", e.GroundOffset);
                Set(agent, "_groundProbeUp", 0.8f);
                Set(agent, "_groundProbeDown", 2.4f);
                Set(agent, "_gravity", -24f);
                Set(agent, "_obstacleRadius", 0.4f);
                Set(agent, "_bodyCenterY", 0.4f);
                Set(agent, "_groundMask", (LayerMask)(~0));
                Set(agent, "_obstacleMask", (LayerMask)(~0));

                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, temp);
                visual.name = "Visual_" + e.ShortName;
                visual.transform.SetParent(root.transform, false);
                visual.transform.localPosition = Vector3.zero;
                // FBX из Blender приходит с корневой осевой поправкой (270° X).
                // Identity её затирал — модель ложилась набок и ехала боком.
                visual.transform.localRotation = model.transform.localRotation;
                ReplaceMaterials(visual);

                root.AddComponent<CompanionVisualMotion>();

                var palette = root.AddComponent<CompanionPalette>();
                palette.SetColors(e.Hull, e.Accent, e.Glow);

                var audio = root.AddComponent<CompanionAudio>();
                Set(audio, "_idleLoop", CompanionAudioBuilder.Load(e, "idle"));
                Set(audio, "_moveLoop", CompanionAudioBuilder.Load(e, "move"));
                Set(audio, "_chirps", new AudioClip[] { CompanionAudioBuilder.Load(e, "chirp") });
                Set(audio, "_volume", 0.32f);
                Set(audio, "_minChirpInterval", 9f);
                Set(audio, "_maxChirpInterval", 18f);

                var vfx = root.AddComponent<CompanionVfx>();
                BuildVfx(root.transform, e, vfx);

                string prefabPath = CompanionRosterDefs.PrefabRoot + "/Companion_" + e.ShortName + ".prefab";
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Object.DestroyImmediate(root);
                root = null;
                EditorSceneManager.CloseScene(temp, true);
                temp = default;
                if (previous.IsValid()) SceneManager.SetActiveScene(previous);

                var item = CreateItem(e, prefab, model);
                RegisterItem(registry, item, e.ItemId);
                CreatePickup(e, item, model);
                return true;
            }
            catch (System.Exception ex)
            {
                LastError = e.ShortName + ": " + ex;
                Debug.LogError($"[CompanionRoster] {e.ShortName}: {ex}");
                return false;
            }
            finally
            {
                if (root != null) Object.DestroyImmediate(root);
                if (temp.IsValid()) EditorSceneManager.CloseScene(temp, true);
                if (previous.IsValid()) SceneManager.SetActiveScene(previous);
            }
        }

        // ------------------------------------------------------------------
        // Материалы и VFX-ассеты
        // ------------------------------------------------------------------

        private static void EnsureMaterials()
        {
            Directory.CreateDirectory(MaterialDir);
            _hull = EnsureMaterial("M_Companion_Hull", new Color(0.58f, 0.60f, 0.63f), 0.6f, 0.42f);
            _accent = EnsureMaterial("M_Companion_Accent", new Color(0.66f, 0.46f, 0.26f), 0.4f, 0.45f);
            _rubber = EnsureMaterial("M_Companion_Rubber", new Color(0.055f, 0.06f, 0.065f), 0.05f, 0.2f);
            _glass = EnsureMaterial("M_Companion_Glass", new Color(0.10f, 0.18f, 0.22f), 0.2f, 0.95f);
            _eye = EnsureMaterial("M_Companion_Eye", new Color(0.04f, 0.05f, 0.06f), 0.1f, 0.9f,
                new Color(1.2f, 1.2f, 1.2f, 1f));
        }

        private static Material EnsureMaterial(string name, Color baseColor, float metallic,
            float smoothness, Color? emission = null)
        {
            string path = MaterialDir + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }

            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", baseColor);
            if (material.HasProperty("_Color")) material.SetColor("_Color", baseColor);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission.Value);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void EnsureVfxMaterials()
        {
            _thrustMat = EnsureParticleMaterial("M_Companion_Vfx_Thrust", true);
            _dustMat = EnsureParticleMaterial("M_Companion_Vfx_Dust", false);
        }

        private static Material EnsureParticleMaterial(string name, bool additive)
        {
            string path = MaterialDir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }

            var tex = EnsureSoftDot();
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 1f : 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend"))
                mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword(additive ? "_BLENDMODE_ADD" : "_BLENDMODE_ALPHA");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Texture2D EnsureSoftDot()
        {
            Directory.CreateDirectory(TextureDir);
            string path = TextureDir + "/T_Companion_SoftDot.png";
            if (!File.Exists(path))
            {
                const int size = 64;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var pixels = new Color32[size * size];
                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a;
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
                tex.SetPixels32(pixels);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------
        // Модель / импорт
        // ------------------------------------------------------------------

        private static void ConfigureModel(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) return;
            importer.globalScale = 1f;
            importer.importAnimation = false;
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.SaveAndReimport();
        }

        private static void ReplaceMaterials(GameObject visual)
        {
            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material mapped = MapMaterial(mats[i]);
                    if (mapped != null && mapped != mats[i])
                    {
                        mats[i] = mapped;
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        private static Material MapMaterial(Material src)
        {
            if (src == null) return null;
            string n = src.name;
            if (n.IndexOf("Hull", System.StringComparison.OrdinalIgnoreCase) >= 0) return _hull;
            if (n.IndexOf("Accent", System.StringComparison.OrdinalIgnoreCase) >= 0) return _accent;
            if (n.IndexOf("Rubber", System.StringComparison.OrdinalIgnoreCase) >= 0) return _rubber;
            if (n.IndexOf("Glass", System.StringComparison.OrdinalIgnoreCase) >= 0) return _glass;
            if (n.IndexOf("Eye", System.StringComparison.OrdinalIgnoreCase) >= 0) return _eye;
            return null;
        }

        // ------------------------------------------------------------------
        // VFX
        // ------------------------------------------------------------------

        private static void BuildVfx(Transform root, CompanionRosterEntry e, CompanionVfx vfx)
        {
            var lightGo = new GameObject("GlowLight");
            lightGo.transform.SetParent(root, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.2f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(e.Glow.r, e.Glow.g, e.Glow.b, 1f);
            light.range = 3f;
            light.intensity = 0.5f;
            light.shadows = LightShadows.None;
            Set(vfx, "_glowLight", light);

            if (e.Kind == CompanionKind.Flying)
            {
                var ps = CreateParticles(root, "VFX_Thrust", _thrustMat,
                    new Color(e.Glow.r, e.Glow.g, e.Glow.b, 1f), new Vector3(0f, -0.26f, 0f), true);
                Set(vfx, "_thrust", ps);
            }
            else
            {
                var ps = CreateParticles(root, "VFX_Dust", _dustMat,
                    new Color(0.58f, 0.52f, 0.44f, 1f), new Vector3(0f, 0.06f, 0f), false);
                Set(vfx, "_dust", ps);
            }
        }

        private static ParticleSystem CreateParticles(Transform parent, string name, Material mat,
            Color color, Vector3 localPos, bool thrust)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = thrust ? 0.35f : 0.8f;
            main.startSpeed = thrust ? 1.5f : 0.55f;
            main.startSize = thrust ? new ParticleSystem.MinMaxCurve(0.08f, 0.16f)
                                    : new ParticleSystem.MinMaxCurve(0.12f, 0.26f);
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 60;
            main.playOnAwake = true;
            main.gravityModifier = thrust ? 0.15f : -0.04f;

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = thrust ? 14f : 38f;
            shape.radius = 0.06f;
            shape.rotation = new Vector3(90f, 0f, 0f);

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.y = new ParticleSystem.MinMaxCurve(thrust ? -1.1f : -0.2f);

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f,
                AnimationCurve.EaseInOut(0f, 1f, 1f, thrust ? 0.15f : 1.4f));

            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            var colorLife = ps.colorOverLifetime;
            colorLife.enabled = true;
            colorLife.color = new ParticleSystem.MinMaxGradient(fade);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = mat;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        // ------------------------------------------------------------------
        // Предмет и пикап
        // ------------------------------------------------------------------

        private static CompanionItemData CreateItem(CompanionRosterEntry e, GameObject prefab, GameObject model)
        {
            string path = CompanionRosterDefs.ItemRoot + "/Item_Companion_" + e.ShortName + ".asset";
            var item = AssetDatabase.LoadAssetAtPath<CompanionItemData>(path);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<CompanionItemData>();
                AssetDatabase.CreateAsset(item, path);
            }

            item.itemName = e.DisplayName;
            item.description = e.Description;
            item.itemType = ItemType.Tech;
            item.equipSlot = ProjectC.Equipment.EquipSlot.None;
            item.maxStack = 1;
            item.weightKg = e.Kind == CompanionKind.Flying ? 8f : 12f;
            item.basePrice = 1400 + (e.ItemId % 10) * 120;
            item.companionKind = e.Kind;
            item.companionPrefab = prefab;
            item.visualPrefab = model;
            item.followDistance = e.FollowDistance;
            item.sideOffset = e.SideOffset;
            item.heightOffset = e.HeightOffset;
            item.stopDistance = e.StopDistance;
            item.maxSpeed = e.MaxSpeed;
            item.acceleration = e.Acceleration;
            item.teleportDistance = 45f;
            item.groundOffset = e.GroundOffset;
            EditorUtility.SetDirty(item);
            return item;
        }

        private static void RegisterItem(ItemRegistry registry, CompanionItemData item, int wantedId)
        {
            var entries = registry.GetEntries();
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].item == item) return;
            }

            int id = wantedId;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].id == id && entries[i].item != item)
                {
                    Debug.LogError($"[CompanionRoster] id {id} занят, беру первый свободный для {item.itemName}.");
                    id = 0;
                    break;
                }
            }

            if (id == 0)
            {
                int max = 0;
                for (int i = 0; i < entries.Count; i++) max = Mathf.Max(max, entries[i].id);
                id = max + 1;
            }

            registry.AddEntry(id, item);
            EditorUtility.SetDirty(registry);
        }

        private static void CreatePickup(CompanionRosterEntry e, CompanionItemData item, GameObject model)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(temp);
            var root = new GameObject("Pickup_Companion_" + e.ShortName);
            SceneManager.MoveGameObjectToScene(root, temp);

            var pickup = root.AddComponent<PickupItem>();
            pickup.itemData = item;
            pickup.itemId = e.ItemId;
            pickup.quantity = 1;
            pickup.interactionRadius = 3f;
            pickup.floatSpeed = 1.1f;
            pickup.floatAmplitude = 0.12f;

            var collider = root.AddComponent<SphereCollider>();
            collider.isTrigger = true;
            collider.radius = 0.7f;
            collider.center = new Vector3(0f, 0.4f, 0f);

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, temp);
            visual.name = "Visual_" + e.ShortName;
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = new Vector3(0f,
                e.Kind == CompanionKind.Flying ? 0.45f : 0.05f, 0f);
            visual.transform.localRotation = model.transform.localRotation;
            ReplaceMaterials(visual);

            string path = CompanionRosterDefs.PrefabRoot + "/Pickup_Companion_" + e.ShortName + ".prefab";
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            EditorSceneManager.CloseScene(temp, true);
            if (previous.IsValid()) SceneManager.SetActiveScene(previous);
        }

        // ------------------------------------------------------------------

        /// <summary>
        /// Восстанавливает осевую поправку FBX (270° X) у корня Visual_* в готовых
        /// префабах, собранных старой версией сборщика (модели лежали на боку).
        /// </summary>
        [MenuItem("ProjectC/Companions/Roster/4. Repair Visual Orientation", false, 604)]
        public static void RepairVisualOrientation()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[CompanionRoster] Остановите Play Mode.");
                return;
            }

            int repaired = 0;
            foreach (var e in CompanionRosterDefs.All)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(e.ModelPath);
                if (model == null) continue;

                repaired += RepairPrefabVisual(
                    CompanionRosterDefs.PrefabRoot + "/Companion_" + e.ShortName + ".prefab", model);
                repaired += RepairPrefabVisual(
                    CompanionRosterDefs.PrefabRoot + "/Pickup_Companion_" + e.ShortName + ".prefab", model);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[CompanionRoster] Осевая поправка восстановлена в {repaired} префабах.");
        }

        private static int RepairPrefabVisual(string path, GameObject model)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return 0;

            GameObject contents = PrefabUtility.LoadPrefabContents(path);
            int repaired = 0;
            try
            {
                var transforms = contents.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < transforms.Length; i++)
                {
                    var t = transforms[i];
                    if (PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject) != model) continue;
                    if (Quaternion.Angle(t.localRotation, model.transform.localRotation) < 0.5f) continue;

                    t.localRotation = model.transform.localRotation;
                    t.localEulerAngles = model.transform.localEulerAngles;
                    repaired++;
                }

                if (repaired > 0) PrefabUtility.SaveAsPrefabAsset(contents, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
            return repaired;
        }

        // ------------------------------------------------------------------

        private static void Set(object target, string fieldName, object value)
        {
            var type = target.GetType();
            while (type != null)
            {
                var field = type.GetField(fieldName,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (field != null)
                {
                    field.SetValue(target, value);
                    return;
                }
                type = type.BaseType;
            }
        }
    }
}
#endif
