// =====================================================================================
// CraftingContentBuilder.cs — идемпотентный генератор контента крафт-системы (T-CRAFT-REV01)
// =====================================================================================
// Создаёт и настраивает:
//   1) 28 рецептов (RecipeData) в Assets/_Project/Resources/Crafting/Recipes/
//      (сплавы, надеваемое оружие, надеваемая броня/одежда, импланты, гранаты, ключ корабля)
//   2) 4 конфига специализированных крафт-станций в Assets/_Project/Resources/Crafting/Stations/
//   3) Связи предметов-источников знаний (unlocksKnowledgeOnPickup) и квеста-испытания
//   4) Тестового NPC Мастера Игнатия (NpcDefinition + DialogTree с кнопками изучения каждого
//      рецепта, всех рецептов, сброса знаний и выдачи тестовых ресурсов)
//   5) Размещение 4 крафт-столов, исследовательского стенда (KnowledgeRevealTrigger) и
//      Мастера Игнатия рядом с NPC [Mira] в WorldScene_0_0 + ребейк каталога Floating Origin.
// =====================================================================================

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectC.Crafting;
using ProjectC.Dialogue;
using ProjectC.Factions;
using ProjectC.Items;
using ProjectC.Knowledge;
using ProjectC.Quests;
using ProjectC.UI;

namespace ProjectC.EditorTools.Crafting
{
    public static class CraftingContentBuilder
    {
        private const string RecipesDir = "Assets/_Project/Resources/Crafting/Recipes";
        private const string StationsDir = "Assets/_Project/Resources/Crafting/Stations";
        private const string NpcDefDir = "Assets/_Project/Quests/Data/Npcs";
        private const string DialogDir = "Assets/_Project/Quests/Data/Dialogs";
        private const string QuestsDir = "Assets/_Project/Quests/Data/Quests";
        private const string WorldScenePath = "Assets/_Project/Scenes/World/WorldScene_0_0.unity";
        private const string BootstrapScenePath = "Assets/_Project/Scenes/BootstrapScene.unity";

        private sealed class RecipeSpec
        {
            public string AssetFileName;
            public string RecipeId;
            public string DisplayName;
            public string Description;
            public RecipeCategory Category;
            public string OutputItemPath;
            public int OutputQty = 1;
            public (string itemPath, int qty)[] Ingredients;
            public float CraftSeconds;
            public int RequiredIntTier;
            public float CustomIntXp;
            public RecipeKnowledgeUnlockType UnlockType;
            public string UnlockId;
            public string UnlockDesc;
            public string UnlockItemPath;
            public string StationGroup; // "workbench", "weapons", "armor", "tech"
        }

        [MenuItem("ProjectC/Crafting/Build All Crafting Content & Place Near Mira (Idempotent)", priority = 200)]
        public static void BuildAllMenu()
        {
            string report = ExecuteBuildAll();
            Debug.Log("[CraftingContentBuilder] " + report);
        }

        public static string ExecuteBuildAll()
        {
            EnsureDirectory(RecipesDir);
            EnsureDirectory(StationsDir);
            EnsureDirectory(NpcDefDir);
            EnsureDirectory(DialogDir);
            EnsureDirectory(QuestsDir);

            var specs = GetRecipeSpecs();
            var createdRecipes = new Dictionary<string, RecipeData>();
            var byGroup = new Dictionary<string, List<RecipeData>>
            {
                ["workbench"] = new List<RecipeData>(),
                ["weapons"] = new List<RecipeData>(),
                ["armor"] = new List<RecipeData>(),
                ["tech"] = new List<RecipeData>(),
            };

            // 1. Создаём или обновляем все RecipeData
            foreach (var s in specs)
            {
                var r = BuildOrUpdateRecipe(s);
                if (r != null)
                {
                    createdRecipes[s.RecipeId] = r;
                    if (byGroup.TryGetValue(s.StationGroup, out var list))
                        list.Add(r);
                }
            }

            // 2. Создаём или обновляем 4 основных конфига крафт-столов (+ Station_Shipyard)
            var stWorkbench = BuildOrUpdateStation(
                "Station_CraftingTable.asset",
                "Инженерный Верстак и Плавильня",
                "Переплавка руды, выплавка бронзовых, стальных и композитных слитков, сборка базового инструмента и ключей.",
                StationType.CraftingTable,
                byGroup["workbench"],
                1.0f,
                4.5f);

            var stWeapons = BuildOrUpdateStation(
                "Station_WeaponsmithAnvil.asset",
                "Оружейная Наковальня Примума",
                "Ковка и сборка холодного, стрелкового и антигравиевого оружия. Случайные боевые бонусы и редкость растут от ИНТ.",
                StationType.Forge,
                byGroup["weapons"],
                1.15f,
                4.5f);

            var stArmor = BuildOrUpdateStation(
                "Station_ArmorsmithBench.asset",
                "Бронная и Портняжная Мастерская",
                "Изготовление надеваемых шлемов, кирас, наручей, поножей, ботинок и инженерных ранцев из тканей и бронеплит.",
                StationType.Loom,
                byGroup["armor"],
                1.15f,
                4.5f);

            var stTech = BuildOrUpdateStation(
                "Station_TechLab.asset",
                "Лаборатория Имплантов и Антиграва",
                "Сборка персонажных нейро-имплантов, сенсорных модулей и гранат на базе антигравиевых чипов и кристаллов.",
                StationType.Alchemy,
                byGroup["tech"],
                1.25f,
                4.5f);

            if (createdRecipes.TryGetValue("recipe_ship_key_light", out var shipKeyRec))
            {
                BuildOrUpdateStation(
                    "Station_Shipyard.asset",
                    "Корабельный Стапель",
                    "Синтез и калибровка корабельных ключей-стержней.",
                    StationType.Shipyard,
                    new List<RecipeData> { shipKeyRec },
                    1.0f,
                    4.5f);
            }

            // 3. Создаём проверочный квест с наградой QuestUnlockType.Recipe и NPC Мастера Игнатия с диалогом
            var sampleQuest = BuildOrUpdateCraftingQuest(createdRecipes);
            var ignatiusDef = BuildOrUpdateMasterIgnatiusAssets(createdRecipes, specs, sampleQuest);

            AssetDatabase.SaveAssets();
            RecipeClientRegistry.Reload();

            // 4. Обновляем CraftingServer.baseRecipes в BootstrapScene
            UpdateBootstrapCraftingServer(createdRecipes.Values);

            // 5. Размещаем 4 крафт-стола, стенд знаний и NPC Мастера Игнатия рядом с [Mira] в WorldScene_0_0
            string placementInfo = PlaceStationsAndMasterNearMira(
                stWorkbench, stWeapons, stArmor, stTech, ignatiusDef, createdRecipes);

            // 6. Обновляем QuestDatabase
            ProjectC.Quests.Editor.QuestDatabaseAutoDiscover.Rescan();
            AssetDatabase.SaveAssets();

            // 7. Запускаем 1-клик ребейк каталога Floating Origin
            string foReport = ProjectC.EditorTools.FloatingOrigin.BakePilotSceneCatalog.RunOneClickRebake();

            return $"Готово: рецептов={createdRecipes.Count}, столов=4, {placementInfo} | FO: {foReport}";
        }

