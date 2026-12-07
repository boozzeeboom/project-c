// =====================================================================================
// MiningContentBuilder.cs — идемпотентный генератор и починка контента майнинга (T-MINE-REV01)
// =====================================================================================
// Назначение:
//   1) Чинит и синхронизирует все ResourceNodeConfig в Assets/_Project/Resources/ResourceNodes/
//      с актуальными ItemData из новой экономики и крафт-системы (T-CRAFT-REV01):
//        • ResourceNode_IronVein.asset      → Железный слиток / руда (Mining, Pickaxe)
//        • ResourceNode_CopperVein.asset    → Медный слиток / руда (Mining, Pickaxe)
//        • ResourceNode_Tree.asset          → Тиковый брус (Lambering, Carpenter's Axe)
//        • ResourceNode_PlantHerb.asset     → Резонансные кристаллы (Gathering, Geological Hammer)
//        • ResourceNode_RawAntigrav.asset   → Сырой антигравий (Mining, Pickaxe)
//   2) Чинит базовый префаб Assets/_Project/Prefabs/ResourceNode_Default.prefab
//   3) Размещает 5 ресурсных узлов (с составным 3D-визуалом, коллайдерами и 3D-вывеской
//      NodeSignTMP + Billboard) в WorldScene_0_0 под WorldRoot_0_0 рядом с ремесленным
//      двором Миры и Мастера Игнатия.
//   4) Запускает 1-клик ребейк каталога Floating Origin (BakePilotSceneCatalog).
// =====================================================================================

#if UNITY_EDITOR
using System;
using System.IO;
using TMPro;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectC.Items;
using ProjectC.ResourceNode;
using ProjectC.UI;
using ProjectC.Audio;
using MetaReq = ProjectC.MetaRequirement.MetaRequirement;

namespace ProjectC.EditorTools.Mining
{
    public static class MiningContentBuilder
    {
        private const string NodesConfigDir = "Assets/_Project/Resources/ResourceNodes";
        private const string DefaultPrefabPath = "Assets/_Project/Prefabs/ResourceNode_Default.prefab";
        private const string WorldScenePath = "Assets/_Project/Scenes/World/WorldScene_0_0.unity";
        private const string ItemRegistryPath = "Assets/_Project/Resources/Items/Data/ItemRegistry.asset";

        [MenuItem("ProjectC/Mining/Build & Repair All Mining Nodes Near Mira (Idempotent)", priority = 210)]
        public static void BuildAllMenu()
        {
            string report = ExecuteBuildAll();
            Debug.Log("[MiningContentBuilder] " + report);
        }

        [MenuItem("ProjectC/Mining/Verify Mining Flow & Tool Check (Headless)", priority = 211)]
        public static void VerifyMenu()
        {
            string report = VerifyMiningLogicHeadless();
            Debug.Log("[MiningContentBuilder][Verify] " + report);
        }

