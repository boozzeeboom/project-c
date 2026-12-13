// T-FARMGEN01: создание ScriptableObject-ассетов фермы (DockStationDefinition + MarketConfig).

using System.Collections.Generic;
using ProjectC.Docking.Core;
using ProjectC.Trade;
using ProjectC.Trade.Config;
using UnityEditor;
using UnityEngine;

namespace ProjectC.Editor.FarmGenerator
{
    public static partial class FarmGenerator
    {
        // T-FARMGEN02 (Task B): товары, которые фермы НЕ скупают (sell-список темы исключения не даёт).
        // Сверено с Trade/Data/Items (DB 143): gt_* — 7 файлов TradeItem_gt_*.asset,
        // resource_skol_* — 3 boxed, mesium_canister_v01 (TradeItem_Mesium_v01.asset).
        private static readonly HashSet<string> FarmBuyExcluded = new HashSet<string>
        {
            "gt_as", "gt_cr", "gt_crx", "gt_lt", "gt_pr", "gt_sm", "gt_wm",
            "resource_skol_5_bronze_box", "resource_skol_10_silver_box", "resource_skol_25_gold_silver_box",
            "mesium_canister_v01"
        };

        private static DockStationDefinition CreateDockDefinition(FarmGenerationSettings s, GenerationReport report)
        {
            EnsureFolder(DockDefsFolder);
            string path = DockDefsFolder + "/DockStation_" + s.namespaceId + ".asset";
            AssetDatabase.DeleteAsset(path);

            var def = ScriptableObject.CreateInstance<DockStationDefinition>();
            using (var so = new SerializedObject(def))
            {
                so.FindProperty("stationId").stringValue = "DockStation_" + s.namespaceId;
                so.FindProperty("locationId").stringValue = s.namespaceId.ToUpperInvariant();
                so.FindProperty("displayName").stringValue = s.displayName.Trim();
                so.FindProperty("maxConcurrentLandings").intValue = 10;
                so.FindProperty("landingWindowSeconds").floatValue = 300f;
                so.ApplyModifiedProperties();
            }

            AssetDatabase.CreateAsset(def, path);
            AssetDatabase.SaveAssets();
            report.notes.Add("DockStationDefinition: " + path);
            return def;
        }

