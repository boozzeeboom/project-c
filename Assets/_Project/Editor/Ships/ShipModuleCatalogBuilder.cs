// =====================================================================================
// ShipModuleCatalogBuilder.cs — генератор и синхронизатор модулей корабля T1–T4 (T-MOD05)
// =====================================================================================
// Создаёт и обновляет линейку модулей T1..T4 по всем категориям (Propulsion, Utility,
// Special, Engine) и редкостям (Common..Legendary), настраивает взаимную несовместимость
// внутри серий, сортирует ModuleShopDatabase.asset и упорядочивает слоты/энергобюджет
// всех префабов кораблей в Assets/_Project/Prefabs/Ships/.
// =====================================================================================

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using ProjectC.Player;
using ProjectC.Ship;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools
{
    public static class ShipModuleCatalogBuilder
    {
        private const string DatabasePath = "Assets/_Project/Data/Modules/ModuleShopDatabase.asset";
        private const string ModulesFolder = "Assets/_Project/Data/Modules";
        private const string ShipsPrefabsFolder = "Assets/_Project/Prefabs/Ships";
        private const string SuppliesFolder = "Assets/_Project/Prefabs/Ships/Supplies";

        private sealed class Spec
        {
            public string id;
            public string displayName;
            public string shortHudTag;
            public string description;
            public string family; // Группа взаимного исключения (incompatibleModules)
            public ModuleType type;
            public int tier;
            public ModuleRarity rarity;
            public int power;
            public int cost;

            // Flight
            public float thrust = 1f;
            public float yaw = 1f;
            public float pitch = 1f;
            public float roll = 1f;
            public float lift = 1f;
            public float maxSpeed = 0f;
            public float windExposure = 0f;
            public bool enablesRoll = false;
            public bool enablesPitch = false;

            // Altitude
            public AltitudePermit altitudePermit;

            // Cargo
            public int cargoSlots = 0;
            public float cargoWeight = 0f;
            public float cargoVolume = 0f;
            public float cargoPenalty = 0f;

            // Radio
            public float commRangeMult = 1f;
            public bool commCoversScene = false;

            // Meziy
            public bool isMeziy = false;
            public MeziyAxis meziyAxis = MeziyAxis.Thrust;
            public float meziyPassive = 1.1f;
            public float meziyForce = 0f;
            public float meziyTurnRate = 12f;
            public float meziyFuel = 0f;

            // Visual & Classes
            public string visualPrefabPath;
            public ShipFlightClass[] classes;
        }

        [MenuItem("ProjectC/Ship/Modules/Build & Sync T1-T4 Module Catalog")]
        public static void Execute()
        {
            var database = AssetDatabase.LoadAssetAtPath<ModuleShopDatabase>(DatabasePath);
            if (database == null)
            {
                Debug.LogError($"[ShipModuleCatalogBuilder] ModuleShopDatabase not found at {DatabasePath}");
                return;
            }

            var specs = BuildSpecs();

            // Группируем по family для автоматического заполнения incompatibleModules
            var byFamily = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var s in specs)
            {
                if (string.IsNullOrEmpty(s.family)) continue;
                if (!byFamily.TryGetValue(s.family, out var list))
                {
                    list = new List<string>();
                    byFamily[s.family] = list;
                }
                list.Add(s.id);
            }

            int created = 0;
            int updated = 0;
            var allModules = new List<ShipModule>(specs.Count);

            foreach (var s in specs)
            {
                string assetPath = $"{ModulesFolder}/{s.id}.asset";
                var mod = AssetDatabase.LoadAssetAtPath<ShipModule>(assetPath);
                if (mod == null)
                {
                    mod = ScriptableObject.CreateInstance<ShipModule>();
                    AssetDatabase.CreateAsset(mod, assetPath);
                    created++;
                }
                else
                {
                    updated++;
                }

                ApplySpecToModule(mod, s, byFamily);
                EditorUtility.SetDirty(mod);
                allModules.Add(mod);
            }

            // Упорядочиваем ModuleShopDatabase: Type → Tier → Rarity → Cost → ID
            Undo.RecordObject(database, "Sync ModuleShopDatabase T1-T4");
            database.entries = allModules
                .Where(m => m != null)
                .OrderBy(m => m.type)
                .ThenBy(m => m.tier)
                .ThenBy(m => m.rarity)
                .ThenBy(m => m.costCredits)
                .ThenBy(m => m.moduleId, StringComparer.Ordinal)
                .ToList();
            EditorUtility.SetDirty(database);

            // Стандартизируем слоты и энергобюджет всех кораблей
            int shipsUpdated = SyncAllShipPrefabs();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            ShipModuleCatalog.Reset();
            ShipModuleCatalog.Initialize(database);

            Debug.Log($"[ShipModuleCatalogBuilder] T-MOD05 complete: total={allModules.Count} modules " +
                      $"(created={created}, updated={updated}), shipsSynced={shipsUpdated}.");
        }

        private static void ApplySpecToModule(ShipModule mod, Spec s, Dictionary<string, List<string>> byFamily)
        {
            mod.moduleId = s.id;
            mod.displayName = s.displayName;
            mod.shortHudTag = s.shortHudTag;
            mod.description = s.description;
            mod.type = s.type;
            mod.tier = s.tier;
            mod.rarity = s.rarity;
            mod.powerConsumption = s.power;
            mod.costCredits = s.cost;

            mod.thrustMultiplier = s.thrust;
            mod.yawMultiplier = s.yaw;
            mod.pitchMultiplier = s.pitch;
            mod.rollMultiplier = s.roll;
            mod.liftMultiplier = s.lift;
            mod.maxSpeedModifier = s.maxSpeed;
            mod.windExposureModifier = s.windExposure;
            mod.enablesRoll = s.enablesRoll;
            mod.enablesPitch = s.enablesPitch;

            mod.altitudePermit = s.altitudePermit;

            mod.cargoSlotsBonus = s.cargoSlots;
            mod.cargoWeightBonus = s.cargoWeight;
            mod.cargoVolumeBonus = s.cargoVolume;
            mod.cargoPenaltyReduction = s.cargoPenalty;

            mod.commRangeMultiplier = s.commRangeMult;
            mod.commRangeCoversScene = s.commCoversScene;

            mod.isMeziyModule = s.isMeziy;
            mod.meziyAxis = s.meziyAxis;
            mod.meziyPassiveMultiplier = s.meziyPassive;
            mod.meziyForce = s.meziyForce;
            mod.meziyTurnRateDegPerSecond = s.meziyTurnRate;
            mod.meziyFuelCost = s.meziyFuel;

            if (!string.IsNullOrEmpty(s.visualPrefabPath))
            {
                var vis = AssetDatabase.LoadAssetAtPath<GameObject>(s.visualPrefabPath);
                if (vis != null)
                    mod.visualPrefab = vis;
            }

            mod.compatibleClasses = s.classes != null && s.classes.Length > 0
                ? new List<ShipFlightClass>(s.classes)
                : new List<ShipFlightClass>
                {
                    ShipFlightClass.Light,
                    ShipFlightClass.Medium,
                    ShipFlightClass.Heavy,
                    ShipFlightClass.HeavyII
                };

            mod.requiredModules ??= new List<string>();
            mod.incompatibleModules = new List<string>();
            if (!string.IsNullOrEmpty(s.family) && byFamily.TryGetValue(s.family, out var siblings))
            {
                foreach (var sibId in siblings)
                {
                    if (!string.Equals(sibId, s.id, StringComparison.Ordinal))
                        mod.incompatibleModules.Add(sibId);
                }
            }
        }

        private static int SyncAllShipPrefabs()
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { ShipsPrefabsFolder });
            int count = 0;

            foreach (var guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path) || path.Contains("/Supplies/")) continue;

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;

                var sc = prefab.GetComponent<ShipController>();
                var mm = prefab.GetComponent<ShipModuleManager>();
                if (sc == null || mm == null) continue;

                bool changed = false;

                // 1. Энергобюджет по классу корабля
                int targetPower = ShipModuleManager.GetDefaultPowerForClass(sc.ShipFlightClass);
                if (mm.availablePower != targetPower)
                {
                    mm.availablePower = targetPower;
                    changed = true;
                }

                // 2. Стандартизация типов слотов
                var childSlots = prefab.GetComponentsInChildren<ModuleSlot>(true);
                foreach (var slot in childSlots)
                {
                    if (slot == null) continue;
                    SlotType desired = ResolveStandardSlotType(slot.gameObject.name, slot.slotType);
                    if (slot.slotType != desired)
                    {
                        slot.slotType = desired;
                        EditorUtility.SetDirty(slot);
                        changed = true;
                    }
                }

                // 3. Актуализация списка слотов в ShipModuleManager
                var slotList = new List<ModuleSlot>(childSlots);
                if (mm.slots == null || !mm.slots.SequenceEqual(slotList))
                {
                    mm.slots = slotList;
                    changed = true;
                }

                if (changed)
                {
                    EditorUtility.SetDirty(mm);
                    EditorUtility.SetDirty(prefab);
                    PrefabUtility.SavePrefabAsset(prefab);
                    count++;
                }
            }

            return count;
        }

        private static SlotType ResolveStandardSlotType(string slotObjectName, SlotType fallback)
        {
            if (string.IsNullOrEmpty(slotObjectName)) return fallback;

            if (slotObjectName.IndexOf("Engine", StringComparison.OrdinalIgnoreCase) >= 0)
                return SlotType.Engine;
            if (slotObjectName.IndexOf("MEZIY", StringComparison.OrdinalIgnoreCase) >= 0)
                return SlotType.Special;
            if (slotObjectName.IndexOf("LIFT", StringComparison.OrdinalIgnoreCase) >= 0 ||
                slotObjectName.IndexOf("PITCH", StringComparison.OrdinalIgnoreCase) >= 0)
                return SlotType.Propulsion;
            if (slotObjectName.IndexOf("YAW", StringComparison.OrdinalIgnoreCase) >= 0 ||
                slotObjectName.IndexOf("ROLL", StringComparison.OrdinalIgnoreCase) >= 0 ||
                slotObjectName.IndexOf("cargo", StringComparison.OrdinalIgnoreCase) >= 0)
                return SlotType.Utility;

            return fallback;
        }

        private static List<Spec> BuildSpecs()
        {
            var HeavyOnly = new[] { ShipFlightClass.Heavy, ShipFlightClass.HeavyII };
            var MediumAndUp = new[] { ShipFlightClass.Medium, ShipFlightClass.Heavy, ShipFlightClass.HeavyII };
            var LightAndMedium = new[] { ShipFlightClass.Light, ShipFlightClass.Medium };

            return new List<Spec>
            {
                // ============================================================
                // 1. PROPULSION — Лифт (вертикальный подъём, family: LIFT)
                // ============================================================
                new Spec
                {
                    id = "MODULE_LIFT_ENH", displayName = "Улучшенный Лифт Mk I", shortHudTag = "LIFT1",
                    description = "Базовый усилитель вертикальных сопел для уверенного набора высоты.",
                    family = "LIFT", type = ModuleType.Propulsion, tier = 1, rarity = ModuleRarity.Common,
                    power = 5, cost = 500, lift = 1.25f
                },
                new Spec
                {
                    id = "MODULE_LIFT_T2", displayName = "Антиграв-Контур Mk II", shortHudTag = "LIFT2",
                    description = "Стабилизированный контур подъёма со снижением ветровой парусности.",
                    family = "LIFT", type = ModuleType.Propulsion, tier = 2, rarity = ModuleRarity.Uncommon,
                    power = 8, cost = 1400, lift = 1.50f, windExposure = -0.05f
                },
                new Spec
                {
                    id = "MODULE_LIFT_T3", displayName = "Резонансный Подъёмник Mk III", shortHudTag = "LIFT3",
                    description = "Крейсерский резонатор подъёмной тяги для быстрых вертикальных манёвров.",
                    family = "LIFT", type = ModuleType.Propulsion, tier = 3, rarity = ModuleRarity.Rare,
                    power = 12, cost = 3600, lift = 1.80f, maxSpeed = 2f, windExposure = -0.08f
                },
                new Spec
                {
                    id = "MODULE_LIFT_T4", displayName = "Грави-Купол «Атлант» Mk IV", shortHudTag = "LIFT4",
                    description = "Высокоэнергетический купол антигравитации, компенсирующий вес тяжёлого груза.",
                    family = "LIFT", type = ModuleType.Propulsion, tier = 4, rarity = ModuleRarity.Epic,
                    power = 17, cost = 9000, lift = 2.20f, maxSpeed = 4f, cargoPenalty = -0.02f
                },

                // ============================================================
                // 2. PROPULSION — Привод тангажа (family: PITCH, открывает C/V)
                // ============================================================
                new Spec
                {
                    id = "MODULE_PITCH_ENH", displayName = "Улучшенный Тангаж Mk I", shortHudTag = "PTCH1",
                    description = "Открывает ручное управление наклоном носа (C/V) и ускоряет отклик.",
                    family = "PITCH", type = ModuleType.Propulsion, tier = 1, rarity = ModuleRarity.Common,
                    power = 4, cost = 500, enablesPitch = true, pitch = 1.25f
                },
                new Spec
                {
                    id = "MODULE_PITCH_T2", displayName = "Сервопривод Тангажа Mk II", shortHudTag = "PTCH2",
                    description = "Усиленные носовые рули глубины с поддержкой вертикального подъёма.",
                    family = "PITCH", type = ModuleType.Propulsion, tier = 2, rarity = ModuleRarity.Uncommon,
                    power = 7, cost = 1350, enablesPitch = true, pitch = 1.50f, lift = 1.08f
                },
                new Spec
                {
                    id = "MODULE_PITCH_T3", displayName = "Гиро-Тангаж Mk III", shortHudTag = "PTCH3",
                    description = "Флотский гиропривод продольного наклона с гашением турбулентности.",
                    family = "PITCH", type = ModuleType.Propulsion, tier = 3, rarity = ModuleRarity.Rare,
                    power = 10, cost = 3400, enablesPitch = true, pitch = 1.80f, lift = 1.15f, windExposure = -0.05f
                },
                new Spec
                {
                    id = "MODULE_PITCH_T4", displayName = "Векторный Тангаж «Сапсан»", shortHudTag = "PTCH4",
                    description = "Сверхбыстрый векторный привод носового оперения для резкого пикирования и кабрирования.",
                    family = "PITCH", type = ModuleType.Propulsion, tier = 4, rarity = ModuleRarity.Epic,
                    power = 14, cost = 8500, enablesPitch = true, pitch = 2.15f, lift = 1.20f, maxSpeed = 3f
                },

                // ============================================================
                // 3. PROPULSION — Маршевая тяга и скорость (family: THRUST)
                // ============================================================
                new Spec
                {
                    id = "MODULE_THRUST_T1", displayName = "Форсажный Инжектор Mk I", shortHudTag = "THR1",
                    description = "Повышает подачу смеси в маршевый контур, увеличивая разгон и крейсерскую скорость.",
                    family = "THRUST", type = ModuleType.Propulsion, tier = 1, rarity = ModuleRarity.Common,
                    power = 6, cost = 700, thrust = 1.15f, maxSpeed = 4f
                },
                new Spec
                {
                    id = "MODULE_THRUST_T2", displayName = "Турбокомпрессор Тяги Mk II", shortHudTag = "THR2",
                    description = "Двухконтурный нагнетатель маршевой тяги для дальних рейсов.",
                    family = "THRUST", type = ModuleType.Propulsion, tier = 2, rarity = ModuleRarity.Uncommon,
                    power = 10, cost = 1900, thrust = 1.30f, maxSpeed = 8f
                },
                new Spec
                {
                    id = "MODULE_THRUST_T3", displayName = "Плазменный Ускоритель Mk III", shortHudTag = "THR3",
                    description = "Мощный разгонный блок; высокая скорость немного повышает чувствительность к ветру.",
                    family = "THRUST", type = ModuleType.Propulsion, tier = 3, rarity = ModuleRarity.Rare,
                    power = 15, cost = 4800, thrust = 1.50f, maxSpeed = 13f, windExposure = 0.05f
                },
                new Spec
                {
                    id = "MODULE_THRUST_T4", displayName = "Контур «Валькирия» Mk IV", shortHudTag = "THR4",
                    description = "Легендарный прямоточный ускоритель с синхронизацией курсовых рулей.",
                    family = "THRUST", type = ModuleType.Propulsion, tier = 4, rarity = ModuleRarity.Legendary,
                    power = 22, cost = 12500, thrust = 1.75f, maxSpeed = 20f, yaw = 1.15f
                },

                // ============================================================
                // 4. UTILITY — Курсовые рули рыскания (family: YAW)
                // ============================================================
                new Spec
                {
                    id = "MODULE_YAW_ENH", displayName = "Улучшенное Рыскание Mk I", shortHudTag = "YAW1",
                    description = "Увеличивает угловую скорость поворота по курсу (A/D).",
                    family = "YAW", type = ModuleType.Utility, tier = 1, rarity = ModuleRarity.Common,
                    power = 4, cost = 500, yaw = 1.30f
                },
                new Spec
                {
                    id = "MODULE_YAW_T2", displayName = "Сдвоенные Рули Курса Mk II", shortHudTag = "YAW2",
                    description = "Сдвоенные кормовые перья для быстрой перекладки курса и удержания дуги.",
                    family = "YAW", type = ModuleType.Utility, tier = 2, rarity = ModuleRarity.Uncommon,
                    power = 7, cost = 1350, yaw = 1.55f, windExposure = -0.05f
                },
                new Spec
                {
                    id = "MODULE_YAW_T3", displayName = "Аэродинамический Киль Mk III", shortHudTag = "YAW3",
                    description = "Активный киль с компенсацией бокового сноса в плотных течениях.",
                    family = "YAW", type = ModuleType.Utility, tier = 3, rarity = ModuleRarity.Rare,
                    power = 11, cost = 3500, yaw = 1.85f, windExposure = -0.10f
                },
                new Spec
                {
                    id = "MODULE_YAW_T4", displayName = "Магнитный Руль «Вихрь» Mk IV", shortHudTag = "YAW4",
                    description = "Магнитогидродинамический руль, кратно ускоряющий разворот даже тяжёлых барж.",
                    family = "YAW", type = ModuleType.Utility, tier = 4, rarity = ModuleRarity.Epic,
                    power = 15, cost = 8800, yaw = 2.30f, windExposure = -0.15f
                },

                // ============================================================
                // 5. UTILITY — Крен и ветрозащита (family: ROLL, открывает Z/X)
                // ============================================================
                new Spec
                {
                    id = "MODULE_ROLL_T1", displayName = "Базовый Привод Крена Mk I", shortHudTag = "ROLL1",
                    description = "Разблокирует управление креном (Z/X) и слегка гасит боковые порывы.",
                    family = "ROLL", type = ModuleType.Utility, tier = 1, rarity = ModuleRarity.Common,
                    power = 5, cost = 550, enablesRoll = true, roll = 1.10f, windExposure = -0.08f
                },
                new Spec
                {
                    id = "MODULE_ROLL", displayName = "Модуль Крена Mk II", shortHudTag = "ROLL2",
                    description = "Штатный гиростабилизатор крена и штормовой устойчивости корпуса.",
                    family = "ROLL", type = ModuleType.Utility, tier = 2, rarity = ModuleRarity.Uncommon,
                    power = 8, cost = 1200, enablesRoll = true, roll = 1.35f, windExposure = -0.18f
                },
                new Spec
                {
                    id = "MODULE_ROLL_T3", displayName = "Штормовой Гироскоп Mk III", shortHudTag = "ROLL3",
                    description = "Тяжёлый двухроторный гироскоп, удерживающий палубу в сильный шторм.",
                    family = "ROLL", type = ModuleType.Utility, tier = 3, rarity = ModuleRarity.Rare,
                    power = 12, cost = 3200, enablesRoll = true, roll = 1.70f, yaw = 1.10f, windExposure = -0.32f
                },
                new Spec
                {
                    id = "MODULE_ROLL_T4", displayName = "Демпфер «Монолит» Mk IV", shortHudTag = "ROLL4",
                    description = "Эпический инерциальный демпфер: гасит половину ветрового сноса и облегчает ход с грузом.",
                    family = "ROLL", type = ModuleType.Utility, tier = 4, rarity = ModuleRarity.Epic,
                    power = 16, cost = 8200, enablesRoll = true, roll = 2.10f, windExposure = -0.50f, cargoPenalty = -0.02f
                },

                // ============================================================
                // 6. UTILITY — Грузовые отсеки (family: CARGO)
                // ============================================================
                new Spec
                {
                    id = "MODULE_CARGO_T1", displayName = "Расширитель Трюма Mk I", shortHudTag = "CRG1",
                    description = "Дополнительные палубные крепления и стеллажи для малых партий груза.",
                    family = "CARGO", type = ModuleType.Utility, tier = 1, rarity = ModuleRarity.Common,
                    power = 4, cost = 800, cargoSlots = 4, cargoWeight = 150f, cargoVolume = 4f, cargoPenalty = -0.01f
                },
                new Spec
                {
                    id = "MODULE_CARGO_T2", displayName = "Грузовой Отсек Mk II", shortHudTag = "CRG2",
                    description = "Унифицированный грузовой блок с разгрузкой несущей рамы.",
                    family = "CARGO", type = ModuleType.Utility, tier = 2, rarity = ModuleRarity.Uncommon,
                    power = 7, cost = 2200, cargoSlots = 8, cargoWeight = 450f, cargoVolume = 10f, cargoPenalty = -0.02f
                },
                new Spec
                {
                    id = "MODULE_CARGO_T3", displayName = "Контейнерный Модуль Mk III", shortHudTag = "CRG3",
                    description = "Промышленный трюмный модуль с грави-компенсацией массы для торговых судов.",
                    family = "CARGO", type = ModuleType.Utility, tier = 3, rarity = ModuleRarity.Rare,
                    power = 11, cost = 5800, cargoSlots = 14, cargoWeight = 1200f, cargoVolume = 25f, cargoPenalty = -0.04f,
                    classes = MediumAndUp
                },
                new Spec
                {
                    id = "MODULE_CARGO_T4", displayName = "Грави-Трюм «Левиафан» Mk IV", shortHudTag = "CRG4",
                    description = "Крупнотоннажный грузовой комплекс с собственной антигравитационной разгрузкой.",
                    family = "CARGO", type = ModuleType.Utility, tier = 4, rarity = ModuleRarity.Epic,
                    power = 16, cost = 13500, cargoSlots = 22, cargoWeight = 3000f, cargoVolume = 55f, cargoPenalty = -0.06f,
                    classes = HeavyOnly
                },

                // ============================================================
                // 7. UTILITY — Бортовая радиосвязь (family: COMM, T-COMM-02)
                // ============================================================
                new Spec
                {
                    id = "MODULE_COMM_RANGE_T1", displayName = "Антенна связи Mk I", shortHudTag = "COM1",
                    description = "Расширяет дальность бортовой рации и вызова диспетчера до 1 км.",
                    family = "COMM", type = ModuleType.Utility, tier = 1, rarity = ModuleRarity.Common,
                    power = 2, cost = 600, commRangeMult = 2.5f
                },
                new Spec
                {
                    id = "MODULE_COMM_RANGE_T2", displayName = "Антенна связи Mk II", shortHudTag = "COM2",
                    description = "Дальняя штыревая антенна: устойчивая связь с портами и бортами на 2.4 км.",
                    family = "COMM", type = ModuleType.Utility, tier = 2, rarity = ModuleRarity.Uncommon,
                    power = 4, cost = 1800, commRangeMult = 6f
                },
                new Spec
                {
                    id = "MODULE_COMM_RANGE_T3", displayName = "Антенна связи Mk III", shortHudTag = "COM3",
                    description = "Направленный фазированный массив: держит связь со станциями на 6 км.",
                    family = "COMM", type = ModuleType.Utility, tier = 3, rarity = ModuleRarity.Rare,
                    power = 8, cost = 5000, commRangeMult = 15f
                },
                new Spec
                {
                    id = "MODULE_COMM_RANGE_T4", displayName = "Антенна связи «Горизонт»", shortHudTag = "COM4",
                    description = "Загоризонтный ретранслятор: покрывает связью весь воздушный сектор (80×80 км).",
                    family = "COMM", type = ModuleType.Utility, tier = 4, rarity = ModuleRarity.Legendary,
                    power = 16, cost = 14000, commRangeMult = 1f, commCoversScene = true
                },

                // ============================================================
                // 8. UTILITY / SPECIAL — Высотные допуски (T-ALT02, T1..T4)
                // ============================================================
                new Spec
                {
                    id = "MODULE_ALT_LOWER_900", displayName = "Барокамера Нижнего Слоя Mk I", shortHudTag = "ALT-L1",
                    description = "Укрепляет обшивку для безопасного спуска в плотные облака до 900 м.",
                    family = "ALT_LOWER", type = ModuleType.Utility, tier = 1, rarity = ModuleRarity.Common,
                    power = 6, cost = 2400,
                    altitudePermit = new AltitudePermit { overrideLowerLimit = true, lowerLimitMeters = 900f }
                },
                new Spec
                {
                    id = "MODULE_ALT_LOWER_600", displayName = "Барокамера Нижнего Слоя Mk II", shortHudTag = "ALT-L2",
                    description = "Позволяет опускаться до эшелона 600 м и снижает тряску от плотных потоков.",
                    family = "ALT_LOWER", type = ModuleType.Utility, tier = 2, rarity = ModuleRarity.Uncommon,
                    power = 10, cost = 5500, windExposure = -0.05f,
                    altitudePermit = new AltitudePermit { overrideLowerLimit = true, lowerLimitMeters = 600f }
                },
                new Spec
                {
                    id = "MODULE_ALT_LOWER_300", displayName = "Дефлектор Завесы Mk III", shortHudTag = "ALT-L3",
                    description = "Экспедиционный экран для глубоких погружений до 300 м над нижней границей.",
                    family = "ALT_LOWER", type = ModuleType.Utility, tier = 3, rarity = ModuleRarity.Rare,
                    power = 15, cost = 11000, windExposure = -0.10f,
                    altitudePermit = new AltitudePermit { overrideLowerLimit = true, lowerLimitMeters = 300f }
                },
                new Spec
                {
                    id = "MODULE_ALT_LOWER_UNLIMITED", displayName = "Снятие нижнего предела", shortHudTag = "ALT-L4",
                    description = "Полная защита от барической турбулентности: снимает нижнее ограничение высоты.",
                    family = "ALT_LOWER", type = ModuleType.Utility, tier = 4, rarity = ModuleRarity.Legendary,
                    power = 20, cost = 18000, windExposure = -0.15f,
                    altitudePermit = new AltitudePermit { bypassLower = true }
                },

                new Spec
                {
                    id = "MODULE_ALT_UPPER_5800", displayName = "Наддув Верхнего Эшелона Mk I", shortHudTag = "ALT-U1",
                    description = "Компрессор разреженного воздуха: поднимает безопасный потолок полёта до 5800 м.",
                    family = "ALT_UPPER", type = ModuleType.Utility, tier = 1, rarity = ModuleRarity.Common,
                    power = 7, cost = 2800,
                    altitudePermit = new AltitudePermit { overrideUpperLimit = true, upperLimitMeters = 5800f }
                },
                new Spec
                {
                    id = "MODULE_ALT_UPPER_7500", displayName = "Наддув Верхнего Эшелона Mk II", shortHudTag = "ALT-U2",
                    description = "Двухступенчатый наддув реактора для полётов над высокими пиками до 7500 м.",
                    family = "ALT_UPPER", type = ModuleType.Utility, tier = 2, rarity = ModuleRarity.Rare,
                    power = 13, cost = 7500, lift = 1.08f,
                    altitudePermit = new AltitudePermit { overrideUpperLimit = true, upperLimitMeters = 7500f }
                },
                new Spec
                {
                    id = "MODULE_ALT_UPPER_9900", displayName = "Верхний предел 9900 м", shortHudTag = "ALT-U3",
                    description = "Стратосферный контур жизнеобеспечения двигателя: поднимает потолок до 9900 м.",
                    family = "ALT_UPPER", type = ModuleType.Utility, tier = 3, rarity = ModuleRarity.Epic,
                    power = 22, cost = 25000, lift = 1.12f,
                    altitudePermit = new AltitudePermit { overrideUpperLimit = true, upperLimitMeters = 9900f }
                },
                new Spec
                {
                    id = "MODULE_ALT_UPPER_UNLIMITED", displayName = "Снятие верхнего предела", shortHudTag = "ALT-U4",
                    description = "Замкнутый цикл «Зенита»: полностью отключает высотную деградацию в верхних слоях.",
                    family = "ALT_UPPER", type = ModuleType.Utility, tier = 4, rarity = ModuleRarity.Legendary,
                    power = 28, cost = 40000, lift = 1.18f,
                    altitudePermit = new AltitudePermit { bypassUpper = true }
                },

                // ============================================================
                // 9. SPECIAL — Мезиевые сопла и гибридные спец-ядра
                // ============================================================
                new Spec
                {
                    id = "MODULE_MEZIY_PITCH", displayName = "Мезиевая Тяга (Тангаж)", shortHudTag = "MZ-P",
                    description = "Пассив +10% к тангажу и активный мезиевый импульс носа по клавишам C/V.",
                    family = "MEZIY_PITCH", type = ModuleType.Special, tier = 2, rarity = ModuleRarity.Rare,
                    power = 12, cost = 1800, enablesPitch = true,
                    isMeziy = true, meziyAxis = MeziyAxis.Pitch, meziyPassive = 1.10f, meziyForce = 500f, meziyTurnRate = 14f, meziyFuel = 4f
                },
                new Spec
                {
                    id = "MODULE_MEZIY_ROLL", displayName = "Мезиевая Тяга (Крен)", shortHudTag = "MZ-R",
                    description = "Пассив +10% к крену и активный импульсный разворот по крену (Z/X).",
                    family = "MEZIY_ROLL", type = ModuleType.Special, tier = 2, rarity = ModuleRarity.Rare,
                    power = 12, cost = 1800, enablesRoll = true,
                    isMeziy = true, meziyAxis = MeziyAxis.Roll, meziyPassive = 1.10f, meziyForce = 800f, meziyTurnRate = 16f, meziyFuel = 4f
                },
                new Spec
                {
                    id = "MODULE_MEZIY_YAW", displayName = "Мезиевая Тяга (Рыскание)", shortHudTag = "MZ-Y",
                    description = "Пассив +10% к курсу и мощный боковой мезиевый доворот по Shift+A/D.",
                    family = "MEZIY_YAW", type = ModuleType.Special, tier = 2, rarity = ModuleRarity.Rare,
                    power = 12, cost = 2200,
                    isMeziy = true, meziyAxis = MeziyAxis.Yaw, meziyPassive = 1.10f, meziyForce = 1000f, meziyTurnRate = 15f, meziyFuel = 4.5f
                },
                new Spec
                {
                    id = "MODULE_MEZIY_THRUST", displayName = "Мезиевая Тяга (Ускорение)", shortHudTag = "MZ-T",
                    description = "Пассив +12% к тяге и продольный мезиевый рывок/экстренное торможение (Shift+W/S).",
                    family = "MEZIY_THRUST", type = ModuleType.Special, tier = 3, rarity = ModuleRarity.Epic,
                    power = 15, cost = 3500,
                    isMeziy = true, meziyAxis = MeziyAxis.Thrust, meziyPassive = 1.12f, meziyForce = 1200f, meziyTurnRate = 12f, meziyFuel = 4f
                },
                new Spec
                {
                    id = "MODULE_MEZIY_YAW_T4", displayName = "Мезиевый Вектор «Гиперион»", shortHudTag = "MZ-Y4",
                    description = "Легендарное курсовое мезиевое сопло: +22% пассивного курса и 26 °/с активного разворота.",
                    family = "MEZIY_YAW", type = ModuleType.Special, tier = 4, rarity = ModuleRarity.Legendary,
                    power = 16, cost = 9500,
                    isMeziy = true, meziyAxis = MeziyAxis.Yaw, meziyPassive = 1.22f, meziyForce = 1600f, meziyTurnRate = 26f, meziyFuel = 3.5f
                },
                new Spec
                {
                    id = "MODULE_MEZIY_THRUST_T4", displayName = "Мезиевый Импульс «Сверхновая»", shortHudTag = "MZ-T4",
                    description = "Флагманский мезиевый ускоритель: +22% пассивной тяги, +5 м/с скорости и рывок 2200 Н.",
                    family = "MEZIY_THRUST", type = ModuleType.Special, tier = 4, rarity = ModuleRarity.Legendary,
                    power = 18, cost = 11000, maxSpeed = 5f,
                    isMeziy = true, meziyAxis = MeziyAxis.Thrust, meziyPassive = 1.22f, meziyForce = 2200f, meziyTurnRate = 12f, meziyFuel = 3.5f
                },
                new Spec
                {
                    id = "MODULE_SPEC_TRIM_T1", displayName = "Аэро-Триммер Корпуса Mk I", shortHudTag = "TRIM1",
                    description = "Компактный балансировщик для спец-слота: равномерно улучшает тягу, курс и лифт.",
                    family = "SPEC_CORE", type = ModuleType.Special, tier = 1, rarity = ModuleRarity.Uncommon,
                    power = 5, cost = 1100, thrust = 1.08f, yaw = 1.08f, lift = 1.08f, windExposure = -0.05f
                },
                new Spec
                {
                    id = "MODULE_SPEC_COURIER_T3", displayName = "Курьерское Ядро «Стриж»", shortHudTag = "COUR3",
                    description = "Высокооборотное ядро для лёгких и средних судов: резкий прирост скорости и манёвренности.",
                    family = "SPEC_CORE", type = ModuleType.Special, tier = 3, rarity = ModuleRarity.Epic,
                    power = 13, cost = 6500, thrust = 1.20f, yaw = 1.20f, maxSpeed = 9f,
                    classes = LightAndMedium
                },
                new Spec
                {
                    id = "MODULE_SPEC_BASTION_T4", displayName = "Крейсерское Ядро «Бастион»", shortHudTag = "BAST4",
                    description = "Тяжёлое матричное ядро для крейсеров и платформ: усиливает лифт, курс, ветрозащиту и тоннаж.",
                    family = "SPEC_CORE", type = ModuleType.Special, tier = 4, rarity = ModuleRarity.Legendary,
                    power = 20, cost = 16000, yaw = 1.35f, lift = 1.35f, windExposure = -0.25f, cargoWeight = 1000f, cargoPenalty = -0.04f,
                    classes = HeavyOnly
                },

                // ============================================================
                // 10. ENGINE — Визуально-ходовые двигательные гондолы (Supplies)
                // ============================================================
                new Spec
                {
                    id = "MODULE_Left_engine", displayName = "Гондольный Двигатель Mk I", shortHudTag = "ENG1",
                    description = "Штатная винтовая гондола снабжения. Даёт базовую прибавку к тяге и крейсерской скорости.",
                    family = "", type = ModuleType.Engine, tier = 1, rarity = ModuleRarity.Common,
                    power = 0, cost = 800, thrust = 1.08f, maxSpeed = 2f, windExposure = 0f,
                    visualPrefabPath = $"{SuppliesFolder}/ProjectC_ship_engine_medium_1_1_Engine.prefab"
                },
                new Spec
                {
                    id = "MODULE_ENGINE_T2", displayName = "Сдвоенная Турбина Mk II", shortHudTag = "ENG2",
                    description = "Модернизированная двухроторная гондола с повышенной тягой и подъёмной силой.",
                    family = "", type = ModuleType.Engine, tier = 2, rarity = ModuleRarity.Uncommon,
                    power = 4, cost = 2400, thrust = 1.16f, lift = 1.10f, maxSpeed = 4f,
                    visualPrefabPath = $"{SuppliesFolder}/ProjectC_ship_engine_medium_v2_1_Engine.prefab"
                },
                new Spec
                {
                    id = "MODULE_ENGINE_T3", displayName = "Крейсерский Реактор Mk III", shortHudTag = "ENG3",
                    description = "Тяжёлая бронированная двигательная установка для дальних грузовых и штормовых рейсов.",
                    family = "", type = ModuleType.Engine, tier = 3, rarity = ModuleRarity.Rare,
                    power = 8, cost = 6000, thrust = 1.26f, lift = 1.18f, maxSpeed = 7f, cargoPenalty = -0.02f,
                    visualPrefabPath = $"{SuppliesFolder}/ProjectC_ship_engine_heavy_1_1_Engine.prefab"
                },
                new Spec
                {
                    id = "MODULE_ENGINE_T4", displayName = "Флагманский Двигатель «Титан»", shortHudTag = "ENG4",
                    description = "Реликтовая силовая гондола сверхтяжёлого класса с колоссальной тягой.",
                    family = "", type = ModuleType.Engine, tier = 4, rarity = ModuleRarity.Legendary,
                    power = 12, cost = 15000, thrust = 1.40f, lift = 1.25f, maxSpeed = 11f, cargoPenalty = -0.03f,
                    visualPrefabPath = $"{SuppliesFolder}/ProjectC_ship_engine_heavyII_1_1_Engine.prefab"
                },
            };
        }
    }
}
#endif