        private static List<RecipeSpec> GetRecipeSpecs()
        {
            return new List<RecipeSpec>
            {
                // ================= СТОЛ 1: ИНЖЕНЕРНЫЙ ВЕРСТАК И ПЛАВИЛЬНЯ =================
                new RecipeSpec
                {
                    AssetFileName = "Recipe_CopperIngot.asset",
                    RecipeId = "recipe_copper_ingot",
                    DisplayName = "Медный слиток",
                    Description = "Выплавка очищенного медного слитка для проводки, латунных листов и бронзового литья.",
                    Category = RecipeCategory.Material,
                    OutputItemPath = "Assets/_Project/Resources/Crafting/Recipes/Item_Медный_слиток.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Items/Item_Resources_Медный_слиток.asset", 2),
                    },
                    CraftSeconds = 6f,
                    RequiredIntTier = 0,
                    CustomIntXp = 15f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия рядом с Мирой или у исследовательского стенда",
                    StationGroup = "workbench"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_IronIngot.asset",
                    RecipeId = "recipe_iron_ingot",
                    DisplayName = "Железный слиток",
                    Description = "Переплавка чернового железа в конструкционный слиток для кузнечных и слесарных работ.",
                    Category = RecipeCategory.Material,
                    OutputItemPath = "Assets/_Project/Resources/Crafting/Recipes/Item_Железный_слиток.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Items/Item_Resources_Железный_слиток.asset", 2),
                    },
                    CraftSeconds = 6f,
                    RequiredIntTier = 0,
                    CustomIntXp = 15f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия рядом с Мирой или у исследовательского стенда",
                    StationGroup = "workbench"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_BronzeIngot.asset",
                    RecipeId = "recipe_bronze_ingot",
                    DisplayName = "Бронзовый кузнечный слиток",
                    Description = "Корабельная оловянистая бронза, устойчивая к влажности облачных ярусов. Основа бронзового оружия и кирас.",
                    Category = RecipeCategory.Material,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Bronze_Ingot.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Items/Item_Resources_Медный_слиток.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Resources_Brass_Sheet.asset", 1),
                    },
                    CraftSeconds = 8f,
                    RequiredIntTier = 0,
                    CustomIntXp = 25f,
                    UnlockType = RecipeKnowledgeUnlockType.Blueprint,
                    UnlockId = "Item_Resources_Brass_Sheet",
                    UnlockDesc = "У Мастера Игнатия или при получении Латунного листа (Brass Sheet)",
                    UnlockItemPath = "Assets/_Project/Resources/Items/Item_Resources_Brass_Sheet.asset",
                    StationGroup = "workbench"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_SteelIngot.asset",
                    RecipeId = "recipe_steel_ingot",
                    DisplayName = "Стальной кузнечный слиток",
                    Description = "Высокоуглеродистая инструментальная сталь Примума для ковки клинков и тяжёлых лат.",
                    Category = RecipeCategory.Material,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Steel_Ingot.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Items/Item_Resources_Железный_слиток.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Resources_Galvanized_Sheet_Steel.asset", 1),
                    },
                    CraftSeconds = 10f,
                    RequiredIntTier = 1,
                    CustomIntXp = 35f,
                    UnlockType = RecipeKnowledgeUnlockType.Blueprint,
                    UnlockId = "Item_Resources_Galvanized_Sheet_Steel",
                    UnlockDesc = "У Мастера Игнатия или при получении Оцинкованного стального листа",
                    UnlockItemPath = "Assets/_Project/Resources/Items/Item_Resources_Galvanized_Sheet_Steel.asset",
                    StationGroup = "workbench"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_CompositeIngot.asset",
                    RecipeId = "recipe_composite_ingot",
                    DisplayName = "Композитный кузнечный слиток",
                    Description = "Спечённый пакет из стали, углеволокна и полимера Plexi-AG для высокотехнологичной брони и оружия.",
                    Category = RecipeCategory.Material,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Composite_Ingot.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Steel_Ingot.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Food_Technical_Carbon_Fiber.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Resources_Polymer_Sheet_Plexi-AG.asset", 1),
                    },
                    CraftSeconds = 12f,
                    RequiredIntTier = 2,
                    CustomIntXp = 50f,
                    UnlockType = RecipeKnowledgeUnlockType.Blueprint,
                    UnlockId = "Item_Food_Technical_Carbon_Fiber",
                    UnlockDesc = "У Мастера Игнатия или при получении Технического углеволокна",
                    UnlockItemPath = "Assets/_Project/Resources/Items/Item_Food_Technical_Carbon_Fiber.asset",
                    StationGroup = "workbench"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_ShipKeyLight.asset",
                    RecipeId = "recipe_ship_key_light",
                    DisplayName = "Ключ-стержень малого судна",
                    Description = "Резонансный пусковой стержень для активации штурвала малого небесного корабля.",
                    Category = RecipeCategory.Ship,
                    OutputItemPath = "Assets/_Project/Resources/Items/Key_light_ship.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Crafting/Recipes/Item_Железный_слиток.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Resources_Crystals.asset", 1),
                    },
                    CraftSeconds = 15f,
                    RequiredIntTier = 1,
                    CustomIntXp = 45f,
                    UnlockType = RecipeKnowledgeUnlockType.QuestReward,
                    UnlockId = "quest_craft_apprentice",
                    UnlockDesc = "Награда за квест Мастера Игнатия или обучение у него",
                    StationGroup = "workbench"
                },

                // ================= СТОЛ 2: ОРУЖЕЙНАЯ НАКОВАЛЬНЯ ПРИМУМА =================
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Wpn_Knife_Steel.asset",
                    RecipeId = "recipe_wpn_knife_steel",
                    DisplayName = "Стальной нож разведчика",
                    Description = "Лёгкий сбалансированный клинок ближнего боя с рукоятью, обтянутой ременной кожей.",
                    Category = RecipeCategory.Weapon,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Weapons/Weapon_KNIFE_01_STEEL.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Items/Item_Resources_Железный_слиток.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Standard_Leather_Belt.asset", 1),
                    },
                    CraftSeconds = 8f,
                    RequiredIntTier = 0,
                    CustomIntXp = 30f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Оружие) или у стенда чертежей",
                    StationGroup = "weapons"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Wpn_Sword_Steel.asset",
                    RecipeId = "recipe_wpn_sword_steel",
                    DisplayName = "Пехотный стальной меч",
                    Description = "Уставной одноручный клинок городской стражи Примума. Отличное сочетание скорости и базового урона.",
                    Category = RecipeCategory.Weapon,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Weapons/Weapon_SWORD_01_STEEL.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Steel_Ingot.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Standard_Leather_Belt.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Steel_Rivets.asset", 1),
                    },
                    CraftSeconds = 10f,
                    RequiredIntTier = 1,
                    CustomIntXp = 40f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Оружие)",
                    StationGroup = "weapons"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Wpn_Axe_Bronze.asset",
                    RecipeId = "recipe_wpn_axe_bronze",
                    DisplayName = "Бронзовый абордажный топор",
                    Description = "Тяжёлый топор на тиковом древке для пробивания палубных переборок и доспехов.",
                    Category = RecipeCategory.Weapon,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Weapons/Weapon_AXE_03_BRONZE.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Bronze_Ingot.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Resources_Teak_Beam.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Steel_Rivets.asset", 1),
                    },
                    CraftSeconds = 10f,
                    RequiredIntTier = 1,
                    CustomIntXp = 40f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Оружие)",
                    StationGroup = "weapons"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Wpn_Rapier_Composite.asset",
                    RecipeId = "recipe_wpn_rapier_composite",
                    DisplayName = "Композитная дуэльная рапира",
                    Description = "Элегантное колющее оружие офицеров флота из упругого композита с повышенным шансом критического удара.",
                    Category = RecipeCategory.Weapon,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Weapons/Weapon_RAPIER_02_COMPOSITE.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Composite_Ingot.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Food_Steel_Frame_Rib.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Copper_Wire_Coil.asset", 1),
                    },
                    CraftSeconds = 12f,
                    RequiredIntTier = 2,
                    CustomIntXp = 55f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Оружие)",
                    StationGroup = "weapons"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Wpn_Gsword_Steel.asset",
                    RecipeId = "recipe_wpn_gsword_steel",
                    DisplayName = "Двуручный меч стражи Примума",
                    Description = "Массивный двуручный клинок из кованой стали Примума, способный сокрушать тяжёлую броню.",
                    Category = RecipeCategory.Weapon,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Weapons/Weapon_GSWORD_01_STEEL.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Steel_Ingot.asset", 3),
                        ("Assets/_Project/Resources/Items/Item_Food_Primium_Forged_Steel.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Standard_Leather_Belt.asset", 1),
                    },
                    CraftSeconds = 14f,
                    RequiredIntTier = 2,
                    CustomIntXp = 60f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Оружие)",
                    StationGroup = "weapons"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Wpn_Xbow_Steel.asset",
                    RecipeId = "recipe_wpn_xbow_steel",
                    DisplayName = "Штурмовой стальной арбалет",
                    Description = "Сборка дальнобойного стального арбалета из стальной ложи, упругих плеч и 6-мм стального троса.",
                    Category = RecipeCategory.Weapon,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Weapons/Weapon_XBOW_01_STEEL.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Equipment/Weapons/Components/Item_WPN_XBOW_PROD_01_STEEL.asset", 1),
                        ("Assets/_Project/Resources/Equipment/Weapons/Components/Item_WPN_XBOW_STOCK_01_STEEL.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Resources_Steel_Cable_6mm.asset", 1),
                    },
                    CraftSeconds = 12f,
                    RequiredIntTier = 2,
                    CustomIntXp = 65f,
                    UnlockType = RecipeKnowledgeUnlockType.Blueprint,
                    UnlockId = "Item_WPN_XBOW_PROD_01_STEEL",
                    UnlockDesc = "У Мастера Игнатия или при находке стальных плеч арбалета (XBOW PROD)",
                    UnlockItemPath = "Assets/_Project/Resources/Equipment/Weapons/Components/Item_WPN_XBOW_PROD_01_STEEL.asset",
                    StationGroup = "weapons"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Wpn_Pistol_Composite.asset",
                    RecipeId = "recipe_wpn_pistol_composite",
                    DisplayName = "Композитный пневмо-пистолет",
                    Description = "Короткоствольное баллистическое оружие на сжатом воздухе с воздушным компрессором высокого давления.",
                    Category = RecipeCategory.Weapon,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Weapons/Weapon_PISTOL_02_COMPOSITE.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Composite_Ingot.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Air_Compressor.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Signal_Pipe.asset", 1),
                    },
                    CraftSeconds = 14f,
                    RequiredIntTier = 2,
                    CustomIntXp = 65f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Оружие)",
                    StationGroup = "weapons"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Wpn_Sword_Agrav.asset",
                    RecipeId = "recipe_wpn_sword_agrav",
                    DisplayName = "Антигравиевый резонансный клинок",
                    Description = "Высокоуровневый клинок со стержнем чистого антигравия, частично игнорирующий физическую защиту цели.",
                    Category = RecipeCategory.Weapon,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Weapons/Weapon_SWORD_04_AGRAV.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Composite_Ingot.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Antigrav_Rod_Antigrav.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Antigrav_Antigrav_Chips.asset", 1),
                    },
                    CraftSeconds = 16f,
                    RequiredIntTier = 3,
                    CustomIntXp = 90f,
                    UnlockType = RecipeKnowledgeUnlockType.Blueprint,
                    UnlockId = "Item_Antigrav_Rod_Antigrav",
                    UnlockDesc = "У Мастера Игнатия или при получении Антигравиевого стержня (Rod Antigrav)",
                    UnlockItemPath = "Assets/_Project/Resources/Items/Item_Antigrav_Rod_Antigrav.asset",
                    StationGroup = "weapons"
                },

                // ================= СТОЛ 3: БРОННАЯ И ПОРТНЯЖНАЯ МАСТЕРСКАЯ =================
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Arm_MiningHelmet.asset",
                    RecipeId = "recipe_arm_mining_helmet",
                    DisplayName = "Каска рудокопа",
                    Description = "Надёжный защитный шлем из оцинкованной стали с кожаным подшлемником для работ на рудниках и палубах.",
                    Category = RecipeCategory.Armor,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Clothing/Clothing_MiningHelmet.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Items/Item_Resources_Galvanized_Sheet_Steel.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Standard_Leather_Belt.asset", 1),
                    },
                    CraftSeconds = 8f,
                    RequiredIntTier = 0,
                    CustomIntXp = 25f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Броня)",
                    StationGroup = "armor"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Arm_WorkCoveralls.asset",
                    RecipeId = "recipe_arm_work_coveralls",
                    DisplayName = "Укреплённый рабочий комбинезон",
                    Description = "Плотный комбинезон из вощёного брезента и гильдейского сукна на металлической молнии.",
                    Category = RecipeCategory.Armor,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Clothing/Clothing_WorkCoveralls.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Items/Item_Resources_Canvas_Tarpaulin.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Resources_Guild_Cloth.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Metal_Zipper.asset", 1),
                    },
                    CraftSeconds = 10f,
                    RequiredIntTier = 0,
                    CustomIntXp = 30f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Броня)",
                    StationGroup = "armor"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Arm_SteelToeBoots.asset",
                    RecipeId = "recipe_arm_steel_boots",
                    DisplayName = "Ботинки со стальным носком",
                    Description = "Палубные сапоги из синтетической замши со стальными каблуками и клепаными носками.",
                    Category = RecipeCategory.Armor,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Clothing/Clothing_SteelToeBoots.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Items/Item_Resources_Synthetic_Suede.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Resources_Steel_Heels.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Steel_Rivets.asset", 1),
                    },
                    CraftSeconds = 8f,
                    RequiredIntTier = 0,
                    CustomIntXp = 25f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Броня)",
                    StationGroup = "armor"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Arm_Bronze_Chest.asset",
                    RecipeId = "recipe_arm_bronze_chest",
                    DisplayName = "Бронзовая кираса навигатора",
                    Description = "Нагрудный панцирь из бронзовых пластин на многослойном войлочном подбое.",
                    Category = RecipeCategory.Armor,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_03_BRONZE_CHEST.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Bronze_Ingot.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Resources_Brass_Sheet.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Resources_Multilayer_Felt.asset", 1),
                    },
                    CraftSeconds = 12f,
                    RequiredIntTier = 1,
                    CustomIntXp = 45f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Броня)",
                    StationGroup = "armor"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Arm_Steel_Chest.asset",
                    RecipeId = "recipe_arm_steel_chest",
                    DisplayName = "Стальной панцирь бастиона",
                    Description = "Тяжёлая нагрудная броня из кованой стали Примума, обеспечивающая высокую защиту торса.",
                    Category = RecipeCategory.Armor,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_01_STEEL_CHEST.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Steel_Ingot.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Food_Primium_Forged_Steel.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Standard_Leather_Belt.asset", 1),
                    },
                    CraftSeconds = 12f,
                    RequiredIntTier = 1,
                    CustomIntXp = 45f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Броня)",
                    StationGroup = "armor"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Arm_Steel_Head.asset",
                    RecipeId = "recipe_arm_steel_head",
                    DisplayName = "Стальной шлем часового",
                    Description = "Закрытый стальной шлем со смотровыми линзами из боросиликатного стекла и акустическим войлоком.",
                    Category = RecipeCategory.Armor,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_01_STEEL_HEAD.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Steel_Ingot.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Resources_Borosilicate_Glass.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Resources_Acoustic_Felt.asset", 1),
                    },
                    CraftSeconds = 10f,
                    RequiredIntTier = 1,
                    CustomIntXp = 40f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Броня)",
                    StationGroup = "armor"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Arm_Ranger_Hands.asset",
                    RecipeId = "recipe_arm_ranger_hands",
                    DisplayName = "Наручи ветрового рейнджера",
                    Description = "Усиленные наручи из замши и латунных накладок со стальными карабинами для работы с такелажем и оружием.",
                    Category = RecipeCategory.Armor,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_11_RANGER_HANDS.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Items/Item_Resources_Synthetic_Suede.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Steel_Climbing_Carabiner.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Resources_Brass_Sheet.asset", 1),
                    },
                    CraftSeconds = 10f,
                    RequiredIntTier = 1,
                    CustomIntXp = 40f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Броня)",
                    StationGroup = "armor"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Arm_Engineer_Back.asset",
                    RecipeId = "recipe_arm_engineer_back",
                    DisplayName = "Инженерный ранец Гильдии Мысли",
                    Description = "Заспинный инструментальный модуль с медными индукционными катушками, повышающий Интеллект носителя.",
                    Category = RecipeCategory.Armor,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_07_ENGINEER_BACK.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Composite_Ingot.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Copper_Wire_Coil.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Resources_Canvas_Tarpaulin.asset", 1),
                    },
                    CraftSeconds = 12f,
                    RequiredIntTier = 2,
                    CustomIntXp = 55f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Броня)",
                    StationGroup = "armor"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Arm_Composite_Legs.asset",
                    RecipeId = "recipe_arm_composite_legs",
                    DisplayName = "Композитные поножи штурмовика",
                    Description = "Лёгкие шарнирные поножи из композита и технической резины, не сковывающие бег и прыжки.",
                    Category = RecipeCategory.Armor,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_02_COMPOSITE_LEGS.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Composite_Ingot.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Resources_Technical_Rubber.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Resources_Cord_Nylon.asset", 1),
                    },
                    CraftSeconds = 12f,
                    RequiredIntTier = 2,
                    CustomIntXp = 55f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Броня)",
                    StationGroup = "armor"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Arm_Agrav_Chest.asset",
                    RecipeId = "recipe_arm_agrav_chest",
                    DisplayName = "Антигравиевый нагрудник стратосферы",
                    Description = "Элитная кираса с пластинами листового антигравия и углерод-антигравиевым композитом.",
                    Category = RecipeCategory.Armor,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_04_AGRAV_CHEST.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Composite_Ingot.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Antigrav_Sheet_Antigrav.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Antigrav_Carbon-Antigrav_Composite.asset", 1),
                    },
                    CraftSeconds = 16f,
                    RequiredIntTier = 3,
                    CustomIntXp = 90f,
                    UnlockType = RecipeKnowledgeUnlockType.Blueprint,
                    UnlockId = "Item_Antigrav_Sheet_Antigrav",
                    UnlockDesc = "У Мастера Игнатия или при получении Листового антигравия (Sheet Antigrav)",
                    UnlockItemPath = "Assets/_Project/Resources/Items/Item_Antigrav_Sheet_Antigrav.asset",
                    StationGroup = "armor"
                },

                // ================= СТОЛ 4: ЛАБОРАТОРИЯ ИМПЛАНТОВ И АНТИГРАВ-МЕХАНИКИ =================
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Mod_BasicRangefinder.asset",
                    RecipeId = "recipe_mod_rangefinder",
                    DisplayName = "Сенсорный имплант «Базовый дальномер»",
                    Description = "Персональный оптико-резонансный модуль (Слот Module1), повышающий точность и восприятие.",
                    Category = RecipeCategory.Module,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Modules/Module_BasicRangefinder.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Items/Item_Resources_Borosilicate_Glass.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Copper_Wire_Coil.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Antigrav_Antigrav_Chips.asset", 1),
                    },
                    CraftSeconds = 10f,
                    RequiredIntTier = 1,
                    CustomIntXp = 50f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Лаборатория)",
                    StationGroup = "tech"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Mod_MemoryAid.asset",
                    RecipeId = "recipe_mod_memory_aid",
                    DisplayName = "Нейро-процессор «Мнемонический усилитель»",
                    Description = "Когнитивный имплант (Слот Module2), усиливающий Интеллект и ускоряющий ремесленную сборку.",
                    Category = RecipeCategory.Module,
                    OutputItemPath = "Assets/_Project/Resources/Equipment/Modules/Module_MemoryAid.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Items/Item_Antigrav_Antigrav_Chips.asset", 2),
                        ("Assets/_Project/Resources/Items/Item_Antigrav_Antigrav_Cable.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Resources_Crystals.asset", 1),
                    },
                    CraftSeconds = 12f,
                    RequiredIntTier = 2,
                    CustomIntXp = 70f,
                    UnlockType = RecipeKnowledgeUnlockType.Blueprint,
                    UnlockId = "Item_Equipment_Archive_Book",
                    UnlockDesc = "У Мастера Игнатия или при изучении Архивной книги (Archive Book)",
                    UnlockItemPath = "Assets/_Project/Resources/Items/Item_Equipment_Archive_Book.asset",
                    StationGroup = "tech"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Wpn_Grenade_Basic.asset",
                    RecipeId = "recipe_wpn_grenade_basic",
                    DisplayName = "Осколочная фугасная граната",
                    Description = "Метательный боеприпас в металлической канистре с кислотным запалом для поражения плотных групп врагов.",
                    Category = RecipeCategory.Gadget,
                    OutputItemPath = "Assets/_Project/Resources/Items/Weapons/Weapon_Grenade_Basic.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Items/Item_Equipment_Marked_Metal_Canister.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Resources_Sulfuric_Acid.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Sealing_Wire.asset", 1),
                    },
                    CraftSeconds = 8f,
                    RequiredIntTier = 1,
                    CustomIntXp = 35f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Лаборатория)",
                    StationGroup = "tech"
                },
                new RecipeSpec
                {
                    AssetFileName = "Recipe_Wpn_Grenade_Agrav.asset",
                    RecipeId = "recipe_wpn_grenade_agrav",
                    DisplayName = "Импульсная антиграв-граната",
                    Description = "Высокотехнологичная граната с нестабильным сырым антигравием, создающая гравитационную ударную волну.",
                    Category = RecipeCategory.Gadget,
                    OutputItemPath = "Assets/_Project/Resources/Items/Weapons/Weapon_Grenade_Antigrav.asset",
                    OutputQty = 1,
                    Ingredients = new[]
                    {
                        ("Assets/_Project/Resources/Items/Item_Antigrav_Raw_Antigrav.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Antigrav_Antigrav_Chips.asset", 1),
                        ("Assets/_Project/Resources/Items/Item_Equipment_Marked_Metal_Canister.asset", 1),
                    },
                    CraftSeconds = 10f,
                    RequiredIntTier = 2,
                    CustomIntXp = 55f,
                    UnlockType = RecipeKnowledgeUnlockType.NpcTeach,
                    UnlockId = "npc_recipe_master_ignatius",
                    UnlockDesc = "Изучить у Мастера Игнатия (раздел Лаборатория)",
                    StationGroup = "tech"
                },
            };
        }

        private static RecipeData BuildOrUpdateRecipe(RecipeSpec spec)
        {
            string assetPath = $"{RecipesDir}/{spec.AssetFileName}";
            var recipe = AssetDatabase.LoadAssetAtPath<RecipeData>(assetPath);
            if (recipe == null)
            {
                recipe = ScriptableObject.CreateInstance<RecipeData>();
                AssetDatabase.CreateAsset(recipe, assetPath);
            }

            var outItem = AssetDatabase.LoadAssetAtPath<ItemData>(spec.OutputItemPath);
            if (outItem == null)
            {
                Debug.LogWarning($"[CraftingContentBuilder] Output item not found at '{spec.OutputItemPath}' for recipe '{spec.RecipeId}'");
            }

            var ingList = new List<RecipeIngredient>();
            if (spec.Ingredients != null)
            {
                foreach (var (itemPath, qty) in spec.Ingredients)
                {
                    var ingItem = AssetDatabase.LoadAssetAtPath<ItemData>(itemPath);
                    if (ingItem == null)
                    {
                        Debug.LogWarning($"[CraftingContentBuilder] Ingredient item not found at '{itemPath}' for recipe '{spec.RecipeId}'");
                        continue;
                    }
                    ingList.Add(new RecipeIngredient { item = ingItem, quantity = Mathf.Max(1, qty) });
                }
            }

            var outputs = outItem != null
                ? new[] { new RecipeOutput { item = outItem, quantity = Mathf.Max(1, spec.OutputQty) } }
                : Array.Empty<RecipeOutput>();

            ItemData unlockItem = !string.IsNullOrEmpty(spec.UnlockItemPath)
                ? AssetDatabase.LoadAssetAtPath<ItemData>(spec.UnlockItemPath)
                : null;

            Sprite icon = outItem != null ? outItem.icon : recipe.Icon;

            recipe.ConfigureForEditor(
                spec.RecipeId,
                spec.DisplayName,
                spec.Description,
                icon,
                spec.Category,
                ingList.ToArray(),
                outputs,
                spec.CraftSeconds,
                spec.UnlockType,
                spec.UnlockId,
                spec.UnlockDesc,
                spec.RequiredIntTier,
                unlockItem,
                spec.CustomIntXp);

            EditorUtility.SetDirty(recipe);

            // Если задан предмет-источник знания — пропишем обратную ссылку unlocksKnowledgeOnPickup
            if (unlockItem != null)
            {
                var curArr = unlockItem.unlocksKnowledgeOnPickup ?? Array.Empty<UnityEngine.Object>();
                bool exists = false;
                for (int i = 0; i < curArr.Length; i++)
                {
                    if (curArr[i] == recipe) { exists = true; break; }
                }
                if (!exists)
                {
                    var next = new UnityEngine.Object[curArr.Length + 1];
                    Array.Copy(curArr, next, curArr.Length);
                    next[curArr.Length] = recipe;
                    unlockItem.unlocksKnowledgeOnPickup = next;
                    EditorUtility.SetDirty(unlockItem);
                }
            }

            return recipe;
        }

        private static CraftingStationConfig BuildOrUpdateStation(
            string fileName,
            string displayName,
            string description,
            StationType stationType,
            List<RecipeData> allowedRecipes,
            float speedMult,
            float interactRadius)
        {
            string path = $"{StationsDir}/{fileName}";
            var cfg = AssetDatabase.LoadAssetAtPath<CraftingStationConfig>(path);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<CraftingStationConfig>();
                AssetDatabase.CreateAsset(cfg, path);
            }

            Sprite icon = cfg.Icon;
            if (icon == null && allowedRecipes != null && allowedRecipes.Count > 0 && allowedRecipes[0] != null)
                icon = allowedRecipes[0].Icon;

            cfg.ConfigureForEditor(displayName, description, icon, stationType, allowedRecipes, speedMult, interactRadius);
            EditorUtility.SetDirty(cfg);
            return cfg;
        }

        private static QuestDefinition BuildOrUpdateCraftingQuest(Dictionary<string, RecipeData> recipes)
        {
            string qPath = $"{QuestsDir}/quest_craft_apprentice.asset";
            var q = AssetDatabase.LoadAssetAtPath<QuestDefinition>(qPath);
            if (q == null)
            {
                q = ScriptableObject.CreateInstance<QuestDefinition>();
                AssetDatabase.CreateAsset(q, qPath);
            }

            q.questId = "quest_craft_apprentice";
            q.displayName = "Испытание ремесленника: Закалка ума";
            q.description = "Мастер-Архивариус Игнатий готов передать вам секретный чертёж корабельного ключа-стержня и антигравиевого клинка после короткого инструктажа.";
            q.discoverable = true;
            q.stages = new[]
            {
                new QuestStage
                {
                    stageId = "stage_talk",
                    description = "Поговорите с Мастером Игнатием рядом с Мирой и подтвердите готовность к работе со станками.",
                    nextStageId = "",
                    objectives = new[]
                    {
                        new QuestObjective
                        {
                            objectiveId = "obj_talk_ignatius",
                            description = "Выслушать наставление Мастера Игнатия",
                            objectiveType = QuestObjectiveType.TalkToNpc,
                            targetNpcId = "npc_recipe_master_ignatius",
                            requiredQuantity = 1
                        }
                    }
                }
            };

            var unlocks = new List<QuestRewardUnlock>();
            if (recipes.TryGetValue("recipe_ship_key_light", out var keyRec))
                unlocks.Add(new QuestRewardUnlock { unlockType = QuestUnlockType.Recipe, unlockId = keyRec.RecipeId, unlockRecipe = keyRec });
            if (recipes.TryGetValue("recipe_wpn_sword_agrav", out var agravRec))
                unlocks.Add(new QuestRewardUnlock { unlockType = QuestUnlockType.Recipe, unlockId = agravRec.RecipeId, unlockRecipe = agravRec });

            // T-GT01R1: обучающая награда — чертёж дробильной мельницы (открывает все CR-рецепты при получении)
            var rewardItems = new List<QuestRewardItem>();
            var bpCrusher = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/_Project/Resources/Items/Item_Tech_GTBlueprintCrusher.asset");
            if (bpCrusher != null)
                rewardItems.Add(new QuestRewardItem { pickupItem = bpCrusher, count = 1 });
            else
                Debug.LogWarning("[CraftingContentBuilder] GT blueprint (crusher) not found — quest reward item skipped");

            q.rewards = new QuestReward
            {
                credits = 150,
                items = rewardItems.ToArray(),
                unlocks = unlocks.ToArray()
            };

            EditorUtility.SetDirty(q);
            return q;
        }

        private static NpcDefinition BuildOrUpdateMasterIgnatiusAssets(
            Dictionary<string, RecipeData> recipes,
            List<RecipeSpec> specs,
            QuestDefinition craftQuest)
        {
            string npcPath = $"{NpcDefDir}/npc_recipe_master_ignatius.asset";
            var npcDef = AssetDatabase.LoadAssetAtPath<NpcDefinition>(npcPath);
            if (npcDef == null)
            {
                npcDef = ScriptableObject.CreateInstance<NpcDefinition>();
                AssetDatabase.CreateAsset(npcDef, npcPath);
            }

            string dlgPath = $"{DialogDir}/dlg_recipe_master_ignatius.asset";
            var tree = AssetDatabase.LoadAssetAtPath<DialogTree>(dlgPath);
            if (tree == null)
            {
                tree = ScriptableObject.CreateInstance<DialogTree>();
                AssetDatabase.CreateAsset(tree, dlgPath);
            }

            var factionThoughts = AssetDatabase.LoadAssetAtPath<FactionDefinition>("Assets/_Project/Resources/Data/Factions/GuildOfThoughts.asset");

            npcDef.npcId = "npc_recipe_master_ignatius";
            npcDef.displayName = "Мастер Игнатий (Архивариус Ремесла)";
            npcDef.factionRef = factionThoughts;
            npcDef.faction = FactionId.GuildOfThoughts;
            npcDef.interactionRadius = 4f;
            npcDef.greetingText = "«Знание чертежа — лишь половина дела. Вторая половина — твой Интеллект: чем острее ум мастера, тем выше редкость и мощь выкованной вещи.»";
            npcDef.defaultDialogTree = tree;
            if (craftQuest != null)
            {
                npcDef.questOfferRefs = new[] { craftQuest };
                npcDef.questTurnInRefs = new[] { craftQuest };
                npcDef.questOffers = new[] { craftQuest.questId };
                npcDef.questTurnIns = new[] { craftQuest.questId };
            }
            EditorUtility.SetDirty(npcDef);

            // Собираем уникальные ингредиенты всех рецептов для кнопки "Выдать тестовый набор ресурсов"
            var uniqueIngPaths = new HashSet<string>();
            foreach (var s in specs)
            {
                if (s.Ingredients == null) continue;
                foreach (var (p, _) in s.Ingredients)
                    if (!string.IsNullOrEmpty(p)) uniqueIngPaths.Add(p);
            }
            var giveMaterialsActions = new List<DialogueAction>();
            foreach (var path in uniqueIngPaths)
            {
                var itemAsset = AssetDatabase.LoadAssetAtPath<ItemData>(path);
                if (itemAsset == null) continue;
                giveMaterialsActions.Add(new DialogueAction
                {
                    type = DialogueActionType.GiveItem,
                    itemRef = itemAsset,
                    itemType = itemAsset.itemType,
                    intParam = 5,
                    stringParam = itemAsset.name
                });
            }

            // Добавляем профильные инструменты добычи (Кирка, Плотницкий топор, Геологический молоток) по 1 шт.
            var miningToolPaths = new[]
            {
                "Assets/_Project/Resources/Items/Pickaxe.asset",
                "Assets/_Project/Resources/Items/Item_Equipment_Carpenter_s_Axe.asset",
                "Assets/_Project/Resources/Items/Item_Equipment_Geological_Hammer.asset",
            };
            foreach (var toolPath in miningToolPaths)
            {
                var toolAsset = AssetDatabase.LoadAssetAtPath<ItemData>(toolPath);
                if (toolAsset == null) continue;
                giveMaterialsActions.Add(new DialogueAction
                {
                    type = DialogueActionType.GiveItem,
                    itemRef = toolAsset,
                    itemType = toolAsset.itemType,
                    intParam = 1,
                    stringParam = toolAsset.name
                });
            }

            var nodes = new List<DialogueNode>();

            // ROOT NODE
            nodes.Add(new DialogueNode
            {
                nodeId = "root",
                speaker = new SpeakerRef { speakerKind = SpeakerRef.Kind.Npc, refId = npcDef.npcId },
                text = "«Приветствую у ремесленных столов Примума! По умолчанию все чертежи закрыты.\n" +
                       "Выбери раздел, чтобы изучить нужный чертёж по кнопке, открой сразу все знания или возьми комплект ресурсов для проверки станков!»",
                edges = new[]
                {
                    MakeEdge("🧱 1. Изучить чертежи: Верстак и Сплавы (6 рецептов)", "cat_workbench"),
                    MakeEdge("⚔ 2. Изучить чертежи: Оружейная Наковальня (8 рецептов)", "cat_weapons"),
                    MakeEdge("🛡 3. Изучить чертежи: Бронная Мастерская (10 рецептов)", "cat_armor"),
                    MakeEdge("⚙ 4. Изучить чертежи: Лаборатория Имплантов и Гранат (4 рецепта)", "cat_tech"),
                    MakeEdge("📚 Открыть ВСЕ 28 рецептов сразу (Тест)", "unlocked_all", new DialogueAction
                    {
                        type = DialogueActionType.UnlockRecipe,
                        stringParam = "all"
                    }),
                    MakeEdge("📦 Получить комплект всех ресурсов для крафта (×5 каждого)", "gave_materials"),
                    MakeEdge("🧹 Забыть все рецепты (Сбросить знания в закрытое состояние)", "reset_done", new DialogueAction
                    {
                        type = DialogueActionType.ResetRecipes
                    }),
                    MakeEdge("До встречи, Мастер.", "", new DialogueAction { type = DialogueActionType.EndConversation })
                }
            });

            // Узлы по категориям с кнопкой на каждый конкретный рецепт!
            nodes.Add(BuildCategoryMenuNode("cat_workbench", "🧱 Чертежи Инженерного Верстака и Плавильни — нажмите на рецепт, чтобы получить его знание:", npcDef, specs, "workbench", recipes));
            nodes.Add(BuildCategoryMenuNode("cat_weapons", "⚔ Чертежи Оружейной Наковальни — нажмите на оружие, чтобы получить его знание:", npcDef, specs, "weapons", recipes));
            nodes.Add(BuildCategoryMenuNode("cat_armor", "🛡 Чертежи Бронной и Портняжной Мастерской — нажмите на доспех, чтобы получить его знание:", npcDef, specs, "armor", recipes));
            nodes.Add(BuildCategoryMenuNode("cat_tech", "⚙ Чертежи Лаборатории Имплантов и Антиграва — нажмите на модуль или гранату, чтобы получить знание:", npcDef, specs, "tech", recipes));

            nodes.Add(new DialogueNode
            {
                nodeId = "unlocked_all",
                speaker = new SpeakerRef { speakerKind = SpeakerRef.Kind.Npc, refId = npcDef.npcId },
                text = "«📚 Все 28 ремесленных чертежей записаны в твою память! Теперь подойди к любому из четырёх крафт-столов рядом со мной и нажми [F].»",
                edges = new[]
                {
                    MakeEdge("📦 Выдать также комплект ресурсов для крафта", "gave_materials"),
                    MakeEdge("↩ Назад к выбору разделов", "root"),
                    MakeEdge("Спасибо! Иду к верстакам.", "", new DialogueAction { type = DialogueActionType.EndConversation })
                }
            });

            nodes.Add(new DialogueNode
            {
                nodeId = "gave_materials",
                speaker = new SpeakerRef { speakerKind = SpeakerRef.Kind.Npc, refId = npcDef.npcId },
                onEnterActions = giveMaterialsActions.ToArray(),
                text = "«📦 Я передал в твой рюкзак по 5 единиц всех слитков, тканей, деталей арбалета, антиграв-чипов и прочих компонентов. Можешь сразу испытывать любые рецепты!»",
                edges = new[]
                {
                    MakeEdge("📚 Открыть также все рецепты сразу", "unlocked_all", new DialogueAction
                    {
                        type = DialogueActionType.UnlockRecipe,
                        stringParam = "all"
                    }),
                    MakeEdge("↩ Назад в меню Мастера", "root"),
                    MakeEdge("Отлично, приступаю к сборке!", "", new DialogueAction { type = DialogueActionType.EndConversation })
                }
            });

            nodes.Add(new DialogueNode
            {
                nodeId = "reset_done",
                speaker = new SpeakerRef { speakerKind = SpeakerRef.Kind.Npc, refId = npcDef.npcId },
                text = "«🧹 Память очищена: теперь ты снова не знаешь ни одного рецепта (состояние по умолчанию). Можешь проверить, что столы скрывают неизвестные чертежи.»",
                edges = new[]
                {
                    MakeEdge("↩ Назад в меню Мастера", "root"),
                    MakeEdge("Понял, пойду проверю.", "", new DialogueAction { type = DialogueActionType.EndConversation })
                }
            });

            tree.treeId = "dlg_recipe_master_ignatius";
            tree.displayName = "Мастер Игнатий — Архив Ремесленных Знаний";
            tree.rootNodeId = "root";
            tree.nodes = nodes.ToArray();
            EditorUtility.SetDirty(tree);

            return npcDef;
        }

        private static DialogueNode BuildCategoryMenuNode(
            string nodeId,
            string promptText,
            NpcDefinition speaker,
            List<RecipeSpec> allSpecs,
            string groupKey,
            Dictionary<string, RecipeData> recipesById)
        {
            var edges = new List<DialogueEdge>();
            var groupRecipeIds = new List<string>();

            foreach (var s in allSpecs)
            {
                if (s.StationGroup != groupKey) continue;
                recipesById.TryGetValue(s.RecipeId, out var recAsset);
                groupRecipeIds.Add(s.RecipeId);

                string intTag = s.RequiredIntTier > 0 ? $" [ИНТ T{s.RequiredIntTier}+]" : " [ИНТ T0+]";
                edges.Add(MakeEdge(
                    $"📖 Изучить: {s.DisplayName}{intTag}",
                    nodeId,
                    new DialogueAction
                    {
                        type = DialogueActionType.UnlockRecipe,
                        recipeRef = recAsset,
                        stringParam = s.RecipeId
                    }));
            }

            edges.Add(MakeEdge(
                "📚 Изучить ВСЕ рецепты этой категории",
                nodeId,
                new DialogueAction
                {
                    type = DialogueActionType.UnlockRecipe,
                    stringParam = string.Join(",", groupRecipeIds)
                }));
            edges.Add(MakeEdge("↩ Назад в главное меню", "root"));

            return new DialogueNode
            {
                nodeId = nodeId,
                speaker = new SpeakerRef { speakerKind = SpeakerRef.Kind.Npc, refId = speaker.npcId },
                text = promptText,
                edges = edges.ToArray()
            };
        }

        private static DialogueEdge MakeEdge(string playerText, string targetNodeId, DialogueAction action = null)
        {
            return new DialogueEdge
            {
                label = playerText,
                targetNodeId = targetNodeId ?? "",
                conditions = Array.Empty<DialogueCondition>(),
                hideIfUnavailable = false,
                action = action ?? new DialogueAction { type = DialogueActionType.EndConversation }
            };
        }

        private static void UpdateBootstrapCraftingServer(IEnumerable<RecipeData> allRecipes)
        {
            var bootScene = SceneManager.GetSceneByPath(BootstrapScenePath);
            if (!bootScene.IsValid() || !bootScene.isLoaded)
                bootScene = EditorSceneManager.OpenScene(BootstrapScenePath, OpenSceneMode.Additive);

            foreach (var root in bootScene.GetRootGameObjects())
            {
                var cs = root.GetComponentInChildren<CraftingServer>(true);
                if (cs != null)
                {
                    var so = new SerializedObject(cs);
                    var prop = so.FindProperty("baseRecipes");
                    if (prop != null && prop.isArray)
                    {
                        prop.ClearArray();
                        int idx = 0;
                        foreach (var r in allRecipes)
                        {
                            if (r == null) continue;
                            prop.InsertArrayElementAtIndex(idx);
                            prop.GetArrayElementAtIndex(idx).objectReferenceValue = r;
                            idx++;
                        }
                        so.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(cs);
                        EditorSceneManager.MarkSceneDirty(bootScene);
                        EditorSceneManager.SaveScene(bootScene);
                    }
                    break;
                }
            }
        }

        private static string PlaceStationsAndMasterNearMira(
            CraftingStationConfig stWorkbench,
            CraftingStationConfig stWeapons,
            CraftingStationConfig stArmor,
            CraftingStationConfig stTech,
            NpcDefinition ignatiusDef,
            Dictionary<string, RecipeData> recipes)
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

            // 1. Создаём/обновляем NPC/[RecipeMaster_Ignatius] рядом с [Mira]
            Transform existingIgnatius = npcRoot.Find("[RecipeMaster_Ignatius]");
            GameObject ignatiusGo;
            if (existingIgnatius != null)
            {
                ignatiusGo = existingIgnatius.gameObject;
            }
            else
            {
                ignatiusGo = UnityEngine.Object.Instantiate(miraTr.gameObject, npcRoot);
                ignatiusGo.name = "[RecipeMaster_Ignatius]";
            }

            // Ставим в 2.8 м справа-впереди от Миры на том же уровне пола
            ignatiusGo.transform.position = miraPos + new Vector3(2.8f, 0f, 1.2f);
            ignatiusGo.transform.rotation = Quaternion.Euler(0f, 200f, 0f);

            var npcCtrl = ignatiusGo.GetComponent<NpcController>();
            if (npcCtrl != null)
            {
                var soNpc = new SerializedObject(npcCtrl);
                var defProp = soNpc.FindProperty("definition");
                if (defProp != null) defProp.objectReferenceValue = ignatiusDef;
                soNpc.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(npcCtrl);
            }

            var tmpLabel = ignatiusGo.GetComponentInChildren<TextMeshPro>(true);
            if (tmpLabel != null)
            {
                tmpLabel.text = "Мастер Игнатий\n<size=70%><color=#E6BD7E>[Чертежи и Знания]</color></size>";
                EditorUtility.SetDirty(tmpLabel);
            }

            // 2. Создаём 4 крафтовых стола рядом с Мирой (полукругом в 4–7 м от Миры, прямо под WorldRoot_0_0)
            var mat = Resources.Load<Material>("Materials/CraftingStation_Default");
            var miraTmp = miraTr.GetComponentInChildren<TextMeshPro>(true);
            var sharedTmpFont = miraTmp != null ? miraTmp.font : null;

            CreateOrUpdateStationObject(
                worldRoot,
                "[CraftingStation_Workbench]",
                stWorkbench,
                miraPos + new Vector3(5.2f, 0f, 2.2f),
                Quaternion.Euler(0f, -35f, 0f),
                new Color(0.75f, 0.56f, 0.32f),
                "Инженерный Верстак\n<size=68%><color=#B2C2D8>[F] Сплавы и Ключи</color></size>",
                mat,
                sharedTmpFont);

            CreateOrUpdateStationObject(
                worldRoot,
                "[CraftingStation_Weaponsmith]",
                stWeapons,
                miraPos + new Vector3(7.4f, 0f, 0.4f),
                Quaternion.Euler(0f, -65f, 0f),
                new Color(0.82f, 0.42f, 0.30f),
                "Оружейная Наковальня\n<size=68%><color=#E6BD7E>[F] Ковка Оружия</color></size>",
                mat,
                sharedTmpFont);

            CreateOrUpdateStationObject(
                worldRoot,
                "[CraftingStation_Armorsmith]",
                stArmor,
                miraPos + new Vector3(7.4f, 0f, -2.2f),
                Quaternion.Euler(0f, -110f, 0f),
                new Color(0.36f, 0.62f, 0.78f),
                "Бронная Мастерская\n<size=68%><color=#8FA4BF>[F] Доспехи и Одежда</color></size>",
                mat,
                sharedTmpFont);

            CreateOrUpdateStationObject(
                worldRoot,
                "[CraftingStation_TechLab]",
                stTech,
                miraPos + new Vector3(5.2f, 0f, -4.0f),
                Quaternion.Euler(0f, -140f, 0f),
                new Color(0.33f, 0.75f, 0.55f),
                "Лаборатория Имплантов\n<size=68%><color=#78B891>[F] Модули и Антиграв</color></size>",
                mat,
                sharedTmpFont);

            // 3. Создаём исследовательский архивный стенд с KnowledgeRevealTrigger (открытие знаний при подходе/исследовании)
            CreateOrUpdateKnowledgeArchiveStand(
                worldRoot,
                "[CraftingKnowledge_ArchiveStand]",
                miraPos + new Vector3(3.2f, 0f, -3.2f),
                recipes,
                mat,
                sharedTmpFont);

            EditorSceneManager.MarkSceneDirty(worldScene);
            EditorSceneManager.SaveScene(worldScene);
            return $"размещены у [Mira] ({miraPos.x:F1}, {miraPos.y:F1}, {miraPos.z:F1})";
        }

        private static void CreateOrUpdateStationObject(
            Transform parent,
            string goName,
            CraftingStationConfig config,
            Vector3 worldPos,
            Quaternion worldRot,
            Color accentColor,
            string signText,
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

            root.transform.position = worldPos + new Vector3(0f, 0.55f, 0f);
            root.transform.rotation = worldRot;
            root.transform.localScale = new Vector3(1.8f, 1.1f, 1.1f);

            var rend = root.GetComponent<MeshRenderer>();
            if (rend != null && baseMat != null)
                rend.sharedMaterial = baseMat;

            // На корне обязан быть Trigger BoxCollider для CraftingStation.OnTriggerEnter
            var boxCol = root.GetComponent<BoxCollider>();
            if (boxCol == null) boxCol = root.AddComponent<BoxCollider>();
            boxCol.isTrigger = true;
            boxCol.size = new Vector3(2.6f, 2.4f, 2.6f);

            if (root.GetComponent<NetworkObject>() == null)
                root.AddComponent<NetworkObject>();

            var stationComp = root.GetComponent<CraftingStation>();
            if (stationComp == null)
                stationComp = root.AddComponent<CraftingStation>();

            var so = new SerializedObject(stationComp);
            var cfgProp = so.FindProperty("_config");
            if (cfgProp != null) cfgProp.objectReferenceValue = config;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(stationComp);

            // Дочерний твёрдый коллайдер стола + декоративная надстройка
            Transform solidChild = root.transform.Find("TableBodySolid");
            if (solidChild == null)
            {
                var solidGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                solidGo.name = "TableBodySolid";
                solidGo.transform.SetParent(root.transform, false);
                solidChild = solidGo.transform;
            }
            solidChild.localPosition = new Vector3(0f, 0.35f, -0.25f);
            solidChild.localRotation = Quaternion.identity;
            solidChild.localScale = new Vector3(0.85f, 0.45f, 0.35f);
            var solidRend = solidChild.GetComponent<MeshRenderer>();
            if (solidRend != null && baseMat != null) solidRend.sharedMaterial = baseMat;

            // Подпись над столом (TextMeshPro + Billboard, как у NPC)
            Transform labelTr = root.transform.Find("StationSignTMP");
            GameObject labelGo;
            if (labelTr == null)
            {
                labelGo = new GameObject("StationSignTMP");
                labelGo.transform.SetParent(root.transform, false);
            }
            else
            {
                labelGo = labelTr.gameObject;
            }
            labelGo.transform.localPosition = new Vector3(0f, 1.55f, 0f);
            labelGo.transform.localRotation = Quaternion.identity;
            labelGo.transform.localScale = new Vector3(1f / 1.8f, 1f / 1.1f, 1f / 1.1f);

            var tmp = labelGo.GetComponent<TextMeshPro>();
            if (tmp == null) tmp = labelGo.AddComponent<TextMeshPro>();
            if (sharedFont != null) tmp.font = sharedFont;
            tmp.text = signText;
            tmp.fontSize = 2.6f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = accentColor;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            if (labelGo.GetComponent<Billboard>() == null)
                labelGo.AddComponent<Billboard>();

            EditorUtility.SetDirty(root);
        }

        private static void CreateOrUpdateKnowledgeArchiveStand(
            Transform parent,
            string goName,
            Vector3 worldPos,
            Dictionary<string, RecipeData> recipes,
            Material baseMat,
            TMP_FontAsset sharedFont)
        {
            Transform existing = parent.Find(goName);
            GameObject stand;
            if (existing != null)
            {
                stand = existing.gameObject;
            }
            else
            {
                stand = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                stand.name = goName;
                stand.transform.SetParent(parent, true);
            }

            stand.transform.position = worldPos + new Vector3(0f, 0.7f, 0f);
            stand.transform.rotation = Quaternion.identity;
            stand.transform.localScale = new Vector3(0.9f, 0.7f, 0.9f);

            var rend = stand.GetComponent<MeshRenderer>();
            if (rend != null && baseMat != null) rend.sharedMaterial = baseMat;

            // Убираем CapsuleCollider примитива и ставим широкий SphereCollider (isTrigger=true)
            var cap = stand.GetComponent<CapsuleCollider>();
            if (cap != null) UnityEngine.Object.DestroyImmediate(cap);
            var sphere = stand.GetComponent<SphereCollider>();
            if (sphere == null) sphere = stand.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = 2.6f;

            var trigger = stand.GetComponent<KnowledgeRevealTrigger>();
            if (trigger == null) trigger = stand.AddComponent<KnowledgeRevealTrigger>();

            var revealList = new List<RecipeData>();
            if (recipes.TryGetValue("recipe_copper_ingot", out var r1)) revealList.Add(r1);
            if (recipes.TryGetValue("recipe_iron_ingot", out var r2)) revealList.Add(r2);
            if (recipes.TryGetValue("recipe_wpn_knife_steel", out var r3)) revealList.Add(r3);
            if (recipes.TryGetValue("recipe_arm_mining_helmet", out var r4)) revealList.Add(r4);
            trigger.recipesToReveal = revealList.ToArray();
            trigger.triggerOnce = true;

            Transform labelTr = stand.transform.Find("ArchiveSignTMP");
            GameObject labelGo = labelTr != null ? labelTr.gameObject : new GameObject("ArchiveSignTMP");
            labelGo.transform.SetParent(stand.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, 1.85f, 0f);
            labelGo.transform.localScale = Vector3.one;

            var tmp = labelGo.GetComponent<TextMeshPro>();
            if (tmp == null) tmp = labelGo.AddComponent<TextMeshPro>();
            if (sharedFont != null) tmp.font = sharedFont;
            tmp.text = "Стенд Чертежей Примума\n<size=65%><color=#E6BD7E>[Подойдите, чтобы изучить базовые чертежи]</color></size>";
            tmp.fontSize = 2.4f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(0.90f, 0.74f, 0.49f);
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            if (labelGo.GetComponent<Billboard>() == null)
                labelGo.AddComponent<Billboard>();

            EditorUtility.SetDirty(stand);
        }

        private static void EnsureDirectory(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath)) return;
            string[] parts = assetFolderPath.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
#endif
