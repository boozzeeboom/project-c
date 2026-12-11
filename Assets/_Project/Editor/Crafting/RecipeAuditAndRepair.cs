// T-RECIPE-AUDIT: ревизия рецептов — каждый ингредиент и результат должен
// существовать в ItemRegistry (единый стабильный int id для сервера и клиента).
// Меню: ProjectC/Crafting/Recipes/*

#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using ProjectC.Crafting;
using ProjectC.Items;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Crafting
{
    public static class RecipeAuditAndRepair
    {
        private const string RegistryPath = "Assets/_Project/Resources/Items/Data/ItemRegistry.asset";
        private const string RecipeRoot = "Assets/_Project/Resources/Crafting/Recipes";

        // T-RECIPE-AUDIT: компаньоны собираются из листовой стали, которую можно получить
        // без кузнечной цепочки (слиток стали требует железного слитка и оцинковки).
        private const string SteelIngotPath = "Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Steel_Ingot.asset";
        private const string GalvanizedSheetPath = "Assets/_Project/Resources/Items/Item_Resources_Galvanized_Sheet_Steel.asset";

        [MenuItem("ProjectC/Crafting/Recipes/1. Audit (report only)", false, 700)]
        public static void Audit()
        {
            var registry = LoadRegistry();
            if (registry == null) return;

            var report = new StringBuilder();
            var recipes = LoadRecipes();
            int bad = 0;
            for (int i = 0; i < recipes.Count; i++)
            {
                var recipe = recipes[i];
                var missing = FindMissing(recipe, registry);
                if (missing.Count == 0) continue;
                bad++;
                report.AppendLine($"{recipe.Category}/{recipe.name} ({recipe.RecipeId}): {string.Join(", ", missing)}");
            }

            Debug.Log($"[RecipeAudit] recipes={recipes.Count}, withMissingItems={bad}\n{report}");
        }

        [MenuItem("ProjectC/Crafting/Recipes/2. Repair All (register items + companion steel)", false, 701)]
        public static void RepairAll()
        {
            var registry = LoadRegistry();
            if (registry == null) return;

            int registered = RegisterMissingItems(registry);
            int swapped = ReplaceCompanionSteel();

            EditorUtility.SetDirty(registry);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[RecipeAudit] repair done: registeredItems={registered}, companionSteelSwapped={swapped}");
        }

        [MenuItem("ProjectC/Crafting/Recipes/3. Companion recipes: steel ingot -> galvanized sheet", false, 702)]
        public static void ReplaceCompanionSteelMenu()
        {
            int swapped = ReplaceCompanionSteel();
            AssetDatabase.SaveAssets();
            Debug.Log($"[RecipeAudit] companion steel swap: {swapped}");
        }

        // ============================================================
        // Repair
        // ============================================================

        private static int RegisterMissingItems(ItemRegistry registry)
        {
            var recipes = LoadRecipes();
            var missing = new List<ItemData>();
            for (int i = 0; i < recipes.Count; i++)
                CollectMissing(recipes[i], registry, missing);

            int nextId = GetMaxId(registry) + 1;
            int registered = 0;
            for (int i = 0; i < missing.Count; i++)
            {
                var item = missing[i];
                if (item == null) continue;

                // Дубликат по имени (например, два «Железных слитка» в разных папках):
                // не заводим второй id, а переиспользуем уже зарегистрированный предмет.
                var canonical = FindRegisteredByName(registry, item);
                if (canonical == null)
                {
                    registry.AddEntry(nextId, item);
                    Debug.Log($"[RecipeAudit] registered id={nextId} '{item.itemName}' ({AssetDatabase.GetAssetPath(item)})");
                    nextId++;
                    registered++;
                    continue;
                }

                if (!ReferenceEquals(canonical, item))
                    Debug.Log($"[RecipeAudit] duplicate '{item.itemName}': using registered {canonical.name}");
            }

            return registered;
        }

        private static int ReplaceCompanionSteel()
        {
            var steel = AssetDatabase.LoadAssetAtPath<ItemData>(SteelIngotPath);
            var sheet = AssetDatabase.LoadAssetAtPath<ItemData>(GalvanizedSheetPath);
            if (steel == null || sheet == null)
            {
                Debug.LogError($"[RecipeAudit] steel={steel != null}, sheet={sheet != null} — swap skipped.");
                return 0;
            }

            int swapped = 0;
            var recipes = LoadRecipes();
            for (int i = 0; i < recipes.Count; i++)
            {
                var recipe = recipes[i];
                if (recipe.Category != RecipeCategory.Companion) continue;
                if (ReplaceInArray(recipe, "_ingredients", steel, sheet))
                {
                    swapped++;
                    EditorUtility.SetDirty(recipe);
                }
            }
            return swapped;
        }

        private static bool ReplaceInArray(RecipeData recipe, string arrayProperty, ItemData from, ItemData to)
        {
            var so = new SerializedObject(recipe);
            var arr = so.FindProperty(arrayProperty);
            if (arr == null || !arr.isArray) return false;

            bool changed = false;
            for (int i = 0; i < arr.arraySize; i++)
            {
                var itemProp = arr.GetArrayElementAtIndex(i).FindPropertyRelative("item");
                if (itemProp == null || itemProp.objectReferenceValue != from) continue;
                itemProp.objectReferenceValue = to;
                changed = true;
            }
            if (changed) so.ApplyModifiedPropertiesWithoutUndo();
            return changed;
        }

        // ============================================================
        // Helpers
        // ============================================================

        private static List<RecipeData> LoadRecipes()
        {
            var list = new List<RecipeData>();
            var loaded = Resources.LoadAll<RecipeData>("Crafting/Recipes");
            for (int i = 0; i < loaded.Length; i++)
                if (loaded[i] != null) list.Add(loaded[i]);
            return list;
        }

        private static ItemRegistry LoadRegistry()
        {
            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(RegistryPath);
            if (registry == null)
                Debug.LogError($"[RecipeAudit] ItemRegistry not found at {RegistryPath}");
            return registry;
        }

        private static void CollectMissing(RecipeData recipe, ItemRegistry registry, List<ItemData> into)
        {
            if (recipe.Ingredients != null)
                for (int i = 0; i < recipe.Ingredients.Length; i++)
                    AddMissing(recipe.Ingredients[i].item, registry, into);
            if (recipe.Outputs != null)
                for (int i = 0; i < recipe.Outputs.Length; i++)
                    AddMissing(recipe.Outputs[i].item, registry, into);
            // T-GT01R1: unlock-предмет (чертёж станции) тоже должен быть в реестре
            AddMissing(recipe.KnowledgeUnlockItem, registry, into);
        }

        private static void AddMissing(ItemData item, ItemRegistry registry, List<ItemData> into)
        {
            if (item == null) return;
            int id;
            if (registry.TryGetId(item, out id)) return;
            if (FindRegisteredByName(registry, item) != null) return;
            if (into.Contains(item)) return;
            into.Add(item);
        }

        private static List<string> FindMissing(RecipeData recipe, ItemRegistry registry)
        {
            var missing = new List<string>();
            if (recipe.Ingredients != null)
                for (int i = 0; i < recipe.Ingredients.Length; i++)
                    CheckMissing(recipe.Ingredients[i].item, "in", registry, missing);
            if (recipe.Outputs != null)
                for (int i = 0; i < recipe.Outputs.Length; i++)
                    CheckMissing(recipe.Outputs[i].item, "out", registry, missing);
            if (recipe.KnowledgeUnlockItem != null)
                CheckMissing(recipe.KnowledgeUnlockItem, "unlock", registry, missing);
            return missing;
        }

        private static void CheckMissing(ItemData item, string side, ItemRegistry registry, List<string> missing)
        {
            if (item == null)
            {
                missing.Add($"{side}:NULL");
                return;
            }
            int id;
            if (registry.TryGetId(item, out id)) return;
            if (FindRegisteredByName(registry, item) != null) return;
            missing.Add($"{side}:{item.itemName} ({item.name})");
        }

        private static ItemData FindRegisteredByName(ItemRegistry registry, ItemData probe)
        {
            if (probe == null || string.IsNullOrEmpty(probe.itemName)) return null;
            var entries = registry.GetEntries();
            for (int i = 0; i < entries.Count; i++)
            {
                var item = entries[i].item;
                if (item != null && item.itemName == probe.itemName) return item;
            }
            return null;
        }

        private static int GetMaxId(ItemRegistry registry)
        {
            int max = 0;
            var entries = registry.GetEntries();
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].id > max) max = entries[i].id;
            return max;
        }
    }
}
#endif