        public static string VerifyMiningLogicHeadless()
        {
            var worldScene = SceneManager.GetSceneByPath(WorldScenePath);
            if (!worldScene.IsValid() || !worldScene.isLoaded)
                worldScene = EditorSceneManager.OpenScene(WorldScenePath, OpenSceneMode.Additive);

            Transform worldRoot = null;
            foreach (var root in worldScene.GetRootGameObjects())
            {
                if (root.name == "WorldRoot_0_0") { worldRoot = root.transform; break; }
            }
            if (worldRoot == null) return "FAIL: WorldRoot_0_0 not found";

            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(ItemRegistryPath);
            if (registry == null) return "FAIL: ItemRegistry not found";
            ItemRegistry.SetInstance(registry);

            string[] nodeNames =
            {
                "[ResourceNode_IronVein]",
                "[ResourceNode_CopperVein]",
                "[ResourceNode_Tree]",
                "[ResourceNode_CrystalCluster]",
                "[ResourceNode_RawAntigrav]"
            };

            string[] pickupNames =
            {
                "[Pickup_MiningPickaxe_1]",
                "[Pickup_MiningPickaxe_2]",
                "[Pickup_MiningAxe_1]",
                "[Pickup_MiningAxe_2]",
                "[Pickup_MiningHammer_1]",
                "[Pickup_MiningHammer_2]",
                "[Pickup_MiningHelmet_1]"
            };

            int verifiedPickups = 0;
            foreach (var pName in pickupNames)
            {
                var pTr = worldRoot.Find(pName);
                if (pTr == null) return $"FAIL: pickup {pName} missing in WorldRoot_0_0";
                var pi = pTr.GetComponent<PickupItem>();
                if (pi == null || pi.itemData == null || pi.itemId <= 0)
                    return $"FAIL: pickup {pName} has invalid PickupItem (item={pi?.itemData?.name}, id={pi?.itemId})";
                verifiedPickups++;
            }

            var sb = new System.Text.StringBuilder();
            sb.Append($"Pickups OK ({verifiedPickups}/7). ");

            ulong testClient = 999001UL;
            foreach (var nName in nodeNames)
            {
                testClient++;
                var nTr = worldRoot.Find(nName);
                if (nTr == null) return $"FAIL: node {nName} missing in WorldRoot_0_0";
                var node = nTr.GetComponent<ProjectC.ResourceNode.ResourceNode>();
                if (node == null || node.Config == null) return $"FAIL: node {nName} missing ResourceNode/Config";

                InventoryWorld.Shutdown();
                var emptyInv = InventoryWorld.CreateAndInitialize();
                node.Config.ResolveItemIds();

                // 1. Проверяем, что БЕЗ инструмента добыча отклоняется с понятным уведомлением
                bool canWithoutTool = node.CanStartGather(testClient, out string denyReason);
                if (canWithoutTool)
                    return $"FAIL: node {nName} allowed gather WITHOUT required tool!";
                if (string.IsNullOrEmpty(denyReason) || !denyReason.Contains("нужен инструмент"))
                    return $"FAIL: node {nName} returned unexpected deny reason: '{denyReason}'";

                // 2. Выдаём требуемый инструмент в инвентарь и проверяем, что теперь сбор разрешён и выдаёт ресурс
                int toolId = node.Config.RequiredToolId;
                var addToolRes = emptyInv.AddItemDirect(testClient, toolId, node.Config.RequiredTool.itemType);
                if (!addToolRes.IsSuccess)
                    return $"FAIL: could not add required tool id={toolId} for {nName}: {addToolRes.message}";

                bool canWithTool = node.CanStartGather(testClient, out string allowReason);
                if (!canWithTool)
                    return $"FAIL: node {nName} denied gather WITH tool! reason='{allowReason}'";

                bool started = node.TryStartGather(testClient, 100f);
                if (!started)
                    return $"FAIL: node {nName} TryStartGather returned false";

                var tickRes = node.TickGather(100f + node.Config.GatherSeconds + 1f);
                if (tickRes.Type != GatherTickResult.ResultType.Completed || tickRes.Quantity < 1)
                    return $"FAIL: node {nName} TickGather did not complete (type={tickRes.Type}, msg={tickRes.Message})";

                int harvestedCount = emptyInv.CountOf(testClient, node.Config.ResultItemId);
                if (harvestedCount < 1)
                    return $"FAIL: node {nName} did not grant item id={node.Config.ResultItemId} to inventory";

                sb.Append($"{node.Config.NodeDisplayName}: deny='{denyReason}' -> +tool('{node.Config.RequiredTool.itemName}') -> harvested ×{harvestedCount} '{node.Config.ResultItem.itemName}'; ");
            }

            InventoryWorld.Shutdown();
            return "ALL PASS! " + sb;
        }

