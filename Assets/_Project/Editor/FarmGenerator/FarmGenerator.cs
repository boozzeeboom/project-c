// T-FARMGEN01: процедурная сборка префаба фермы из набора Farm_parts.
//
// Собирает из подпрефабов (Assets/_Project/Prefabs/Farm_parts):
//   площадки (круглая + прямоугольные), мостики, опоры, стыковочные площадки,
//   жилые дома, склады/производство, лестницы и пропсы.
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
using ProjectC.Trade.Config;
using ProjectC.Trade.Network;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace ProjectC.Editor.FarmGenerator
{
    public enum FarmMarketTheme
    {
        Timber = 0,
        Food = 1,
        Metal = 2,
        Chemistry = 3,
        Antigrav = 4,
        Textile = 5,
        Technical = 6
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
        private const float PadStairRun = 4.2f;
        private const float PadStairLanding = 1.2f;
        private const float PadDepth = 12f;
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

        private static readonly Dictionary<FarmMarketTheme, string> ThemeNames = new Dictionary<FarmMarketTheme, string>
        {
            { FarmMarketTheme.Timber, "Лесопильня: древесина, бумага, воск, чай" },
            { FarmMarketTheme.Food, "Провизия: крупы, масло, вино" },
            { FarmMarketTheme.Metal, "Металлургия: железо, медь, сталь, крепёж" },
            { FarmMarketTheme.Chemistry, "Химия: мезий, растворители, герметики" },
            { FarmMarketTheme.Antigrav, "Антиграв: сырьё, слитки, пластины, чипы" },
            { FarmMarketTheme.Textile, "Текстиль: войлок, ткань, брезент, одежда" },
            { FarmMarketTheme.Technical, "Техника: магазины, инструмент, расходники" }
        };

        private static readonly Dictionary<FarmMarketTheme, string[]> ThemeItems = new Dictionary<FarmMarketTheme, string[]>
        {
            { FarmMarketTheme.Timber, new[]
                {
                    "resource_wood_box", "resource_farm_timber_box", "resource_aviation_plywood_box",
                    "resource_oak_veneer_box", "resource_teak_beam_box", "resource_pressed_cork_box",
                    "resource_shellac_varnish_box", "resource_beeswax_box", "resource_technical_cardboard_box",
                    "resource_corrugated_cardboard_box_box", "resource_book_poetry_above_the_clouds_box",
                    "resource_poster_caution_mezium_box"
                } },
            { FarmMarketTheme.Food, new[]
                {
                    "resource_buckwheat_porridge_with_butter_box", "resource_butter_pancakes_box",
                    "resource_salted_butter_box", "resource_granulated_sugar_box",
                    "resource_imported_olive_oil_box", "resource_vegetable_oil_box",
                    "resource_black_leaf_tea_primium_box", "resource_dry_white_table_wine_box",
                    "resource_red_table_wine_box", "resource_cafeteria_menu_buffet_no5_box"
                } },
            { FarmMarketTheme.Metal, new[]
                {
                    "resource_iron_box", "resource_copper_box", "resource_gray_cast_iron_box",
                    "resource_tin_bronze_box", "resource_duralumin_aluminum_box",
                    "resource_galvanized_sheet_steel_box", "resource_brass_sheet_box",
                    "resource_primium_forged_steel_box", "resource_steel_rivets_box",
                    "resource_steel_frame_rib_box", "resource_steel_cable_6mm_box",
                    "resource_cast_iron_bollard_box", "resource_steel_helmet_with_clips_box"
                } },
            { FarmMarketTheme.Chemistry, new[]
                {
                    "resource_raw_mezium_box", "resource_mezium_oil_box", "resource_mezium_fuel_m_100_box",
                    "resource_refined_mezium_fuel_box", "resource_stabilized_mezium_m_1_box",
                    "resource_mezium_neutralizer_n_7_box", "resource_mezium_skin_neutralizer_box",
                    "resource_caustic_alkali_box", "resource_sulfuric_acid_box",
                    "resource_universal_solvent_ru_5_box", "resource_seam_sealant_nm_300_box",
                    "resource_mezium_resistant_sealant_hm_200_box", "resource_mezium_mag_concentrate_box"
                } },
            { FarmMarketTheme.Antigrav, new[]
                {
                    "resource_raw_antigrav_box", "resource_antigrav_box", "resource_antigrav_chips_box",
                    "resource_rod_antigrav_box", "resource_sheet_antigrav_box",
                    "resource_purified_antigrav_ag_1_box", "resource_technical_antigrav_ag_2_box",
                    "resource_antigrav_brass_agl_8_box", "resource_antigrav_bronze_agb_12_box",
                    "resource_antigrav_steel_ags_40_box", "antigrav_ingot_v01"
                } },
            { FarmMarketTheme.Textile, new[]
                {
                    "resource_mountain_wool_box", "resource_filter_grade_silk_box", "resource_guild_cloth_box",
                    "resource_lightweight_canvas_box", "resource_canvas_tarpaulin_box",
                    "resource_canvas_apron_box", "resource_underwear_knit_box", "resource_multilayer_felt_box",
                    "resource_acoustic_felt_box", "resource_balaclava_mask_box", "resource_steel_heels_box",
                    "resource_canvas_tape_measure_20m_box"
                } },
            { FarmMarketTheme.Technical, new[]
                {
                    "resource_engineers_square_box", "resource_steel_ruler_500mm_box",
                    "resource_technical_tweezers_box", "resource_technical_pressure_gauge_box",
                    "resource_technical_graphite_box", "resource_technical_rubber_box",
                    "resource_technical_paraffin_box", "resource_mag_graphite_brushes_box",
                    "resource_industrial_mag_5_box", "resource_standard_mag_3_box",
                    "resource_portable_mag_1_box", "resource_gmag_7_box", "resource_gmag_9_box",
                    "resource_gmag_grease_s_4_box", "resource_mag_technical_passport_box"
                } }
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

            var theme = s.randomTheme ? (FarmMarketTheme)new System.Random(s.seed).Next(0, 7) : s.theme;
            s.theme = theme;
            report.notes.Add($"Тема рынка: {theme} — {ThemeNames[theme]}");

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
                BuildProps(plan, s, report);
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
                "PM_FRM_PT_PLATFORM_SUPPORT",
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
                "PM_FRM_PROP_PALLET"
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

            // Плаза хаба: маркет, ремонтный менеджер и подход к паду — без пропсов.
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

            foreach (var p in plan.Platforms.Where(x => x.Role == "Industrial"))
            {
                p.Industrial = 1;
                plan.IndustrialPlaced++;
            }

            AddPad(hub, plan, "Pad_Hub", 1f);
            foreach (var yard in plan.Platforms.Where(x => x.Role == "IndustrialYard"))
                if (plan.PadsPlaced < plan.PadsRequested) AddPad(yard, plan, "Pad_" + yard.Index.ToString("00"), -yard.ShedSide);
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
                    if (IsFree(p, body) && IsApronFree(p, apron))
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

        private static void AddPad(PlatformSpec p, FarmPlan plan, string id, float side)
        {
            if (plan.PadsPlaced >= plan.PadsRequested) return;
            float z = side * (p.HalfZ + PadStairRun + PadStairLanding + PadDepth * 0.5f);
            p.Pads.Add(new PadSpec
            {
                Owner = p,
                PadId = id,
                LocalCenter = new Vector3(0f, -PadDrop, z),
                Yaw = side > 0f ? 0f : 180f,
                Side = side
            });
            // Лестница пада поднимается к самому краю настила — прорезаем перила под неё.
            OpenSideZ(p, side, PadStairHalfWidth);
            plan.PadsPlaced++;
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
                AddDeckCollider(p, holder);
                BuildSupports(p, report);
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

        private static void BuildSupports(PlatformSpec p, GenerationReport report)
        {
            var g = NewGroup("Supports", p.Root);

            // Верх опоры цепляем к низу настила, а не к константе 12: реальная высота
            // подпрефаба — 12.26 м, низ настила круглого хаба — -1.07, прямоугольных — -1.02.
            // Раньше опора стояла на +0.26 и вылезала сквозь пол площадки/пада.
            var supportBounds = MeasurePrefab("PM_FRM_PT_PLATFORM_SUPPORT");
            var deckBounds = MeasurePrefab(p.PrefabName);
            float supportTop = supportBounds.max.y;
            float supportPivotY = deckBounds.min.y - supportTop;
            float supportHalfX = supportBounds.extents.x;
            float supportHalfZ = supportBounds.extents.z;
            float supportHalfDiag = new Vector2(supportHalfX, supportHalfZ).magnitude;

            var offsets = new List<Vector3>();
            if (p.Round)
            {
                // Квадратная опора 6.4x6.4 при радиусе 5.5 уходила углом на радиус 10.03
                // при диске R=9, т.е. торчала за край площадки.
                float radius = Mathf.Min(4.2f, Mathf.Max(1.5f, p.HalfX - 0.25f - supportHalfDiag));
                for (int i = 0; i < 3; i++)
                {
                    float a = Mathf.PI * 0.5f + i * Mathf.PI * 2f / 3f;
                    offsets.Add(new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                }
            }
            else if (p.Role == "Annex")
            {
                offsets.Add(Vector3.zero);
            }
            else
            {
                float x = Mathf.Max(0f, p.HalfX - 0.25f - supportHalfX);
                float z = Mathf.Max(0f, p.HalfZ - 0.25f - supportHalfZ);
                offsets.Add(new Vector3(-x, 0f, -z));
                offsets.Add(new Vector3(x, 0f, -z));
                offsets.Add(new Vector3(-x, 0f, z));
                offsets.Add(new Vector3(x, 0f, z));
            }

            int n = 0;
            foreach (var off in offsets)
            {
                Spawn(LoadPart("PM_FRM_PT_PLATFORM_SUPPORT"), g, "Support_" + (n + 1).ToString("00"),
                    new Vector3(off.x, supportPivotY, off.z), 0f);
                n++;
                report.supports++;
            }

            if (p.Pads.Count == 0) return;

            var padBounds = MeasurePrefab("PM_FRM_PT_DOCKING_PAD");
            float padPivotY = padBounds.min.y - supportTop;
            float padHalfX = Mathf.Max(0f, padBounds.extents.x - 1.5f - supportHalfX);
            float padHalfZ = Mathf.Max(0f, padBounds.extents.z - 1.5f - supportHalfZ);

            foreach (var pad in p.Pads)
            {
                var padOffsets = new[]
                {
                    new Vector3(-padHalfX, 0f, -padHalfZ), new Vector3(padHalfX, 0f, -padHalfZ),
                    new Vector3(-padHalfX, 0f, padHalfZ), new Vector3(padHalfX, 0f, padHalfZ)
                };
                foreach (var off in padOffsets)
                {
                    Spawn(LoadPart("PM_FRM_PT_PLATFORM_SUPPORT"), g, "PadSupport_" + (n + 1).ToString("00"),
                        new Vector3(pad.LocalCenter.x + off.x, pad.LocalCenter.y + padPivotY, pad.LocalCenter.z + off.z), 0f);
                    n++;
                    report.supports++;
                }
            }
        }

        private static void BuildBuildings(PlatformSpec p, FarmGenerationSettings s, GenerationReport report)
        {
            var g = NewGroup("Buildings", p.Root);
            var rng = new System.Random(unchecked(s.seed * 397) ^ (p.Index * 31));

            if (p.Role == "Industrial")
            {
                bool warehouse = rng.Next(2) == 0;
                string part = warehouse ? "PM_FRM_PT_WAREHOUSE_2F" : "PM_FRM_PT_PRODUCTION";
                var b = MeasurePrefab(part);
                var deck = MeasurePrefab(p.PrefabName);
                float front = b.max.z;   // выступ порога ворот от пивота (9.41 / 9.21)
                float back = -b.min.z;   // задняя стена от пивота (6.41 / 6.93)

                // Ворота смотрят на двор (ShedSide указывает, где двор), а не в обрыв:
                // весь корпус вместе с порогом обязан стоять на настиле своей площадки.
                float doorSide = -p.ShedSide;
                float yaw = doorSide < 0f ? 180f : 0f;
                float z = doorSide < 0f
                    ? deck.min.z + 0.15f + front
                    : deck.max.z - 0.15f - front;

                if (doorSide < 0f && z + back > deck.max.z - 0.15f) z = deck.max.z - 0.15f - back;
                if (doorSide > 0f && z - back < deck.min.z + 0.15f) z = deck.min.z + 0.15f + back;

                Spawn(LoadPart(part), g, warehouse ? "Warehouse_01" : "Production_01",
                    new Vector3(0f, 0f, z), yaw);
                report.industrial++;

                // на площадке под зданием пропсов нет — их место на дворе
                p.Reserved.Add(Rect.MinMaxRect(-p.HalfX, -p.HalfZ, p.HalfX, p.HalfZ));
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
                    var padRoot = new GameObject(pad.PadId);
                    padRoot.transform.SetParent(g, false);
                    padRoot.transform.localPosition = pad.LocalCenter;
                    padRoot.transform.localRotation = Quaternion.Euler(0f, pad.Yaw, 0f);

                    var col = padRoot.AddComponent<BoxCollider>();
                    col.isTrigger = true;
                    col.center = new Vector3(0f, 1.5f, 0f);
                    col.size = new Vector3(8f, 3f, 8f);

                    var trig = padRoot.AddComponent<DockingPadTriggerBox>();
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

                    padRoot.AddComponent<PadTriggerReference>();

                    var marker = padRoot.AddComponent<DockPadVisualMarker>();
                    using (var so = new SerializedObject(marker))
                    {
                        so.FindProperty("neutralMat").objectReferenceValue = PadMat("M_Pad_Neutral");
                        so.FindProperty("freeMat").objectReferenceValue = PadMat("M_Pad_Free");
                        so.FindProperty("pendingMat").objectReferenceValue = PadMat("M_Pad_Pending");
                        so.FindProperty("assignedToMeMat").objectReferenceValue = PadMat("M_Pad_AssignedToMe");
                        so.FindProperty("assignedOtherMat").objectReferenceValue = PadMat("M_Pad_AssignedOther");
                        so.FindProperty("occupiedNpcMat").objectReferenceValue = PadMat("M_Pad_OccupiedNpc");
                        so.FindProperty("occupiedPlayerMat").objectReferenceValue = PadMat("M_Pad_Occupied");
                        so.FindProperty("markerSize").floatValue = 8f;
                        so.FindProperty("markerHeight").floatValue = 0.1f;
                        so.ApplyModifiedProperties();
                    }
                    EditorUtility.SetDirty(marker);

                    Spawn(LoadPart("PM_FRM_PT_DOCKING_PAD"), padRoot.transform, "PadVisual", Vector3.zero, 0f);

                    var labelGo = new GameObject(pad.PadId + "_Label");
                    labelGo.transform.SetParent(padRoot.transform, false);
                    labelGo.transform.localPosition = new Vector3(0f, 4f, 0f);
                    var tmp = labelGo.AddComponent<TMPro.TextMeshPro>();
                    tmp.text = pad.PadId;
                    tmp.fontSize = 18f;
                    tmp.alignment = TMPro.TextAlignmentOptions.Center;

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

            var dockings = NewGroup("Dockings", root);
            var rm = new GameObject("RepairManager");
            rm.transform.SetParent(dockings, false);
            rm.transform.localPosition = hub.Root.localPosition + new Vector3(3.2f, 0f, 0.6f);
            rm.transform.localScale = Vector3.one;

            var mf = rm.AddComponent<MeshFilter>();
            mf.sharedMesh = Resources.GetBuiltinResource<Mesh>("Capsule.fbx")
                           ?? Resources.GetBuiltinResource<Mesh>("Capsule");
            var mr = rm.AddComponent<MeshRenderer>();
            mr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Lit.mat");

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

            var npcPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MarketNpcPrefabPath);
            var npc = (GameObject)PrefabUtility.InstantiatePrefab(npcPrefab, zone.transform);
            npc.name = "Npc_peacfull_market_zone";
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
                int want = s.propsPerPlatform;
                int placed = 0;
                int attempts = 0;
                while (placed < want && attempts < want * 30)
                {
                    attempts++;
                    string name = propNames[rng.Next(propNames.Length)];
                    var b = MeasurePrefab(name);
                    float rx = Mathf.Max(0.4f, b.extents.x);
                    float rz = Mathf.Max(0.4f, b.extents.z);
                    float x = Mathf.Lerp(-p.HalfX + 1.5f + rx, p.HalfX - 1.5f - rx, (float)rng.NextDouble());
                    float z = Mathf.Lerp(-p.HalfZ + 1.5f + rz, p.HalfZ - 1.5f - rz, (float)rng.NextDouble());
                    var r = Rect.MinMaxRect(x - rx - 0.4f, z - rz - 0.4f, x + rx + 0.4f, z + rz + 0.4f);
                    if (!RectInDeck(p, r) || !IsFree(p, r)) continue;

                    p.Occupied.Add(r);
                    var go = Spawn(LoadPart(name), p.Root, p.Role + "_" + p.Index.ToString("00") + "_Prop_" + (placed + 1).ToString("00"),
                        new Vector3(x, 0f, z), rng.Next(0, 4) * 90f);
                    go.transform.SetParent(propsRoot, true);
                    placed++;
                    report.props++;
                }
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
        private const string CutMeshVersion = "cut2";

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

                var sup = holder.Find("Supports");
                int supCount = sup != null ? sup.childCount : 0;
                supports += supCount;
                if (supCount == 0) outLines.Add("  ! " + holder.name + ": нет опор");
                else
                {
                    // Низ настила у каждой площадки свой (−1.02 / −1.07), а опоры падов
                    // крепятся к низу самого пада (−3.5 − 0.88 = −4.38), не к настилу.
                    var deckB = MeasurePrefab(DeckPrefabFor(holder.name));
                    var padB = MeasurePrefab("PM_FRM_PT_DOCKING_PAD");
                    float deckBottom = deckB.min.y;
                    float padBottom = -PadDrop + padB.min.y;
                    foreach (Transform s in sup)
                    {
                        bool padSupport = s.name.StartsWith("PadSupport_");
                        float target = padSupport ? padBottom : deckBottom;
                        var sb = LocalRendererBounds(s, holder);
                        if (sb.max.y > target + 0.05f || sb.max.y < target - 0.25f)
                            outLines.Add($"  ! {holder.name}/{s.name}: опора не примыкает к низу " +
                                         $"{(padSupport ? "пада" : "настила")} " +
                                         $"(верх {sb.max.y:0.00}, низ {target:0.00})");
                    }
                }

                var buildings = holder.Find("Buildings");
                if (buildings != null)
                {
                    // Габариты настила — измеренные, а не константы 24x16:
                    // реальный настил 24.3x16.21, иначе проверка врёт на 0.1 м.
                    var deckBounds = MeasurePrefab(DeckPrefabFor(holder.name));
                    foreach (Transform b in buildings)
                    {
                        if (b.name.StartsWith("House_")) houses++;
                        else if (b.name.StartsWith("Warehouse_") || b.name.StartsWith("Production_")) industrial++;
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
                        float expectedZ = halfZ + PadStairRun + PadStairLanding + PadDepth * 0.5f;
                        var lp = pad.localPosition;
                        if (Mathf.Abs(Mathf.Abs(lp.z) - expectedZ) > 0.15f || Mathf.Abs(lp.y + PadDrop) > 0.15f)
                            outLines.Add($"  ! {pad.name}: неверная привязка к площадке ({lp.z:0.00} вместо ±{expectedZ:0.00})");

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
            sb.AppendLine("  Опоры: " + r.supports + ", мосты: " + r.bridges + ", лестницы: " + r.stairs + ", пропсы: " + r.props);
            foreach (var n in r.notes) sb.AppendLine("  · " + n);
            foreach (var p in r.problems) sb.AppendLine("  ! " + p);
            if (r.Ok) Debug.Log(sb.ToString());
            else Debug.LogError(sb.ToString());
        }
    }
}
