using System.Collections.Generic;
using ProjectC.Items;
using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP03: каталог 20 архетипов из Resources/Companions/Archetypes.
    /// Кэшируется при первом обращении (сервер и клиент).
    /// </summary>
    public static class CompanionArchetypeCatalog
    {
        private static List<CompanionArchetype> _all;
        private static Dictionary<string, CompanionArchetype> _byKey;

        public static IReadOnlyList<CompanionArchetype> All
        {
            get
            {
                EnsureLoaded();
                return _all;
            }
        }

        public static void Reload()
        {
            _all = null;
            _byKey = null;
            EnsureLoaded();
        }

        public static CompanionArchetype FindByKey(string key)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(key)) return null;
            return _byKey.TryGetValue(key, out var a) ? a : null;
        }

        public static CompanionArchetype FindByItem(ItemData item)
        {
            if (item == null) return null;
            EnsureLoaded();
            foreach (var kv in _byKey)
            {
                var a = kv.Value;
                if (a != null && a.companionItem == item) return a;
            }
            return null;
        }

        public static CompanionArchetype FindByItemId(int itemId)
        {
            if (itemId <= 0) return null;
            EnsureLoaded();
            // В редакторе и до старта InventoryWorld реестр уже содержит itemId → ItemData.
            var registry = ItemRegistry.Instance;
            if (registry == null)
                registry = Resources.Load<ItemRegistry>("Items/Data/ItemRegistry");
            if (registry != null && registry.TryGetItem(itemId, out var registered))
                return FindByItem(registered);

            var world = InventoryWorld.Instance;
            if (world == null) return null;
            for (int i = 0; i < _all.Count; i++)
            {
                var a = _all[i];
                if (a != null && a.companionItem != null && world.GetItemId(a.companionItem) == itemId)
                    return a;
            }
            return null;
        }

        public static CompanionArchetype FindByCompanionItemData(CompanionItemData item)
        {
            return FindByItem(item);
        }

        private static void EnsureLoaded()
        {
            if (_all != null) return;
            var loaded = Resources.LoadAll<CompanionArchetype>("Companions/Archetypes");
            _all = new List<CompanionArchetype>(loaded != null ? loaded.Length : 0);
            _byKey = new Dictionary<string, CompanionArchetype>(System.StringComparer.OrdinalIgnoreCase);

            if (loaded != null)
            {
                for (int i = 0; i < loaded.Length; i++)
                {
                    var a = loaded[i];
                    if (a == null || string.IsNullOrEmpty(a.archetypeKey)) continue;
                    _all.Add(a);
                    _byKey[a.archetypeKey] = a;
                }
            }
            _all.Sort((x, y) => x.sortOrder.CompareTo(y.sortOrder));
        }
    }
}
