// T-GT01: генератор пилотного GT-контента из docs/dev/gtnh/gt01_spec.json.
// Идемпотентно: существующие ассеты обновляются по спецификации, reuse-ассеты не трогаются.
// Меню: ProjectC/Crafting/GT01/Build All Pilot Content (предметы -> рецепты -> станции -> реестр).
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ProjectC.Crafting;
using ProjectC.Items;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Crafting
{
    public static class GT01PilotContentBuilder
    {
        // T-GT01 batch6b: + ANY-family альтернативы (guard по материалу выхода)
        private const string SpecRelPath = "docs/dev/gtnh/gt07_spec.json";
        private const string RecipesDir = "Assets/_Project/Resources/Crafting/Recipes";
        private const string StationsDir = "Assets/_Project/Resources/Crafting/Stations";
        private const string PickableDir = "Assets/_Project/Prefabs/Items/PickableModels";

        // ---------- JSON-модель спецификации (подмножество полей gt01_spec.json) ----------
        [Serializable] private class SpecRoot { public SpecItem[] items; public SpecRecipe[] recipes; public SpecStation[] stations; }
        [Serializable] private class SpecItem
        {
            public string key; public string file; public string itemName; public string enGloss;
            public string itemType; public int itemTypeId; public int maxStack; public float weightKg;
            public int basePrice; public string visual; public string reuse_existing;
            public string prefix; public string material; public string component_ref; public bool questionable;
        }
        [Serializable] private class SpecEntry { public string item; public int qty; public int chance; public string[] alternatives; }
        [Serializable] private class SpecTool { public string tool; public int count; }
        [Serializable] private class SpecRecipe
        {
            public string recipeId; public string station; public SpecEntry[] inputs; public SpecEntry[] outputs;
            public SpecTool[] tools; public float eu_t; public float duration_ticks; public float eu_total;
            public string fluid_class; public int @int; public float craftSeconds; public float customIntXp;
            public string category; public bool byproduct_unresolved; public string notes;
        }
        [Serializable] private class SpecStation
        {
            public string code; public string displayName; public string stationType;
            public float craftSpeedMultiplier; public string[] recipeIds;
        }

        private static readonly Dictionary<string, string> StationAssetNames = new Dictionary<string, string>
        {
            { "CR", "Station_Crusher" }, { "SM", "Station_Smelter" }, { "PR", "Station_FormingPress" },
            { "LT", "Station_Lathe" }, { "WM", "Station_Wiremill" }, { "AS", "Station_Assembler" },
            { "CRX", "Station_ChemicalReactor" },
        };

        private static readonly Dictionary<string, string> StationDescriptions = new Dictionary<string, string>
        {
            { "CR", "Дробильная мельница: руда дробится в crushed, затем в пыль (Crusher/Hammer/Mortar)." },
            { "SM", "Тигельная плавильня: пыль переплавляется в слитки, здесь же сплавы (CrucibleSmelting/Smelter)." },
            { "PR", "Прокатно-прессовый стан: прокатка пластин, гнутьё plateCurved, пресс платы (RollingMill/Press/Anvil)." },
            { "LT", "Токарно-экструзионный станок: шестерни, болты, винты, пружины (Extruder/Lathe)." },
            { "WM", "Проволочный стан: проволока и кабель из стержней и слитков (Wiremill/ClusterMill)." },
            { "AS", "Сборочный автомат: мотор, поршень, конвейер, ротор и схемы (MIT-сборка/Welder/Bath с припоем)." },
            { "CRX", "Химический реактор: жидкости-бутыли 1000 мл, кислоты, электролиз, дистилляция (Mixer/Bath/Distillery/Autoclave). Тара не используется." },
        };

        // T-GT01R1: ключи blueprint-предметов станций (совпадают с unlockId gt_<код>)
        private static readonly System.Collections.Generic.HashSet<string> BlueprintKeys = new System.Collections.Generic.HashSet<string>
        { "gt_cr", "gt_sm", "gt_pr", "gt_wm", "gt_lt", "gt_as", "gt_crx" };

        private static readonly Dictionary<string, string> StationTitles = new Dictionary<string, string>
        {
            { "CR", "Дробильная мельница" }, { "SM", "Тигельная плавильня" },
            { "PR", "Прокатно-прессовый стан" }, { "LT", "Токарно-экструзионный станок" },
            { "WM", "Проволочный стан" }, { "AS", "Сборочный автомат" },
            { "CRX", "Химический реактор" },
        };

        [MenuItem("ProjectC/Crafting/GT01/Build All Pilot Content", false, 710)]
        public static void BuildAll()
        {
            var spec = LoadSpec();
            if (spec == null) return;
            var items = BuildItems(spec);
            if (items == null) return;
            var recipes = BuildRecipes(spec, items);
            BuildStations(spec, recipes);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            // Реестр предметов: существующий инструмент (регистрирует отсутствующие + идемпотентный swap стали компаньонов)
            RecipeAuditAndRepair.RepairAll();
            Debug.Log($"[GT01] BuildAll done: items={items.Count}, recipes={recipes.Count}");
        }

        private static SpecRoot LoadSpec()
        {
            string path = Path.Combine(Application.dataPath, "..", SpecRelPath);
            if (!File.Exists(path))
            {
                Debug.LogError($"[GT01] Spec не найден: {path}");
                return null;
            }
            var spec = JsonUtility.FromJson<SpecRoot>(File.ReadAllText(path));
            if (spec == null || spec.items == null || spec.recipes == null || spec.stations == null)
            {
                Debug.LogError("[GT01] Spec не распарсился или неполон.");
                return null;
            }
            return spec;
        }

        private static Sprite PlaceholderIcon()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<CraftingStationConfig>(
                "Assets/_Project/Resources/Crafting/Stations/Station_CraftingTable.asset");
            return cfg != null ? cfg.Icon : null;
        }

        private static void EnsureFolder(string assetDir)
        {
            if (AssetDatabase.IsValidFolder(assetDir)) return;
            string parent = Path.GetDirectoryName(assetDir)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent) && parent != "Assets" && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            string leaf = Path.GetFileName(assetDir);
            if (!string.IsNullOrEmpty(leaf)) AssetDatabase.CreateFolder(parent, leaf);
        }

        // ============================================================
        // Items
        // ============================================================
        private static Dictionary<string, ItemData> BuildItems(SpecRoot spec)
        {
            var result = new Dictionary<string, ItemData>();
            var icon = PlaceholderIcon();
            var missingVisuals = new List<string>();
            int created = 0, updated = 0, reused = 0;

            foreach (var si in spec.items)
            {
                if (!string.IsNullOrEmpty(si.reuse_existing))
                {
                    var existing = AssetDatabase.LoadAssetAtPath<ItemData>(si.reuse_existing);
                    if (existing == null)
                    {
                        Debug.LogError($"[GT01] reuse-ассет не найден: {si.reuse_existing} ({si.key})");
                        return null;
                    }
                    result[si.key] = existing;
                    reused++;
                    continue;
                }

                bool isNew = !File.Exists(Path.Combine(Application.dataPath, "..", si.file));
                var item = AssetDatabase.LoadAssetAtPath<ItemData>(si.file);
                if (item == null)
                {
                    item = ScriptableObject.CreateInstance<ItemData>();
                    EnsureFolder(Path.GetDirectoryName(si.file)?.Replace('\\', '/'));
                    AssetDatabase.CreateAsset(item, si.file);
                    created++;
                }
                else updated++;

                item.itemName = si.itemName;
                // T-GT01R1 линтер имён (диагностика, имя не правим): битая скобка тира / двойной пробел / имя==stem файла
                if (!string.IsNullOrEmpty(si.itemName) && (si.itemName.Contains("[tier") || si.itemName.Contains("  ")))
                    Debug.LogWarning($"[GT01] Подозрительное itemName у {si.key}: '{si.itemName}'");
                if (si.itemName == System.IO.Path.GetFileNameWithoutExtension(si.file))
                    Debug.LogWarning($"[GT01] itemName равен stem файла у {si.key}: '{si.itemName}'");
                item.itemType = (ItemType)si.itemTypeId;
                item.description = BuildItemDescription(si);
                item.icon = icon;
                // T-GT01R1: чертежи станций — категориальная иконка Tech вместо заглушки стола
                if (BlueprintKeys.Contains(si.key))
                {
                    var catIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/UI/Icons/Categories/Icon_Cat_Tech.png");
                    if (catIcon != null) item.icon = catIcon;
                }
                item.maxStack = Mathf.Max(1, si.maxStack);
                item.weightKg = Mathf.Max(0.01f, si.weightKg);
                item.basePrice = Mathf.Max(0, si.basePrice);
                item.visualPrefab = ResolveVisual(si, missingVisuals);
                // T-GT01R1: форменная иконка из Generated (рендер префаба) переживает перегенерации
                if (item.visualPrefab != null)
                {
                    var formSpr = AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/_Project/UI/Icons/Generated/{item.visualPrefab.name}.png");
                    if (formSpr != null) item.icon = formSpr;
                }
                EditorUtility.SetDirty(item);
                result[si.key] = item;
            }

            Debug.Log($"[GT01] Items: created={created}, updated={updated}, reused={reused}, total={result.Count}");
            if (missingVisuals.Count > 0)
                Debug.LogWarning($"[GT01] Нет visualPrefab (нужны новые модели PF_Item_*): {string.Join(", ", missingVisuals)}");
            return result;
        }

        private static string BuildItemDescription(SpecItem si)
        {
            // T-GT01R1: короткое человеческое описание без английского глоссария и пилотного жаргона
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(si.component_ref)) sb.Append($"Компонент: {si.component_ref}.");
            else if (!string.IsNullOrEmpty(si.material)) sb.Append($"Материал: {si.material}.");
            if (si.questionable) sb.Append(" Редкий вариант материала — встречается не везде.");
            if (sb.Length == 0) sb.Append("Предмет для крафта и строительства.");
            return sb.ToString()
                .Replace("wireGt02", "wire2")
                .Replace("gt_comp_", "comp_");
        }

        private static GameObject ResolveVisual(SpecItem si, List<string> missingVisuals)
        {
            string v = si.visual ?? "";
            // T-GT01 review: NEW:PF_Item_* — префабы уже построены, префикс просто снимаем (раньше возвращался null и BuildAll затирал визуалы)
            if (v.StartsWith("NEW:")) v = v.Substring(4);
            if (!v.StartsWith("PF_Item_")) return null;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PickableDir}/{v}.prefab");
            if (prefab == null) missingVisuals.Add($"{si.key} -> {v}");
            return prefab;
        }

        // ============================================================
        // Recipes
        // ============================================================
        private static Dictionary<string, RecipeData> BuildRecipes(SpecRoot spec, Dictionary<string, ItemData> items)
        {
            var result = new Dictionary<string, RecipeData>();
            int created = 0, updated = 0;

            foreach (var sr in spec.recipes)
            {
                var ingredients = ToEntries(sr.inputs, items, sr.recipeId, "вход");
                var outputs = ToEntriesOut(sr.outputs, items, sr.recipeId, "выход");
                if (ingredients == null || outputs == null) continue;

                string idNoPrefix = sr.recipeId.StartsWith("recipe_") ? sr.recipeId.Substring("recipe_".Length) : sr.recipeId;
                string fileName = "Recipe_" + PascalFromId(idNoPrefix) + ".asset";
                string path = $"{RecipesDir}/{fileName}";
                var recipe = AssetDatabase.LoadAssetAtPath<RecipeData>(path);
                if (recipe == null)
                {
                    recipe = ScriptableObject.CreateInstance<RecipeData>();
                    AssetDatabase.CreateAsset(recipe, path);
                    created++;
                }
                else updated++;

                string display = outputs.Length > 0 && outputs[0].item != null ? outputs[0].item.itemName : sr.recipeId;
                var category = Enum.TryParse<RecipeCategory>(sr.category, true, out var cat) ? cat : RecipeCategory.Material;
                // T-GT01R1: чертёж станции — unlock-предмет всех рецептов станции; unlockId = имя ассета чертежа
                string stationCode = sr.station != null ? sr.station.ToLowerInvariant() : "";
                ItemData blueprintItem = items.TryGetValue("gt_" + stationCode, out var bp) ? bp : null;
                string unlockId = blueprintItem != null ? blueprintItem.name : "gt_" + stationCode;
                string unlockDesc = blueprintItem != null
                    ? (stationCode == "cr"
                        ? "Чертёж: выдаётся Мастером Игнатием за испытание ремесленника или продаётся на рынке Примума."
                        : "Чертёж: продаётся на рынке Примума (вкладка «Обмен» — распаковать в инвентарь).")
                    : "Чертёж: выдаётся по мере прогресса.";
                recipe.ConfigureForEditor(
                    sr.recipeId,
                    display,
                    BuildRecipeDescription(sr, ingredients, outputs),
                    outputs.Length > 0 && outputs[0].item != null ? outputs[0].item.icon : PlaceholderIcon(),
                    category,
                    ingredients,
                    outputs,
                    Mathf.Max(1f, sr.craftSeconds),
                    // T-GT01R1: GT-рецепты закрыты чертежом станции (предмет в инвентаре открывает всю станцию)
                    RecipeKnowledgeUnlockType.Blueprint,
                    unlockId,
                    unlockDesc,
                    Mathf.Clamp(sr.@int, 0, 10),
                    blueprintItem,
                    Mathf.Max(0f, sr.customIntXp));
                EditorUtility.SetDirty(recipe);
                result[sr.recipeId] = recipe;
            }

            Debug.Log($"[GT01] Recipes: created={created}, updated={updated}, total={result.Count}");
            return result;
        }

        private static RecipeIngredient[] ToEntries(SpecEntry[] entries, Dictionary<string, ItemData> items, string recipeId, string role)
        {
            if (entries == null) entries = Array.Empty<SpecEntry>();
            var list = new List<RecipeIngredient>();
            foreach (var e in entries)
            {
                if (!items.TryGetValue(e.item, out var item) || item == null)
                {
                    Debug.LogError($"[GT01] Рецепт {recipeId}: неизвестный предмет '{e.item}' ({role}) — рецепт пропущен.");
                    return null;
                }
                var entry = new RecipeIngredient { item = item, quantity = Mathf.Max(1, e.qty) };
                // T-GT01 §9: ИЛИ-альтернативы слота из спецификации
                if (e.alternatives != null && e.alternatives.Length > 0)
                {
                    var alts = new List<ItemData>();
                    foreach (var altKey in e.alternatives)
                    {
                        if (items.TryGetValue(altKey, out var altItem) && altItem != null && altItem != item && !alts.Contains(altItem))
                            alts.Add(altItem);
                        else
                            Debug.LogWarning($"[GT01] Рецепт {recipeId}: альтернатива '{altKey}' не разрешилась (слот {item.itemName})");
                    }
                    if (alts.Count > 0) entry.alternatives = alts.ToArray();
                }
                // T-GT01 фикс лога 2026-12-12: одинаковые входы спеки (стержень 1+1, бутыль криолита 1+1)
                // сливаются в один слот с суммарным количеством — иначе RecipeData.OnValidate шумит
                // дублями, а игрок видит две одинаковые строки. Сливаем только при равных альтернативах.
                int existingIdx = -1;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].item == item && AlternativesEqual(list[i].alternatives, entry.alternatives))
                    { existingIdx = i; break; }
                }
                if (existingIdx >= 0)
                {
                    var merged = list[existingIdx];
                    merged.quantity += entry.quantity;
                    list[existingIdx] = merged;
                }
                else list.Add(entry);
            }
            return list.ToArray();
        }

        private static bool AlternativesEqual(ItemData[] a, ItemData[] b)
        {
            bool aEmpty = a == null || a.Length == 0;
            bool bEmpty = b == null || b.Length == 0;
            if (aEmpty || bEmpty) return aEmpty && bEmpty;
            if (a.Length != b.Length) return false;
            foreach (var x in a)
                if (System.Array.IndexOf(b, x) < 0) return false;
            return true;
        }

        // RecipeOutput структурно совпадает по полям; chance в RecipeData нет (все шансы пилота = 10000, кроме помеченных)
        private static RecipeOutput[] ToEntriesOut(SpecEntry[] entries, Dictionary<string, ItemData> items, string recipeId, string role)
        {
            if (entries == null) entries = Array.Empty<SpecEntry>();
            var list = new List<RecipeOutput>();
            foreach (var e in entries)
            {
                if (!items.TryGetValue(e.item, out var item) || item == null)
                {
                    Debug.LogError($"[GT01] Рецепт {recipeId}: неизвестный предмет '{e.item}' ({role}) — рецепт пропущен.");
                    return null;
                }
                list.Add(new RecipeOutput { item = item, quantity = Mathf.Max(1, e.qty) });
            }
            return list.ToArray();
        }

        private static string BuildRecipeDescription(SpecRecipe sr, RecipeIngredient[] inputs, RecipeOutput[] outputs)
        {
            // T-GT01R1: человекочитаемое описание для игрока (без заметок спеки и технического жаргона)
            var sb = new StringBuilder();
            string stationName = StationTitles.TryGetValue(sr.station, out var title) ? title : sr.station;
            sb.Append($"Делается на станции: {stationName}.");
            sb.Append($" Нужно: {JoinEntries(inputs)}. Получите: {JoinEntriesOut(outputs)}.");
            if (sr.@int > 0)
                sb.Append($" Требуется Интеллект T{sr.@int}+.");
            if (sr.tools != null && sr.tools.Length > 0)
                sb.Append($" Нужен инструмент: {string.Join(", ", System.Array.ConvertAll(sr.tools, t => t.tool))}.");
            if (sr.byproduct_unresolved)
                sb.Append(" Возможны побочные выходы.");
            return sb.ToString()
                .Replace("GT casting", "casting")
                .Replace("recipe_gt_", "recipe_")
                .Replace("gt_carrier_empty", "carrier_empty");
        }

        private static string JoinEntries(RecipeIngredient[] entries) =>
            string.Join("; ", System.Array.ConvertAll(entries, e =>
                $"{e.item.itemName}x{e.quantity}" +
                (e.alternatives != null && e.alternatives.Length > 0
                    ? $" (или: {string.Join(", ", System.Array.ConvertAll(e.alternatives, a => a != null ? a.itemName : "?"))})"
                    : "")));

        private static string JoinEntriesOut(RecipeOutput[] entries) =>
            string.Join("; ", System.Array.ConvertAll(entries, e => $"{e.item.itemName}x{e.quantity}"));

        private static string PascalFromId(string recipeId)
        {
            var sb = new StringBuilder();
            foreach (var part in recipeId.Split('_', StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.Length == 0) continue;
                sb.Append(char.ToUpperInvariant(part[0]));
                if (part.Length > 1) sb.Append(part.Substring(1));
            }
            return sb.ToString();
        }

        // ============================================================
        // Stations
        // ============================================================
        private static void BuildStations(SpecRoot spec, Dictionary<string, RecipeData> recipes)
        {
            var icon = PlaceholderIcon();
            foreach (var ss in spec.stations)
            {
                if (!StationAssetNames.TryGetValue(ss.code, out string assetName))
                {
                    Debug.LogError($"[GT01] Неизвестный код станции: {ss.code}");
                    continue;
                }
                string path = $"{StationsDir}/{assetName}.asset";
                var config = AssetDatabase.LoadAssetAtPath<CraftingStationConfig>(path);
                bool isNew = config == null;
                if (isNew)
                {
                    config = ScriptableObject.CreateInstance<CraftingStationConfig>();
                    AssetDatabase.CreateAsset(config, path);
                }

                var allowed = new List<RecipeData>();
                foreach (var id in ss.recipeIds ?? Array.Empty<string>())
                {
                    if (recipes.TryGetValue(id, out var r) && r != null) allowed.Add(r);
                    else Debug.LogWarning($"[GT01] Станция {ss.code}: рецепт {id} не собран");
                }

                var type = Enum.TryParse<StationType>(ss.stationType, true, out var st) ? st : StationType.CraftingTable;
                string display = StationTitles.TryGetValue(ss.code, out var title) ? title : ss.displayName;
                string desc = StationDescriptions.TryGetValue(ss.code, out var d) ? d : ss.displayName;
                config.ConfigureForEditor(display, desc, icon, type, allowed,
                    ss.craftSpeedMultiplier > 0 ? ss.craftSpeedMultiplier : 1f, 4.5f);
                EditorUtility.SetDirty(config);
                Debug.Log($"[GT01] Station {assetName}: {(isNew ? "created" : "updated")}, recipes={allowed.Count}");
            }
        }
    }
}
#endif
