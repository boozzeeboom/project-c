// T-COMM-02: генератор модулей-антенн бортовой радиосвязи (4 тира).
// Ассеты создаются и правятся через Unity AssetDatabase — вручную .asset не пишем.
// Меню: ProjectC/Ship/Radio/Generate Comm Range Modules

using System.Collections.Generic;
using ProjectC.Ship;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools
{
    public static class CommRangeModuleBuilder
    {
        private const string DatabasePath = "Assets/_Project/Data/Modules/ModuleShopDatabase.asset";
        private const string ModulesFolder = "Assets/_Project/Data/Modules";

        private struct Spec
        {
            public string id;
            public string displayName;
            public int tier;
            public float multiplier;
            public bool coversScene;
            public int power;
            public int cost;
        }

        private static readonly Spec[] Specs =
        {
            new Spec { id = "MODULE_COMM_RANGE_T1", displayName = "Антенна связи Mk I",   tier = 1, multiplier = 2.5f, power = 2,  cost = 600   },
            new Spec { id = "MODULE_COMM_RANGE_T2", displayName = "Антенна связи Mk II",  tier = 2, multiplier = 6f,   power = 4,  cost = 1800  },
            new Spec { id = "MODULE_COMM_RANGE_T3", displayName = "Антенна связи Mk III", tier = 3, multiplier = 15f,  power = 8,  cost = 5000  },
            new Spec { id = "MODULE_COMM_RANGE_T4", displayName = "Антенна связи «Горизонт»", tier = 4, multiplier = 1f, coversScene = true, power = 16, cost = 14000 },
        };

        [MenuItem("ProjectC/Ship/Radio/Generate Comm Range Modules")]
        public static void Generate()
        {
            var database = AssetDatabase.LoadAssetAtPath<ModuleShopDatabase>(DatabasePath);
            if (database == null)
            {
                Debug.LogError($"[CommRangeModuleBuilder] ModuleShopDatabase not found at {DatabasePath}");
                return;
            }

            var created = 0;
            for (int i = 0; i < Specs.Length; i++)
            {
                var spec = Specs[i];
                string path = $"{ModulesFolder}/{spec.id}.asset";
                var module = AssetDatabase.LoadAssetAtPath<ShipModule>(path);
                if (module == null)
                {
                    module = ScriptableObject.CreateInstance<ShipModule>();
                    AssetDatabase.CreateAsset(module, path);
                    created++;
                }

                module.moduleId = spec.id;
                module.displayName = spec.displayName;
                module.type = ModuleType.Utility;
                module.tier = spec.tier;
                module.commRangeMultiplier = spec.multiplier;
                module.commRangeCoversScene = spec.coversScene;
                module.powerConsumption = spec.power;
                module.costCredits = spec.cost;
                module.compatibleClasses = new List<ProjectC.Player.ShipFlightClass>();
                module.requiredModules = new List<string>();
                module.incompatibleModules = BuildIncompatibleList(spec.id);
                EditorUtility.SetDirty(module);

                if (!database.entries.Contains(module))
                    database.entries.Add(module);
            }

            EditorUtility.SetDirty(database);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[CommRangeModuleBuilder] Comm range modules ready: {Specs.Length} (new: {created})");
        }

        private static List<string> BuildIncompatibleList(string ownId)
        {
            var ids = new List<string>(Specs.Length - 1);
            for (int i = 0; i < Specs.Length; i++)
            {
                if (!string.Equals(Specs[i].id, ownId, System.StringComparison.Ordinal))
                    ids.Add(Specs[i].id);
            }
            return ids;
        }
    }
}
