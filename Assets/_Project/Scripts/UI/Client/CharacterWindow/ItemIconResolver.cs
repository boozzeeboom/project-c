// =====================================================================================
// ItemIconResolver.cs — единый резолвер иконок предметов для меню персонажа
// =====================================================================================
// T-INV-ICON01 (2026-12-07): иконки не показывались ни в одной под-вкладке CharacterWindow.
// Причины:
//   1) не было единого резолвера ItemData (UI полагался на InventoryServer.Instance,
//      который мог быть null в момент bindItem; в остальных вкладках резолвера не было);
//   2) у иконочных боксов не было правил масштабирования спрайта.
//
// Резолвер не зависит от сетевого состояния: ID → ItemRegistry (Resources), затем
// серверный кэш, затем поиск по имени из DTO, затем fallback — иконка категории.
//
// Использование:
//   ItemIconResolver.Apply(iconElement, itemId, ItemType.Resources, displayName);
//   var sprite = ItemIconResolver.GetIcon(itemId, type, name);
// =====================================================================================

using System.Collections.Generic;
using ProjectC.Crafting;
using ProjectC.Factions;
using ProjectC.Items;
using ProjectC.Skills;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectC.UI.Client
{
    public static class ItemIconResolver
    {
        private const string ITEMS_RESOURCES_PATH = "Items";
        private const string EQUIPMENT_RESOURCES_PATH = "Equipment";
        private const string SKILLS_RESOURCES_PATH = "Skills";
        private const string RECIPES_RESOURCES_PATH = "Crafting/Recipes";
        private const string FACTIONS_RESOURCES_PATH = "Data/Factions";

        private static Dictionary<int, ItemData> _itemsById;
        private static Dictionary<string, ItemData> _itemsByName;
        private static Dictionary<ItemType, Sprite> _fallbackByType;
        private static bool _resourcesScanned;
        private static Dictionary<string, SkillNodeConfig> _skillsById;
        private static Dictionary<string, RecipeData> _recipesById;
        private static Dictionary<string, FactionDefinition> _factionsById;

        private static readonly Dictionary<int, Sprite> _iconByItemId = new Dictionary<int, Sprite>();
        private static readonly Dictionary<string, Sprite> _iconByName = new Dictionary<string, Sprite>();

        /// <summary>Сбросить все кэши (например после reload ресурсов / смены локали).</summary>
        public static void Invalidate()
        {
            _itemsById = null;
            _itemsByName = null;
            _fallbackByType = null;
            _resourcesScanned = false;
            _skillsById = null;
            _recipesById = null;
            _factionsById = null;
            _iconByItemId.Clear();
            _iconByName.Clear();
        }

        // ============================================================
        // Items
        // ============================================================

        /// <summary>
        /// ItemData по числовому id. Порядок: ItemRegistry → InventoryWorld → InventoryServer
        /// → поиск по имени → null.
        /// </summary>
        public static ItemData GetDefinition(int itemId, string itemName = null)
        {
            if (itemId > 0)
            {
                EnsureItemIndexes();
                if (_itemsById != null && _itemsById.TryGetValue(itemId, out var byId) && byId != null)
                    return byId;

                var world = InventoryWorld.Instance;
                if (world != null)
                {
                    var fromWorld = world.GetItemDefinition(itemId);
                    if (fromWorld != null) return fromWorld;
                }

                var server = ProjectC.Items.Network.InventoryServer.Instance;
                if (server != null)
                {
                    var fromServer = server.GetCachedDefinition(itemId);
                    if (fromServer != null) return fromServer;
                }
            }

            return GetDefinitionByName(itemName);
        }

        /// <summary>ItemData по имени (для DTO, где id не совпадает с клиентской базой).</summary>
        public static ItemData GetDefinitionByName(string itemName)
        {
            if (string.IsNullOrEmpty(itemName)) return null;
            EnsureItemIndexes();
            if (_itemsByName != null && _itemsByName.TryGetValue(itemName, out var def))
                return def;

            // T-INV-ICON01: редкий путь — экипировка/модули вне ItemRegistry.
            // Ресурсы сканируются только по промаху (не на каждый первый вызов).
            if (!_resourcesScanned)
            {
                ScanResourcesForItems();
                if (_itemsByName != null && _itemsByName.TryGetValue(itemName, out def))
                    return def;
            }
            return null;
        }

        /// <summary>Иконка предмета. Никогда не бросает; null = иконки нет.</summary>
        public static Sprite GetIcon(int itemId, ItemType type = ItemType.Resources, string itemName = null)
        {
            if (itemId > 0 && _iconByItemId.TryGetValue(itemId, out var cached))
                return cached;

            var def = GetDefinition(itemId, itemName);
            Sprite icon = def != null ? def.icon : null;
            if (icon == null)
                icon = GetTypeFallbackIcon(def != null ? def.itemType : type);

            if (itemId > 0) _iconByItemId[itemId] = icon;
            return icon;
        }

        /// <summary>Fallback-иконка категории (ItemType) — чтобы строка не была пустой.</summary>
        public static Sprite GetTypeFallbackIcon(ItemType type)
        {
            EnsureItemIndexes();
            if (_fallbackByType == null) return null;
            return _fallbackByType.TryGetValue(type, out var sprite) ? sprite : null;
        }

        /// <summary>Иконка для DTO по имени (кэшируется по имени).</summary>
        public static Sprite GetIconByName(string itemName)
        {
            if (string.IsNullOrEmpty(itemName)) return null;
            if (_iconByName.TryGetValue(itemName, out var cached)) return cached;
            var def = GetDefinitionByName(itemName);
            var icon = def != null ? def.icon : null;
            _iconByName[itemName] = icon;
            return icon;
        }

        // ============================================================
        // Knowledge: skills / recipes / factions
        // ============================================================

        public static Sprite GetSkillIcon(string skillId)
        {
            if (string.IsNullOrEmpty(skillId)) return null;
            EnsureSkillIndex();
            if (_skillsById != null && _skillsById.TryGetValue(skillId, out var cfg) && cfg != null)
                return cfg.icon;
            return null;
        }

        public static Sprite GetRecipeIcon(string recipeId)
        {
            if (string.IsNullOrEmpty(recipeId)) return null;
            EnsureRecipeIndex();
            if (_recipesById != null && _recipesById.TryGetValue(recipeId, out var recipe) && recipe != null)
                return recipe.Icon;
            return null;
        }

        public static Sprite GetFactionIcon(string factionId)
        {
            if (string.IsNullOrEmpty(factionId)) return null;
            EnsureFactionIndex();
            if (_factionsById != null && _factionsById.TryGetValue(factionId, out var faction) && faction != null)
                return faction.iconSprite;
            return null;
        }

        // ============================================================
        // UI helpers
        // ============================================================

        /// <summary>Поставить иконку предмета в VisualElement (null-safe).</summary>
        public static void Apply(VisualElement iconElement, int itemId, ItemType type = ItemType.Resources, string itemName = null)
        {
            Apply(iconElement, GetIcon(itemId, type, itemName));
        }

        /// <summary>Поставить готовый спрайт в VisualElement (null-safe).</summary>
        public static void Apply(VisualElement iconElement, Sprite sprite)
        {
            if (iconElement == null) return;
            if (sprite != null)
            {
                iconElement.style.backgroundImage = new StyleBackground(sprite);
                iconElement.RemoveFromClassList("icon-empty");
                iconElement.AddToClassList("icon-filled");
            }
            else
            {
                iconElement.style.backgroundImage = new StyleBackground(StyleKeyword.Null);
                iconElement.RemoveFromClassList("icon-filled");
                iconElement.AddToClassList("icon-empty");
            }
        }

        // ============================================================
        // Index building (lazy)
        // ============================================================

        private static void EnsureItemIndexes()
        {
            if (_itemsById != null) return;

            _itemsById = new Dictionary<int, ItemData>();
            _itemsByName = new Dictionary<string, ItemData>(System.StringComparer.OrdinalIgnoreCase);
            _fallbackByType = new Dictionary<ItemType, Sprite>();

            // 1) ItemRegistry — единый источник ID (Resources/Items/Data/ItemRegistry).
            var registry = ItemRegistry.Instance;
            if (registry == null)
            {
                registry = Resources.Load<ItemRegistry>("ItemRegistry");
                if (registry == null) registry = Resources.Load<ItemRegistry>("Items/Data/ItemRegistry");
                if (registry != null) ItemRegistry.SetInstance(registry);
            }
            if (registry != null)
            {
                registry.EnsureLoaded();
                foreach (var entry in registry.GetEntries())
                {
                    if (entry.item == null) continue;
                    if (!_itemsById.ContainsKey(entry.id)) _itemsById[entry.id] = entry.item;
                    CacheByName(entry.item);
                }
            }

            // 2) Fallback-иконки по типу (первый предмет категории с иконкой).
            foreach (var kvp in _itemsById)
            {
                var def = kvp.Value;
                if (def == null || def.icon == null) continue;
                if (!_fallbackByType.ContainsKey(def.itemType))
                    _fallbackByType[def.itemType] = def.icon;
            }
        }

        /// <summary>
        /// T-INV-ICON01: полный скан Resources для предметов вне ItemRegistry
        /// (экипировка/модули, которые регистрируются в runtime-базе отдельно).
        /// Вызывается только при промахе поиска по имени — первый показ окна не платит за него.
        /// </summary>
        private static void ScanResourcesForItems()
        {
            if (_resourcesScanned) return;
            _resourcesScanned = true;
            CacheAll(Resources.LoadAll<ItemData>(ITEMS_RESOURCES_PATH));
            CacheAll(Resources.LoadAll<ItemData>(EQUIPMENT_RESOURCES_PATH));
        }

        private static void CacheAll(ItemData[] items)
        {
            if (items == null) return;
            foreach (var def in items)
            {
                if (def == null) continue;
                CacheByName(def);
            }
        }

        private static void CacheByName(ItemData def)
        {
            if (def == null || string.IsNullOrEmpty(def.itemName)) return;
            string key = def.itemName.Trim();
            if (!_itemsByName.ContainsKey(key))
                _itemsByName[key] = def;
        }

        private static void EnsureSkillIndex()
        {
            if (_skillsById != null) return;
            _skillsById = new Dictionary<string, SkillNodeConfig>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var cfg in Resources.LoadAll<SkillNodeConfig>(SKILLS_RESOURCES_PATH))
            {
                if (cfg == null || string.IsNullOrEmpty(cfg.skillId)) continue;
                _skillsById[cfg.skillId] = cfg;
            }
        }

        private static void EnsureRecipeIndex()
        {
            if (_recipesById != null) return;
            _recipesById = new Dictionary<string, RecipeData>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var recipe in Resources.LoadAll<RecipeData>(RECIPES_RESOURCES_PATH))
            {
                if (recipe == null || string.IsNullOrEmpty(recipe.RecipeId)) continue;
                _recipesById[recipe.RecipeId] = recipe;
            }
        }

        private static void EnsureFactionIndex()
        {
            if (_factionsById != null) return;
            _factionsById = new Dictionary<string, FactionDefinition>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var faction in Resources.LoadAll<FactionDefinition>(FACTIONS_RESOURCES_PATH))
            {
                if (faction == null) continue;
                if (!string.IsNullOrEmpty(faction.factionKey))
                    _factionsById[faction.factionKey] = faction;
                string enumKey = faction.factionId.ToString();
                if (!string.IsNullOrEmpty(enumKey) && !_factionsById.ContainsKey(enumKey))
                    _factionsById[enumKey] = faction;
            }
        }
    }
}