        public static string ExecuteBuildAll()
        {
            if (!AssetDatabase.IsValidFolder(NodesConfigDir))
            {
                Directory.CreateDirectory(NodesConfigDir);
                AssetDatabase.Refresh();
            }

            // Загружаем актуальные предметы и инструменты
            var ironItem = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/_Project/Resources/Items/Item_Resources_Железный_слиток.asset");
            var copperItem = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/_Project/Resources/Items/Item_Resources_Медный_слиток.asset");
            var teakItem = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/_Project/Resources/Items/Item_Resources_Teak_Beam.asset");
            var crystalsItem = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/_Project/Resources/Items/Item_Resources_Crystals.asset");
            var rawAntigravItem = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/_Project/Resources/Items/Item_Antigrav_Raw_Antigrav.asset");

            var pickaxeTool = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/_Project/Resources/Items/Pickaxe.asset");
            var axeTool = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/_Project/Resources/Items/Item_Equipment_Carpenter_s_Axe.asset");
            var geoHammerTool = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/_Project/Resources/Items/Item_Equipment_Geological_Hammer.asset");
            var miningHelmet = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/_Project/Resources/Equipment/Clothing/Clothing_MiningHelmet.asset");

            // Актуализируем русское имя и описание Pickaxe.asset
            if (pickaxeTool != null)
            {
                pickaxeTool.itemName = "Кирка рудокопа";
                pickaxeTool.description = "Тяжёлая горняцкая кирка из закалённой стали Примума. Ускоряет добычу рудных и антигравиевых жил и повышает шанс двойного выхода сырья.";
                pickaxeTool.basePrice = 45;
                EditorUtility.SetDirty(pickaxeTool);
            }
            if (miningHelmet != null)
            {
                miningHelmet.itemName = "Каска рудокопа";
                miningHelmet.description = "Защитный горняцкий шлем (+1 к Силе). Повышает скорость и эффективность добычи ресурсов.";
                miningHelmet.basePrice = 60;
                EditorUtility.SetDirty(miningHelmet);
            }

            // Убеждаемся, что все инструменты и ресурсы зарегистрированы в ItemRegistry.asset
            EnsureRegisteredInItemRegistry(new[]
            {
                ironItem, copperItem, teakItem, crystalsItem, rawAntigravItem,
                pickaxeTool, axeTool, geoHammerTool, miningHelmet
            });

            // 1. Обновляем/создаём 5 ResourceNodeConfig
            var cfgIron = BuildOrUpdateNodeConfig(
                "ResourceNode_IronVein.asset",
                GatherType.Mining,
                ironItem,
                pickaxeTool,
                requireToolStrictly: true,
                gatherSeconds: 2.8f,
                maxHarvests: 5,
                cooldownSeconds: 45f,
                gatherRange: 3.5f,
                displayName: "Железная жила",
                minYield: 1,
                maxYield: 2,
                toolSpeedMult: 1.4f,
                toolBonusChance: 0.30f,
                idleEmission: new Color(0.06f, 0.08f, 0.12f, 1f),
                gatherEmission: new Color(0.45f, 0.85f, 1.35f, 1f),
                sfxKind: GatherSfxKind.OreHeavy);

            var cfgCopper = BuildOrUpdateNodeConfig(
                "ResourceNode_CopperVein.asset",
                GatherType.Mining,
                copperItem,
                pickaxeTool,
                requireToolStrictly: true,
                gatherSeconds: 2.6f,
                maxHarvests: 5,
                cooldownSeconds: 40f,
                gatherRange: 3.5f,
                displayName: "Медная жила",
                minYield: 1,
                maxYield: 2,
                toolSpeedMult: 1.4f,
                toolBonusChance: 0.30f,
                idleEmission: new Color(0.12f, 0.06f, 0.03f, 1f),
                gatherEmission: new Color(1.35f, 0.65f, 0.25f, 1f),
                sfxKind: GatherSfxKind.OreBright);

            var cfgTree = BuildOrUpdateNodeConfig(
                "ResourceNode_Tree.asset",
                GatherType.Lambering,
                teakItem,
                axeTool,
                requireToolStrictly: true,
                gatherSeconds: 3.0f,
                maxHarvests: 4,
                cooldownSeconds: 45f,
                gatherRange: 3.5f,
                displayName: "Тиковое дерево",
                minYield: 1,
                maxYield: 2,
                toolSpeedMult: 1.45f,
                toolBonusChance: 0.30f,
                idleEmission: new Color(0.05f, 0.09f, 0.04f, 1f),
                gatherEmission: new Color(0.45f, 1.25f, 0.35f, 1f),
                sfxKind: GatherSfxKind.Wood);

            var cfgCrystal = BuildOrUpdateNodeConfig(
                "ResourceNode_PlantHerb.asset",
                GatherType.Gathering,
                crystalsItem,
                geoHammerTool,
                requireToolStrictly: true,
                gatherSeconds: 2.0f,
                maxHarvests: 4,
                cooldownSeconds: 35f,
                gatherRange: 3.5f,
                displayName: "Кристаллическая друза",
                minYield: 1,
                maxYield: 2,
                toolSpeedMult: 1.35f,
                toolBonusChance: 0.25f,
                idleEmission: new Color(0.06f, 0.14f, 0.18f, 1f),
                gatherEmission: new Color(0.30f, 1.40f, 1.60f, 1f),
                sfxKind: GatherSfxKind.Crystal);

            var cfgAntigrav = BuildOrUpdateNodeConfig(
                "ResourceNode_RawAntigrav.asset",
                GatherType.Mining,
                rawAntigravItem,
                pickaxeTool,
                requireToolStrictly: true,
                gatherSeconds: 3.4f,
                maxHarvests: 3,
                cooldownSeconds: 55f,
                gatherRange: 3.5f,
                displayName: "Залежь сырого антигравия",
                minYield: 1,
                maxYield: 1,
                toolSpeedMult: 1.4f,
                toolBonusChance: 0.30f,
                idleEmission: new Color(0.10f, 0.05f, 0.18f, 1f),
                gatherEmission: new Color(0.85f, 0.35f, 1.65f, 1f),
                sfxKind: GatherSfxKind.Antigrav);

            // 2. Чиним базовый префаб ResourceNode_Default.prefab
            RepairDefaultPrefab(cfgIron);

            // 3. Размещаем 5 узлов добычи и стойку с инструментами рядом с ремесленным двором Миры в WorldScene_0_0
            string placementReport = PlaceMiningClusterNearMira(
                cfgIron, cfgCopper, cfgTree, cfgCrystal, cfgAntigrav,
                pickaxeTool, axeTool, geoHammerTool, miningHelmet);

            AssetDatabase.SaveAssets();

            // 4. Запускаем ребейк каталога Floating Origin (T-FO09S)
            string foReport = ProjectC.EditorTools.FloatingOrigin.BakePilotSceneCatalog.RunOneClickRebake();

            return $"Конфиги=5 (Iron, Copper, Tree, Crystal, RawAntigrav), {placementReport} | FO: {foReport}";
        }

