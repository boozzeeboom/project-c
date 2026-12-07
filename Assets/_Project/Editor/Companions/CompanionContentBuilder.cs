// CompanionContentBuilder.cs (T-COMP01)
// Меню:
//   ProjectC/Companions/1. Rebuild Content (Prefabs + Items)
//   ProjectC/Companions/2. Validate Content
//
// Собирает процедурные low-poly префабы двух компаньонов (летающая сфера и
// гусеничный робот), материалы, предметы CompanionItemData и pickup-префабы.
// Предметы регистрируются в ItemRegistry, чтобы id совпадали на сервере и клиенте.

#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectC.Companions;
using ProjectC.Items;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectC.EditorTools.Companions
{
    public static class CompanionContentBuilder
    {
        private const string PrefabDir = "Assets/_Project/Prefabs/Companions";
        private const string MaterialDir = "Assets/_Project/Materials/Companions";
        private const string ItemDir = "Assets/_Project/Resources/Items/Companions";
        private const string ItemRegistryPath = "Assets/_Project/Resources/Items/Data/ItemRegistry.asset";

        private const string SentryVisualPath = PrefabDir + "/Companion_SentryBall_Visual.prefab";
        private const string SentryPrefabPath = PrefabDir + "/Companion_SentryBall.prefab";
        private const string CrawlerVisualPath = PrefabDir + "/Companion_Crawler_Visual.prefab";
        private const string CrawlerPrefabPath = PrefabDir + "/Companion_Crawler.prefab";
        private const string SentryPickupPath = PrefabDir + "/Pickup_Companion_SentryBall.prefab";
        private const string CrawlerPickupPath = PrefabDir + "/Pickup_Companion_Crawler.prefab";
        private const string SentryItemPath = ItemDir + "/Item_Companion_SentryBall.asset";
        private const string CrawlerItemPath = ItemDir + "/Item_Companion_Crawler.asset";

        private static Material _hull;
        private static Material _accent;
        private static Material _rubber;
        private static Material _eye;
        private static Material _glass;

        [MenuItem("ProjectC/Companions/1. Rebuild Content (Prefabs + Items)", false, 500)]
        public static void RebuildContent()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[Companions] Остановите Play Mode перед сборкой контента.");
                return;
            }

            EnsureFolder(PrefabDir);
            EnsureFolder(MaterialDir);
            EnsureFolder(ItemDir);

            CreateMaterials();
            GameObject sentryVisual = BuildSentryVisual();
            GameObject crawlerVisual = BuildCrawlerVisual();
            GameObject sentryPrefab = BuildSentryAgent(sentryVisual);
            GameObject crawlerPrefab = BuildCrawlerAgent(crawlerVisual);

            CompanionItemData sentryItem = CreateItem(
                SentryItemPath,
                "Дрон-Сфера «Страж-1»",
                "Летающий робот-сфера. Парит рядом с владельцем и следует за ним.",
                CompanionKind.Flying,
                sentryPrefab,
                sentryVisual,
                3.2f,
                1.1f,
                1.6f,
                8f,
                18f);

            CompanionItemData crawlerItem = CreateItem(
                CrawlerItemPath,
                "Гусеничный Робот «Ползун-2»",
                "Гусеничный робот. Едет по поверхностям, берёт уклоны и ступеньки.",
                CompanionKind.Ground,
                crawlerPrefab,
                crawlerVisual,
                2.8f,
                -1.0f,
                0f,
                7f,
                16f);

            int sentryId = RegisterItem(sentryItem);
            int crawlerId = RegisterItem(crawlerItem);

            BuildPickupPrefab("Pickup_Companion_SentryBall", sentryItem, sentryVisual, sentryId, 0.45f, SentryPickupPath);
            BuildPickupPrefab("Pickup_Companion_Crawler", crawlerItem, crawlerVisual, crawlerId, 0.2f, CrawlerPickupPath);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[Companions] Готово: {SentryPrefabPath}, {CrawlerPrefabPath}. Items: {sentryId}, {crawlerId}.");
        }

        [MenuItem("ProjectC/Companions/2. Validate Content", false, 501)]
        public static void ValidateContent()
        {
            var problems = new List<string>();
            ValidateAgentPrefab(SentryPrefabPath, CompanionKind.Flying, problems);
            ValidateAgentPrefab(CrawlerPrefabPath, CompanionKind.Ground, problems);
            ValidateItem(SentryItemPath, SentryPrefabPath, problems);
            ValidateItem(CrawlerItemPath, CrawlerPrefabPath, problems);
            ValidatePickup(SentryPickupPath, problems);
            ValidatePickup(CrawlerPickupPath, problems);

            if (problems.Count == 0)
                Debug.Log("[Companions] Проверка пройдена: префабы, предметы и pickup'ы на месте.");
            else
                Debug.LogError("[Companions] Проблемы:\n- " + string.Join("\n- ", problems));
        }

        // ============================================================
        // Materials
        // ============================================================

        private static void CreateMaterials()
        {
            _hull = EnsureMaterial("M_Companion_Hull", new Color(0.23f, 0.25f, 0.27f), 0.75f, 0.5f);
            _accent = EnsureMaterial("M_Companion_Accent", new Color(0.62f, 0.28f, 0.08f), 0.35f, 0.4f);
            _rubber = EnsureMaterial("M_Companion_Rubber", new Color(0.055f, 0.06f, 0.065f), 0.05f, 0.2f);
            _glass = EnsureMaterial("M_Companion_Glass", new Color(0.05f, 0.12f, 0.15f), 0.2f, 0.92f);
            _eye = EnsureMaterial("M_Companion_Eye", new Color(0.04f, 0.28f, 0.34f), 0.1f, 0.9f,
                new Color(0.15f, 1.9f, 2.6f, 1f));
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
            else if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", Color.black);
            }

            EditorUtility.SetDirty(material);
            return material;
        }

        // ============================================================
        // Visual prefabs
        // ============================================================

        private static GameObject BuildSentryVisual()
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(temp);
            var root = new GameObject("Companion_SentryBall_Visual");
            SceneManager.MoveGameObjectToScene(root, temp);
            var motion = root.AddComponent<CompanionVisualMotion>();

            var bob = new GameObject("Bob");
            bob.transform.SetParent(root.transform, false);
            Transform b = bob.transform;

            Primitive("Body", PrimitiveType.Sphere, b, Vector3.zero,
                new Vector3(0.9f, 0.9f, 0.9f), Quaternion.identity, _hull);
            Primitive("Ring", PrimitiveType.Cylinder, b, Vector3.zero,
                new Vector3(1.04f, 0.024f, 1.04f), Quaternion.identity, _accent);
            Primitive("Brow", PrimitiveType.Cube, b, new Vector3(0f, 0.18f, 0.37f),
                new Vector3(0.34f, 0.05f, 0.1f), Quaternion.Euler(-14f, 0f, 0f), _accent);
            Primitive("EyeSocket", PrimitiveType.Sphere, b, new Vector3(0f, 0.02f, 0.40f),
                new Vector3(0.24f, 0.2f, 0.18f), Quaternion.identity, _glass);
            GameObject eye = Primitive("Eye", PrimitiveType.Sphere, b, new Vector3(0f, 0.02f, 0.49f),
                new Vector3(0.15f, 0.13f, 0.1f), Quaternion.identity, _eye);

            Primitive("DuctL", PrimitiveType.Cylinder, b, new Vector3(-0.55f, 0f, 0f),
                new Vector3(0.3f, 0.045f, 0.3f), Quaternion.Euler(0f, 0f, 90f), _accent);
            Primitive("DuctR", PrimitiveType.Cylinder, b, new Vector3(0.55f, 0f, 0f),
                new Vector3(0.3f, 0.045f, 0.3f), Quaternion.Euler(0f, 0f, 90f), _accent);
            GameObject rotorL = Primitive("RotorL", PrimitiveType.Cylinder, b, new Vector3(-0.58f, 0f, 0f),
                new Vector3(0.25f, 0.012f, 0.25f), Quaternion.Euler(0f, 0f, 90f), _rubber);
            GameObject rotorR = Primitive("RotorR", PrimitiveType.Cylinder, b, new Vector3(0.58f, 0f, 0f),
                new Vector3(0.25f, 0.012f, 0.25f), Quaternion.Euler(0f, 0f, 90f), _rubber);

            Primitive("ThrusterA", PrimitiveType.Cylinder, b, new Vector3(0f, -0.4f, 0.12f),
                new Vector3(0.1f, 0.08f, 0.1f), Quaternion.identity, _eye);
            Primitive("ThrusterB", PrimitiveType.Cylinder, b, new Vector3(-0.18f, -0.37f, -0.06f),
                new Vector3(0.08f, 0.07f, 0.08f), Quaternion.identity, _eye);
            Primitive("ThrusterC", PrimitiveType.Cylinder, b, new Vector3(0.18f, -0.37f, -0.06f),
                new Vector3(0.08f, 0.07f, 0.08f), Quaternion.identity, _eye);

            Primitive("Antenna", PrimitiveType.Cylinder, b, new Vector3(0f, 0.58f, -0.08f),
                new Vector3(0.014f, 0.19f, 0.014f), Quaternion.identity, _hull);
            Primitive("AntennaTip", PrimitiveType.Sphere, b, new Vector3(0f, 0.79f, -0.08f),
                new Vector3(0.05f, 0.05f, 0.05f), Quaternion.identity, _eye);

            Set(motion, "_bobRoot", bob.transform);
            SetArray(motion, "_rotors", new Object[] { rotorL.transform, rotorR.transform });
            Set(motion, "_eyeRenderer", eye.GetComponent<Renderer>());
            Set(motion, "_bobAmplitude", 0.035f);
            Set(motion, "_bobSpeed", 2f);
            Set(motion, "_rotorIdleSpeed", 120f);
            Set(motion, "_rotorFlySpeed", 1100f);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, SentryVisualPath);
            Object.DestroyImmediate(root);
            EditorSceneManager.CloseScene(temp, true);
            if (previous.IsValid()) SceneManager.SetActiveScene(previous);
            return prefab;
        }

        private static GameObject BuildCrawlerVisual()
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(temp);
            var root = new GameObject("Companion_Crawler_Visual");
            SceneManager.MoveGameObjectToScene(root, temp);
            var motion = root.AddComponent<CompanionVisualMotion>();
            Transform r = root.transform;

            Primitive("Chassis", PrimitiveType.Cube, r, new Vector3(0f, 0.36f, 0f),
                new Vector3(0.9f, 0.36f, 1.3f), Quaternion.identity, _hull);
            Primitive("Belly", PrimitiveType.Cube, r, new Vector3(0f, 0.16f, 0f),
                new Vector3(0.7f, 0.12f, 1.16f), Quaternion.identity, _rubber);
            Primitive("Deck", PrimitiveType.Cube, r, new Vector3(0f, 0.57f, 0.02f),
                new Vector3(0.74f, 0.16f, 1.02f), Quaternion.identity, _accent);
            Primitive("Nose", PrimitiveType.Cube, r, new Vector3(0f, 0.38f, 0.72f),
                new Vector3(0.72f, 0.28f, 0.34f), Quaternion.Euler(-8f, 0f, 0f), _accent);
            Primitive("Cabin", PrimitiveType.Cube, r, new Vector3(0f, 0.64f, -0.2f),
                new Vector3(0.6f, 0.3f, 0.5f), Quaternion.identity, _glass);
            Primitive("SensorHousing", PrimitiveType.Sphere, r, new Vector3(0f, 0.66f, 0.6f),
                new Vector3(0.32f, 0.26f, 0.26f), Quaternion.identity, _hull);
            GameObject eye = Primitive("Eye", PrimitiveType.Sphere, r, new Vector3(0f, 0.68f, 0.73f),
                new Vector3(0.11f, 0.1f, 0.08f), Quaternion.identity, _eye);
            Primitive("HeadlightL", PrimitiveType.Sphere, r, new Vector3(-0.26f, 0.43f, 0.86f),
                new Vector3(0.075f, 0.075f, 0.06f), Quaternion.identity, _eye);
            Primitive("HeadlightR", PrimitiveType.Sphere, r, new Vector3(0.26f, 0.43f, 0.86f),
                new Vector3(0.075f, 0.075f, 0.06f), Quaternion.identity, _eye);

            Primitive("TrackL", PrimitiveType.Cube, r, new Vector3(-0.62f, 0.2f, 0f),
                new Vector3(0.24f, 0.4f, 1.62f), Quaternion.identity, _rubber);
            Primitive("TrackR", PrimitiveType.Cube, r, new Vector3(0.62f, 0.2f, 0f),
                new Vector3(0.24f, 0.4f, 1.62f), Quaternion.identity, _rubber);
            Primitive("FenderL", PrimitiveType.Cube, r, new Vector3(-0.62f, 0.43f, 0f),
                new Vector3(0.28f, 0.07f, 1.66f), Quaternion.identity, _accent);
            Primitive("FenderR", PrimitiveType.Cube, r, new Vector3(0.62f, 0.43f, 0f),
                new Vector3(0.28f, 0.07f, 1.66f), Quaternion.identity, _accent);

            var wheels = new List<Object>();
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = -1; i <= 1; i++)
                {
                    GameObject wheel = Primitive($"Wheel_{(side < 0 ? "L" : "R")}_{i + 1}",
                        PrimitiveType.Cylinder, r,
                        new Vector3(0.76f * side, 0.18f, i * 0.55f),
                        new Vector3(0.34f, 0.06f, 0.34f),
                        Quaternion.Euler(0f, 0f, 90f), _hull);
                    wheels.Add(wheel.transform);
                }
            }

            Primitive("Antenna", PrimitiveType.Cylinder, r, new Vector3(0f, 0.84f, -0.6f),
                new Vector3(0.014f, 0.2f, 0.014f), Quaternion.identity, _hull);
            Primitive("AntennaTip", PrimitiveType.Sphere, r, new Vector3(0f, 1.05f, -0.6f),
                new Vector3(0.05f, 0.05f, 0.05f), Quaternion.identity, _eye);
            Primitive("TowHook", PrimitiveType.Cube, r, new Vector3(0f, 0.3f, 0.98f),
                new Vector3(0.22f, 0.1f, 0.08f), Quaternion.identity, _accent);

            SetArray(motion, "_wheels", wheels.ToArray());
            Set(motion, "_wheelRadius", 0.17f);
            Set(motion, "_eyeRenderer", eye.GetComponent<Renderer>());
            Set(motion, "_bobAmplitude", 0f);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, CrawlerVisualPath);
            Object.DestroyImmediate(root);
            EditorSceneManager.CloseScene(temp, true);
            if (previous.IsValid()) SceneManager.SetActiveScene(previous);
            return prefab;
        }

        // ============================================================
        // Agent prefabs
        // ============================================================

        private static GameObject BuildSentryAgent(GameObject visual)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(temp);
            var root = new GameObject("Companion_SentryBall");
            SceneManager.MoveGameObjectToScene(root, temp);
            var agent = root.AddComponent<FlyingCompanionAgent>();
            AttachVisual(visual, root.transform);

            Set(agent, "_followDistance", 3.2f);
            Set(agent, "_sideOffset", 1.1f);
            Set(agent, "_stopDistance", 0.7f);
            Set(agent, "_maxSpeed", 8f);
            Set(agent, "_acceleration", 18f);
            Set(agent, "_teleportDistance", 45f);
            Set(agent, "_turnSpeed", 10f);
            Set(agent, "_heightOffset", 1.6f);
            Set(agent, "_groundClearance", 0.9f);
            Set(agent, "_groundMask", ~0);
            Set(agent, "_obstacleMask", ~0);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, SentryPrefabPath);
            Object.DestroyImmediate(root);
            EditorSceneManager.CloseScene(temp, true);
            if (previous.IsValid()) SceneManager.SetActiveScene(previous);
            return prefab;
        }

        private static GameObject BuildCrawlerAgent(GameObject visual)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(temp);
            var root = new GameObject("Companion_Crawler");
            SceneManager.MoveGameObjectToScene(root, temp);
            var agent = root.AddComponent<GroundCompanionAgent>();
            AttachVisual(visual, root.transform);

            Set(agent, "_followDistance", 2.8f);
            Set(agent, "_sideOffset", -1.0f);
            Set(agent, "_stopDistance", 0.8f);
            Set(agent, "_maxSpeed", 7f);
            Set(agent, "_acceleration", 16f);
            Set(agent, "_teleportDistance", 45f);
            Set(agent, "_turnSpeed", 8f);
            Set(agent, "_maxSlopeAngle", 45f);
            Set(agent, "_stepHeight", 0.45f);
            Set(agent, "_groundOffset", 0.03f);
            Set(agent, "_groundProbeUp", 0.8f);
            Set(agent, "_groundProbeDown", 2.4f);
            Set(agent, "_gravity", -24f);
            Set(agent, "_obstacleRadius", 0.4f);
            Set(agent, "_bodyCenterY", 0.5f);
            Set(agent, "_groundMask", ~0);
            Set(agent, "_obstacleMask", ~0);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, CrawlerPrefabPath);
            Object.DestroyImmediate(root);
            EditorSceneManager.CloseScene(temp, true);
            if (previous.IsValid()) SceneManager.SetActiveScene(previous);
            return prefab;
        }

        // ============================================================
        // Items / pickups
        // ============================================================

        private static CompanionItemData CreateItem(string path, string displayName, string description,
            CompanionKind kind, GameObject companionPrefab, GameObject visualPrefab,
            float followDistance, float sideOffset, float heightOffset, float maxSpeed, float acceleration)
        {
            var item = AssetDatabase.LoadAssetAtPath<CompanionItemData>(path);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<CompanionItemData>();
                AssetDatabase.CreateAsset(item, path);
            }

            item.itemName = displayName;
            item.description = description;
            item.itemType = ItemType.Tech;
            item.equipSlot = ProjectC.Equipment.EquipSlot.None;
            item.maxStack = 1;
            item.weightKg = 9f;
            item.basePrice = 1200;
            item.companionKind = kind;
            item.companionPrefab = companionPrefab;
            item.visualPrefab = visualPrefab;
            item.followDistance = followDistance;
            item.sideOffset = sideOffset;
            item.heightOffset = heightOffset;
            item.stopDistance = 0.7f;
            item.maxSpeed = maxSpeed;
            item.acceleration = acceleration;
            item.teleportDistance = 45f;
            item.groundOffset = 0.03f;
            EditorUtility.SetDirty(item);
            return item;
        }

        private static int RegisterItem(CompanionItemData item)
        {
            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(ItemRegistryPath);
            if (registry == null)
            {
                Debug.LogError($"[Companions] ItemRegistry не найден: {ItemRegistryPath}");
                return 0;
            }

            int maxId = 0;
            bool found = false;
            int foundId = 0;
            var entries = registry.GetEntries();
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].id > maxId) maxId = entries[i].id;
                if (entries[i].item == item)
                {
                    found = true;
                    foundId = entries[i].id;
                }
            }

            if (!found)
            {
                foundId = maxId + 1;
                registry.AddEntry(foundId, item);
            }

            EditorUtility.SetDirty(registry);
            return foundId;
        }

        private static void BuildPickupPrefab(string name, CompanionItemData item, GameObject visual,
            int itemId, float visualY, string path)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(temp);
            var root = new GameObject(name);
            SceneManager.MoveGameObjectToScene(root, temp);

            var pickup = root.AddComponent<ProjectC.Items.PickupItem>();
            pickup.itemData = item;
            pickup.itemId = itemId;
            pickup.quantity = 1;
            pickup.interactionRadius = 3f;
            pickup.floatSpeed = 1.1f;
            pickup.floatAmplitude = 0.12f;

            var collider = root.AddComponent<SphereCollider>();
            collider.isTrigger = true;
            collider.radius = 0.7f;
            collider.center = new Vector3(0f, 0.4f, 0f);

            GameObject visualInstance = AttachVisual(visual, root.transform);
            visualInstance.transform.localPosition = new Vector3(0f, visualY, 0f);

            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            EditorSceneManager.CloseScene(temp, true);
            if (previous.IsValid()) SceneManager.SetActiveScene(previous);
        }

        // ============================================================
        // Validation
        // ============================================================

        private static void ValidateAgentPrefab(string path, CompanionKind kind, List<string> problems)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                problems.Add("Нет префаба: " + path);
                return;
            }

            var agent = prefab.GetComponent<CompanionAgent>();
            if (agent == null) problems.Add("Нет CompanionAgent: " + path);
            if (kind == CompanionKind.Flying && prefab.GetComponent<FlyingCompanionAgent>() == null)
                problems.Add("Нет FlyingCompanionAgent: " + path);
            if (kind == CompanionKind.Ground && prefab.GetComponent<GroundCompanionAgent>() == null)
                problems.Add("Нет GroundCompanionAgent: " + path);
            if (prefab.GetComponentInChildren<CompanionVisualMotion>(true) == null)
                problems.Add("Нет CompanionVisualMotion в детях: " + path);
            if (prefab.GetComponentInChildren<Renderer>(true) == null)
                problems.Add("Нет визуала (Renderer): " + path);
        }

        private static void ValidateItem(string itemPath, string prefabPath, List<string> problems)
        {
            var item = AssetDatabase.LoadAssetAtPath<CompanionItemData>(itemPath);
            if (item == null)
            {
                problems.Add("Нет CompanionItemData: " + itemPath);
                return;
            }
            if (item.companionPrefab == null ||
                AssetDatabase.GetAssetPath(item.companionPrefab) != prefabPath)
                problems.Add("companionPrefab не привязан: " + itemPath);
            if (item.visualPrefab == null)
                problems.Add("visualPrefab не привязан: " + itemPath);
            if (item.maxStack != 1)
                problems.Add("maxStack должен быть 1: " + itemPath);
        }

        private static void ValidatePickup(string path, List<string> problems)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                problems.Add("Нет pickup-префаба: " + path);
                return;
            }
            var pickup = prefab.GetComponent<ProjectC.Items.PickupItem>();
            if (pickup == null) problems.Add("Нет PickupItem: " + path);
            else if (pickup.itemData == null || pickup.itemId <= 0)
                problems.Add("Pickup без itemData/itemId: " + path);
            if (prefab.GetComponentInChildren<Renderer>(true) == null)
                problems.Add("Pickup без визуала: " + path);
        }

        // ============================================================
        // Helpers
        // ============================================================

        private static GameObject Primitive(string name, PrimitiveType type, Transform parent,
            Vector3 localPosition, Vector3 localScale, Quaternion localRotation, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.DestroyImmediate(collider);

            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = localScale;

            var renderer = go.GetComponent<Renderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;
            return go;
        }

        private static GameObject AttachVisual(GameObject visualPrefab, Transform parent)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(visualPrefab);
            instance.name = "Visual";
            instance.transform.SetParent(parent, false);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;
            return instance;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = path.Substring(0, path.LastIndexOf('/'));
            string name = path.Substring(path.LastIndexOf('/') + 1);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        private static void Set(Object target, string field, object value)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(field);
            if (property == null)
            {
                Debug.LogError($"[Companions] Поле не найдено: {target.GetType().Name}.{field}");
                return;
            }

            switch (value)
            {
                case float f: property.floatValue = f; break;
                case int i: property.intValue = i; break;
                case bool b: property.boolValue = b; break;
                case Color c: property.colorValue = c; break;
                case Object o: property.objectReferenceValue = o; break;
                default:
                    Debug.LogError($"[Companions] Неподдерживаемый тип для {field}: {value?.GetType()}");
                    return;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(field);
            if (property == null)
            {
                Debug.LogError($"[Companions] Массив не найден: {target.GetType().Name}.{field}");
                return;
            }
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