        private static MarketConfig CreateMarketConfig(FarmGenerationSettings s, FarmMarketTheme theme, GenerationReport report)
        {
            EnsureFolder(MarketConfigsFolder);
            string path = MarketConfigsFolder + "/MarketConfig_" + s.namespaceId + ".asset";
            AssetDatabase.DeleteAsset(path);

            var db = AssetDatabase.LoadAssetAtPath<TradeDatabase>(TradeDatabasePath);
            var all = db != null ? db.GetAllItems() : new List<TradeItemDefinition>();

            // T-ECON02: продажа = финалы темы + 1 редкий товар; скупка = входы темы + жизнь минус свои продукты.
            // (Прежнее правило «скупает всё кроме 11 исключений» отменено — см. docs/world/economics/02 §3-5.)
            var themeIds = new HashSet<string>(ThemeItems[theme]);
            string rareId = ThemeRare.TryGetValue(theme, out var rareStr) ? rareStr : null;
            var wantedBuy = new HashSet<string>(ThemeInputs[theme]);
            foreach (var life in LifeItems) wantedBuy.Add(life);
            wantedBuy.ExceptWith(themeIds);
            if (!string.IsNullOrEmpty(rareId)) wantedBuy.Remove(rareId);

            var byId = new Dictionary<string, TradeItemDefinition>();
            foreach (var item in all)
            {
                if (item == null || string.IsNullOrEmpty(item.itemId)) continue;
                if (item.isContraband) continue;
                if (item.requiredFaction != Faction.None) continue;
                byId[item.itemId] = item;
            }
            var sell = new List<TradeItemDefinition>();
            foreach (var id in ThemeItems[theme])
                if (byId.TryGetValue(id, out var def)) sell.Add(def);
            TradeItemDefinition rare = null;
            if (!string.IsNullOrEmpty(rareId)) byId.TryGetValue(rareId, out rare);
            var buy = new List<TradeItemDefinition>();
            foreach (var id in wantedBuy)
                if (byId.TryGetValue(id, out var def)) buy.Add(def);
            buy.Sort((a, b) => string.CompareOrdinal(a.itemId, b.itemId));

            if (sell.Count == 0)
            {
                report.problems.Add("Тема " + theme + ": в TradeItemDatabase нет ни одного товара темы");
                return null;
            }

            var config = ScriptableObject.CreateInstance<MarketConfig>();
            using (var so = new SerializedObject(config))
            {
                so.FindProperty("locationId").stringValue = s.namespaceId.ToUpperInvariant();
                so.FindProperty("displayName").stringValue = s.displayName.Trim();
                so.FindProperty("description").stringValue =
                    "Фермерский рынок «" + s.displayName.Trim() + "». Тема: " + ThemeNames[theme] +
                    ". Продаёт свой продукт и редкий связанный товар; закупает входы производства и провиант/медикаменты.";
                so.FindProperty("tradeMode").enumValueIndex = (int)MarketTradeMode.BuyAndSell;
                so.FindProperty("buyAnyItem").boolValue = false;
                so.FindProperty("globalBuyPriceConfig").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<GlobalBuyPriceConfig>(GlobalBuyPricesPath);
                so.FindProperty("sellCommission").floatValue = 1.0f;
                so.FindProperty("buyCommission").floatValue = 1.0f;
                so.FindProperty("priceFloorRatio").floatValue = 0.5f;
                so.FindProperty("priceCeilingRatio").floatValue = 5f;
                so.FindProperty("decayHalfLifeSeconds").floatValue = 1800f;
                so.FindProperty("regenMultiplier").floatValue = 1.0f; // T-ECON02

                var items = so.FindProperty("items");
                items.arraySize = sell.Count + buy.Count + (rare != null ? 1 : 0);
                int idx = 0;
                foreach (var item in sell)
                {
                    var e = items.GetArrayElementAtIndex(idx++);
                    e.FindPropertyRelative("itemId").stringValue = item.itemId;
                    e.FindPropertyRelative("definition").objectReferenceValue = item;
                    e.FindPropertyRelative("basePrice").floatValue = Mathf.Max(1f, item.basePrice * 0.9f);
                    e.FindPropertyRelative("initialStock").intValue = 60;   // T-ECON02: суточная выработка 36
                    e.FindPropertyRelative("regenPerTick").floatValue = 0.05f;
                    e.FindPropertyRelative("factionRestriction").enumValueIndex = 0;
                    e.FindPropertyRelative("allowBuy").boolValue = true;
                    e.FindPropertyRelative("allowSell").boolValue = false;
                }
                if (rare != null)
                {
                    var e = items.GetArrayElementAtIndex(idx++);
                    e.FindPropertyRelative("itemId").stringValue = rare.itemId;
                    e.FindPropertyRelative("definition").objectReferenceValue = rare;
                    e.FindPropertyRelative("basePrice").floatValue = Mathf.Max(1f, rare.basePrice * 1.35f);
                    e.FindPropertyRelative("initialStock").intValue = 4;
                    e.FindPropertyRelative("regenPerTick").floatValue = 0.0208f;
                    e.FindPropertyRelative("factionRestriction").enumValueIndex = 0;
                    e.FindPropertyRelative("allowBuy").boolValue = true;
                    e.FindPropertyRelative("allowSell").boolValue = false;
                }
                foreach (var item in buy)
                {
                    var e = items.GetArrayElementAtIndex(idx++);
                    e.FindPropertyRelative("itemId").stringValue = item.itemId;
                    e.FindPropertyRelative("definition").objectReferenceValue = item;
                    e.FindPropertyRelative("basePrice").floatValue = Mathf.Max(1f, item.basePrice * 1.5f); // T-ECON02 rev4: премия покупателя 1.5xV
                    e.FindPropertyRelative("initialStock").intValue = 20;
                    e.FindPropertyRelative("regenPerTick").floatValue = 0f;
                    e.FindPropertyRelative("factionRestriction").enumValueIndex = 0;
                    e.FindPropertyRelative("allowBuy").boolValue = false;
                    e.FindPropertyRelative("allowSell").boolValue = true;
                }
                so.ApplyModifiedProperties();
            }

            AssetDatabase.CreateAsset(config, path);
            AssetDatabase.SaveAssets();
            report.notes.Add("Рынок: продаёт " + sell.Count + ", скупает " + buy.Count + " товаров");
            return config;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parts = path.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
