// T-COMP03: сборка архетипов, рецептов, чертежей, стола крафта компаньонов
// и размещение стола/компендиума у Миры в WorldScene_0_0.
// Меню: ProjectC/Companions/Progression/*

#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ProjectC.Companions;
using ProjectC.Crafting;
using ProjectC.Items;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectC.EditorTools.Companions
{
    public static class CompanionProgressionBuilder
    {
        public const string ArchetypeRoot = "Assets/_Project/Resources/Companions/Archetypes";
        public const string BlueprintRoot = "Assets/_Project/Resources/Items/Companions/Blueprints";
        public const string RecipeRoot = "Assets/_Project/Resources/Crafting/Recipes";
        public const string StationConfigPath = "Assets/_Project/Resources/Crafting/Stations/Station_CompanionWorkbench.asset";
        public const string StationPrefabPath = "Assets/_Project/Prefabs/Stations/Crafting/Station_CompanionWorkbench.prefab";
        public const string CompendiumItemPath = "Assets/_Project/Resources/Items/Companions/Item_Companion_Compendium.asset";
        public const string CompendiumPickupPath = "Assets/_Project/Prefabs/Companions/Pickup_Companion_Compendium.prefab";
        public const string WorldScenePath = "Assets/_Project/Scenes/World/WorldScene_0_0.unity";
        public const string RegistryPath = "Assets/_Project/Resources/Items/Data/ItemRegistry.asset";

        private const int CompendiumItemId = 2220;
        private const int BlueprintItemIdBase = 2221;

        // T-RECIPE-AUDIT: листовая сталь вместо слитка — слиток требует кузнечной цепочки
        // (железный слиток + оцинковка), а оцинкованный лист уже введён в игре.
        private const string SteelSheetPath = "Assets/_Project/Resources/Items/Item_Resources_Galvanized_Sheet_Steel.asset";
        private const string AntigravPath = "Assets/_Project/Resources/Items/Item_Antigrav_Antigrav.asset";
        private const string PurifiedAntigravPath = "Assets/_Project/Resources/Items/Item_Antigrav_Purified_Antigrav_AG-1.asset";
        private const string AntigravChipsPath = "Assets/_Project/Resources/Items/Item_Antigrav_Antigrav_Chips.asset";
        private const string AntigravCablePath = "Assets/_Project/Resources/Items/Item_Antigrav_Antigrav_Cable.asset";
        private const string CarbonCompositePath = "Assets/_Project/Resources/Items/Item_Antigrav_Carbon-Antigrav_Composite.asset";
        private const string AntigravSteelPath = "Assets/_Project/Resources/Items/Item_Antigrav_Antigrav_Steel_AGS-40.asset";

        private const string MaterialDir = "Assets/_Project/Materials/Companions";

        [MenuItem("ProjectC/Companions/Progression/1. Build Archetypes + Recipes", false, 650)]
        public static void BuildContent()
        {
            Directory.CreateDirectory(ArchetypeRoot);
            Directory.CreateDirectory(BlueprintRoot);
            Directory.CreateDirectory(RecipeRoot);

            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(RegistryPath);
            if (registry == null)
            {
                Debug.LogError("[CompanionProgression] ItemRegistry не найден.");
                return;
            }

            var companionItems = new List<CompanionItemData>();
            var archetypes = new List<CompanionArchetype>();
            var recipes = new List<RecipeData>();
            var blueprints = new List<ItemData>();

            for (int i = 0; i < CompanionRosterDefs.All.Length; i++)
            {
                var e = CompanionRosterDefs.All[i];
                string itemPath = CompanionRosterDefs.ItemRoot + "/Item_Companion_" + e.ShortName + ".asset";
                var item = AssetDatabase.LoadAssetAtPath<CompanionItemData>(itemPath);
                if (item == null)
                {
                    Debug.LogError($"[CompanionProgression] Нет предмета компаньона: {itemPath}. Сначала соберите 20 компаньонов.");
                    continue;
                }

                int tier = ResolveTier(e);
                int indexInKind = ResolveIndexInKind(e);

                var archetype = BuildArchetype(e, item, tier, indexInKind, i);
                archetypes.Add(archetype);
                companionItems.Add(item);

                var blueprint = BuildBlueprint(e, tier, i);
                blueprints.Add(blueprint);
                RegisterItem(registry, blueprint, BlueprintItemIdBase + i);

                var recipe = BuildRecipe(e, item, blueprint, tier, archetype);
                recipes.Add(recipe);
            }

            var compendium = BuildCompendium(recipes);
            RegisterItem(registry, compendium, CompendiumItemId);

            EditorUtility.SetDirty(registry);
            AssetDatabase.SaveAssets();
            Debug.Log($"[CompanionProgression] Готово: архетипов={archetypes.Count}, рецептов={recipes.Count}, " +
                      $"чертежей={blueprints.Count}, компендиум={compendium.name}");
        }

        [MenuItem("ProjectC/Companions/Progression/2. Build Station + Place In World", false, 651)]
        public static void BuildStationAndPlace()
        {
            var config = BuildStationConfig();
            var prefab = BuildStationPrefab(config);
            BuildCompendiumPickup();
            PlaceInWorld(prefab);
            AssetDatabase.SaveAssets();
            Debug.Log("[CompanionProgression] Стол компаньонов собран и размещён у Миры.");
        }

        [MenuItem("ProjectC/Companions/Progression/3. Build All", false, 652)]
        public static void BuildAll()
        {
            BuildContent();
            BuildStationAndPlace();
        }

        [MenuItem("ProjectC/Companions/Progression/4. Validate", false, 653)]
        public static void Validate()
        {
            var archetypes = Resources.LoadAll<CompanionArchetype>("Companions/Archetypes");
            var recipes = Resources.LoadAll<RecipeData>("Crafting/Recipes");
            int companionRecipes = 0;
            foreach (var r in recipes)
                if (r != null && r.Category == RecipeCategory.Companion) companionRecipes++;

            var config = AssetDatabase.LoadAssetAtPath<CraftingStationConfig>(StationConfigPath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StationPrefabPath);
            var compendium = AssetDatabase.LoadAssetAtPath<ItemData>(CompendiumItemPath);
            Debug.Log($"[CompanionProgression] Validate: archetypes={archetypes.Length}/20, " +
                      $"companionRecipes={companionRecipes}/20, config={(config != null)}, " +
                      $"prefab={(prefab != null)}, compendium={(compendium != null)}");
        }

        // ------------------------------------------------------------------
        // Archetypes
        // ------------------------------------------------------------------

        private static CompanionArchetype BuildArchetype(CompanionRosterEntry e, CompanionItemData item,
            int tier, int indexInKind, int order)
        {
            string path = ArchetypeRoot + "/CompanionArchetype_" + e.ShortName + ".asset";
            var archetype = AssetDatabase.LoadAssetAtPath<CompanionArchetype>(path);
            if (archetype == null)
            {
                archetype = ScriptableObject.CreateInstance<CompanionArchetype>();
                AssetDatabase.CreateAsset(archetype, path);
            }

            archetype.archetypeKey = e.Key;
            archetype.displayName = e.DisplayName;
            archetype.description = e.Description;
            archetype.kind = e.Kind;
            archetype.sortOrder = order;
            archetype.companionItem = item;
            archetype.hullColor = e.Hull;
            archetype.accentColor = e.Accent;
            archetype.glowColor = e.Glow;
            archetype.recipeTier = tier;
            archetype.craftSeconds = 20f + tier * 34f;
            archetype.requiredIntelligenceTier = Mathf.Max(0, tier - 1);
            archetype.statWeights = BuildWeights(e.Kind, indexInKind);

            EditorUtility.SetDirty(archetype);
            return archetype;
        }

        private static CompanionStatWeight[] BuildWeights(CompanionKind kind, int index)
        {
            CompanionStatId[] stats;
            if (kind == CompanionKind.Flying)
            {
                if (index <= 2)
                    stats = new[] { CompanionStatId.MoveSpeed, CompanionStatId.LootChance, CompanionStatId.Intelligence,
                        CompanionStatId.CraftSpeed, CompanionStatId.CompanionPower, CompanionStatId.MaxHealth };
                else if (index <= 4)
                    stats = new[] { CompanionStatId.CraftSpeed, CompanionStatId.Intelligence, CompanionStatId.CompanionPower,
                        CompanionStatId.MoveSpeed, CompanionStatId.HealthRegen, CompanionStatId.Armor };
                else if (index <= 6)
                    stats = new[] { CompanionStatId.Damage, CompanionStatId.Dexterity, CompanionStatId.LootChance,
                        CompanionStatId.MoveSpeed, CompanionStatId.MaxHealth, CompanionStatId.ShipSpeed };
                else if (index <= 8)
                    stats = new[] { CompanionStatId.HealthRegen, CompanionStatId.MaxHealth, CompanionStatId.Armor,
                        CompanionStatId.CraftSpeed, CompanionStatId.FuelEfficiency, CompanionStatId.HullRepair };
                else
                    stats = new[] { CompanionStatId.Intelligence, CompanionStatId.CompanionPower, CompanionStatId.ShipSpeed,
                        CompanionStatId.HullMax, CompanionStatId.MoveSpeed, CompanionStatId.LootChance };
            }
            else
            {
                if (index <= 2)
                    stats = new[] { CompanionStatId.Armor, CompanionStatId.MaxHealth, CompanionStatId.HealthRegen,
                        CompanionStatId.Strength, CompanionStatId.HullRepair, CompanionStatId.ShipArmor };
                else if (index <= 4)
                    stats = new[] { CompanionStatId.MoveSpeed, CompanionStatId.LootChance, CompanionStatId.Dexterity,
                        CompanionStatId.CargoCapacity, CompanionStatId.FuelEfficiency, CompanionStatId.CompanionPower };
                else if (index <= 6)
                    stats = new[] { CompanionStatId.Damage, CompanionStatId.Strength, CompanionStatId.Armor,
                        CompanionStatId.MaxHealth, CompanionStatId.MoveSpeed, CompanionStatId.HullRepair };
                else if (index <= 8)
                    stats = new[] { CompanionStatId.CraftSpeed, CompanionStatId.Intelligence, CompanionStatId.HealthRegen,
                        CompanionStatId.HullMax, CompanionStatId.FuelEfficiency, CompanionStatId.CargoCapacity };
                else
                    stats = new[] { CompanionStatId.ShipArmor, CompanionStatId.HullRepair, CompanionStatId.HullMax,
                        CompanionStatId.Strength, CompanionStatId.CargoCapacity, CompanionStatId.Armor };
            }

            int[] weights = { 34, 28, 20, 14, 10, 6 };
            var result = new CompanionStatWeight[stats.Length];
            for (int i = 0; i < stats.Length; i++)
                result[i] = new CompanionStatWeight { stat = stats[i], weight = weights[i] };
            return result;
        }

        private static int ResolveTier(CompanionRosterEntry e)
        {
            int index = ResolveIndexInKind(e);
            return Mathf.Clamp((index - 1) / 2 + 1, 1, 5);
        }

        private static int ResolveIndexInKind(CompanionRosterEntry e)
        {
            int n = 0;
            for (int i = 0; i < CompanionRosterDefs.All.Length; i++)
            {
                var other = CompanionRosterDefs.All[i];
                if (other.Kind != e.Kind) continue;
                n++;
                if (other.Key == e.Key) return n;
            }
            return 1;
        }

        // ------------------------------------------------------------------
        // Recipes / blueprints
        // ------------------------------------------------------------------

        private static ItemData BuildBlueprint(CompanionRosterEntry e, int tier, int order)
        {
            string path = BlueprintRoot + "/Item_CompanionBlueprint_" + e.ShortName + ".asset";
            var blueprint = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (blueprint == null)
            {
                blueprint = ScriptableObject.CreateInstance<ItemData>();
                AssetDatabase.CreateAsset(blueprint, path);
            }

            blueprint.itemName = $"Чертёж: {e.DisplayName}";
            blueprint.description = $"Схема сборки компаньона «{e.DisplayName}» (T{tier}). " +
                                    "Изучите, чтобы открыть рецепт на столе сборки компаньонов.";
            blueprint.itemType = ItemType.Tech;
            blueprint.maxStack = 1;
            blueprint.weightKg = 0.2f;
            blueprint.basePrice = 300 * tier;
            blueprint.icon = AssetDatabase.LoadAssetAtPath<CompanionItemData>(
                CompanionRosterDefs.ItemRoot + "/Item_Companion_" + e.ShortName + ".asset")?.icon;
            EditorUtility.SetDirty(blueprint);
            return blueprint;
        }

        private static RecipeData BuildRecipe(CompanionRosterEntry e, CompanionItemData item,
            ItemData blueprint, int tier, CompanionArchetype archetype)
        {
            string path = RecipeRoot + "/Recipe_Companion_" + e.ShortName + ".asset";
            var recipe = AssetDatabase.LoadAssetAtPath<RecipeData>(path);
            if (recipe == null)
            {
                recipe = ScriptableObject.CreateInstance<RecipeData>();
                AssetDatabase.CreateAsset(recipe, path);
            }

            var ingredients = BuildIngredients(tier);
            var outputs = new[] { new RecipeOutput { item = item, quantity = 1 } };
            recipe.ConfigureForEditor(
                recipeId: "recipe_companion_" + e.Key.ToLowerInvariant(),
                displayName: $"Собрать: {e.DisplayName} (T{tier})",
                description: $"{e.Description}\n\nТир рецепта: {tier}. Редкость результата роллится от INT; " +
                             "минимум — тир рецепта. Чем выше INT, тем больше шанс эпического/легендарного экземпляра.",
                icon: blueprint.icon,
                category: RecipeCategory.Companion,
                ingredients: ingredients,
                outputs: outputs,
                craftSeconds: archetype.craftSeconds,
                unlockType: RecipeKnowledgeUnlockType.Blueprint,
                unlockId: blueprint.name,
                unlockDescription: $"Найдите «{blueprint.itemName}» или изучите Компендиум компаньонов.",
                requiredIntTier: Mathf.Max(0, tier - 1),
                unlockItem: blueprint,
                customIntXp: 40f * tier);
            EditorUtility.SetDirty(recipe);
            return recipe;
        }

        private static RecipeIngredient[] BuildIngredients(int tier)
        {
            var steel = Load<ItemData>(SteelSheetPath);
            var antigrav = Load<ItemData>(AntigravPath);
            var purified = Load<ItemData>(PurifiedAntigravPath);
            var chips = Load<ItemData>(AntigravChipsPath);
            var cable = Load<ItemData>(AntigravCablePath);
            var carbon = Load<ItemData>(CarbonCompositePath);
            var agSteel = Load<ItemData>(AntigravSteelPath);

            switch (tier)
            {
                case 1:
                    return new[]
                    {
                        Ingredient(antigrav, 20), Ingredient(steel, 8), Ingredient(chips, 4), Ingredient(cable, 2),
                    };
                case 2:
                    return new[]
                    {
                        Ingredient(antigrav, 45), Ingredient(steel, 16), Ingredient(chips, 9),
                        Ingredient(cable, 4), Ingredient(carbon, 2),
                    };
                case 3:
                    return new[]
                    {
                        Ingredient(purified, 90), Ingredient(steel, 30), Ingredient(chips, 18),
                        Ingredient(cable, 8), Ingredient(carbon, 5), Ingredient(agSteel, 2),
                    };
                case 4:
                    return new[]
                    {
                        Ingredient(purified, 180), Ingredient(steel, 60), Ingredient(chips, 35),
                        Ingredient(cable, 15), Ingredient(carbon, 10), Ingredient(agSteel, 5),
                    };
                default:
                    return new[]
                    {
                        Ingredient(purified, 360), Ingredient(steel, 120), Ingredient(chips, 70),
                        Ingredient(cable, 30), Ingredient(carbon, 20), Ingredient(agSteel, 10),
                    };
            }
        }

        private static RecipeIngredient Ingredient(ItemData item, int quantity)
        {
            return new RecipeIngredient { item = item, quantity = quantity };
        }

        private static ItemData BuildCompendium(List<RecipeData> recipes)
        {
            var compendium = AssetDatabase.LoadAssetAtPath<ItemData>(CompendiumItemPath);
            if (compendium == null)
            {
                compendium = ScriptableObject.CreateInstance<ItemData>();
                AssetDatabase.CreateAsset(compendium, CompendiumItemPath);
            }

            compendium.itemName = "Компендиум компаньонов «Орбита»";
            compendium.description = "Архив всех 20 базовых схем компаньонов. При подборе открывает " +
                                     "все рецепты стола сборки. Редкость и характеристики каждого крафта роллятся заново.";
            compendium.itemType = ItemType.Tech;
            compendium.maxStack = 1;
            compendium.weightKg = 0.6f;
            compendium.basePrice = 5000;
            compendium.unlocksKnowledgeOnPickup = recipes.ToArray();
            EditorUtility.SetDirty(compendium);
            return compendium;
        }

        // ------------------------------------------------------------------
        // Station config / prefab
        // ------------------------------------------------------------------

        private static CraftingStationConfig BuildStationConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<CraftingStationConfig>(StationConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<CraftingStationConfig>();
                AssetDatabase.CreateAsset(config, StationConfigPath);
            }

            var recipes = new List<RecipeData>();
            var loaded = Resources.LoadAll<RecipeData>("Crafting/Recipes");
            for (int i = 0; i < loaded.Length; i++)
                if (loaded[i] != null && loaded[i].Category == RecipeCategory.Companion)
                    recipes.Add(loaded[i]);
            recipes.Sort((a, b) => string.CompareOrdinal(a.DisplayName, b.DisplayName));

            config.ConfigureForEditor(
                displayName: "Стол сборки компаньонов «Орбита»",
                description: "Сборка дронов и наземных роботов из антигравия, стали и композитных компонентов. " +
                             "Редкость и характеристики каждого компаньона роллятся заново.",
                icon: null,
                stationType: StationType.CompanionBench,
                allowedRecipes: recipes,
                craftSpeedMultiplier: 1.0f,
                interactRadius: 4.5f);

            config.ConfigureAudioForEditor(
                Resources.Load<AudioClip>("Audio/Crafting/Crafting_Open_TechLab"),
                Resources.Load<AudioClip>("Audio/Crafting/Crafting_Work_TechLab"));
            EditorUtility.SetDirty(config);
            return config;
        }

        private static GameObject BuildStationPrefab(CraftingStationConfig config)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StationPrefabPath) ?? "Assets/_Project/Prefabs/Stations/Crafting");
            var metal = EnsureMaterial("M_CompanionBench_Metal", new Color(0.16f, 0.18f, 0.22f), 0.75f, 0.55f);
            var accent = EnsureMaterial("M_CompanionBench_Accent", new Color(0.72f, 0.38f, 0.10f), 0.55f, 0.45f);
            var glow = EnsureMaterial("M_CompanionBench_Glow", new Color(0.10f, 0.55f, 0.72f), 0.2f, 0.9f,
                new Color(0.35f, 2.2f, 3.2f, 1f));

            var previous = SceneManager.GetActiveScene();
            var temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(temp);
            GameObject root = null;
            try
            {
                root = new GameObject("Station_CompanionWorkbench");
                SceneManager.MoveGameObjectToScene(root, temp);

                var collider = root.AddComponent<BoxCollider>();
                collider.isTrigger = true;
                collider.center = new Vector3(0f, 1.2f, 0f);
                collider.size = new Vector3(3.4f, 2.4f, 2.6f);

                root.AddComponent<Unity.Netcode.NetworkObject>();
                var station = root.AddComponent<CraftingStation>();
                var so = new SerializedObject(station);
                so.FindProperty("_config").objectReferenceValue = config;
                so.ApplyModifiedPropertiesWithoutUndo();

                var model = new GameObject("Model");
                model.transform.SetParent(root.transform, false);

                Primitive(PrimitiveType.Cylinder, model.transform, "BASE_Dais", new Vector3(0f, 0.10f, 0f),
                    new Vector3(2.4f, 0.10f, 2.4f), metal);
                Primitive(PrimitiveType.Cylinder, model.transform, "BASE_Pedestal", new Vector3(0f, 0.50f, 0f),
                    new Vector3(0.9f, 0.40f, 0.9f), metal);
                Primitive(PrimitiveType.Cube, model.transform, "MECH_Cradle", new Vector3(0f, 1.0f, 0f),
                    new Vector3(1.0f, 0.18f, 1.0f), accent);

                // Кольцо из 8 сегментов.
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI * 2f / 8f;
                    var p = new Vector3(Mathf.Cos(a) * 1.35f, 1.28f, Mathf.Sin(a) * 1.35f);
                    var seg = Primitive(PrimitiveType.Cube, model.transform, "RING_Segment_" + i, p,
                        new Vector3(0.55f, 0.08f, 0.12f), glow);
                    seg.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                }

                for (int i = 0; i < 3; i++)
                {
                    float a = i * Mathf.PI * 2f / 3f + Mathf.PI / 6f;
                    var p = new Vector3(Mathf.Cos(a) * 1.45f, 0.85f, Mathf.Sin(a) * 1.45f);
                    Primitive(PrimitiveType.Cube, model.transform, "PYLON_" + i, p,
                        new Vector3(0.16f, 1.55f, 0.16f), metal);
                    Primitive(PrimitiveType.Cube, model.transform, "PYLON_Glyph_" + i, p + Vector3.up * 0.35f,
                        new Vector3(0.20f, 0.35f, 0.06f), glow);
                }

                Primitive(PrimitiveType.Sphere, model.transform, "MECH_Core", new Vector3(0f, 1.62f, 0f),
                    Vector3.one * 0.42f, glow);

                var lightGo = new GameObject("GlowLight");
                lightGo.transform.SetParent(root.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 1.5f, 0f);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(0.25f, 0.9f, 1f);
                light.range = 5f;
                light.intensity = 1.4f;
                light.shadows = LightShadows.None;

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, StationPrefabPath);
                Object.DestroyImmediate(root);
                root = null;
                EditorSceneManager.CloseScene(temp, true);
                if (previous.IsValid()) SceneManager.SetActiveScene(previous);
                return prefab;
            }
            finally
            {
                if (root != null) Object.DestroyImmediate(root);
                if (temp.IsValid()) EditorSceneManager.CloseScene(temp, true);
                if (previous.IsValid()) SceneManager.SetActiveScene(previous);
            }
        }

        private static void BuildCompendiumPickup()
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemData>(CompendiumItemPath);
            if (item == null) return;

            var metal = EnsureMaterial("M_CompanionBench_Metal", new Color(0.16f, 0.18f, 0.22f), 0.75f, 0.55f);
            var glow = EnsureMaterial("M_CompanionBench_Glow", new Color(0.10f, 0.55f, 0.72f), 0.2f, 0.9f,
                new Color(0.35f, 2.2f, 3.2f, 1f));
            var accent = EnsureMaterial("M_CompanionBench_Accent", new Color(0.72f, 0.38f, 0.10f), 0.55f, 0.45f);

            var previous = SceneManager.GetActiveScene();
            var temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(temp);
            GameObject root = null;
            try
            {
                root = new GameObject("Pickup_Companion_Compendium");
                SceneManager.MoveGameObjectToScene(root, temp);

                var pickup = root.AddComponent<PickupItem>();
                pickup.itemData = item;
                pickup.itemId = CompendiumItemId;
                pickup.quantity = 1;
                pickup.interactionRadius = 3f;
                pickup.floatSpeed = 0.9f;
                pickup.floatAmplitude = 0.10f;

                var collider = root.AddComponent<SphereCollider>();
                collider.isTrigger = true;
                collider.radius = 0.8f;
                collider.center = new Vector3(0f, 0.45f, 0f);

                var slab = Primitive(PrimitiveType.Cube, root.transform, "VISUAL_Slab",
                    new Vector3(0f, 0.55f, 0f), new Vector3(0.55f, 0.72f, 0.08f), metal);
                slab.transform.localRotation = Quaternion.Euler(0f, 0f, 8f);
                Primitive(PrimitiveType.Cube, root.transform, "VISUAL_Trim",
                    new Vector3(0f, 0.55f, -0.045f), new Vector3(0.48f, 0.08f, 0.02f), glow);
                Primitive(PrimitiveType.Cube, root.transform, "VISUAL_Seal",
                    new Vector3(0f, 0.30f, -0.045f), new Vector3(0.18f, 0.18f, 0.02f), accent);

                var lightGo = new GameObject("GlowLight");
                lightGo.transform.SetParent(root.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 0.7f, 0f);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(0.25f, 0.85f, 1f);
                light.range = 2.5f;
                light.intensity = 0.9f;
                light.shadows = LightShadows.None;

                PrefabUtility.SaveAsPrefabAsset(root, CompendiumPickupPath);
                Object.DestroyImmediate(root);
                root = null;
                EditorSceneManager.CloseScene(temp, true);
                if (previous.IsValid()) SceneManager.SetActiveScene(previous);
            }
            finally
            {
                if (root != null) Object.DestroyImmediate(root);
                if (temp.IsValid()) EditorSceneManager.CloseScene(temp, true);
                if (previous.IsValid()) SceneManager.SetActiveScene(previous);
            }
        }

        private static void PlaceInWorld(GameObject stationPrefab)
        {
            Scene world = SceneManager.GetSceneByPath(WorldScenePath);
            bool opened = false;
            if (!world.IsValid() || !world.isLoaded)
            {
                world = EditorSceneManager.OpenScene(WorldScenePath, OpenSceneMode.Additive);
                opened = true;
            }

            var worldRoot = FindInScene(world, "WorldRoot_0_0")?.transform;
            if (worldRoot == null)
            {
                Debug.LogError("[CompanionProgression] WorldRoot_0_0 не найден в WorldScene_0_0.");
                return;
            }

            var existingStation = FindInScene(world, "Station_CompanionWorkbench");
            if (existingStation == null && stationPrefab != null)
            {
                var station = (GameObject)PrefabUtility.InstantiatePrefab(stationPrefab, world);
                station.name = "Station_CompanionWorkbench";
                station.transform.SetParent(worldRoot, true);
                station.transform.position = new Vector3(40034.6f, 2481.59f, 40106.8f);
                station.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            }
            else if (existingStation != null)
            {
                existingStation.transform.position = new Vector3(40034.6f, 2481.59f, 40106.8f);
                existingStation.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            }

            var existingPickup = FindInScene(world, "Pickup_Companion_Compendium");
            if (existingPickup == null)
            {
                var pickupPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CompendiumPickupPath);
                if (pickupPrefab != null)
                {
                    var pickup = (GameObject)PrefabUtility.InstantiatePrefab(pickupPrefab, world);
                    pickup.name = "Pickup_Companion_Compendium";
                    pickup.transform.SetParent(worldRoot, true);
                    pickup.transform.position = new Vector3(40033.6f, 2481.45f, 40114.8f);
                }
            }
            else
            {
                existingPickup.transform.position = new Vector3(40033.6f, 2481.45f, 40114.8f);
            }

            EditorSceneManager.MarkSceneDirty(world);
            EditorSceneManager.SaveScene(world);
            if (opened && SceneManager.GetSceneByPath(WorldScenePath).IsValid())
            {
                // Оставляем сцену открытой: так пользователь сразу видит изменения.
            }
        }

        private static GameObject FindInScene(Scene scene, string name)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var found = FindRecursive(root.transform, name);
                if (found != null) return found.gameObject;
            }
            return null;
        }

        private static Transform FindRecursive(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var found = FindRecursive(t.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        // ------------------------------------------------------------------

        private static GameObject Primitive(PrimitiveType type, Transform parent, string name,
            Vector3 localPos, Vector3 localScale, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            var renderer = go.GetComponent<Renderer>();
            if (renderer != null) renderer.sharedMaterial = material;
            return go;
        }

        private static Material EnsureMaterial(string name, Color baseColor, float metallic, float smoothness,
            Color? emission = null)
        {
            Directory.CreateDirectory(MaterialDir);
            string path = MaterialDir + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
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

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
                Debug.LogWarning($"[CompanionProgression] Ассет не найден: {path}");
            return asset;
        }

        private static void RegisterItem(ItemRegistry registry, ItemData item, int wantedId)
        {
            if (registry == null || item == null) return;
            var entries = registry.GetEntries();
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].item == item) return;

            int id = wantedId;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].id == id && entries[i].item != item)
                {
                    Debug.LogWarning($"[CompanionProgression] id {id} занят — беру свободный для {item.itemName}.");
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
    }
}
#endif
