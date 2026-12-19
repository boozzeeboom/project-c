// T-FARMGEN01: процедурная сборка префаба фермы из набора Farm_parts.
//
// Собирает из подпрефабов (Assets/_Project/Prefabs/Farm_parts):
//   площадки (круглая + прямоугольные), мостики, стыковочные площадки,
//   жилые дома, склады/производство, лестницы и пропсы.
// T-FARMGEN03: фиксированных опор PM_FRM_PT_PLATFORM_SUPPORT в префабе больше нет —
// адаптивные башни до террейна печёт в сцене FarmPlatformSupportTool (как Примум).
// Плюс фермерская обвязка по эталону других ферм:
//   DockStationDefinition + MarketConfig + DockStationController + OuterCommZone,
//   менеджер маркета (NPC), ремонтный менеджер, пады со DockingPadTriggerBox.
//
// Меню: ProjectC/World/Farm Generator/Open Farm Generator…

using System;
using System.Collections.Generic;
using System.Linq;
using ProjectC.Docking.Core;
using ProjectC.Docking.Network;
using ProjectC.Docking.Stations;
using ProjectC.Docking.Zones;
using ProjectC.Ship;
using ProjectC.Trade;
using ProjectC.World.NpcPrimum;
using UnityEngine.AI;
using ProjectC.Trade.Config;
using ProjectC.Trade.Network;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace ProjectC.Editor.FarmGenerator
{
    // T-FARMGEN02: 9 фермерских специальностей. Числа оставшихся членов НЕ перенумеровываем
    // (пробелы 2,3,4,6 — удалённые Metal/Chemistry/Antigrav/Technical): enum нигде не сериализуется,
    // но номера Timber=0/Crops=1/Fiber=5 стабильны для любых ручных мест.
    public enum FarmMarketTheme
    {
        Timber = 0,
        Crops = 1,
        Fiber = 5,
        Orchard = 7,
        Livestock = 8,
        Apiary = 9,
        Artisan = 10,
        Carpentry = 11,
        Herbal = 12
    }

    public sealed class FarmGenerationSettings
    {
        public int seed = 1001;
        public string namespaceId = "Primium_farm_gen_01";
        public string displayName = "Генеративная ферма 01";
        public FarmMarketTheme theme = FarmMarketTheme.Timber;
        public bool randomTheme;
        public int houses = 6;
        public int industrial = 3;
        public int dockPads = 2;
        public int propsPerPlatform = 8;
        public string outputFolder = FarmGenerator.GeneratedPrefabFolder;
    }

    public sealed class GenerationReport
    {
        public string prefabPath;
        public string dockDefinitionPath;
        public string marketConfigPath;
        public int platforms;
        public int houses;
        public int industrial;
        public int pads;
        public int supports;
        public int bridges;
        public int stairs;
        public int props;
        // T-FARMGEN02: модель торговца рынка и целевое число жителей толпы (аудит/отчёт).
        public string marketNpcModel;
        public int crowdTarget;
        public readonly List<string> problems = new List<string>();
        public readonly List<string> notes = new List<string>();

        public bool Ok { get { return problems.Count == 0; } }
    }

    public static partial class FarmGenerator
    {
        public const string KitFolder = "Assets/_Project/Prefabs/Farm_parts";
        public const string GeneratedPrefabFolder = "Assets/_Project/Prefabs/City/Farms/Generated";
        public const string DockDefsFolder = "Assets/_Project/Docking/Resources/Data";
        public const string MarketConfigsFolder = "Assets/_Project/Trade/Data/Markets";
        public const string TradeDatabasePath = "Assets/_Project/Trade/Data/TradeItemDatabase.asset";
        public const string GlobalBuyPricesPath = "Assets/_Project/Trade/Data/GlobalBuyPrices_Road.asset";
        public const string ModuleShopDbPath = "Assets/_Project/Data/Modules/ModuleShopDatabase.asset";
        public const string MarketNpcPrefabPath = "Assets/_Project/Prefabs/NPC_ZONES/Npc_peacfull_market_zone Variant.prefab";
        // T-FARMGEN02: пул фермеров-торговцев (PrimumFarmMerchantBuilder) и конфиг фермерской толпы.
        public const string FarmMerchantFolder = "Assets/_Project/Prefabs/NPC/PrimumCrowd/FarmMerchant";
        public const string FarmCrowdConfigPath = "Assets/_Project/Data/NPC/PrimumFarmCrowdConfig.asset";
        // T-FARMGEN02: кит торгового места на хабе (City/props/Market).
        public const string StallCounterPath = "Assets/_Project/Prefabs/City/props/Market/PM_PROP_STALL_COUNTER_A.prefab";
        public const string StallCanopyPath = "Assets/_Project/Prefabs/City/props/Market/PM_PROP_STALL_CANOPY_A.prefab";
        public const string StallScalePath = "Assets/_Project/Prefabs/City/props/Market/PM_PROP_SCALE_STALL_A.prefab";

        private const float RectHalfX = 12f;
        private const float RectHalfZ = 8f;
        private const float RoundHubRadius = 9f;
        private const float AnnexHalfX = 6f;
        private const float AnnexHalfZ = 4f;

        private const float DeckInset = 1.0f;
        private const float BuildingGap = 1.5f;
        private const float DoorApron = 3.0f;
        private const float RowGap = 0.0f;
        private const float PadDrop = 3.5f;
        // T-FARMGEN03: глубина старого кит-пада — нужна только позиции лестницы-чайлда и аудиту;
        // привязка рута пада к площадке считается от забора пада (FNC_Rails), см. AddPad.
        private const float PadDepth = 12f;
        // T-FARMGEN03: зазор между кромкой площадки (номинальная HalfZ) и наружной гранью
        // забора пада (DPME_FNC_Rails). Замерено по ручной правке gen_01: 0.65–0.8 м.
        private const float PadRailGap = 0.8f;
        private const string PadPrefabPath = "Assets/_Project/Prefabs/Docking/DockPad_Medium.prefab";
        // Расстояние от рута пада до наружной грани FNC_Rails (локальный −Z); меряется один раз из префаба.
        private static float? _padRailFaceDistance;
        // Пром-двор: две площадки 24x16 встык (настил площадки 16.21 м, шов перекрыт на 0.11 м).
        private const float IndustrialYardDepth = 16.1f;
        // Ширина проёма в заборе на стыке двора и настила склада (полуширина).
        private const float IndustrialJointHalfWidth = 9.5f;
        // Полуширина проёма под лестницу пада (сама лестница 2.4 м).
        private const float PadStairHalfWidth = 1.5f;
        // Уровень настила и толщина простого бокс-коллайдера пола.
        private const float DeckTop = 0f;
        private const float DeckColliderThickness = 0.6f;
        private const int StructureLayer = 8;

        private static readonly Dictionary<string, Bounds> BoundsCache = new Dictionary<string, Bounds>();

        // T-FARMGEN02: названия 9 специальностей (пул §4 T-FARMGEN02_SPECIALTIES_OPTIMIZATION).
        private static readonly Dictionary<FarmMarketTheme, string> ThemeNames = new Dictionary<FarmMarketTheme, string>
        {
            { FarmMarketTheme.Timber, "Лесозаготовка и лесопилка" },
            { FarmMarketTheme.Crops, "Поля и теплицы" },
            { FarmMarketTheme.Orchard, "Плодовый сад и дендрарий" },
            { FarmMarketTheme.Livestock, "Скотоводство и птицеводство" },
            { FarmMarketTheme.Apiary, "Пасека" },
            { FarmMarketTheme.Fiber, "Волокно и ткачество" },
            { FarmMarketTheme.Artisan, "Пекарня, сыроварня и консервация" },
            { FarmMarketTheme.Carpentry, "Столярная и бондарная мастерская" },
            { FarmMarketTheme.Herbal, "Травы, цветы и чаи" }
        };

        // T-FARMGEN02: разрешённые темы для случайного выбора (вместо старого Next(0,7)).
        private static readonly FarmMarketTheme[] RandomThemes =
        {
            FarmMarketTheme.Timber, FarmMarketTheme.Crops, FarmMarketTheme.Fiber,
            FarmMarketTheme.Orchard, FarmMarketTheme.Livestock, FarmMarketTheme.Apiary,
            FarmMarketTheme.Artisan, FarmMarketTheme.Carpentry, FarmMarketTheme.Herbal
        };

        private static readonly Dictionary<FarmMarketTheme, string[]> ThemeItems = new Dictionary<FarmMarketTheme, string[]>
        {
            // T-FARMGEN02: все id сверены с Trade/Data/Items (DB 143 на 2026-12-12, пропусков нет).
            { FarmMarketTheme.Timber, new[]
                {
                    "resource_wood_box", "resource_farm_timber_box", "resource_pressed_cork_box"
                } },
            { FarmMarketTheme.Crops, new[]
                {
                    "resource_granulated_sugar_box", "resource_vegetable_oil_box",
                    "resource_wheat_flour_grade_1_box", "resource_sunflower_seeds_box",
                    "resource_fresh_farm_vegetables_box"
                } },
            { FarmMarketTheme.Orchard, new[]
                {
                    "resource_apple_jam_box", "resource_cherry_preserves_box", "resource_dry_apple_cider_box",
                    "resource_greenhouse_fruits_box", "resource_dry_white_table_wine_box",
                    "resource_red_table_wine_box"
                } },
            { FarmMarketTheme.Livestock, new[]
                {
                    "resource_salted_butter_box", "resource_mountain_wool_box", "resource_chicken_eggs_box",
                    "resource_boiled_condensed_milk_box", "resource_salted_pork_fat_box",
                    "resource_flight_dried_meat_box"
                } },
            { FarmMarketTheme.Apiary, new[]
                {
                    "resource_beeswax_box", "resource_mountain_honey_box", "resource_honeycomb_box"
                } },
            { FarmMarketTheme.Fiber, new[]
                {
                    // T-ECON02: mountain_wool — продукт Livestock; у Fiber это вход (ThemeInputs).
                    "resource_filter_grade_silk_box", "resource_guild_cloth_box",
                    "resource_lightweight_canvas_box", "resource_canvas_tarpaulin_box",
                    "resource_canvas_apron_box", "resource_multilayer_felt_box", "resource_acoustic_felt_box"
                } },
            { FarmMarketTheme.Artisan, new[]
                {
                    // T-ECON02: salted_butter — продукт Livestock; у Artisan это вход (ThemeInputs).
                    "resource_buckwheat_porridge_with_butter_box", "resource_butter_pancakes_box",
                    "resource_cafeteria_menu_buffet_no5_box",
                    "resource_rye_bread_primium_box", "resource_hard_mountain_cheese_box",
                    "resource_butter_pretzel_box", "resource_honey_gingerbread_box"
                } },
            { FarmMarketTheme.Carpentry, new[]
                {
                    "resource_aviation_plywood_box", "resource_oak_veneer_box", "resource_teak_beam_box",
                    "resource_shellac_varnish_box", "resource_technical_cardboard_box",
                    "resource_corrugated_cardboard_box_box", "resource_oak_barrel_50l_box",
                    "resource_fiberboard_box"
                } },
            { FarmMarketTheme.Herbal, new[]
                {
                    "resource_black_leaf_tea_primium_box", "resource_activated_charcoal_box",
                    "resource_mountain_herbal_tea_box", "resource_sea_buckthorn_tea_box",
                    "resource_ginger_tea_box", "resource_chicory_box"
                } }
        };

        // T-ECON02 (docs/world/economics/02_DESIGN_RULES.md §4-5): ферма покупает ТОЛЬКО входы
        // своего производства + товары жизни; продаёт финалы темы (ThemeItems) и 1 редкий товар.
        // Те же таблицы использует патчер существующих ассетов (docs/world/economics/tools/patch_economy.py).
        private static readonly string[] LifeItems =
        {
            "resource_cafeteria_menu_buffet_no5_box", "resource_rye_bread_primium_box",
            "resource_buckwheat_porridge_with_butter_box", "resource_hard_mountain_cheese_box",
            "resource_flight_dried_meat_box", "resource_salted_pork_fat_box",
            "resource_apple_jam_box", "resource_cherry_preserves_box",
            "resource_black_leaf_tea_primium_box", "resource_mountain_herbal_tea_box",
            "resource_ginger_tea_box", "resource_sea_buckthorn_tea_box", "resource_chicory_box",
            "resource_dry_white_table_wine_box", "resource_red_table_wine_box",
            "resource_surgical_silk_suture_box", "resource_activated_charcoal_box",
            "resource_mezium_fuel_m_100_box"
        };

        private static readonly Dictionary<FarmMarketTheme, string[]> ThemeInputs = new Dictionary<FarmMarketTheme, string[]>
        {
            { FarmMarketTheme.Timber, new[] { "resource_activated_charcoal_box", "resource_vegetable_oil_box", "resource_technical_rubber_box" } },
            { FarmMarketTheme.Crops, new[] { "resource_activated_charcoal_box", "resource_glass_vial_50ml_box", "resource_mountain_honey_box" } },
            { FarmMarketTheme.Orchard, new[] { "resource_granulated_sugar_box", "resource_pressed_cork_box", "resource_oak_barrel_50l_box", "resource_glass_vial_50ml_box" } },
            { FarmMarketTheme.Livestock, new[] { "resource_fresh_farm_vegetables_box", "resource_sunflower_seeds_box", "resource_wheat_flour_grade_1_box", "resource_vegetable_oil_box" } },
            { FarmMarketTheme.Apiary, new[] { "resource_greenhouse_fruits_box", "resource_fresh_farm_vegetables_box" } },
            { FarmMarketTheme.Fiber, new[] { "resource_mountain_wool_box", "resource_activated_charcoal_box", "resource_vegetable_oil_box" } },
            { FarmMarketTheme.Artisan, new[] { "resource_wheat_flour_grade_1_box", "resource_granulated_sugar_box", "resource_vegetable_oil_box", "resource_salted_butter_box", "resource_chicken_eggs_box", "resource_boiled_condensed_milk_box", "resource_mountain_honey_box", "resource_fresh_farm_vegetables_box", "resource_wood_box", "resource_farm_timber_box" } },
            { FarmMarketTheme.Carpentry, new[] { "resource_wood_box", "resource_farm_timber_box", "resource_pressed_cork_box", "resource_vegetable_oil_box" } },
            { FarmMarketTheme.Herbal, new[] { "resource_wood_box", "resource_fresh_farm_vegetables_box", "resource_greenhouse_fruits_box" } }
        };

        private static readonly Dictionary<FarmMarketTheme, string> ThemeRare = new Dictionary<FarmMarketTheme, string>
        {
            { FarmMarketTheme.Timber, "resource_raw_antigrav_box" },
            { FarmMarketTheme.Crops, "resource_raw_mezium_box" },
            { FarmMarketTheme.Orchard, "resource_honeycomb_box" },
            { FarmMarketTheme.Livestock, "resource_beeswax_box" },
            { FarmMarketTheme.Apiary, "resource_chicory_box" },
            { FarmMarketTheme.Fiber, "resource_surgical_silk_suture_box" },
            { FarmMarketTheme.Artisan, "resource_skol_5_bronze_box" },
            { FarmMarketTheme.Carpentry, "resource_book_poetry_above_the_clouds_box" },
            { FarmMarketTheme.Herbal, "resource_glass_vial_50ml_box" }
        };

        // ---- T-FARMGEN02 (Task C): постройки и пропсы по специальностям ----
        // Фасад новых зданий — +Z Unity (дверные зоны в +Z, см. FarmPartsPrefabBuilder), поэтому
        // обобщённая постановка ниже переиспользует старую логику ворот (doorSide=-ShedSide).

        private sealed class InteriorPropSpec
        {
            public readonly string Prefab;
            public readonly Vector3 Offset; // локально зданию: x — поперечно, z — вглубь от центра, y=0 (пол)
            public readonly float Yaw;
            public InteriorPropSpec(string prefab, float x, float z, float yaw = 0f)
            {
                Prefab = prefab; Offset = new Vector3(x, 0f, z); Yaw = yaw;
            }
        }

        private sealed class YardPropSpec
        {
            public readonly string Prefab;
            public readonly int Count;
            public YardPropSpec(string prefab, int count) { Prefab = prefab; Count = count; }
        }

        private static readonly Dictionary<FarmMarketTheme, string> MainBuilding = new Dictionary<FarmMarketTheme, string>
        {
            { FarmMarketTheme.Timber, "PM_FRM_PT_SAWMILL_12X8" },
            { FarmMarketTheme.Crops, "PM_FRM_PT_GREENHOUSE_12X8" },
            { FarmMarketTheme.Orchard, "PM_FRM_PT_ORCHARD_DOME" },
            { FarmMarketTheme.Livestock, "PM_FRM_PT_BARN_12X8" },
            { FarmMarketTheme.Apiary, "PM_FRM_PT_APIARY_SHED_6X4" },
            { FarmMarketTheme.Fiber, "PM_FRM_PT_WORKSHOP_8X6" },
            { FarmMarketTheme.Artisan, "PM_FRM_PT_WORKSHOP_8X6" },
            { FarmMarketTheme.Carpentry, "PM_FRM_PT_SAWMILL_12X8" },
            { FarmMarketTheme.Herbal, "PM_FRM_PT_WORKSHOP_8X6" }
        };

        // Вторая пром-пара; третья и дальше — склад PM_FRM_PT_WAREHOUSE_2F (см. ResolveThemeBuilding).
        private static readonly Dictionary<FarmMarketTheme, string> SecondaryBuilding = new Dictionary<FarmMarketTheme, string>
        {
            { FarmMarketTheme.Timber, "PM_FRM_PT_WORKSHOP_8X6" },
            { FarmMarketTheme.Crops, "PM_FRM_PT_WORKSHOP_8X6" },
            { FarmMarketTheme.Orchard, "PM_FRM_PT_WORKSHOP_8X6" },
            { FarmMarketTheme.Livestock, "PM_FRM_PT_COOP_6X4" },
            { FarmMarketTheme.Apiary, "PM_FRM_PT_WORKSHOP_8X6" },
            { FarmMarketTheme.Fiber, "PM_FRM_PT_WORKSHOP_8X6" },
            { FarmMarketTheme.Artisan, "PM_FRM_PT_WAREHOUSE_2F" },
            { FarmMarketTheme.Carpentry, "PM_FRM_PT_COOPERAGE_8X6" },
            { FarmMarketTheme.Herbal, "PM_FRM_PT_WORKSHOP_8X6" }
        };

        private static string AnnexBuildingFor(FarmMarketTheme theme)
        {
            // Annex-платформа 12x8 всегда последняя: пасека-бонус для всех тем, кроме самой Apiary
            // (у неё главная уже пасечный сарай, а annex — восковая мастерская). Детерминированно, без rng.
            return theme == FarmMarketTheme.Apiary ? "PM_FRM_PT_WORKSHOP_8X6" : "PM_FRM_PT_APIARY_SHED_6X4";
        }

        private static readonly Dictionary<FarmMarketTheme, InteriorPropSpec[]> InteriorMain = new Dictionary<FarmMarketTheme, InteriorPropSpec[]>
        {
            { FarmMarketTheme.Timber, new[] { new InteriorPropSpec("PM_FRM_PROP_SAWMILL_FRAME", 0f, 0f) } },
            { FarmMarketTheme.Crops, new InteriorPropSpec[0] }, // столы теплицы встроены
            { FarmMarketTheme.Orchard, new[]
                {
                    new InteriorPropSpec("PM_FRM_PROP_TREE_FRUIT", -1.6f, -1.6f, 0f),
                    new InteriorPropSpec("PM_FRM_PROP_TREE_FRUIT", 1.6f, -1.6f, 90f),
                    new InteriorPropSpec("PM_FRM_PROP_TREE_FRUIT", 1.6f, 1.6f, 180f),
                    new InteriorPropSpec("PM_FRM_PROP_TREE_FRUIT", -1.6f, 1.6f, 270f)
                } },
            { FarmMarketTheme.Livestock, new[]
                {
                    new InteriorPropSpec("PM_FRM_PROP_TROUGH", -3f, -2.5f),
                    new InteriorPropSpec("PM_FRM_PROP_TROUGH", 3f, -2.5f)
                } },
            { FarmMarketTheme.Apiary, new[] { new InteriorPropSpec("PM_FRM_PROP_HONEY_CRATE", 1.5f, 0.5f) } },
            { FarmMarketTheme.Fiber, new[]
                {
                    new InteriorPropSpec("PM_FRM_PROP_LOOM", -1.8f, -0.5f, 180f),
                    new InteriorPropSpec("PM_FRM_PROP_LOOM", 1.8f, -0.5f, 180f)
                } },
            { FarmMarketTheme.Artisan, new[]
                {
                    new InteriorPropSpec("PM_FRM_PROP_BAKERY_OVEN", -2f, -1.5f),
                    new InteriorPropSpec("PM_FRM_PROP_WORKBENCH", 1.5f, 1f)
                } },
            { FarmMarketTheme.Carpentry, new[]
                {
                    new InteriorPropSpec("PM_FRM_PROP_WORKBENCH", -2f, -1f),
                    new InteriorPropSpec("PM_FRM_PROP_WORKBENCH", 2f, -1f)
                } },
            { FarmMarketTheme.Herbal, new[] { new InteriorPropSpec("PM_FRM_PROP_DRYING_RACK", 0f, -1.5f) } }
        };

        private static readonly Dictionary<FarmMarketTheme, InteriorPropSpec[]> InteriorSecondary = new Dictionary<FarmMarketTheme, InteriorPropSpec[]>
        {
            { FarmMarketTheme.Timber, new[] { new InteriorPropSpec("PM_FRM_PROP_WORKBENCH", -2f, 1f) } },
            { FarmMarketTheme.Crops, new[] { new InteriorPropSpec("PM_FRM_PROP_WORKBENCH", 2f, 1f) } },
            { FarmMarketTheme.Orchard, new[]
                {
                    new InteriorPropSpec("PM_FRM_PROP_FRUIT_CRATE", -1.5f, 0.5f),
                    new InteriorPropSpec("PM_FRM_PROP_FRUIT_CRATE", 1.5f, 0.5f)
                } },
            { FarmMarketTheme.Livestock, new InteriorPropSpec[0] }, // курятник самодостаточен
            { FarmMarketTheme.Apiary, new[]
                {
                    new InteriorPropSpec("PM_FRM_PROP_HONEY_CRATE", -1.5f, 0.5f),
                    new InteriorPropSpec("PM_FRM_PROP_HONEY_CRATE", 1.5f, 0.5f)
                } },
            { FarmMarketTheme.Fiber, new InteriorPropSpec[0] },
            { FarmMarketTheme.Artisan, new[] { new InteriorPropSpec("PM_FRM_PROP_DAIRY_BOXES", 0f, 2f) } },
            { FarmMarketTheme.Carpentry, new[]
                {
                    new InteriorPropSpec("PM_FRM_PROP_BARREL", -1.5f, 0f),
                    new InteriorPropSpec("PM_FRM_PROP_BARREL", 0f, 0f),
                    new InteriorPropSpec("PM_FRM_PROP_BARREL", 1.5f, 0f)
                } },
            { FarmMarketTheme.Herbal, new InteriorPropSpec[0] }
        };

        // Двор пром-пары (площадка 24x16 без здания): расстановка вдоль краёв, центр — проход.
        private static readonly Dictionary<FarmMarketTheme, YardPropSpec[]> YardProps = new Dictionary<FarmMarketTheme, YardPropSpec[]>
        {
            { FarmMarketTheme.Timber, new[] { new YardPropSpec("PM_FRM_PROP_TREE_PINE", 3), new YardPropSpec("PM_FRM_PROP_LOGPILE", 2) } },
            { FarmMarketTheme.Crops, new[] { new YardPropSpec("PM_FRM_PROP_CROPBED_2X6", 4) } },
            { FarmMarketTheme.Orchard, new[] { new YardPropSpec("PM_FRM_PROP_TREE_FRUIT", 4) } },
            { FarmMarketTheme.Livestock, new[] { new YardPropSpec("PM_FRM_PROP_HAYBALE", 2), new YardPropSpec("PM_FRM_PROP_TROUGH", 1) } },
            { FarmMarketTheme.Apiary, new[] { new YardPropSpec("PM_FRM_PROP_HIVE", 8) } },
            { FarmMarketTheme.Fiber, new[] { new YardPropSpec("PM_FRM_PROP_CROPBED_2X6", 3), new YardPropSpec("PM_FRM_PROP_DRYING_RACK", 1) } },
            { FarmMarketTheme.Artisan, new[] { new YardPropSpec("PM_FRM_PROP_SMOKER", 1), new YardPropSpec("PM_FRM_PROP_LOGPILE", 1) } },
            { FarmMarketTheme.Carpentry, new[] { new YardPropSpec("PM_FRM_PROP_BARREL", 4), new YardPropSpec("PM_FRM_PROP_LOGPILE", 1) } },
            { FarmMarketTheme.Herbal, new[] { new YardPropSpec("PM_FRM_PROP_FLOWERBED_2X6", 4) } }
        };

        private sealed class PlatformSpec
        {
            public string Role;
            public string PrefabName;
            public Vector3 Center;
            public float Yaw;
            public float HalfX;
            public float HalfZ;
            public bool Round;
            public int Index;
            public int Houses;
            public int Industrial;
            // T-FARMGEN02: номер пром-пары (0=главная, 1=вторая, 2+=склад); -1 у непро­мышленных.
            public int IndustrialPair = -1;
            // T-FARMGEN02: кандидатов в дома, отклонённых из-за проёма в проходе перед дверью.
            public int HousesRejectedOpening;
            // Направление на двор (+1/-1 по Z) для пром-пары «двор + склад»; 0 у остальных площадок.
            public float ShedSide;
            public Transform Root;
            public readonly List<Rect> Occupied = new List<Rect>();
            public readonly List<Rect> Reserved = new List<Rect>();
            // Корпуса домов: нужны отдельно от Occupied, чтобы проход перед дверями
            // мог пересекаться с проходом соседнего ряда (общий коридор).
            public readonly List<Rect> HouseBodies = new List<Rect>();
            // Проёмы в ограждении настила (XZ, локально площадки): под мостики, лестницы
            // падов и стык двор–склад. Без них персонаж упирается в перила кит-площадки.
            public readonly List<Opening> Openings = new List<Opening>();
            public readonly List<PadSpec> Pads = new List<PadSpec>();
            public readonly List<HouseSlot> HouseSlots = new List<HouseSlot>();
        }

        /// <summary>
        /// Проём в ограждении настила. Площадка может быть повёрнута (у хаба yaw -45),
        /// а мостик всегда приходит в осях секции, поэтому проём — не Rect, а повёрнутый
        /// прямоугольник в плоскости XZ настила: центр + полуразмеры + угол прямоугольника.
        /// </summary>
        private struct Opening
        {
            public Vector2 Center;
            public Vector2 Half;
            public float Yaw;
            // Ось X прямоугольника направлена вглубь настила (проход поперёк кромки).
            // У проёма под мостик это так, у проёма под лестницу пада — нет (там вглубь идёт Y).
            public bool DepthIsX;

            public Opening(Vector2 center, Vector2 half, float yaw, bool depthIsX = true)
            {
                Center = center;
                Half = half;
                Yaw = yaw;
                DepthIsX = depthIsX;
            }

            /// <summary>Точка в осях площадки → оси прямоугольника проёма.</summary>
            private Vector2 ToFrame(Vector3 deckPoint)
            {
                var d = new Vector2(deckPoint.x, deckPoint.z) - Center;
                return RotateXZ(d, -Yaw);
            }

            public bool ContainsPoint(Vector3 deckPoint)
            {
                var d = ToFrame(deckPoint);
                return Mathf.Abs(d.x) <= Half.x && Mathf.Abs(d.y) <= Half.y;
            }

            /// <summary>
            /// Пересекается ли проекция треугольника с проёмом. Режем по пересечению, а не по
            /// «вершина внутри»: перекладина, проходящая сквозь проём концами наружу, при
            /// проверке вершин остаётся и перекрывает проход.
            /// </summary>
            public bool IntersectsTriangle(Vector3 a, Vector3 b, Vector3 c)
            {
                return TriangleRectOverlap(ToFrame(a), ToFrame(b), ToFrame(c), Half);
            }

            public string Key()
            {
                return $"{Center.x:0.00}/{Center.y:0.00}/{Half.x:0.00}/{Half.y:0.00}/{Yaw:0.0}";
            }
        }

        private sealed class HouseSlot
        {
            public string PrefabName;
            public Vector3 LocalPos;
            public float Yaw;
        }

        private sealed class BridgeSpec
        {
            public float Length;
            public Vector3 LocalCenter;
            public float LocalYaw;
            public string Name;
        }

        private sealed class PadSpec
        {
            public PlatformSpec Owner;
            public Vector3 LocalCenter;
            public string PadId;
            public float Yaw;
            public float Side;
        }

        private sealed class FarmPlan
        {
            public readonly List<PlatformSpec> Platforms = new List<PlatformSpec>();
            public readonly List<BridgeSpec> Bridges = new List<BridgeSpec>();
            public readonly List<BridgeSpec> AnnexBridges = new List<BridgeSpec>();
            public int HousesRequested;
            public int IndustrialRequested;
            public int HousesPlaced;
            public int IndustrialPlaced;
            public int PadsRequested;
            public int PadsPlaced;
        }

        [MenuItem("ProjectC/World/Farm Generator/Open Farm Generator…", false, 430)]
        public static void OpenWindow()
        {
            EditorWindow.GetWindow<FarmGeneratorWindow>("Farm Generator");
        }

        [MenuItem("ProjectC/World/Farm Generator/Generate Sample Farm (seed 1001)", false, 431)]
        public static void GenerateSample()
        {
            var s = new FarmGenerationSettings
            {
                seed = 1001,
                namespaceId = "Primium_farm_gen_sample",
                displayName = "Генеративная ферма (sample)",
                theme = FarmMarketTheme.Timber,
                houses = 6,
                industrial = 3,
                dockPads = 2,
                propsPerPlatform = 8
            };
            LogReport(Generate(s));
        }

        [MenuItem("ProjectC/World/Farm Generator/Preview Layout (лог, без ассетов)", false, 432)]
        public static void PreviewSample()
        {
            var s = new FarmGenerationSettings();
            Debug.Log(PreviewToLog(s));
        }

        public static string PreviewToLog(FarmGenerationSettings s)
        {
            var plan = Plan(s);
            var lines = new List<string>
            {
                $"[FarmGenerator] Превью seed={s.seed}, тема={s.theme}, платформ={plan.Platforms.Count}"
            };
            foreach (var p in plan.Platforms)
            {
                lines.Add($"  {p.Role} #{p.Index}: center={p.Center}, yaw={p.Yaw}, " +
                          $"size={p.HalfX * 2:0.#}x{p.HalfZ * 2:0.#}, домов={p.Houses}, " +
                          $"пром={p.Industrial}, падов={p.Pads.Count}");
            }
            lines.Add($"  Мостов: {plan.Bridges.Count + plan.AnnexBridges.Count}, " +
                      $"домов: {plan.HousesPlaced}/{plan.HousesRequested}, " +
                      $"пром: {plan.IndustrialPlaced}/{plan.IndustrialRequested}, " +
                      $"падов: {plan.PadsPlaced}/{plan.PadsRequested}");
            return string.Join("\n", lines);
        }

        public static GenerationReport Generate(FarmGenerationSettings s)
        {
            var report = new GenerationReport();
            if (!ValidateSettings(s, report)) return report;
            EnsureDeckMeshesReadable(report);

            var plan = Plan(s);
            report.platforms = plan.Platforms.Count;
            // T-FARMGEN02 (Task F): дома, отклонённые из-за проёма в проходе перед дверью, — только в notes.
            int rejectedHouses = plan.Platforms.Sum(x => x.HousesRejectedOpening);
            if (rejectedHouses > 0)
                report.notes.Add("Домов отклонено из-за проёмов в проходе перед дверью: " + rejectedHouses);

            // T-FARMGEN02: случайная тема — только из 9 разрешённых (Next(0,7) ломал новые номера enum).
            var theme = s.randomTheme ? RandomThemes[new System.Random(s.seed).Next(RandomThemes.Length)] : s.theme;
            s.theme = theme;
            report.notes.Add($"Тема рынка: {theme} — {ThemeNames[theme]}");
            // T-FARMGEN03: опор в префабе нет — после постановки в сцену их печёт Farm Supports.
            report.notes.Add("Опоры в префаб не встроены (T-FARMGEN03): адаптивные башни — Tools/ProjectC/World/Farm Supports в сцене");

            var dockDef = CreateDockDefinition(s, report);
            var marketConfig = CreateMarketConfig(s, theme, report);
            report.dockDefinitionPath = dockDef != null ? AssetDatabase.GetAssetPath(dockDef) : null;
            report.marketConfigPath = marketConfig != null ? AssetDatabase.GetAssetPath(marketConfig) : null;

            var root = new GameObject(s.displayName.Trim());
            root.layer = 0;
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            try
            {
                BuildStationRoot(root, s, dockDef);
                BuildPlatforms(root.transform, plan, s, report);
                BuildBridges(root.transform, plan, report);
                BuildPadsAndStairs(plan, report);
                BuildManagers(root.transform, plan, s, marketConfig, report);
                BuildCrowd(root.transform, s, report);
                BuildProps(plan, s, report);
                // T-FARMLIGHT01: лампы PRIMUM_FARMLIGHT внутри префаба (свет ведут пул и группа ALIC).
                int farmLights = GeneratedFarmLighting.ApplyToFarmRoot(root);
                if (farmLights > 0) report.notes.Add("Ламп PRIMUM_FARMLIGHT: " + farmLights);
                return SavePrefab(root, s, report);
            }
            catch (Exception ex)
            {
                report.problems.Add("Исключение при сборке: " + ex.Message + "\n" + ex.StackTrace);
                return report;
            }
            finally
            {
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static bool ValidateSettings(FarmGenerationSettings s, GenerationReport report)
        {
            if (string.IsNullOrWhiteSpace(s.namespaceId))
            {
                report.problems.Add("namespaceId пуст");
                return false;
            }
            if (!s.namespaceId.All(ch => char.IsLetterOrDigit(ch) || ch == '_'))
            {
                report.problems.Add("namespaceId: только буквы, цифры и _");
                return false;
            }
            if (string.IsNullOrWhiteSpace(s.displayName))
            {
                report.problems.Add("displayName пуст");
                return false;
            }

            foreach (var name in RequiredParts())
                if (LoadPart(name) == null)
                    report.problems.Add($"Нет подпрефаба: {KitFolder}/{name}.prefab");

            if (AssetDatabase.LoadAssetAtPath<GameObject>(MarketNpcPrefabPath) == null)
                report.problems.Add("Нет префаба NPC рынка: " + MarketNpcPrefabPath);
            if (AssetDatabase.LoadAssetAtPath<TradeDatabase>(TradeDatabasePath) == null)
                report.problems.Add("Нет TradeItemDatabase: " + TradeDatabasePath);
            if (AssetDatabase.LoadAssetAtPath<ModuleShopDatabase>(ModuleShopDbPath) == null)
                report.problems.Add("Нет ModuleShopDatabase: " + ModuleShopDbPath);
            // T-FARMGEN02: ларёк и конфиг фермерской толпы — обязательны для генерации.
            foreach (var stallPath in new[] { StallCounterPath, StallCanopyPath, StallScalePath })
                if (AssetDatabase.LoadAssetAtPath<GameObject>(stallPath) == null)
                    report.problems.Add("Нет префаба ларька: " + stallPath);
            if (AssetDatabase.LoadAssetAtPath<PrimumCrowdConfig>(FarmCrowdConfigPath) == null)
                report.problems.Add("Нет конфига фермерской толпы: " + FarmCrowdConfigPath);

            s.houses = Mathf.Clamp(s.houses, 3, 10);
            s.industrial = Mathf.Clamp(s.industrial, 2, 10);
            s.dockPads = Mathf.Clamp(s.dockPads, 1, 4);
            s.propsPerPlatform = Mathf.Clamp(s.propsPerPlatform, 0, 24);
            return report.problems.Count == 0;
        }

        private static string[] RequiredParts()
        {
            return new[]
            {
                "PM_FRM_PT_PLATFORM",
                "PM_FRM_PT_PLATFORM_RECT_24X16",
                "PM_FRM_PT_PLATFORM_RECT_12X8",
                // T-FARMGEN03: PM_FRM_PT_PLATFORM_SUPPORT больше не спавнится (опоры — адаптивный бейк в сцене).
                "PM_FRM_PT_BRIDGE_6M",
                "PM_FRM_PT_BRIDGE_12M",
                "PM_FRM_PT_DOCKING_PAD",
                "PM_FRM_PT_STAIRS_35",
                "PM_FRM_PT_HOUSE_CNT_1F",
                "PM_FRM_PT_HOUSE_CNT_2F",
                "PM_FRM_PT_WAREHOUSE_2F",
                "PM_FRM_PT_PRODUCTION",
                "PM_FRM_PROP_CRATE_L",
                "PM_FRM_PROP_CRATE_S",
                "PM_FRM_PROP_BARREL",
                "PM_FRM_PROP_CONTAINER_S",
                "PM_FRM_PROP_PALLET",
                // T-FARMGEN02 (Task C): новые тематические здания и пропы (47-частный кит v2).
                "PM_FRM_PT_WORKSHOP_8X6",
                "PM_FRM_PT_GREENHOUSE_12X8",
                "PM_FRM_PT_SAWMILL_12X8",
                "PM_FRM_PT_ORCHARD_DOME",
                "PM_FRM_PT_BARN_12X8",
                "PM_FRM_PT_COOP_6X4",
                "PM_FRM_PT_APIARY_SHED_6X4",
                "PM_FRM_PT_COOPERAGE_8X6",
                "PM_FRM_PROP_TREE_PINE",
                "PM_FRM_PROP_TREE_FRUIT",
                "PM_FRM_PROP_LOGPILE",
                "PM_FRM_PROP_CROPBED_2X6",
                "PM_FRM_PROP_FLOWERBED_2X6",
                "PM_FRM_PROP_HIVE",
                "PM_FRM_PROP_HAYBALE",
                "PM_FRM_PROP_TROUGH",
                "PM_FRM_PROP_SAWMILL_FRAME",
                "PM_FRM_PROP_WORKBENCH",
                "PM_FRM_PROP_FRUIT_CRATE",
                "PM_FRM_PROP_HONEY_CRATE",
                "PM_FRM_PROP_LOOM",
                "PM_FRM_PROP_BAKERY_OVEN",
                "PM_FRM_PROP_DAIRY_BOXES",
                "PM_FRM_PROP_DRYING_RACK",
                "PM_FRM_PROP_SMOKER",
                "PM_FRM_PROP_WOOL_BALE"
            };
        }

        private static GameObject LoadPart(string name)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(KitFolder + "/" + name + ".prefab");
        }

        private static FarmPlan Plan(FarmGenerationSettings s)
        {
            var rng = new System.Random(s.seed);
            var plan = new FarmPlan
            {
                HousesRequested = s.houses,
                IndustrialRequested = s.industrial,
                PadsRequested = s.dockPads
            };

            var hub = new PlatformSpec
            {
                Role = "Hub",
                PrefabName = "PM_FRM_PT_PLATFORM",
                Center = Vector3.zero,
                Yaw = -45f,
                HalfX = RoundHubRadius,
                HalfZ = RoundHubRadius,
                Round = true,
                Index = 0
            };
            plan.Platforms.Add(hub);

            // Плаза хаба: маркет, ремонтный менеджер и кромка без пада (T-FARMGEN03) — без пропсов.
            hub.Reserved.Add(Rect.MinMaxRect(-5.5f, -2.0f, 5.5f, 3.5f));
            hub.Reserved.Add(Rect.MinMaxRect(-2.5f, 8.0f, 2.5f, 12.0f));

            var roles = new List<string>();
            int industrialLeft = s.industrial;
            int houseSlotsLeft = s.houses;
            while (industrialLeft > 0 || houseSlotsLeft > 0)
            {
                bool wantIndustrial = industrialLeft > 0 && (houseSlotsLeft <= 0 || rng.Next(2) == 0);
                if (wantIndustrial)
                {
                    roles.Add("Industrial");
                    industrialLeft--;
                }
                else
                {
                    roles.Add("Residential");
                    houseSlotsLeft -= 4;
                }
                if (roles.Count >= 16) break;
            }

            PlatformSpec prev = hub;
            float prevHalfX = RoundHubRadius;
            for (int i = 0; i < roles.Count; i++)
            {
                float gap = rng.Next(2) == 0 ? 6f : 12f;
                var center = new Vector3(prev.Center.x + prevHalfX + gap + RectHalfX, 0f, 0f);
                PlatformSpec chainDeck;
                if (roles[i] == "Industrial")
                {
                    // Пром-здание 15.8x20.7 м вместе с порогом ворот не влезает на 24x16:
                    // ставим его на отдельную площадку, а ворота выводим на свободный двор.
                    chainDeck = AddIndustrialYard(plan, center, rng);
                }
                else
                {
                    chainDeck = new PlatformSpec
                    {
                        Role = "Residential",
                        PrefabName = "PM_FRM_PT_PLATFORM_RECT_24X16",
                        Center = center,
                        Yaw = rng.Next(2) == 0 ? 0f : 180f,
                        HalfX = RectHalfX,
                        HalfZ = RectHalfZ,
                        Index = plan.Platforms.Count
                    };
                    plan.Platforms.Add(chainDeck);
                }

                plan.Bridges.Add(new BridgeSpec
                {
                    Length = gap,
                    LocalCenter = new Vector3(prev.Center.x + prevHalfX + gap * 0.5f, 0f, 0f),
                    LocalYaw = 0f,
                    Name = "Bridge_" + (plan.Bridges.Count + 1).ToString("00")
                });
                OpenBridgeSide(prev, 1f);
                OpenBridgeSide(chainDeck, -1f);
                prev = chainDeck;
                prevHalfX = RectHalfX;
            }

            var annex = new PlatformSpec
            {
                Role = "Annex",
                PrefabName = "PM_FRM_PT_PLATFORM_RECT_12X8",
                Center = new Vector3(prev.Center.x + prevHalfX + 6f + AnnexHalfX, 0f, 0f),
                Yaw = 0f,
                HalfX = AnnexHalfX,
                HalfZ = AnnexHalfZ,
                Index = plan.Platforms.Count
            };
            plan.Platforms.Add(annex);
            plan.AnnexBridges.Add(new BridgeSpec
            {
                Length = 6f,
                LocalCenter = new Vector3(prev.Center.x + prevHalfX + 3f, 0f, 0f),
                LocalYaw = 0f,
                Name = "Bridge_Annex"
            });
            OpenBridgeSide(prev, 1f);
            OpenBridgeSide(annex, -1f);

            foreach (var p in plan.Platforms.Where(x => x.Role == "Residential"))
            {
                int want = Mathf.Min(4, plan.HousesRequested - plan.HousesPlaced);
                p.Houses = PlantHouses(p, want, rng);
                plan.HousesPlaced += p.Houses;
            }

            int industrialPair = 0;
            foreach (var p in plan.Platforms.Where(x => x.Role == "Industrial"))
            {
                p.Industrial = 1;
                // T-FARMGEN02: порядок пар = порядок в плане (главная, вторая, далее склад).
                p.IndustrialPair = industrialPair++;
                plan.IndustrialPlaced++;
            }

            // T-FARMGEN03: пады — только к прямоугольным пром-платформам (IndustrialYard/Shed).
            // Круглая Hub падов не получает: она только соединяет площадки мостами
            // (в будущем на неё может заходить паром и т.п.).
            // Слоты: сначала наружные +Z (фасадные) кромки пром-пар по порядку плана —
            // северная площадка пары (Yard или Shed, кто севернее); затем наружные −Z кромки;
            // последним — Annex (+Z). Для gen_01 это даёт Yard_03 (+Z) и Shed_06 (+Z), как в ручной правке.
            var northSlots = new List<PlatformSpec>();
            var southSlots = new List<PlatformSpec>();
            foreach (var yard in plan.Platforms.Where(x => x.Role == "IndustrialYard"))
            {
                var shed = plan.Platforms.FirstOrDefault(x => x.Role == "Industrial" && x.Index == yard.Index + 1);
                if (shed == null) continue;
                if (yard.ShedSide > 0f) { northSlots.Add(shed); southSlots.Add(yard); }
                else { northSlots.Add(yard); southSlots.Add(shed); }
            }
            foreach (var p in northSlots)
                if (plan.PadsPlaced < plan.PadsRequested) AddPad(p, plan, "Pad_" + p.Index.ToString("00"), 1f);
            foreach (var p in southSlots)
                if (plan.PadsPlaced < plan.PadsRequested) AddPad(p, plan, "Pad_" + p.Index.ToString("00"), -1f);
            if (plan.PadsPlaced < plan.PadsRequested) AddPad(annex, plan, "Pad_Annex", 1f);

            return plan;
        }

        /// <summary>
        /// Пром-единица = две площадки 24x16: двор (в линии мостов, открытый) и настил под склад.
        /// Склад ставится на второй, ворота ангара смотрят на двор, поэтому выход ведёт на настил,
        /// к мостам и паду, а не в обрыв. Возвращает площадку, которая продолжает цепочку мостов.
        /// </summary>
        private static PlatformSpec AddIndustrialYard(FarmPlan plan, Vector3 center, System.Random rng)
        {
            float sign = rng.Next(2) == 0 ? 1f : -1f;

            var yard = new PlatformSpec
            {
                Role = "IndustrialYard",
                PrefabName = "PM_FRM_PT_PLATFORM_RECT_24X16",
                Center = center,
                Yaw = 0f,
                HalfX = RectHalfX,
                HalfZ = RectHalfZ,
                Index = plan.Platforms.Count,
                ShedSide = sign
            };
            plan.Platforms.Add(yard);

            var shed = new PlatformSpec
            {
                Role = "Industrial",
                PrefabName = "PM_FRM_PT_PLATFORM_RECT_24X16",
                Center = new Vector3(center.x, 0f, center.z + sign * IndustrialYardDepth),
                Yaw = 0f,
                HalfX = RectHalfX,
                HalfZ = RectHalfZ,
                Index = plan.Platforms.Count,
                ShedSide = sign
            };
            plan.Platforms.Add(shed);

            // Полоса перед воротами на дворе — проход, пропсы туда не ставим.
            float edge = sign * RectHalfZ;
            yard.Reserved.Add(Rect.MinMaxRect(-5.5f, Mathf.Min(edge, edge - sign * 5f), 5.5f, Mathf.Max(edge, edge - sign * 5f)));

            // Стык двор–склад: воротная стена обоих настилов должна быть прорезана,
            // иначе персонаж из ангара упирается в забор, а не выходит на двор.
            OpenSideZ(yard, sign, IndustrialJointHalfWidth);
            OpenSideZ(shed, -sign, IndustrialJointHalfWidth);

            return yard;
        }

        /// <summary>
        /// Габарит дома в плоскости настила для нужного поворота (в осях площадки).
        /// Пивот дома стоит не в центре корпуса, поэтому прямоугольник считается от пивота.
        /// </summary>
        private static Rect HouseFootprint(string prefabName, float yaw)
        {
            var b = MeasurePrefab(prefabName);
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, 180f)) < 1f)
                return Rect.MinMaxRect(-b.max.x, -b.max.z, -b.min.x, -b.min.z);
            return Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z);
        }

        /// <summary>
        /// Раскладка домов по ИЗМЕРЕННЫМ габаритам подпрефаба (1F 9.34x3.90, 2F 10.61x5.11),
        /// а не по константам 9x3. Ряды идут от краёв настила внутрь, дверями к общему
        /// проходу, поэтому порог дома всегда стоит на настиле, а не свисает с кромки.
        /// </summary>
        private static int PlantHouses(PlatformSpec p, int want, System.Random rng)
        {
            p.HouseSlots.Clear();
            if (want <= 0) return 0;

            float xLo = -p.HalfX + DeckInset;
            float xHi = p.HalfX - DeckInset;
            float zLo = -p.HalfZ + DeckInset;
            float zHi = p.HalfZ - DeckInset;
            float zDeckLo = -p.HalfZ + 0.2f;
            float zDeckHi = p.HalfZ - 0.2f;

            int placed = 0;
            bool facePlus = true;
            while (placed < want)
            {
                // 1) набираем дома вдоль ряда, пока они влезают по X
                var parts = new List<string>();
                var widths = new List<float>();
                float x = xLo;
                while (placed + parts.Count < want)
                {
                    string part = rng.NextDouble() < 0.3 ? "PM_FRM_PT_HOUSE_CNT_2F" : "PM_FRM_PT_HOUSE_CNT_1F";
                    float w = HouseFootprint(part, facePlus ? 0f : 180f).width;
                    if (x + w > xHi + 0.001f)
                    {
                        // 2F шире 1F — если не влез, пробуем одноэтажный, а не бросаем ряд
                        if (part == "PM_FRM_PT_HOUSE_CNT_2F") part = "PM_FRM_PT_HOUSE_CNT_1F";
                        w = HouseFootprint(part, facePlus ? 0f : 180f).width;
                        if (x + w > xHi + 0.001f) break;
                    }
                    parts.Add(part);
                    widths.Add(w);
                    x += w + BuildingGap;
                }
                if (parts.Count == 0) break;

                float rowDepth = 0f;
                foreach (var part in parts)
                    rowDepth = Mathf.Max(rowDepth, HouseFootprint(part, facePlus ? 0f : 180f).height);

                // 2) полоса ряда от свободного края + проход перед дверями
                float bandLo, bandHi, apronLo, apronHi;
                if (facePlus)
                {
                    bandLo = zLo;
                    bandHi = zLo + rowDepth;
                    if (bandHi > zHi + 0.001f) break;
                    apronLo = bandHi;
                    apronHi = bandHi + DoorApron;
                    if (apronHi > zDeckHi) break; // проход ушёл бы с настила
                }
                else
                {
                    bandHi = zHi;
                    bandLo = zHi - rowDepth;
                    if (bandLo < zLo - 0.001f) break;
                    apronHi = bandLo;
                    apronLo = bandLo - DoorApron;
                    if (apronLo < zDeckLo) break;
                }

                // 3) ставим дома ряда; край с дверью прижимаем к проходу
                int before = placed;
                float cursorX = xLo;
                for (int i = 0; i < parts.Count && placed < want; i++)
                {
                    float yaw = facePlus ? 0f : 180f;
                    var fp = HouseFootprint(parts[i], yaw);
                    float pivotZ = facePlus ? bandHi - fp.yMax : bandLo - fp.yMin;
                    var body = Rect.MinMaxRect(cursorX + fp.xMin, pivotZ + fp.yMin,
                        cursorX + fp.xMax, pivotZ + fp.yMax);
                    var apron = Rect.MinMaxRect(body.xMin - 0.4f, apronLo, body.xMax + 0.4f, apronHi);
                    // T-FARMGEN02 (Task F): проход перед дверью (DoorApron) не должен пересекать
                    // проём в ограждении — иначе дом встанет поперёк входа с моста/лестницы.
                    // Openings уже в осях площадки (Center — локальный XZ площадки).
                    bool openingHit = ApronIntersectsOpening(p, apron);
                    if (openingHit && IsFree(p, body) && IsApronFree(p, apron))
                        p.HousesRejectedOpening++;
                    if (!openingHit && IsFree(p, body) && IsApronFree(p, apron))
                    {
                        p.Occupied.Add(body);
                        p.Occupied.Add(apron);
                        p.HouseBodies.Add(body);
                        p.HouseSlots.Add(new HouseSlot
                        {
                            PrefabName = parts[i],
                            LocalPos = new Vector3(cursorX - fp.xMin, 0f, pivotZ),
                            Yaw = yaw
                        });
                        placed++;
                    }
                    cursorX += widths[i] + BuildingGap;
                }
                if (placed == before) break;

                // 4) следующий ряд начинается за проходом текущего
                if (facePlus) zLo = apronHi + RowGap;
                else zHi = apronLo - RowGap;
                facePlus = !facePlus;
            }
            return placed;
        }

        /// <summary>
        /// T-FARMGEN03: привязка пада к площадке — по забору пада, а не по глубине старого кит-пада.
        /// Нос корабля при посадке смотрит на платформу (SnapYawOffset 180°), забор FNC_Rails
        /// стоит на стороне носа (локальный −Z пада): наружную грань рельсов ставим в PadRailGap
        /// за кромкой площадки, рут — дальше на измеренное расстояние рут→рельсы. Формула работает
        /// для пада любого класса: расстояние меряется из префаба (PadRailFaceDistance), не хардкодится.
        /// Следствие: направляющие парковки PRK_Guides (локальный −Z от палубы) уходят под площадку
        /// на уровне рута (−PadDrop) — так задумано (замерено по ручной правке gen_01).
        /// Лестница-чайлд остаётся на (0,0,−PadDepth/2) от рута пада, как была (T-FARMGEN03: к площадке
        /// она при такой длине пада не дотягивается — известный разрыв, см. docs/dev/T-FARMGEN03).
        /// </summary>
        private static void AddPad(PlatformSpec p, FarmPlan plan, string id, float side)
        {
            if (plan.PadsPlaced >= plan.PadsRequested) return;
            float z = side * (p.HalfZ + PadRailGap + PadRailFaceDistance());
            p.Pads.Add(new PadSpec
            {
                Owner = p,
                PadId = id,
                LocalCenter = new Vector3(0f, -PadDrop, z),
                Yaw = side > 0f ? 0f : 180f,
                Side = side
            });
            // Проём в ограждении площадки на оси пада — прорезаем перила под неё.
            OpenSideZ(p, side, PadStairHalfWidth);
            plan.PadsPlaced++;
        }

        /// <summary>
        /// T-FARMGEN03: расстояние от рута DockPad_* до наружной (к платформе) грани забора
        /// FNC_Rails в локальном −Z префаба пада. Для Medium: рельсы z −47.14…−46.48 → 47.14.
        /// Меряется один раз LoadPrefabContents; нет рельсов — фолбэк по общему min.z модели.
        /// </summary>
        private static float PadRailFaceDistance()
        {
            if (_padRailFaceDistance.HasValue) return _padRailFaceDistance.Value;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PadPrefabPath);
            if (prefab == null)
                throw new InvalidOperationException("Не найден префаб пада: " + PadPrefabPath);
            var root = PrefabUtility.LoadPrefabContents(PadPrefabPath);
            try
            {
                Renderer rails = null;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.gameObject.name.Contains("FNC_Rails")) { rails = r; break; }
                }
                Bounds b;
                if (rails != null)
                {
                    b = LocalRendererBounds(rails.transform, root.transform);
                }
                else
                {
                    b = LocalRendererBounds(root.transform, root.transform);
                }
                _padRailFaceDistance = -b.min.z;
                return _padRailFaceDistance.Value;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Проём под мостик на стороне ±X. Мостик строится в осях секции и приходит к кромке
        /// настила в точке (sign*HalfX, 0), а площадка может быть повёрнута — у хаба yaw -45.
        /// Поэтому центр проёма переводим из осей секции в оси площадки: иначе прорезь уходит
        /// вбок на угол поворота, а вход с моста остаётся за перилами (перекрыт).
        /// </summary>
        private static void OpenBridgeSide(PlatformSpec p, float sign)
        {
            var center = RotateXZ(new Vector2(sign * p.HalfX, 0f), p.Yaw);
            p.Openings.Add(new Opening(center, new Vector2(1.6f, 1.8f), p.Yaw, true));
        }

        /// <summary>
        /// Проём на стороне ±Z — под лестницу пада или стык двор–склад. Пад и второй настил
        /// пром-пары ставятся в осях самой площадки, поэтому поворот проёма не нужен.
        /// </summary>
        private static void OpenSideZ(PlatformSpec p, float sign, float halfWidth)
        {
            p.Openings.Add(new Opening(new Vector2(0f, sign * p.HalfZ),
                new Vector2(halfWidth, 1.6f), 0f, false));
        }

        /// <summary>Поворот вектора в плоскости настила (x, z) на угол в градусах.</summary>
        private static Vector2 RotateXZ(Vector2 v, float deg)
        {
            if (Mathf.Abs(deg) < 0.01f) return v;
            float t = deg * Mathf.Deg2Rad;
            float cs = Mathf.Cos(t), sn = Mathf.Sin(t);
            return new Vector2(v.x * cs - v.y * sn, v.x * sn + v.y * cs);
        }

        /// <summary>Пересечение треугольника и прямоугольника с центром в нуле (SAT в плоскости).</summary>
        private static bool TriangleRectOverlap(Vector2 a, Vector2 b, Vector2 c, Vector2 half)
        {
            for (int i = 0; i < 5; i++)
            {
                Vector2 axis;
                if (i == 0) axis = Vector2.right;
                else if (i == 1) axis = Vector2.up;
                else
                {
                    Vector2 e = i == 2 ? b - a : i == 3 ? c - b : a - c;
                    if (e.sqrMagnitude < 1e-10f) continue;
                    axis = new Vector2(-e.y, e.x).normalized;
                }

                float p0 = Vector2.Dot(a, axis);
                float p1 = Vector2.Dot(b, axis);
                float p2 = Vector2.Dot(c, axis);
                float lo = Mathf.Min(p0, Mathf.Min(p1, p2));
                float hi = Mathf.Max(p0, Mathf.Max(p1, p2));
                float r = half.x * Mathf.Abs(axis.x) + half.y * Mathf.Abs(axis.y);
                if (hi < -r || lo > r) return false;
            }
            return true;
        }

        private static bool IsFree(PlatformSpec p, Rect r)
        {
            foreach (var o in p.Occupied) if (o.Overlaps(r)) return false;
            foreach (var o in p.Reserved) if (o.Overlaps(r)) return false;
            return true;
        }

        /// <summary>Проход перед дверями не должен налезать только на корпус дома, с другим проходом можно.</summary>
        private static bool IsApronFree(PlatformSpec p, Rect r)
        {
            foreach (var o in p.Reserved) if (o.Overlaps(r)) return false;
            foreach (var o in p.HouseBodies) if (o.Overlaps(r)) return false;
            return true;
        }

        /// <summary>
        /// T-FARMGEN02 (Task F): пересекается ли проход-перед-дверью (Rect в осях площадки, y=z)
        /// с каким-либо проёмом. Углы прохода переводим в оси проёма (обратный поворот на -Yaw
        /// относительно Center, как Opening.ToFrame) и сравниваем с AABB проёма — консервативно.
        /// </summary>
        private static bool ApronIntersectsOpening(PlatformSpec p, Rect apron)
        {
            if (p.Openings.Count == 0) return false;
            var corners = new[]
            {
                new Vector2(apron.xMin, apron.yMin), new Vector2(apron.xMax, apron.yMin),
                new Vector2(apron.xMax, apron.yMax), new Vector2(apron.xMin, apron.yMax)
            };
            foreach (var o in p.Openings)
            {
                var min = new Vector2(float.MaxValue, float.MaxValue);
                var max = new Vector2(float.MinValue, float.MinValue);
                foreach (var c in corners)
                {
                    var f = RotateXZ(c - o.Center, -o.Yaw);
                    min = Vector2.Min(min, f);
                    max = Vector2.Max(max, f);
                }
                if (min.x <= o.Half.x && max.x >= -o.Half.x && min.y <= o.Half.y && max.y >= -o.Half.y)
                    return true;
            }
            return false;
        }

        private static bool RectInDeck(PlatformSpec p, Rect r)
        {
            return r.xMin >= -p.HalfX + 0.2f && r.xMax <= p.HalfX - 0.2f &&
                   r.yMin >= -p.HalfZ + 0.2f && r.yMax <= p.HalfZ - 0.2f;
        }

        private static void BuildStationRoot(GameObject root, FarmGenerationSettings s, DockStationDefinition dockDef)
        {
            root.AddComponent<NetworkObject>();

            var sphere = root.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = 60f;

            var comm = root.AddComponent<OuterCommZone>();
            using (var so = new SerializedObject(comm))
            {
                so.FindProperty("stationId").stringValue = "DockStation_" + s.namespaceId;
                so.FindProperty("commRange").floatValue = 1000f;
                so.FindProperty("triggerRadius").floatValue = 60f;
                so.FindProperty("drawGizmos").boolValue = true;
                so.ApplyModifiedProperties();
            }
            EditorUtility.SetDirty(comm);

            var dock = root.AddComponent<DockStationController>();
            using (var so = new SerializedObject(dock))
            {
                so.FindProperty("dockStationDefinition").objectReferenceValue = dockDef;
                so.FindProperty("debugMode").boolValue = false;
                so.ApplyModifiedProperties();
            }
            EditorUtility.SetDirty(dock);

            if (root.GetComponent<PadStateSync>() == null) root.AddComponent<PadStateSync>();
        }

        private static void BuildPlatforms(Transform root, FarmPlan plan, FarmGenerationSettings s, GenerationReport report)
        {
            var group = NewGroup("Platforms", root);
            foreach (var p in plan.Platforms)
            {
                var holder = new GameObject("Platform_" + p.Index.ToString("00") + "_" + p.Role);
                holder.layer = StructureLayer;
                holder.transform.SetParent(group, false);
                holder.transform.localPosition = p.Center;
                holder.transform.localRotation = Quaternion.Euler(0f, p.Yaw, 0f);
                p.Root = holder.transform;

                Spawn(LoadPart(p.PrefabName), holder.transform, "Visual", Vector3.zero, 0f);
                CutRailings(holder.transform, p.PrefabName, p.Openings);
                VerifyPassages(p, report);
                // T-FARMGEN02 (Task F): меш-коллайдеры кита сняты оптимизатором — перила/забор
                // площадки получают бокс-коллайдеры здесь (проёмы режутся per-instance, в префаб нельзя).
                AddRailingColliders(p, holder);
                AddDeckCollider(p, holder);
                // T-FARMGEN03: опоры в префаб не ставим (Support_*-сегменты удалены) —
                // адаптивные башни печёт FarmPlatformSupportTool в сцене (forced из геометрии холдеров).
                BuildBuildings(p, s, report);
            }
        }

        /// <summary>
        /// Простой бокс-коллайдер настила: сплошной пол площадки независимо от меш-коллайдеров
        /// подпрефаба. Круглому хабу не добавляем — бокс вылез бы углами за диск.
        /// </summary>
        private static void AddDeckCollider(PlatformSpec p, GameObject holder)
        {
            if (p.Round) return;
            var b = MeasurePrefab(p.PrefabName);
            var box = holder.AddComponent<BoxCollider>();
            box.center = new Vector3((b.min.x + b.max.x) * 0.5f, DeckTop - DeckColliderThickness * 0.5f,
                (b.min.z + b.max.z) * 0.5f);
            box.size = new Vector3(b.size.x - 0.1f, DeckColliderThickness, b.size.z - 0.1f);
        }

        // ---- T-FARMGEN02 (Task F, дизайн §7): бокс-коллайдеры перил и забора настила ----
        // Линии — из build_farm_parts.py (build_rect_platform/build_platform), Blender(x,y) -> Unity(-x,-y):
        // rect: фасад-перила Unity z=+HalfZ-0.20 минус gap_front=min(4.2,L*0.24) по центру;
        //   бока x=±(HalfX-0.20) минус gap_side=min(3.6,W*0.34), до y_back (Unity z=-(HalfZ-2.55));
        //   задний забор h2.15 Unity z=-HalfZ+0.14 + боковые возвраты длиной 2.2 от задних углов.
        // round: забор дуга Blender 10..170° R-0.12; перила дуги Blender (170,215),(235,305),(325,370) R-0.20.
        // Сегменты режутся кусками ≤1.5 м (дуги — хордами ≤15°), куски внутри AABB проёмов пропускаются.
        private const float RailingHeight = 1.10f;
        private const float FenceHeight = 2.15f;

        private static void AddRailingColliders(PlatformSpec p, GameObject holder)
        {
            var group = new GameObject("COL_Railings");
            group.layer = StructureLayer;
            group.transform.SetParent(holder.transform, false);
            group.transform.localPosition = Vector3.zero;
            group.transform.localRotation = Quaternion.identity;
            group.transform.localScale = Vector3.one;

            var openingRects = OpeningAabbs(p);
            if (p.Round)
            {
                // Blender-точка (cos*R, sin*R) -> Unity (-x, -y).
                AddArcColliders(group.transform, p, 10f, 170f, RoundHubRadius - 0.12f, FenceHeight, openingRects);
                foreach (var arc in new[] { new Vector2(170f, 215f), new Vector2(235f, 305f), new Vector2(325f, 370f) })
                    AddArcColliders(group.transform, p, arc.x, arc.y, RoundHubRadius - 0.20f, RailingHeight, openingRects);
                return;
            }

            float hx = p.HalfX, hz = p.HalfZ;
            float L = hx * 2f, W = hz * 2f;
            float gapFront = Mathf.Min(4.2f, L * 0.24f);
            float gapSide = Mathf.Min(3.6f, W * 0.34f);
            float frontZ = hz - 0.20f;
            float backZ = -hz + 0.14f;
            // Фасад (+Z Unity): перила минус центральный gap_front.
            AddRailingSegment(group.transform, p, new Vector2(-hx + 0.2f, frontZ), new Vector2(-gapFront * 0.5f, frontZ), RailingHeight, openingRects);
            AddRailingSegment(group.transform, p, new Vector2(gapFront * 0.5f, frontZ), new Vector2(hx - 0.2f, frontZ), RailingHeight, openingRects);
            // Бока: от фасада до -(HalfZ-2.55), минус центральный gap_side.
            float sideBackZ = -(hz - 2.55f);
            foreach (float sx in new[] { -1f, 1f })
            {
                float ex = sx * (hx - 0.20f);
                AddRailingSegment(group.transform, p, new Vector2(ex, frontZ), new Vector2(ex, -gapSide * 0.5f), RailingHeight, openingRects);
                AddRailingSegment(group.transform, p, new Vector2(ex, gapSide * 0.5f), new Vector2(ex, sideBackZ), RailingHeight, openingRects);
                // Боковой возврат заднего забора: 2.2 м от заднего угла вдоль бока.
                float rx = sx * (hx - 0.14f);
                AddRailingSegment(group.transform, p, new Vector2(rx, backZ), new Vector2(rx, backZ + 2.2f), FenceHeight, openingRects);
            }
            // Задний забор (-Z Unity) на всю ширину.
            AddRailingSegment(group.transform, p, new Vector2(-hx + 0.3f, backZ), new Vector2(hx - 0.3f, backZ), FenceHeight, openingRects);
        }

        private static void AddArcColliders(Transform group, PlatformSpec p, float deg0, float deg1, float radius, float height, List<Rect> openingRects)
        {
            const float maxStepDeg = 15f;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(deg1 - deg0) / maxStepDeg));
            Vector2 prev = default;
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Deg2Rad * (deg0 + (deg1 - deg0) * i / steps);
                var pt = new Vector2(-Mathf.Cos(a) * radius, -Mathf.Sin(a) * radius); // Blender -> Unity
                if (i > 0) AddRailingSegment(group, p, prev, pt, height, openingRects);
                prev = pt;
            }
        }

        /// <summary>AABB проёмов в осях площадки — как ReservePassages (проход от кромки с запасом 0.5), расширенные на 0.4 м.</summary>
        private static List<Rect> OpeningAabbs(PlatformSpec p)
        {
            var rects = new List<Rect>();
            foreach (var o in p.Openings)
            {
                var passage = o.DepthIsX
                    ? new Vector2(PassageInset, o.Half.y + 0.5f)
                    : new Vector2(o.Half.x + 0.5f, PassageInset);
                var min = new Vector2(float.MaxValue, float.MaxValue);
                var max = new Vector2(float.MinValue, float.MinValue);
                for (int i = 0; i < 4; i++)
                {
                    var f = new Vector2((i & 1) == 0 ? -passage.x : passage.x,
                        (i & 2) == 0 ? -passage.y : passage.y);
                    var d = o.Center + RotateXZ(f, o.Yaw);
                    min = Vector2.Min(min, d);
                    max = Vector2.Max(max, d);
                }
                rects.Add(Rect.MinMaxRect(min.x - 0.4f, min.y - 0.4f, max.x + 0.4f, max.y + 0.4f));
            }
            return rects;
        }

        /// <summary>Сегмент в плоскости настила -> бокс(ы) длиной ≤1.5 м; куски в проёмах пропускаются.</summary>
        private static void AddRailingSegment(Transform group, PlatformSpec p, Vector2 a, Vector2 b, float height, List<Rect> openingRects)
        {
            float len = Vector2.Distance(a, b);
            if (len < 0.05f) return;
            int chunks = Mathf.Max(1, Mathf.CeilToInt(len / 1.5f));
            float thickness = height > RailingHeight + 0.01f ? 0.12f : 0.08f;
            var dir = (b - a) / len;
            float yaw = Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg; // Unity Yaw: +X -> (cos, -sin)
            for (int i = 0; i < chunks; i++)
            {
                var mid = a + dir * (len * (i + 0.5f) / chunks);
                bool inOpening = false;
                foreach (var r in openingRects)
                    if (mid.x >= r.xMin && mid.x <= r.xMax && mid.y >= r.yMin && mid.y <= r.yMax) { inOpening = true; break; }
                if (inOpening) continue;
                var go = new GameObject("RailCol");
                go.layer = StructureLayer;
                go.transform.SetParent(group, false);
                go.transform.localPosition = new Vector3(mid.x, height * 0.5f, mid.y);
                go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                go.transform.localScale = Vector3.one;
                var box = go.AddComponent<BoxCollider>();
                box.center = Vector3.zero;
                box.size = new Vector3(len / chunks, height, thickness);
            }
        }

        // T-FARMGEN03: BuildSupports удалён — фиксированные сегменты опор в префаб не ставятся;
        // FarmPlatformSupportTool выводит forced-точки из геометрии Visual холдеров в сцене.

        private static void BuildBuildings(PlatformSpec p, FarmGenerationSettings s, GenerationReport report)
        {
            var g = NewGroup("Buildings", p.Root);

            // T-FARMGEN02 (Task C): тематические здания по парам — главная/вторая/склад.
            if (p.Role == "Industrial")
            {
                string requested;
                InteriorPropSpec[] interior;
                if (p.IndustrialPair <= 0)
                {
                    requested = MainBuilding[s.theme];
                    interior = InteriorMain[s.theme];
                }
                else if (p.IndustrialPair == 1)
                {
                    requested = SecondaryBuilding[s.theme];
                    interior = InteriorSecondary[s.theme];
                }
                else
                {
                    requested = "PM_FRM_PT_WAREHOUSE_2F";
                    interior = new InteriorPropSpec[0];
                }
                string part = ResolveBuildingPart(requested, report);
                if (part != requested) interior = new InteriorPropSpec[0]; // fallback без тематического интерьера

                var building = PlaceBuildingOnDeck(p, g, part, part + "_01", -p.ShedSide);
                AddInteriorProps(building, interior, report);
                report.industrial++;

                // на площадке под зданием пропсов нет — их место на дворе
                p.Reserved.Add(Rect.MinMaxRect(-p.HalfX, -p.HalfZ, p.HalfX, p.HalfZ));
                return;
            }

            // T-FARMGEN02 (Task C): annex-платформа 12x8 (всегда последняя) — пасека-бонус
            // или восковая мастерская у Apiary. Дверь — в +Z (сторона пада annex), пром не считаем.
            if (p.Role == "Annex")
            {
                string requested = AnnexBuildingFor(s.theme);
                string part = ResolveBuildingPart(requested, report);
                var building = PlaceBuildingOnDeck(p, g, part, part + "_01", 1f);
                InteriorPropSpec[] interior;
                if (part == "PM_FRM_PT_APIARY_SHED_6X4")
                    interior = new[] { new InteriorPropSpec("PM_FRM_PROP_HONEY_CRATE", 1.5f, 0.5f) };
                else if (part == "PM_FRM_PT_WORKSHOP_8X6")
                    interior = new[]
                    {
                        new InteriorPropSpec("PM_FRM_PROP_HONEY_CRATE", -1.5f, 0.5f),
                        new InteriorPropSpec("PM_FRM_PROP_HONEY_CRATE", 1.5f, 0.5f)
                    };
                else interior = new InteriorPropSpec[0];
                AddInteriorProps(building, interior, report);

                // След здания в Occupied — иначе случайные пропсы встанут внутрь корпуса annex.
                var bb = MeasurePrefab(part);
                var lp = building.transform.localPosition;
                p.Occupied.Add(Rect.MinMaxRect(lp.x - bb.extents.x - 0.3f, lp.z - bb.extents.z - 0.3f,
                    lp.x + bb.extents.x + 0.3f, lp.z + bb.extents.z + 0.3f));
                return;
            }

            if (p.Role != "Residential") return;

            for (int i = 0; i < p.HouseSlots.Count; i++)
            {
                var slot = p.HouseSlots[i];
                Spawn(LoadPart(slot.PrefabName), g, "House_" + (i + 1).ToString("00"), slot.LocalPos, slot.Yaw);
                report.houses++;
            }
        }

        /// <summary>T-FARMGEN02 (Task C): отсутствующий тематический префаб — problem + старый PRODUCTION fallback, генерация не падает.</summary>
        private static string ResolveBuildingPart(string requested, GenerationReport report)
        {
            if (LoadPart(requested) != null) return requested;
            report.problems.Add("Нет тематического здания: " + requested + " — fallback PM_FRM_PT_PRODUCTION");
            return "PM_FRM_PT_PRODUCTION";
        }

        /// <summary>
        /// T-FARMGEN02 (Task C): обобщённая постановка пром-здания на настил (старая логика ворот
        /// Warehouse/Production.index:998-1010): фасад префаба — +Z локально (проверено по дверным
        /// зонам билдера), doorSide задаёт, куда фасад смотрит в осях площадки; корпус с порогом
        /// целиком на настиле (clamp как раньше). Возвращает корень инстанса здания.
        /// </summary>
        private static GameObject PlaceBuildingOnDeck(PlatformSpec p, Transform parent, string part, string goName, float doorSide)
        {
            var b = MeasurePrefab(part);
            var deck = MeasurePrefab(p.PrefabName);
            float front = b.max.z;   // выступ фасада/порога от пивота в локальном +Z префаба
            float back = -b.min.z;   // задняя стена от пивота

            float yaw = doorSide < 0f ? 180f : 0f;
            float z = doorSide < 0f
                ? deck.min.z + 0.15f + front
                : deck.max.z - 0.15f - front;

            if (doorSide < 0f && z + back > deck.max.z - 0.15f) z = deck.max.z - 0.15f - back;
            if (doorSide > 0f && z - back < deck.min.z + 0.15f) z = deck.min.z + 0.15f + back;

            // Пивот новых корпусов симметричен по X — центрируем по измеренному центру на всякий случай.
            float centerX = (b.min.x + b.max.x) * 0.5f;
            return Spawn(LoadPart(part), parent, goName, new Vector3(-centerX, 0f, z), yaw);
        }

        /// <summary>T-FARMGEN02 (Task C): интерьерные пропсы — дети корня здания, смещения локально зданию.</summary>
        private static void AddInteriorProps(GameObject building, InteriorPropSpec[] specs, GenerationReport report)
        {
            if (building == null || specs == null || specs.Length == 0) return;
            foreach (var spec in specs)
            {
                var prefab = LoadPart(spec.Prefab);
                if (prefab == null)
                {
                    report.problems.Add("Нет интерьерного пропа: " + spec.Prefab);
                    continue;
                }
                Spawn(prefab, building.transform, spec.Prefab, spec.Offset, spec.Yaw);
            }
        }

        private static void BuildBridges(Transform root, FarmPlan plan, GenerationReport report)
        {
            var g = NewGroup("Bridges", root);
            foreach (var b in plan.Bridges.Concat(plan.AnnexBridges))
            {
                string part = Mathf.Approximately(b.Length, 6f) ? "PM_FRM_PT_BRIDGE_6M" : "PM_FRM_PT_BRIDGE_12M";
                Spawn(LoadPart(part), g, b.Name, b.LocalCenter, b.LocalYaw);
                report.bridges++;
            }
        }

        private static void BuildPadsAndStairs(FarmPlan plan, GenerationReport report)
        {
            foreach (var p in plan.Platforms)
            {
                if (p.Pads.Count == 0) continue;
                var g = NewGroup("Dockings", p.Root);
                foreach (var pad in p.Pads)
                {
                    // T-DOCKPAD06: пад — инстанс префаба класса (DockPad_Medium для ферм:
                    // зона/платформа/забор/табличка/мувер внутри), а не кодогенерация 8×3×8 + квад.
                    // Совместимость по-прежнему все 4 класса (фермерские пады принимают любой борт).
                    var padPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PadPrefabPath);
                    if (padPrefab == null)
                        throw new InvalidOperationException("Не найден префаб DockPad_Medium (T-DOCKPAD05)");
                    var padRoot = Spawn(padPrefab, g, pad.PadId, pad.LocalCenter, pad.Yaw);

                    var trig = padRoot.GetComponent<DockingPadTriggerBox>();
                    using (var so = new SerializedObject(trig))
                    {
                        so.FindProperty("padId").stringValue = pad.PadId;
                        var compat = so.FindProperty("compatibleShipClasses");
                        compat.arraySize = 4;
                        compat.GetArrayElementAtIndex(0).enumValueIndex = 0;
                        compat.GetArrayElementAtIndex(1).enumValueIndex = 1;
                        compat.GetArrayElementAtIndex(2).enumValueIndex = 2;
                        compat.GetArrayElementAtIndex(3).enumValueIndex = 3;
                        so.ApplyModifiedProperties();
                    }
                    EditorUtility.SetDirty(trig);

                    // Номер таблички — сегментные цифры префаба по порядковому номеру пада плана.
                    int padNumber = report.pads + 1;
                    ProjectC.EditorTools.DockPadPipeline.SetPadNumber(padRoot, padNumber);

                    Spawn(LoadPart("PM_FRM_PT_STAIRS_35"), padRoot.transform, "Stairs",
                        new Vector3(0f, 0f, -PadDepth * 0.5f), -90f);
                    report.stairs++;
                    report.pads++;
                }
            }
        }

        private static void BuildManagers(Transform root, FarmPlan plan, FarmGenerationSettings s,
            MarketConfig marketConfig, GenerationReport report)
        {
            var hub = plan.Platforms[0];

            // T-FARMGEN02 (Task D): пул фермеров-торговцев из PrimumFarmCrowdConfig (без Child-моделей).
            // Выбор детерминирован по seed: idx=(uint)(seed*2654435761u)%count.
            var merchantPool = ResolveMerchantPool(report);
            int merchantIdx = -1;
            GameObject merchantPrefab = null;
            string merchantModel = null;
            if (merchantPool != null && merchantPool.Count > 0)
            {
                merchantIdx = (int)(unchecked((uint)s.seed * 2654435761u) % (uint)merchantPool.Count);
                merchantPrefab = MerchantPrefabForModel(merchantPool[merchantIdx], report, out merchantModel);
            }
            bool useMerchantPool = merchantPrefab != null;
            if (!useMerchantPool)
            {
                report.problems.Add("Пул фермеров-торговцев недоступен — fallback на старого NPC маркета");
                merchantPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MarketNpcPrefabPath);
                merchantModel = "Npc_peacfull_market_zone (fallback)";
            }
            report.marketNpcModel = merchantModel;

            var dockings = NewGroup("Dockings", root);
            var rm = new GameObject("RepairManager");
            rm.transform.SetParent(dockings, false);
            rm.transform.localPosition = hub.Root.localPosition + new Vector3(3.2f, 0f, 0.6f);
            rm.transform.localScale = Vector3.one;

            // T-FARMGEN02 (Task D): визуал ремонтника — следующая модель пула как ребёнок RepairManager.
            // Его Capsule/Sphere коллайдеры снимаем (триггер-зона ремонта — на родительском GO ниже);
            // MarketZone у визуала нет. Не вышло — старый builtin-капсула fallback + problem в notes.
            bool repairVisualOk = false;
            if (useMerchantPool && merchantPool != null && merchantPool.Count > 0)
            {
                GameObject repairPrefab = MerchantPrefabForModel(
                    merchantPool[(merchantIdx + 1) % merchantPool.Count], report, out var repairModel);
                if (repairPrefab != null)
                {
                    var visual = (GameObject)PrefabUtility.InstantiatePrefab(repairPrefab, rm.transform);
                    if (visual != null)
                    {
                        visual.name = "Visual";
                        visual.transform.localPosition = Vector3.zero;
                        visual.transform.localRotation = Quaternion.identity;
                        visual.transform.localScale = Vector3.one;
                        var requireCapsule = visual.GetComponent<CapsuleCollider>();
                        if (requireCapsule != null) UnityEngine.Object.DestroyImmediate(requireCapsule);
                        var requireSphere = visual.GetComponent<SphereCollider>();
                        if (requireSphere != null) UnityEngine.Object.DestroyImmediate(requireSphere);
                        repairVisualOk = true;
                        report.notes.Add("Ремонтный менеджер: визуал " + repairModel);
                    }
                }
            }
            if (!repairVisualOk)
            {
                var mf = rm.AddComponent<MeshFilter>();
                mf.sharedMesh = Resources.GetBuiltinResource<Mesh>("Capsule.fbx")
                               ?? Resources.GetBuiltinResource<Mesh>("Capsule");
                var mr = rm.AddComponent<MeshRenderer>();
                mr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                    "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Lit.mat");
                report.notes.Add("Ремонтный менеджер: визуал-капсула fallback (модель пула недоступна)");
            }

            var capsule = rm.AddComponent<CapsuleCollider>();
            capsule.isTrigger = true;
            capsule.radius = 0.5f;
            capsule.height = 2f;
            var sphere = rm.AddComponent<SphereCollider>();
            sphere.radius = 1f;

            var repair = rm.AddComponent<RepairManager>();
            using (var so = new SerializedObject(repair))
            {
                so.FindProperty("_shopDatabase").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<ModuleShopDatabase>(ModuleShopDbPath);
                so.FindProperty("_repaintCost").intValue = 500;
                so.FindProperty("_hullRepairCost").intValue = 300;
                so.FindProperty("_shipRecallCost").intValue = 500;
                so.FindProperty("_interactionRadius").floatValue = 22f;
                so.FindProperty("_interactHint").stringValue = "🛠 Ремонтный менеджер [E]";
                so.ApplyModifiedProperties();
            }
            EditorUtility.SetDirty(repair);
            rm.AddComponent<StationRootReference>();

            var zone = new GameObject("Market_zone_" + s.namespaceId);
            zone.transform.SetParent(root, false);
            zone.transform.localPosition = hub.Root.localPosition + new Vector3(-3.0f, 0f, 0.8f);
            zone.transform.localRotation = Quaternion.identity;
            // Инстанцируем NPC в выключенной ветке: у эталонного префаба корень
            // масштабирован ~0.005, и CharacterController ругается stepOffset'ом
            // ещё до того, как мы выставим scale = 1 (как во всех инстансах сцены).
            zone.SetActive(false);

            // T-FARMGEN02 (Task D): фермер-торговец из пула (fallback — старый префаб выше).
            // Yaw: фигура humanoid в Unity смотрит в +Z, прилавок стоит в +Z от торговца — yaw=0, лицом к прилавку/игроку.
            var npc = (GameObject)PrefabUtility.InstantiatePrefab(merchantPrefab, zone.transform);
            npc.name = useMerchantPool ? ("PrimumFarmMerchant_" + merchantModel) : "Npc_peacfull_market_zone";
            npc.transform.localPosition = Vector3.zero;
            npc.transform.localRotation = Quaternion.identity;
            npc.transform.localScale = Vector3.one;

            var mz = npc.GetComponent<MarketZone>();
            if (mz == null) mz = npc.AddComponent<MarketZone>();
            using (var so = new SerializedObject(mz))
            {
                so.FindProperty("_marketConfig").objectReferenceValue = marketConfig;
                so.FindProperty("tradeRadius").floatValue = 14f;
                so.FindProperty("shipDockRadius").floatValue = 240f;
                so.FindProperty("drawGizmos").boolValue = true;
                so.ApplyModifiedProperties();
            }
            EditorUtility.SetDirty(mz);
            PrefabUtility.RecordPrefabInstancePropertyModifications(mz);
            zone.SetActive(true);
            report.notes.Add("Менеджер маркета и ремонтный менеджер на хабе");
            report.notes.Add("Торговец рынка: " + merchantModel + (useMerchantPool ? " (пул фермеров)" : " (fallback)"));

            // T-FARMGEN02 (Task D): торговое место вокруг якоря торговца на хабе.
            BuildMarketStall(root, hub, s, report);
        }

        /// <summary>T-FARMGEN02 (Task D): взрослый пул моделей PrimumFarmCrowdConfig (без Child).</summary>
        private static List<GameObject> ResolveMerchantPool(GenerationReport report)
        {
            var config = AssetDatabase.LoadAssetAtPath<PrimumCrowdConfig>(FarmCrowdConfigPath);
            if (config == null || config.modelCatalog == null)
            {
                report.problems.Add("Нет конфига пула торговцев: " + FarmCrowdConfigPath);
                return null;
            }
            var pool = new List<GameObject>();
            foreach (var model in config.modelCatalog)
            {
                if (model == null) continue;
                if (model.name.IndexOf("Child", System.StringComparison.Ordinal) >= 0) continue;
                pool.Add(model);
            }
            if (pool.Count == 0)
            {
                report.problems.Add("Пул торговцев пуст: в " + FarmCrowdConfigPath + " нет взрослых моделей");
                return null;
            }
            return pool;
        }

        /// <summary>T-FARMGEN02 (Task D): префаб торговца по модели пула; null + problem, если файла нет.</summary>
        private static GameObject MerchantPrefabForModel(GameObject model, GenerationReport report, out string shortName)
        {
            shortName = model != null ? model.name.Replace("_Rigged_NPC_Humanoid", string.Empty) : null;
            string path = FarmMerchantFolder + "/PrimumFarmMerchant_" + shortName + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
                report.problems.Add("Нет префаба торговца: " + path);
            return prefab;
        }

        /// <summary>
        /// T-FARMGEN02 (Task D): ларёк на хабе в корневых координатах фермы вокруг якоря торговца (-3,0,0.8).
        /// Торговец стоит ЗА прилавком (якорь), прилавок — в +Z от него (центр z=+1.6 локально группы
        /// ларька), навес центрирован над прилавком: его сплошной BoxCollider (2.7x2.05) не накрывает
        /// торговца — дистанция торговец↔центр навеса 1.6 &gt; полуглубины навеса 1.025 + радиуса капсулы 0.35.
        /// Игрок подходит с +Z; tradeRadius 14 (сфера торговца) перекрывает прилавок в любом случае.
        /// </summary>
        private static void BuildMarketStall(Transform root, PlatformSpec hub, FarmGenerationSettings s, GenerationReport report)
        {
            var stall = new GameObject("MarketStall");
            stall.transform.SetParent(root, false);
            stall.transform.localPosition = hub.Root.localPosition + new Vector3(-3.0f, 0f, 0.8f);
            stall.transform.localRotation = Quaternion.identity;
            stall.transform.localScale = Vector3.one;

            SpawnFromPath(StallCounterPath, stall.transform, "PM_PROP_STALL_COUNTER_A", new Vector3(0f, 0f, 1.6f), 0f, report);
            SpawnFromPath(StallCanopyPath, stall.transform, "PM_PROP_STALL_CANOPY_A", new Vector3(0f, 0f, 1.6f), 0f, report);
            // Весы — на столешнице прилавка (верх 0.62 м) у правого конца.
            SpawnFromPath(StallScalePath, stall.transform, "PM_PROP_SCALE_STALL_A", new Vector3(0.7f, 0.62f, 1.6f), 0f, report);

            // Тематическая dressing справа от прилавка (на земле хаба).
            string[] dressing;
            switch (s.theme)
            {
                case FarmMarketTheme.Apiary: dressing = new[] { "PM_FRM_PROP_HONEY_CRATE" }; break;
                case FarmMarketTheme.Orchard: dressing = new[] { "PM_FRM_PROP_FRUIT_CRATE" }; break;
                case FarmMarketTheme.Fiber: dressing = new[] { "PM_FRM_PROP_WOOL_BALE" }; break;
                case FarmMarketTheme.Livestock: dressing = new[] { "PM_FRM_PROP_CRATE_L", "PM_FRM_PROP_BARREL" }; break;
                case FarmMarketTheme.Artisan: dressing = new[] { "PM_FRM_PROP_DAIRY_BOXES" }; break;
                case FarmMarketTheme.Carpentry: dressing = new[] { "PM_FRM_PROP_LOGPILE" }; break;
                case FarmMarketTheme.Herbal: dressing = new[] { "PM_FRM_PROP_DRYING_RACK" }; break;
                default: dressing = new[] { "PM_FRM_PROP_CRATE_L" }; break; // Timber, Crops
            }
            for (int i = 0; i < dressing.Length; i++)
            {
                var prefab = LoadPart(dressing[i]);
                if (prefab == null)
                {
                    report.problems.Add("Нет пропа для ларька (" + s.theme + "): " + dressing[i]);
                    continue;
                }
                Spawn(prefab, stall.transform, dressing[i], new Vector3(2.1f + i * 1.1f, 0f, 1.6f), i * 35f);
            }
            report.notes.Add("Ларёк маркета на хабе: прилавок, навес, весы, dressing темы " + s.theme);
        }

        private static GameObject SpawnFromPath(string path, Transform parent, string name, Vector3 localPos, float localYaw, GenerationReport report)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                report.problems.Add("Нет префаба ларька: " + path);
                return null;
            }
            return Spawn(prefab, parent, name, localPos, localYaw);
        }

        /// <summary>
        /// T-FARMGEN02 (Task E): директор фермерской толпы на корень фермы (одна зона = namespaceId фермы).
        /// Требования рантайма директора: запечённая навмеш под фермой и ферма под WorldRoot_0_0
        /// (ResolveWorldRoot директора ищет корень сцены Floating Origin).
        /// </summary>
        private static void BuildCrowd(Transform root, FarmGenerationSettings s, GenerationReport report)
        {
            var config = AssetDatabase.LoadAssetAtPath<PrimumCrowdConfig>(FarmCrowdConfigPath);
            if (config == null)
            {
                report.problems.Add("Нет конфига фермерской толпы: " + FarmCrowdConfigPath);
                return;
            }

            int target = Mathf.Clamp(4 + 2 * s.houses, 8, 24);
            report.crowdTarget = target;

            var go = new GameObject("PRIMUM_FARM_NPC_CROWD");
            go.transform.SetParent(root, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var director = go.AddComponent<PrimumNpcCrowdDirector>();
            using (var so = new SerializedObject(director))
            {
                so.FindProperty("config").objectReferenceValue = config;
                so.FindProperty("zoneKind").enumValueIndex = (int)PrimumNpcCrowdDirector.CrowdZoneKind.Farm;
                var zones = so.FindProperty("farmZones");
                zones.arraySize = 1;
                var zone0 = zones.GetArrayElementAtIndex(0);
                zone0.FindPropertyRelative("zoneId").stringValue = s.namespaceId;
                zone0.FindPropertyRelative("farmRoot").objectReferenceValue = root;
                zone0.FindPropertyRelative("targetCount").intValue = target;
                so.FindProperty("spawnOnStart").boolValue = true;
                so.ApplyModifiedProperties();
            }
            EditorUtility.SetDirty(director);
            report.notes.Add("Толпа жителей: PRIMUM_FARM_NPC_CROWD target=" + target +
                " (нужны запечённая навмеш и ферма под WorldRoot_0_0)");
        }

        /// <summary>
        /// Полоса вдоль каждого проёма — проход: от кромки настила внутрь на PassageInset.
        /// Резервируется ПОСЛЕ домов (дома решают свои ряды), чтобы пропсы не вставали
        /// в дверях мостов и лестниц: раньше ящик на кромке хаба перекрывал вход с моста.
        /// Прямоугольник проёма может быть повёрнут, поэтому в Reserved идёт его AABB —
        /// для пропсов это только строже (больше свободного места).
        /// </summary>
        private static void ReservePassages(PlatformSpec p)
        {
            foreach (var o in p.Openings)
            {
                var passage = o.DepthIsX
                    ? new Vector2(PassageInset, o.Half.y + 0.5f)
                    : new Vector2(o.Half.x + 0.5f, PassageInset);
                var min = new Vector2(float.MaxValue, float.MaxValue);
                var max = new Vector2(float.MinValue, float.MinValue);
                for (int i = 0; i < 4; i++)
                {
                    var f = new Vector2((i & 1) == 0 ? -passage.x : passage.x,
                        (i & 2) == 0 ? -passage.y : passage.y);
                    var d = o.Center + RotateXZ(f, o.Yaw);
                    min = Vector2.Min(min, d);
                    max = Vector2.Max(max, d);
                }
                p.Reserved.Add(Rect.MinMaxRect(min.x, min.y, max.x, max.y));
            }
        }

        private static void BuildProps(FarmPlan plan, FarmGenerationSettings s, GenerationReport report)
        {
            var propsRoot = NewGroup("Props", plan.Platforms[0].Root.parent);
            var rng = new System.Random(unchecked(s.seed * 7919));
            var propNames = new[]
            {
                "PM_FRM_PROP_CRATE_L", "PM_FRM_PROP_CRATE_S", "PM_FRM_PROP_BARREL",
                "PM_FRM_PROP_CONTAINER_S", "PM_FRM_PROP_PALLET"
            };

            foreach (var p in plan.Platforms)
            {
                ReservePassages(p);
                // T-FARMGEN02 (Task C): тематические пропсы двора — до случайных, по краям площадки.
                if (p.Role == "IndustrialYard")
                    PlaceYardProps(p, s, report, propsRoot, rng);
                int want = s.propsPerPlatform;
                int placed = 0;
                int attempts = 0;
                while (placed < want && attempts < want * 30)
                {
                    attempts++;
                    string name = propNames[rng.Next(propNames.Length)];
                    var b = MeasurePrefab(name);
                    // T-FARMGEN02 (Task F known minor): при yaw 90/270 экстенты меняются местами.
                    float propYaw = rng.Next(0, 4) * 90f;
                    bool swapAxes = Mathf.Abs(propYaw % 180f - 90f) < 0.01f;
                    float rx = Mathf.Max(0.4f, swapAxes ? b.extents.z : b.extents.x);
                    float rz = Mathf.Max(0.4f, swapAxes ? b.extents.x : b.extents.z);
                    float x = Mathf.Lerp(-p.HalfX + 1.5f + rx, p.HalfX - 1.5f - rx, (float)rng.NextDouble());
                    float z = Mathf.Lerp(-p.HalfZ + 1.5f + rz, p.HalfZ - 1.5f - rz, (float)rng.NextDouble());
                    var r = Rect.MinMaxRect(x - rx - 0.4f, z - rz - 0.4f, x + rx + 0.4f, z + rz + 0.4f);
                    if (!RectInDeck(p, r) || !IsFree(p, r)) continue;

                    p.Occupied.Add(r);
                    var go = Spawn(LoadPart(name), p.Root, p.Role + "_" + p.Index.ToString("00") + "_Prop_" + (placed + 1).ToString("00"),
                        new Vector3(x, 0f, z), propYaw);
                    go.transform.SetParent(propsRoot, true);
                    placed++;
                    report.props++;
                }
            }
        }

        /// <summary>
        /// T-FARMGEN02 (Task C): тематические пропсы пром-двора вдоль краёв настила (центр — проход
        /// двор↔склад и мосты). Попытки случайны, но позиция всегда в полосе у одной из четырёх кромок;
        /// занятость/проходы проверяются Occupied/Reserved/RectInDeck как у обычных пропсов.
        /// Загоны Livestock сознательно НЕ сегментируются забором — читаются через корыто/сено.
        /// Ульи сверх четырёх ставятся вторым ярусом (y+=0.95) на те же места.
        /// </summary>
        private static void PlaceYardProps(PlatformSpec p, FarmGenerationSettings s, GenerationReport report, Transform propsRoot, System.Random rng)
        {
            YardPropSpec[] specs;
            if (!YardProps.TryGetValue(s.theme, out specs)) return;

            foreach (var spec in specs)
            {
                var prefab = LoadPart(spec.Prefab);
                if (prefab == null)
                {
                    report.problems.Add("Нет дворового пропа темы: " + spec.Prefab);
                    continue;
                }
                var b = MeasurePrefab(spec.Prefab);
                bool longAlongX = b.extents.x >= b.extents.z;
                int placed = 0;
                var placedPos = new List<Vector3>();

                for (int i = 0; i < spec.Count; i++)
                {
                    if (spec.Prefab == "PM_FRM_PROP_HIVE" && i >= 4 && placedPos.Count > 0)
                    {
                        var basePos = placedPos[(i - 4) % placedPos.Count];
                        var stacked = Spawn(prefab, p.Root,
                            p.Role + "_" + p.Index.ToString("00") + "_YardProp_HIVE_" + (placed + 1).ToString("00"),
                            new Vector3(basePos.x, placedPos.Count > 0 ? 0.95f : 0f, basePos.z), 0f);
                        stacked.transform.SetParent(propsRoot, true);
                        placed++;
                        report.props++;
                        continue;
                    }

                    for (int attempt = 0; attempt < 80 && placed <= i; attempt++)
                    {
                        int side = rng.Next(4); // 0=-Z, 1=+Z, 2=-X, 3=+X
                        bool wantLongX = side < 2;
                        float yaw = wantLongX == longAlongX ? 0f : 90f;
                        bool swapAxes = Mathf.Abs(yaw % 180f - 90f) < 0.01f;
                        float rx = Mathf.Max(0.4f, swapAxes ? b.extents.z : b.extents.x);
                        float rz = Mathf.Max(0.4f, swapAxes ? b.extents.x : b.extents.z);
                        float x, z;
                        if (side < 2)
                        {
                            float lo = -p.HalfX + 1.2f + rx, hi = p.HalfX - 1.2f - rx;
                            if (hi <= lo) continue;
                            x = Mathf.Lerp(lo, hi, (float)rng.NextDouble());
                            z = side == 0 ? -p.HalfZ + 0.9f + rz : p.HalfZ - 0.9f - rz;
                        }
                        else
                        {
                            float lo = -p.HalfZ + 1.2f + rz, hi = p.HalfZ - 1.2f - rz;
                            if (hi <= lo) continue;
                            z = Mathf.Lerp(lo, hi, (float)rng.NextDouble());
                            x = side == 2 ? -p.HalfX + 0.9f + rx : p.HalfX - 0.9f - rx;
                        }
                        var r = Rect.MinMaxRect(x - rx - 0.4f, z - rz - 0.4f, x + rx + 0.4f, z + rz + 0.4f);
                        if (!RectInDeck(p, r) || !IsFree(p, r)) continue;

                        p.Occupied.Add(r);
                        var go = Spawn(prefab, p.Root,
                            p.Role + "_" + p.Index.ToString("00") + "_YardProp_" +
                            spec.Prefab.Replace("PM_FRM_PROP_", string.Empty) + "_" + (placed + 1).ToString("00"),
                            new Vector3(x, 0f, z), yaw);
                        go.transform.SetParent(propsRoot, true);
                        placedPos.Add(new Vector3(x, 0f, z));
                        placed++;
                        report.props++;
                        break;
                    }
                }
                report.notes.Add($"Двор #{p.Index} ({s.theme}): {spec.Prefab} размещено {placed}/{spec.Count}");
            }
        }

        private static Material PadMat(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Docking/" + name + ".mat");
        }

        private static GameObject Spawn(GameObject prefab, Transform parent, string name, Vector3 localPos, float localYaw)
        {
            if (prefab == null) throw new InvalidOperationException("Не найден подпрефаб " + name);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, localYaw, 0f);
            go.transform.localScale = Vector3.one;
            return go;
        }

        private static Transform NewGroup(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            return go.transform;
        }

        private static Bounds MeasurePrefab(string prefabName)
        {
            Bounds cached;
            if (BoundsCache.TryGetValue(prefabName, out cached)) return cached;
            var prefab = LoadPart(prefabName);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.transform.position = Vector3.zero;
            inst.transform.rotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            bool has = false;
            var b = new Bounds(Vector3.zero, Vector3.one);
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            UnityEngine.Object.DestroyImmediate(inst);
            BoundsCache[prefabName] = b;
            return b;
        }

        private static string DeckPrefabFor(string holderName)
        {
            if (holderName.Contains("Hub")) return "PM_FRM_PT_PLATFORM";
            if (holderName.Contains("Annex")) return "PM_FRM_PT_PLATFORM_RECT_12X8";
            return "PM_FRM_PT_PLATFORM_RECT_24X16";
        }

        /// <summary>Габариты объекта в локальной системе указанного трансформа (для аудита).</summary>
        private static Bounds LocalRendererBounds(Transform target, Transform space)
        {
            var toLocal = space.worldToLocalMatrix;
            bool has = false;
            var result = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var r in target.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                var wb = r.bounds;
                var c = wb.center;
                var e = wb.extents;
                for (int i = 0; i < 8; i++)
                {
                    var corner = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                    var lp = toLocal.MultiplyPoint3x4(corner);
                    if (!has) { result = new Bounds(lp, Vector3.zero); has = true; }
                    else result.Encapsulate(lp);
                }
            }
            return result;
        }

        // Глубина свободного от пропсов прохода от кромки настила внутрь.
        private const float PassageInset = 3.0f;

        // Выше этой отметки срезаем геометрию в проёме: настил и его отделка ниже (0.02–0.19).
        private const float OpeningCutYMin = 0.25f;
        // Выше этой отметки геометрия проходу уже не мешает — по ней проверяем проёмы.
        private const float PassageProbeYMax = 2.0f;
        // Версия правил прорезки входит в ключ кэша: без неё после правки правил
        // переиспользовался бы старый меш и проём оставался бы закрытым.
        private const string CutMeshVersion = "cut3"; // T-FARMGEN02: меши без MeshCollider, LOD1 включён в нарезку

        private static readonly string[] DeckParts =
        {
            "PM_FRM_PT_PLATFORM",
            "PM_FRM_PT_PLATFORM_RECT_24X16",
            "PM_FRM_PT_PLATFORM_RECT_12X8"
        };

        /// <summary>
        /// Прорезка проёмов читает вершины мешей настила, а кит Farm_parts импортируется без
        /// Read/Write — тогда CutRailings молча ничего не делает. Включаем доступ к вершинам
        /// только у моделей площадок и сообщаем об этом в отчёте.
        /// </summary>
        private static void EnsureDeckMeshesReadable(GenerationReport report)
        {
            var touched = new HashSet<string>();
            foreach (var part in DeckParts)
            {
                var prefab = LoadPart(part);
                if (prefab == null) continue;
                foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh = mf.sharedMesh;
                    if (mesh == null || mesh.isReadable) continue;
                    string path = AssetDatabase.GetAssetPath(mesh);
                    if (string.IsNullOrEmpty(path) || !touched.Add(path)) continue;
                    var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                    if (mi == null) continue;
                    mi.isReadable = true;
                    mi.SaveAndReimport();
                    report.notes.Add("Read/Write включён у модели настила: " + path);
                }
            }
        }

        /// <summary>
        /// Прорезает проёмы в ограждении настила. Кит-площадка собрана как единый меш на
        /// материал (Body_Steel_v2_Safety — перила, Body_Steel_v2_Dark — стойки и забор),
        /// поэтому убрать «секцию» нельзя: вырезаем треугольники внутри прямоугольника
        /// проёма выше настила и сохраняем результат мешем-ассетом.
        /// Ключ кэша — префаб + набор проёмов + объект, так что повторная генерация
        /// переиспользует уже нарезанные меши.
        /// </summary>
        private static void CutRailings(Transform visual, string prefabName, List<Opening> openings)
        {
            if (openings.Count == 0) return;
            string key = CutMeshVersion + "|" + prefabName + "|" + string.Join("_", openings
                .Select(o => o.Key()).OrderBy(s => s));

            foreach (var mf in visual.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                var toDeck = visual.worldToLocalMatrix * mf.transform.localToWorldMatrix;

                var cut = LoadOrBuildCutMesh(key, mf.name, mesh, toDeck, openings);
                if (cut == null) continue;
                mf.sharedMesh = cut;
                var mc = mf.GetComponent<MeshCollider>();
                if (mc != null) mc.sharedMesh = cut;
            }
        }

        /// <summary>
        /// Проверка условия «проход не перекрыт»: после прорезки смотрим фактическую геометрию
        /// настила в полосе проёма (уже проёма на 0.3 м по бокам) на высоте тела персонажа.
        /// Если что-то осталось — это ошибка сборки: без свободного проёма игрок не пройдёт,
        /// поэтому блокировщик уходит в problems отчёта, а не остаётся незамеченным.
        /// </summary>
        private static void VerifyPassages(PlatformSpec p, GenerationReport report)
        {
            if (p.Root == null || p.Openings.Count == 0) return;
            var visual = p.Root.Find("Visual");
            if (visual == null) return;

            foreach (var o in p.Openings)
            {
                var probe = new Opening(o.Center,
                    new Vector2(Mathf.Max(0.4f, o.Half.x - 0.3f), Mathf.Max(0.4f, o.Half.y - 0.3f)),
                    o.Yaw, o.DepthIsX);
                string blocker = FindPassageBlocker(visual, probe);
                if (blocker != null)
                    report.problems.Add("Проход перекрыт: " + p.Root.name + " / " + blocker);
            }
        }

        private static string FindPassageBlocker(Transform visual, Opening probe)
        {
            foreach (var mf in visual.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                var verts = mesh.vertices;
                if (verts.Length == 0) continue;
                var toDeck = visual.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                var tris = mesh.triangles;
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    var a = toDeck.MultiplyPoint3x4(verts[tris[t]]);
                    var b = toDeck.MultiplyPoint3x4(verts[tris[t + 1]]);
                    var c = toDeck.MultiplyPoint3x4(verts[tris[t + 2]]);
                    if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < OpeningCutYMin) continue;
                    if (Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > PassageProbeYMax) continue;
                    if (probe.IntersectsTriangle(a, b, c)) return mf.name;
                }
            }
            return null;
        }

        private static Mesh LoadOrBuildCutMesh(string key, string objName, Mesh source,
            Matrix4x4 toDeck, List<Opening> openings)
        {
            string folder = GeneratedPrefabFolder + "/Meshes";
            string assetName = SafeKey(key + "|" + objName);
            string path = folder + "/" + assetName + ".asset";
            var cached = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (cached != null) return cached;

            var cut = BuildCutMesh(source, toDeck, openings);
            if (cut == null) return null;

            EnsureFolder(folder);
            cut.name = assetName;
            AssetDatabase.CreateAsset(cut, path);
            AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }

        private static Mesh BuildCutMesh(Mesh source, Matrix4x4 toDeck, List<Opening> openings)
        {
            var verts = source.vertices;
            if (verts.Length == 0) return null; // без Read/Write резать нечем
            var deck = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) deck[i] = toDeck.MultiplyPoint3x4(verts[i]);

            var mesh = new Mesh();
            mesh.name = source.name + "_open";
            mesh.indexFormat = source.indexFormat;
            mesh.vertices = verts;
            if (source.normals != null && source.normals.Length == verts.Length) mesh.normals = source.normals;
            if (source.tangents != null && source.tangents.Length == verts.Length) mesh.tangents = source.tangents;
            if (source.uv != null && source.uv.Length == verts.Length) mesh.uv = source.uv;
            if (source.colors != null && source.colors.Length == verts.Length) mesh.colors = source.colors;
            mesh.subMeshCount = source.subMeshCount;

            int removed = 0;
            for (int s = 0; s < source.subMeshCount; s++)
            {
                var tris = source.GetTriangles(s);
                var keep = new List<int>(tris.Length);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    if (CaughtByOpenings(deck[a], deck[b], deck[c], openings)) { removed++; continue; }
                    keep.Add(a);
                    keep.Add(b);
                    keep.Add(c);
                }
                mesh.SetTriangles(keep, s, false);
            }

            if (removed == 0)
            {
                UnityEngine.Object.DestroyImmediate(mesh);
                return null;
            }

            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Треугольник попадает в проём: только то, что поднимается выше настила, и только
        /// если проекция пересекает проём. Пол и его отделку (ниже OpeningCutYMin) не трогаем.
        /// </summary>
        private static bool CaughtByOpenings(Vector3 a, Vector3 b, Vector3 c, List<Opening> openings)
        {
            if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < OpeningCutYMin) return false;
            for (int o = 0; o < openings.Count; o++)
                if (openings[o].IntersectsTriangle(a, b, c)) return true;
            return false;
        }

        /// <summary>
        /// Имя ассета нарезанного меша. Оно обязано быть уникальным для пары «набор проёмов +
        /// объект»: раньше '-' превращался в '_' (проёмы +Z и -Z давали одно имя), а длинный ключ
        /// обрезался на 120 символах. В обоих случаях второй настил подхватывал ЧУЖОЙ нарезанный
        /// меш (или подхватывал его все материалы сразу) и нужный проём оставался закрыт.
        /// Поэтому хеш считается по исходному ключу, включая знаки, и не обрезается.
        /// </summary>
        private static string SafeKey(string key)
        {
            var sb = new System.Text.StringBuilder(key.Length);
            foreach (char ch in key) sb.Append(char.IsLetterOrDigit(ch) ? ch : '_');
            string s = sb.ToString();
            while (s.Contains("__")) s = s.Replace("__", "_");

            const int Keep = 72;
            string prefix = s.Length > Keep ? s.Substring(0, Keep) : s;
            uint hash = 2166136261u;
            for (int i = 0; i < key.Length; i++)
            {
                hash ^= key[i];
                hash *= 16777619u;
            }
            return prefix + "_" + hash.ToString("x8");
        }

        private static GenerationReport SavePrefab(GameObject root, FarmGenerationSettings s, GenerationReport report)
        {
            EnsureFolder(s.outputFolder);
            string path = s.outputFolder + "/FARM_GEN_" + s.namespaceId + ".prefab";
            var saved = PrefabUtility.SaveAsPrefabAsset(root, path);
            if (saved == null)
            {
                report.problems.Add("Не удалось сохранить префаб: " + path);
                return report;
            }
            report.prefabPath = path;
            AssetDatabase.SaveAssets();
            ValidatePrefab(saved, report);

            if (report.houses < s.houses)
                report.notes.Add("Домов размещено " + report.houses + " из " + s.houses);
            if (report.industrial < s.industrial)
                report.notes.Add("Пром-зданий размещено " + report.industrial + " из " + s.industrial);
            if (report.pads < s.dockPads)
                report.notes.Add("Падов размещено " + report.pads + " из " + s.dockPads);

            var audit = AuditPrefab(saved);
            report.notes.AddRange(audit);
            int auditProblems = audit.Count(l => l.Contains("!"));
            int doorCount = saved.GetComponentsInChildren<DoorController>(true).Length;
            Debug.Log($"[FarmAudit] {saved.name}: {audit[audit.Count - 1].Trim()} | " +
                      $"дверей={doorCount} | замечаний={auditProblems}");
            return report;
        }

        private static void ValidatePrefab(GameObject prefab, GenerationReport report)
        {
            var pads = prefab.GetComponentsInChildren<DockingPadTriggerBox>(true);
            foreach (var pad in pads)
            {
                if (pad.GetComponent<PadTriggerReference>() == null)
                    report.problems.Add(pad.name + ": нет PadTriggerReference");
                if (pad.GetComponent<DockPadVisualMarker>() == null)
                    report.problems.Add(pad.name + ": нет DockPadVisualMarker");
                var col = pad.GetComponent<BoxCollider>();
                if (col == null || !col.isTrigger)
                    report.problems.Add(pad.name + ": BoxCollider должен быть trigger");
                if (string.IsNullOrEmpty(pad.PadId))
                    report.problems.Add(pad.name + ": пустой padId");
            }

            if (prefab.GetComponent<DockStationController>() == null) report.problems.Add("На корне нет DockStationController");
            if (prefab.GetComponent<NetworkObject>() == null) report.problems.Add("На корне нет NetworkObject");
            if (prefab.GetComponent<OuterCommZone>() == null) report.problems.Add("На корне нет OuterCommZone");
            if (prefab.GetComponent<PadStateSync>() == null) report.problems.Add("На корне нет PadStateSync");

            var mz = prefab.GetComponentInChildren<MarketZone>(true);
            if (mz == null) report.problems.Add("Нет MarketZone (NPC рынка)");
            else if (mz.Config == null) report.problems.Add("MarketZone без MarketConfig");

            // T-FARMGEN02 (Task D): аудит торговца — стационарный фермер без боевой логики/агента.
            if (mz != null)
            {
                var merchantGo = mz.gameObject;
                if (merchantGo.GetComponentInChildren<Animator>(true) == null)
                    report.problems.Add("Торговец " + merchantGo.name + ": нет Animator в детях");
                var agent = merchantGo.GetComponentInChildren<NavMeshAgent>(true);
                if (agent != null && agent.enabled)
                    report.problems.Add("Торговец " + merchantGo.name + ": есть включённый NavMeshAgent");
                foreach (var comp in merchantGo.GetComponentsInChildren<Component>(true))
                {
                    if (comp == null) continue;
                    string typeName = comp.GetType().Name;
                    if (typeName == "NpcBrain" || typeName == "NpcAttacker")
                        report.problems.Add("Торговец " + merchantGo.name + ": есть " + typeName + " (нужен стационарный фермер)");
                }
            }

            // T-FARMGEN02 (Task E): аудит толпы — директор, одна зона, farmRoot = корень префаба.
            var crowdDirector = prefab.GetComponentInChildren<PrimumNpcCrowdDirector>(true);
            if (crowdDirector == null) report.problems.Add("Нет PrimumNpcCrowdDirector (толпа жителей)");
            else
            {
                if (crowdDirector.Config == null) report.problems.Add("Толпа: директор без конфига");
                if (crowdDirector.Zone != PrimumNpcCrowdDirector.CrowdZoneKind.Farm)
                    report.problems.Add("Толпа: zoneKind должен быть Farm");
                using (var so = new SerializedObject(crowdDirector))
                {
                    var zones = so.FindProperty("farmZones");
                    if (zones == null || zones.arraySize != 1)
                        report.problems.Add("Толпа: ожидается ровно 1 farmZone, получено " + (zones != null ? zones.arraySize.ToString() : "null"));
                    else
                    {
                        var zone0 = zones.GetArrayElementAtIndex(0);
                        var farmRoot = zone0.FindPropertyRelative("farmRoot").objectReferenceValue as Transform;
                        if (farmRoot != prefab.transform)
                            report.problems.Add("Толпа: farmRoot зоны не равен корню фермы");
                        if (report.crowdTarget > 0 &&
                            zone0.FindPropertyRelative("targetCount").intValue != report.crowdTarget)
                            report.problems.Add("Толпа: targetCount зоны не равен crowdTarget отчёта");
                    }
                }
            }

            var repair = prefab.GetComponentInChildren<RepairManager>(true);
            if (repair == null) report.problems.Add("Нет RepairManager");
            else if (repair.GetComponent<StationRootReference>() == null)
                report.problems.Add("RepairManager без StationRootReference");

            var doors = prefab.GetComponentsInChildren<DoorController>(true).Length;
            report.notes.Add("Дверей DoorController: " + doors);
            report.notes.Add("Падов: " + pads.Length);

            // Явный бокс-коллайдер настила — чтобы ферма была самодостаточной,
            // а не держалась только на меш-коллайдерах вложенных подпрефабов.
            var platformsRoot = prefab.transform.Find("Platforms");
            if (platformsRoot != null)
            {
                int boxes = 0;
                foreach (Transform holder in platformsRoot)
                {
                    if (!holder.name.StartsWith("Platform_")) continue;
                    if (holder.name.Contains("Hub")) continue; // круглому хабу бокс не годится
                    var box = holder.GetComponent<BoxCollider>();
                    if (box == null) report.problems.Add(holder.name + ": нет бокс-коллайдера настила");
                    else boxes++;
                }
                report.notes.Add("Бокс-коллайдеров настила: " + boxes);
                // T-FARMGEN02 (Task F): боксы перил/забора всех площадок (группа COL_Railings на холдере).
                int railBoxes = 0;
                foreach (Transform holder in platformsRoot)
                {
                    if (!holder.name.StartsWith("Platform_")) continue;
                    var railGroup = holder.Find("COL_Railings");
                    if (railGroup != null) railBoxes += railGroup.GetComponentsInChildren<BoxCollider>(true).Length;
                }
                report.notes.Add("Бокс-коллайдеров перил/забора (COL_Railings): " + railBoxes);
            }
        }

        [MenuItem("ProjectC/World/Farm Generator/Audit Selected Prefab", false, 433)]
        public static void AuditSelected()
        {
            var go = Selection.activeGameObject;
            if (go == null || !PrefabUtility.IsPartOfPrefabAsset(go))
            {
                Debug.LogWarning("[FarmAudit] Выберите префаб фермы в Project.");
                return;
            }
            var lines = AuditPrefab(go);
            Debug.Log(string.Join("\n", lines.ToArray()));
        }

        public static List<string> AuditPrefab(GameObject prefab)
        {
            var outLines = new List<string> { "[FarmAudit] " + prefab.name };
            var platformsRoot = prefab.transform.Find("Platforms");
            if (platformsRoot == null)
            {
                outLines.Add("  ! нет группы Platforms");
                return outLines;
            }

            int platforms = 0, houses = 0, industrial = 0, pads = 0, supports = 0, props = 0;
            foreach (Transform holder in platformsRoot)
            {
                if (holder.name == "Props") continue;
                if (!holder.name.StartsWith("Platform_")) continue;
                platforms++;

                float halfZ = holder.name.Contains("Hub") ? RoundHubRadius
                    : holder.name.Contains("Annex") ? AnnexHalfZ : RectHalfZ;

                var visual = holder.Find("Visual");
                if (visual == null) outLines.Add("  ! " + holder.name + ": нет Visual (вложенного префаба)");

                // T-FARMGEN03: фиксированных опор в префабе быть не должно (адаптивные башни в сцене).
                var sup = holder.Find("Supports");
                int supCount = sup != null ? sup.childCount : 0;
                supports += supCount;
                if (supCount > 0)
                    outLines.Add("  ! " + holder.name + ": в префабе остались фиксированные опоры (" + supCount +
                                 ") — T-FARMGEN03: опоры печёт Farm Supports в сцене, сегменты из префаба убрать");

                var buildings = holder.Find("Buildings");
                if (buildings != null)
                {
                    // Габариты настила — измеренные, а не константы 24x16:
                    // реальный настил 24.3x16.21, иначе проверка врёт на 0.1 м.
                    var deckBounds = MeasurePrefab(DeckPrefabFor(holder.name));
                    foreach (Transform b in buildings)
                    {
                        if (b.name.StartsWith("House_")) houses++;
                        // T-FARMGEN02: тематические здания именуются именем префаба (PM_FRM_PT_*_01);
                        // annex-корпус в счёт пром-единиц аудита не входит (бонусная площадка).
                        else if (b.name.Contains("_PT_") || b.name.StartsWith("Warehouse_") || b.name.StartsWith("Production_"))
                        {
                            if (!holder.name.Contains("Annex")) industrial++;
                        }
                        else { outLines.Add("  ! " + holder.name + ": неизвестное здание " + b.name); continue; }

                        var lb = LocalRendererBounds(b, holder);
                        if (lb.min.x < deckBounds.min.x - 0.1f || lb.max.x > deckBounds.max.x + 0.1f ||
                            lb.min.z < deckBounds.min.z - 0.1f || lb.max.z > deckBounds.max.z + 0.1f)
                            outLines.Add($"  ! {holder.name}/{b.name}: корпус/порог ворот выходит за настил " +
                                         $"x[{lb.min.x:0.0};{lb.max.x:0.0}] z[{lb.min.z:0.0};{lb.max.z:0.0}] " +
                                         $"при настиле {deckBounds.size.x:0.#}x{deckBounds.size.z:0.#}");
                    }
                }

                var dockings = holder.Find("Dockings");
                if (dockings != null)
                {
                    foreach (Transform pad in dockings)
                    {
                        pads++;
                        if (holder.name.Contains("Hub"))
                            outLines.Add("  ! " + pad.name + ": пад на круглой Hub — T-FARMGEN03: пады только к прямоугольным платформам");
                        // T-FARMGEN03: рут на HalfZ + зазор + рут→FNC_Rails (забор у кромки площадки).
                        float expectedZ = halfZ + PadRailGap + PadRailFaceDistance();
                        var lp = pad.localPosition;
                        if (Mathf.Abs(Mathf.Abs(lp.z) - expectedZ) > 0.15f || Mathf.Abs(lp.y + PadDrop) > 0.15f)
                            outLines.Add($"  ! {pad.name}: неверная привязка к площадке ({lp.z:0.00} вместо ±{expectedZ:0.00})");
                        // Нос корабля смотрит на платформу: забор пада (локальный −Z) — к площадке.
                        float expectedYaw = lp.z >= 0f ? 0f : 180f;
                        if (Mathf.Abs(Mathf.DeltaAngle(pad.localEulerAngles.y, expectedYaw)) > 0.5f)
                            outLines.Add($"  ! {pad.name}: пад повёрнут не забором к площадке (yaw {pad.localEulerAngles.y:0.0} вместо {expectedYaw:0.0})");

                        if (pad.GetComponent<DockingPadTriggerBox>() == null)
                            outLines.Add("  ! " + pad.name + ": нет DockingPadTriggerBox");
                        var col = pad.GetComponent<BoxCollider>();
                        if (col == null || !col.isTrigger) outLines.Add("  ! " + pad.name + ": BoxCollider не trigger");

                        var stair = pad.Find("Stairs");
                        if (stair == null) outLines.Add("  ! " + pad.name + ": нет лестницы");
                        else
                        {
                            if (Mathf.Abs(stair.localPosition.z + PadDepth * 0.5f) > 0.1f)
                                outLines.Add("  ! " + pad.name + ": лестница не на краю пада");
                            if (Mathf.Abs(Mathf.DeltaAngle(stair.localEulerAngles.y, -90f)) > 0.5f)
                                outLines.Add("  ! " + pad.name + ": лестница повёрнута не к площадке");
                        }
                    }
                }
            }

            var bridgesRoot = prefab.transform.Find("Bridges");
            int bridges = bridgesRoot != null ? bridgesRoot.childCount : 0;
            var propsRoot = platformsRoot.Find("Props");
            props = propsRoot != null ? propsRoot.childCount : 0;

            var repair = prefab.GetComponentInChildren<RepairManager>(true);
            if (repair == null) outLines.Add("  ! нет RepairManager");
            else if (repair.GetComponent<StationRootReference>() == null) outLines.Add("  ! RepairManager без StationRootReference");

            var mz = prefab.GetComponentInChildren<MarketZone>(true);
            if (mz == null) outLines.Add("  ! нет MarketZone");
            else if (mz.Config == null) outLines.Add("  ! MarketZone без MarketConfig");

            if (prefab.GetComponent<DockStationController>() == null) outLines.Add("  ! нет DockStationController");
            if (prefab.GetComponent<NetworkObject>() == null) outLines.Add("  ! нет NetworkObject");
            if (prefab.GetComponent<OuterCommZone>() == null) outLines.Add("  ! нет OuterCommZone");

            outLines.Add($"  Итог: площадок {platforms}, домов {houses}, пром {industrial}, падов {pads}, " +
                         $"опор {supports}, мостов {bridges}, пропсов {props}");
            return outLines;
        }

        public static void LogReport(GenerationReport r)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(r.Ok ? "[FarmGenerator] Готово." : "[FarmGenerator] Есть проблемы.");
            if (!string.IsNullOrEmpty(r.prefabPath)) sb.AppendLine("  Prefab: " + r.prefabPath);
            if (!string.IsNullOrEmpty(r.dockDefinitionPath)) sb.AppendLine("  DockStationDef: " + r.dockDefinitionPath);
            if (!string.IsNullOrEmpty(r.marketConfigPath)) sb.AppendLine("  MarketConfig: " + r.marketConfigPath);
            sb.AppendLine("  Площадки: " + r.platforms + ", дома: " + r.houses + ", пром: " + r.industrial + ", пады: " + r.pads);
            sb.AppendLine("  Опоры в префабе: " + r.supports + " (T-FARMGEN03: адаптивные башни печёт Farm Supports в сцене), мосты: " + r.bridges + ", лестницы: " + r.stairs + ", пропсы: " + r.props);
            sb.AppendLine("  Торговец: " + (r.marketNpcModel ?? "?") + ", толпа target=" + r.crowdTarget);
            foreach (var n in r.notes) sb.AppendLine("  · " + n);
            foreach (var p in r.problems) sb.AppendLine("  ! " + p);
            if (r.Ok) Debug.Log(sb.ToString());
            else Debug.LogError(sb.ToString());
        }
    }
}