        private static void EnsureRegisteredInItemRegistry(ItemData[] items)
        {
            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(ItemRegistryPath);
            if (registry == null || items == null) return;

            int maxId = 0;
            var entries = registry.GetEntries();
            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i].id > maxId) maxId = entries[i].id;
                }
            }

            bool modified = false;
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                if (it == null) continue;
                if (!registry.TryGetId(it, out int existingId) || existingId <= 0)
                {
                    maxId++;
                    registry.AddEntry(maxId, it);
                    modified = true;
                    Debug.Log($"[MiningContentBuilder] Registered '{it.itemName}' ({it.name}) in ItemRegistry with id={maxId}");
                }
            }

            if (modified)
            {
                EditorUtility.SetDirty(registry);
            }
        }

        private static ResourceNodeConfig BuildOrUpdateNodeConfig(
            string fileName,
            GatherType gatherType,
            ItemData resultItem,
            ItemData requiredTool,
            bool requireToolStrictly,
            float gatherSeconds,
            int maxHarvests,
            float cooldownSeconds,
            float gatherRange,
            string displayName,
            int minYield,
            int maxYield,
            float toolSpeedMult,
            float toolBonusChance,
            Color idleEmission,
            Color gatherEmission,
            GatherSfxKind sfxKind)
        {
            string path = $"{NodesConfigDir}/{fileName}";
            var cfg = AssetDatabase.LoadAssetAtPath<ResourceNodeConfig>(path);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<ResourceNodeConfig>();
                AssetDatabase.CreateAsset(cfg, path);
            }

            cfg.ConfigureForEditor(
                gatherType,
                resultItem,
                requiredTool,
                requireToolStrictly,
                gatherSeconds,
                maxHarvests,
                cooldownSeconds,
                gatherRange,
                displayName,
                minYield,
                maxYield,
                toolSpeedMult,
                toolBonusChance,
                idleEmission,
                gatherEmission,
                sfxKind);

            EditorUtility.SetDirty(cfg);
            return cfg;
        }

        private static void RepairDefaultPrefab(ResourceNodeConfig defaultConfig)
        {
            var prefabGo = AssetDatabase.LoadAssetAtPath<GameObject>(DefaultPrefabPath);
            if (prefabGo == null) return;

            var rn = prefabGo.GetComponent<ProjectC.ResourceNode.ResourceNode>();
            if (rn != null && defaultConfig != null)
            {
                var so = new SerializedObject(rn);
                var cfgProp = so.FindProperty("_config");
                if (cfgProp != null) cfgProp.objectReferenceValue = defaultConfig;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rn);
            }

            var meta = prefabGo.GetComponent<MetaReq>();
            if (meta != null)
            {
                var soMeta = new SerializedObject(meta);
                var reqItems = soMeta.FindProperty("_requiredItems");
                if (reqItems != null && reqItems.isArray) reqItems.ClearArray();
                var logicProp = soMeta.FindProperty("_logic");
                if (logicProp != null) logicProp.enumValueIndex = 0; // RequirementLogic.All
                soMeta.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(meta);
            }

            EditorUtility.SetDirty(prefabGo);
        }

        private static string PlaceMiningClusterNearMira(
            ResourceNodeConfig cfgIron,
            ResourceNodeConfig cfgCopper,
            ResourceNodeConfig cfgTree,
            ResourceNodeConfig cfgCrystal,
            ResourceNodeConfig cfgAntigrav,
            ItemData pickaxeTool,
            ItemData axeTool,
            ItemData geoHammerTool,
            ItemData miningHelmet)
        {
            var worldScene = SceneManager.GetSceneByPath(WorldScenePath);
            if (!worldScene.IsValid() || !worldScene.isLoaded)
                worldScene = EditorSceneManager.OpenScene(WorldScenePath, OpenSceneMode.Additive);

            Transform npcRoot = null;
            Transform miraTr = null;
            Transform worldRoot = null;

            foreach (var root in worldScene.GetRootGameObjects())
            {
                if (root.name == "WorldRoot_0_0") worldRoot = root.transform;
                if (root.name == "NPC")
                {
                    npcRoot = root.transform;
                    miraTr = npcRoot.Find("[Mira]");
                }
            }

            if (miraTr == null || worldRoot == null)
                return "Не найден NPC/[Mira] или WorldRoot_0_0 в WorldScene_0_0";

            Vector3 miraPos = miraTr.position;
            var baseMat = Resources.Load<Material>("Materials/ResourceNode_Default");
            if (baseMat == null)
                baseMat = Resources.Load<Material>("Materials/CraftingStation_Default");

            var miraTmp = miraTr.GetComponentInChildren<TextMeshPro>(true);
            var sharedFont = miraTmp != null ? miraTmp.font : null;

            // Размещаем 5 ресурсных узлов дугой на площадке возле ремесленного двора Миры
            CreateOrUpdateNodeObject(
                worldRoot,
                "[ResourceNode_IronVein]",
                cfgIron,
                miraPos + new Vector3(-5.5f, 0f, 3.8f),
                Quaternion.Euler(0f, 25f, 0f),
                new Color(0.72f, 0.84f, 0.96f),
                NodeVisualKind.OreVein,
                baseMat,
                sharedFont);

            CreateOrUpdateNodeObject(
                worldRoot,
                "[ResourceNode_CopperVein]",
                cfgCopper,
                miraPos + new Vector3(-7.8f, 0f, 1.2f),
                Quaternion.Euler(0f, 55f, 0f),
                new Color(0.95f, 0.68f, 0.42f),
                NodeVisualKind.OreVein,
                baseMat,
                sharedFont);

            CreateOrUpdateNodeObject(
                worldRoot,
                "[ResourceNode_Tree]",
                cfgTree,
                miraPos + new Vector3(-7.8f, 0f, -2.0f),
                Quaternion.Euler(0f, 80f, 0f),
                new Color(0.68f, 0.90f, 0.56f),
                NodeVisualKind.Tree,
                baseMat,
                sharedFont);

            CreateOrUpdateNodeObject(
                worldRoot,
                "[ResourceNode_CrystalCluster]",
                cfgCrystal,
                miraPos + new Vector3(-5.5f, 0f, -4.4f),
                Quaternion.Euler(0f, 115f, 0f),
                new Color(0.52f, 0.92f, 0.98f),
                NodeVisualKind.Crystal,
                baseMat,
                sharedFont);

            CreateOrUpdateNodeObject(
                worldRoot,
                "[ResourceNode_RawAntigrav]",
                cfgAntigrav,
                miraPos + new Vector3(-2.6f, 0f, -5.2f),
                Quaternion.Euler(0f, 145f, 0f),
                new Color(0.82f, 0.62f, 0.98f),
                NodeVisualKind.AntigravDeposit,
                baseMat,
                sharedFont);

            // Размещаем стойку со всеми инструментами добычи прямо перед жилами (в 3.2 м слева от Миры)
            CreateOrUpdateMiningToolsRack(
                worldRoot,
                miraPos + new Vector3(-3.6f, 0f, -0.4f),
                Quaternion.Euler(0f, 75f, 0f),
                pickaxeTool,
                axeTool,
                geoHammerTool,
                miningHelmet,
                baseMat,
                sharedFont);

            EditorSceneManager.MarkSceneDirty(worldScene);
            EditorSceneManager.SaveScene(worldScene);

            return $"размещены 5 узлов добычи + стойка инструментов (7 предметов) у [Mira] ({miraPos.x:F1}, {miraPos.y:F1}, {miraPos.z:F1})";
        }

        private static void CreateOrUpdateMiningToolsRack(
            Transform worldRoot,
            Vector3 rackGroundPos,
            Quaternion rackRot,
            ItemData pickaxeTool,
            ItemData axeTool,
            ItemData geoHammerTool,
            ItemData miningHelmet,
            Material baseMat,
            TMP_FontAsset sharedFont)
        {
            const string rackName = "[MiningTools_Rack]";
            Transform existingRack = worldRoot.Find(rackName);
            GameObject rackGo;
            if (existingRack != null)
            {
                rackGo = existingRack.gameObject;
            }
            else
            {
                rackGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rackGo.name = rackName;
                rackGo.transform.SetParent(worldRoot, true);
            }

            rackGo.transform.position = rackGroundPos + new Vector3(0f, 0.42f, 0f);
            rackGo.transform.rotation = rackRot;
            rackGo.transform.localScale = new Vector3(2.4f, 0.84f, 1.1f);

            var rackRend = rackGo.GetComponent<MeshRenderer>();
            if (rackRend != null && baseMat != null)
                rackRend.sharedMaterial = baseMat;

            // Вывеска над стойкой инструментов
            Transform signTr = rackGo.transform.Find("RackSignTMP");
            GameObject signGo = signTr != null ? signTr.gameObject : new GameObject("RackSignTMP");
            signGo.transform.SetParent(rackGo.transform, false);
            signGo.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            signGo.transform.localRotation = Quaternion.identity;
            signGo.transform.localScale = new Vector3(1f / 2.4f, 1f / 0.84f, 1f / 1.1f);

            var tmp = signGo.GetComponent<TextMeshPro>();
            if (tmp == null) tmp = signGo.AddComponent<TextMeshPro>();
            if (sharedFont != null) tmp.font = sharedFont;
            tmp.text = "Снаряжение Рудокопа\n<size=66%><color=#FFD166>[F] Возьмите Кирку, Топор и Молоток со стола</color></size>";
            tmp.fontSize = 2.4f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(0.96f, 0.82f, 0.46f);
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            if (signGo.GetComponent<Billboard>() == null)
                signGo.AddComponent<Billboard>();

            EditorUtility.SetDirty(rackGo);

            // Раскладываем подбираемые инструменты на стойке (под WorldRoot_0_0, чтобы были независимыми PickupItem)
            Vector3 right = rackRot * Vector3.right;
            Vector3 forward = rackRot * Vector3.forward;
            Vector3 topSurface = rackGroundPos + new Vector3(0f, 1.05f, 0f);

            CreateOrUpdateToolPickup(worldRoot, "[Pickup_MiningPickaxe_1]", pickaxeTool,
                topSurface - right * 0.85f + forward * 0.15f,
                "Кирка рудокопа\n<size=65%><color=#A8E6BE>[F] Взять (для руды и антигравия)</color></size>",
                baseMat, sharedFont);

            CreateOrUpdateToolPickup(worldRoot, "[Pickup_MiningPickaxe_2]", pickaxeTool,
                topSurface - right * 0.55f - forward * 0.18f,
                "Кирка рудокопа\n<size=65%><color=#A8E6BE>[F] Взять</color></size>",
                baseMat, sharedFont);

            CreateOrUpdateToolPickup(worldRoot, "[Pickup_MiningAxe_1]", axeTool,
                topSurface - right * 0.10f + forward * 0.15f,
                "Плотницкий топор\n<size=65%><color=#A8E6BE>[F] Взять (для тикового дерева)</color></size>",
                baseMat, sharedFont);

            CreateOrUpdateToolPickup(worldRoot, "[Pickup_MiningAxe_2]", axeTool,
                topSurface + right * 0.18f - forward * 0.18f,
                "Плотницкий топор\n<size=65%><color=#A8E6BE>[F] Взять</color></size>",
                baseMat, sharedFont);

            CreateOrUpdateToolPickup(worldRoot, "[Pickup_MiningHammer_1]", geoHammerTool,
                topSurface + right * 0.52f + forward * 0.15f,
                "Геологический молоток\n<size=65%><color=#A8E6BE>[F] Взять (для кристаллов)</color></size>",
                baseMat, sharedFont);

            CreateOrUpdateToolPickup(worldRoot, "[Pickup_MiningHammer_2]", geoHammerTool,
                topSurface + right * 0.75f - forward * 0.18f,
                "Геологический молоток\n<size=65%><color=#A8E6BE>[F] Взять</color></size>",
                baseMat, sharedFont);

            CreateOrUpdateToolPickup(worldRoot, "[Pickup_MiningHelmet_1]", miningHelmet,
                topSurface + right * 0.98f + forward * 0.05f,
                "Каска рудокопа (+1 СИЛ)\n<size=65%><color=#FFD166>[F] Взять</color></size>",
                baseMat, sharedFont);
        }

        private static void CreateOrUpdateToolPickup(
            Transform parent,
            string goName,
            ItemData itemData,
            Vector3 worldPos,
            string labelText,
            Material fallbackMat,
            TMP_FontAsset sharedFont)
        {
            if (itemData == null) return;

            Transform existing = parent.Find(goName);
            if (existing != null)
            {
                UnityEngine.Object.DestroyImmediate(existing.gameObject);
            }

            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = goName;
            go.transform.SetParent(parent, true);
            go.transform.position = worldPos;
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = new Vector3(0.32f, 0.32f, 0.32f);
            go.SetActive(true);

            var boxCol = go.GetComponent<BoxCollider>();
            if (boxCol != null) UnityEngine.Object.DestroyImmediate(boxCol);

            var sphereCol = go.AddComponent<SphereCollider>();
            sphereCol.isTrigger = true;
            sphereCol.radius = 2.5f;

            var rend = go.GetComponent<MeshRenderer>();
            if (rend != null && fallbackMat != null)
                rend.sharedMaterial = fallbackMat;

            int resolvedId = 0;
            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(ItemRegistryPath);
            if (registry != null && registry.TryGetId(itemData, out int regId))
                resolvedId = regId;

            var pickup = go.AddComponent<PickupItem>();
            pickup.itemData = itemData;
            pickup.itemId = resolvedId;
            pickup.interactionRadius = 3.2f;
            pickup.floatAmplitude = 0.06f;
            pickup.floatSpeed = 1.5f;

            if (itemData.visualPrefab != null)
            {
                if (rend != null) rend.enabled = false;
                var vis = (GameObject)PrefabUtility.InstantiatePrefab(itemData.visualPrefab, go.transform);
                if (vis == null)
                    vis = UnityEngine.Object.Instantiate(itemData.visualPrefab, go.transform);
                vis.name = "ToolVisual";
                vis.transform.localPosition = Vector3.zero;
                vis.transform.localRotation = Quaternion.identity;
                vis.transform.localScale = Vector3.one * 2.2f;
                foreach (var c in vis.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(c);
            }

            // Подпись над предметом
            var signGo = new GameObject("PickupSignTMP");
            signGo.transform.SetParent(go.transform, false);
            signGo.transform.localPosition = new Vector3(0f, 1.9f, 0f);
            signGo.transform.localScale = Vector3.one * (1f / 0.32f);
            var tmp = signGo.AddComponent<TextMeshPro>();
            if (sharedFont != null) tmp.font = sharedFont;
            tmp.text = labelText;
            tmp.fontSize = 1.65f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            signGo.AddComponent<Billboard>();

            EditorUtility.SetDirty(go);
        }

        private enum NodeVisualKind
        {
            OreVein,
            Tree,
            Crystal,
            AntigravDeposit
        }

        private static void CreateOrUpdateNodeObject(
            Transform parent,
            string goName,
            ResourceNodeConfig config,
            Vector3 groundPos,
            Quaternion rot,
            Color labelColor,
            NodeVisualKind visualKind,
            Material baseMat,
            TMP_FontAsset sharedFont)
        {
            Transform existing = parent.Find(goName);
            GameObject root;
            if (existing != null)
            {
                root = existing.gameObject;
            }
            else
            {
                root = GameObject.CreatePrimitive(PrimitiveType.Cube);
                root.name = goName;
                root.transform.SetParent(parent, true);
            }

            root.transform.position = groundPos + new Vector3(0f, 0.65f, 0f);
            root.transform.rotation = rot;
            root.transform.localScale = new Vector3(1.3f, 1.3f, 1.3f);

            var rootRend = root.GetComponent<MeshRenderer>();
            if (rootRend != null && baseMat != null)
                rootRend.sharedMaterial = baseMat;

            // На корне обязан быть Trigger BoxCollider для ResourceNode.OnTriggerEnter
            var triggerCol = root.GetComponent<BoxCollider>();
            if (triggerCol == null) triggerCol = root.AddComponent<BoxCollider>();
            triggerCol.isTrigger = true;
            triggerCol.size = new Vector3(3.2f, 2.5f, 3.2f);
            triggerCol.center = Vector3.zero;

            if (root.GetComponent<NetworkObject>() == null)
                root.AddComponent<NetworkObject>();

            var nodeComp = root.GetComponent<ProjectC.ResourceNode.ResourceNode>();
            if (nodeComp == null)
                nodeComp = root.AddComponent<ProjectC.ResourceNode.ResourceNode>();

            var metaComp = root.GetComponent<MetaReq>();
            if (metaComp == null)
                metaComp = root.AddComponent<MetaReq>();

            // Очищаем строгий MetaRequirement (инструмент даёт бонус через ResourceNodeConfig)
            var soMeta = new SerializedObject(metaComp);
            var reqProp = soMeta.FindProperty("_requiredItems");
            if (reqProp != null && reqProp.isArray) reqProp.ClearArray();
            var logicProp = soMeta.FindProperty("_logic");
            if (logicProp != null) logicProp.enumValueIndex = 0; // All (пустой = всегда разрешено)
            var dispProp = soMeta.FindProperty("_interactableDisplayName");
            if (dispProp != null) dispProp.stringValue = config != null ? config.NodeDisplayName : goName;
            soMeta.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(metaComp);

            var soNode = new SerializedObject(nodeComp);
            var cfgProp = soNode.FindProperty("_config");
            if (cfgProp != null) cfgProp.objectReferenceValue = config;
            var metaRefProp = soNode.FindProperty("_metaRequirement");
            if (metaRefProp != null) metaRefProp.objectReferenceValue = metaComp;
            soNode.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(nodeComp);

            // Дочерний твёрдый коллайдер + декоративный элемент по типу узла
            BuildNodeSubVisual(root.transform, visualKind, baseMat);

            // 3D-подпись над узлом (NodeSignTMP + Billboard)
            Transform signTr = root.transform.Find("NodeSignTMP");
            GameObject signGo = signTr != null ? signTr.gameObject : new GameObject("NodeSignTMP");
            signGo.transform.SetParent(root.transform, false);
            signGo.transform.localPosition = new Vector3(0f, 1.45f, 0f);
            signGo.transform.localRotation = Quaternion.identity;
            signGo.transform.localScale = new Vector3(1f / 1.3f, 1f / 1.3f, 1f / 1.3f);

            var tmp = signGo.GetComponent<TextMeshPro>();
            if (tmp == null) tmp = signGo.AddComponent<TextMeshPro>();
            if (sharedFont != null) tmp.font = sharedFont;
            int maxH = config != null ? config.MaxHarvests : 5;
            string title = config != null ? config.NodeDisplayName : goName;
            string actionVerb = config != null && config.GatherType == GatherType.Lambering
                ? "Рубить древесину"
                : config != null && config.GatherType == GatherType.Gathering
                    ? "Собирать ресурс"
                    : "Добывать руду";
            string toolLine = "";
            if (config != null && config.RequiredTool != null)
            {
                string toolName = config.RequiredToolDisplayName;
                toolLine = config.RequireToolStrictly
                    ? $"\n<size=58%><color=#FFD166>Нужен инструмент: {toolName}</color></size>"
                    : $"\n<size=58%><color=#B2C2D8>Бонус от: {toolName}</color></size>";
            }
            tmp.text = $"{title}\n<size=68%><color=#A8E6BE>[F] {actionVerb} ({maxH}/{maxH})</color></size>{toolLine}";
            tmp.fontSize = 2.5f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = labelColor;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            if (signGo.GetComponent<Billboard>() == null)
                signGo.AddComponent<Billboard>();

            EditorUtility.SetDirty(root);
        }

        private static void BuildNodeSubVisual(Transform root, NodeVisualKind kind, Material baseMat)
        {
            Transform subA = root.Find("NodeBodySolid");
            if (subA != null) UnityEngine.Object.DestroyImmediate(subA.gameObject);
            Transform subB = root.Find("NodeAccent");
            if (subB != null) UnityEngine.Object.DestroyImmediate(subB.gameObject);

            PrimitiveType mainPrim = kind == NodeVisualKind.Tree ? PrimitiveType.Cylinder : PrimitiveType.Sphere;
            var solidGo = GameObject.CreatePrimitive(mainPrim);
            solidGo.name = "NodeBodySolid";
            solidGo.transform.SetParent(root, false);

            var accentGo = GameObject.CreatePrimitive(kind == NodeVisualKind.Tree ? PrimitiveType.Sphere : PrimitiveType.Cube);
            accentGo.name = "NodeAccent";
            accentGo.transform.SetParent(root, false);
            var accentCol = accentGo.GetComponent<Collider>();
            if (accentCol != null) UnityEngine.Object.DestroyImmediate(accentCol);

            switch (kind)
            {
                case NodeVisualKind.OreVein:
                    solidGo.transform.localPosition = new Vector3(0f, 0.1f, 0f);
                    solidGo.transform.localRotation = Quaternion.Euler(12f, 25f, -8f);
                    solidGo.transform.localScale = new Vector3(0.95f, 0.75f, 0.85f);
                    accentGo.transform.localPosition = new Vector3(0.18f, 0.38f, -0.12f);
                    accentGo.transform.localRotation = Quaternion.Euler(28f, 40f, 15f);
                    accentGo.transform.localScale = new Vector3(0.48f, 0.55f, 0.48f);
                    break;

                case NodeVisualKind.Tree:
                    solidGo.transform.localPosition = new Vector3(0f, 0.25f, 0f);
                    solidGo.transform.localRotation = Quaternion.identity;
                    solidGo.transform.localScale = new Vector3(0.42f, 0.65f, 0.42f);
                    accentGo.transform.localPosition = new Vector3(0f, 0.92f, 0f);
                    accentGo.transform.localRotation = Quaternion.identity;
                    accentGo.transform.localScale = new Vector3(1.05f, 0.72f, 1.05f);
                    break;

                case NodeVisualKind.Crystal:
                    solidGo.transform.localPosition = new Vector3(-0.12f, 0.22f, 0.08f);
                    solidGo.transform.localRotation = Quaternion.Euler(18f, 10f, -15f);
                    solidGo.transform.localScale = new Vector3(0.45f, 0.95f, 0.45f);
                    accentGo.transform.localPosition = new Vector3(0.20f, 0.30f, -0.10f);
                    accentGo.transform.localRotation = Quaternion.Euler(-22f, 35f, 20f);
                    accentGo.transform.localScale = new Vector3(0.36f, 0.82f, 0.36f);
                    break;

                case NodeVisualKind.AntigravDeposit:
                    solidGo.transform.localPosition = new Vector3(0f, 0.35f, 0f);
                    solidGo.transform.localRotation = Quaternion.Euler(35f, 45f, 15f);
                    solidGo.transform.localScale = new Vector3(0.78f, 0.78f, 0.78f);
                    accentGo.transform.localPosition = new Vector3(0f, 0.62f, 0f);
                    accentGo.transform.localRotation = Quaternion.Euler(45f, 15f, 45f);
                    accentGo.transform.localScale = new Vector3(0.52f, 0.52f, 0.52f);
                    break;
            }

            if (baseMat != null)
            {
                var r1 = solidGo.GetComponent<MeshRenderer>();
                if (r1 != null) r1.sharedMaterial = baseMat;
                var r2 = accentGo.GetComponent<MeshRenderer>();
                if (r2 != null) r2.sharedMaterial = baseMat;
            }
        }
    }
}
#endif
