// Cloudy Navigator — сравнение предмета из багажа с надетым в тот же слот (T-CN-EQUIP03).
//
// Карточка показывает две колонки «НАДЕТО» и «НОВОЕ» и разницу по каждой характеристике: зелёная —
// новое лучше, красная — хуже. Данные не выдумываются: обе стороны читаются из тех же ассетов ItemData,
// что использует сервер (ClothingItemData.armorDefense / statBonus, ModuleItemData effects, WeaponItemData ERPR).
// Если слот пуст (или надет ровно тот же ассет), сравнение вырождается в список характеристик предмета.
using System.Collections.Generic;
using ProjectC.Equipment;
using ProjectC.Items;
using ProjectC.Items.Client;
using ProjectCCloudyNavigator.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Таблица «надето / новое» для подсказки предмета багажа.</summary>
    public static class CnItemCompare
    {
        private const float TableWidth = 430f;

        private const byte FormatFlat = 0;
        private const byte FormatDecimal = 1;
        private const byte FormatPercent = 2;

        private sealed class Entry
        {
            public string key;
            public float value;
            public byte format;
            public bool higherBetter;
        }

        /// <summary>
        /// Карточка предмета багажа: шапка, таблица характеристик (сравнение с надетым, если слот занят),
        /// сноска о двойном клике. Строки курса и подсказки сброса вызывающий добавляет сам — они остаются.
        /// </summary>
        public static CnTipCard Build(CnBagItem item)
        {
            int slotIndex = EquipmentData.SlotToIndex((EquipSlot)item.equipSlot);
            var card = CnTipCard.Make(item.itemName,
                "×" + item.quantity + " · " + (item.quantity * item.weightKg).ToString("0.0") + " кг · " +
                CnStationView.SlotName(slotIndex), item.icon);

            var hovered = InventoryClientState.Instance?.GetItemDefinition(item.itemId);
            if (hovered == null) return card;

            var equipped = EquippedInSlot(slotIndex);
            bool compare = equipped != null && !ReferenceEquals(equipped, hovered);

            card.Body(() => compare ? CompareTable(hovered, equipped) : SoloTable(hovered), TableWidth);
            card.Foot(compare
                ? "двойной клик — заменить надетое · перетащите на слот"
                : "двойной клик — надеть · перетащите на слот");
            return card;
        }

        /// <summary>Надетый предмет слота; null — слот пуст или снапшота ещё нет.</summary>
        private static ItemData EquippedInSlot(int slotIndex)
        {
            if (slotIndex < 0) return null;
            var snapshot = EquipmentClientState.Instance?.CurrentSnapshot;
            if (snapshot == null) return null;
            var equip = snapshot.Value.equip;
            var occupied = equip.slotOccupied;
            var ids = equip.slotItemIds;
            if (occupied == null || ids == null) return null;
            if (slotIndex >= occupied.Length || slotIndex >= ids.Length) return null;
            if (occupied[slotIndex] == 0 || ids[slotIndex] <= 0) return null;
            return InventoryClientState.Instance?.GetItemDefinition(ids[slotIndex]);
        }

        /// <summary>
        /// Карточка слота станции: что надето и его характеристики. wornName — имя из снапшота,
        /// если ассет предмета клиенту ещё не известен: тогда карточка честно говорит об этом.
        /// </summary>
        public static CnTipCard SlotCard(int slotIndex, string slotName, string wornName, bool hasData)
        {
            bool module = slotIndex >= CnStationView.FirstModuleSlot;
            var equipped = EquippedInSlot(slotIndex);
            if (equipped == null)
            {
                bool worn = !string.IsNullOrEmpty(wornName);
                var empty = CnTipCard.Make(slotName, !string.IsNullOrEmpty(wornName)
                    ? wornName + " · характеристики недоступны"
                    : hasData ? "слот пуст" : "нет данных экипировки");
                return empty.Foot(worn
                    ? "клик — меню · 2×клик или ПКМ — снять · потяните слот — снять"
                    : module ? "клик — модули корабля · перетащите модуль сюда" : "клик — багаж · перетащите предмет сюда");
            }

            var card = CnTipCard.Make(equipped.itemName, slotName + " · надето", equipped.icon);
            card.Body(() => SoloTable(equipped), TableWidth);
            return card.Foot(module
                ? "клик — меню · 2×клик или ПКМ — снять · потяните слот — снять · перетащите модуль — заменит"
                : "клик — меню · 2×клик или ПКМ — снять · потяните слот — снять · перетащите предмет — заменит");
        }

        // ------------------------------------------------------------------ таблица сравнения

        private static VisualElement CompareTable(ItemData hovered, ItemData equipped)
        {
            var table = CnStyle.Box("cn-cmp");
            table.AddToClassList("is-compare");
            table.Add(Header("НАДЕТО", "НОВОЕ", "Δ"));

            var names = CnStyle.Row("cn-cmp__row");
            names.AddToClassList("cn-cmp__names");
            names.Add(CnStyle.Label("предмет", "cn-cmp__k"));
            names.Add(CnStyle.Label(Short(equipped.itemName), "cn-cmp__v is-worn"));
            names.Add(CnStyle.Label(Short(hovered.itemName), "cn-cmp__v is-new"));
            names.Add(CnStyle.Label(string.Empty, "cn-cmp__d"));
            table.Add(names);

            var oldStats = Stats(equipped);
            var newStats = Stats(hovered);
            var keys = MergeKeys(newStats, oldStats);
            int betterCount = 0, worseCount = 0;

            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                var oldStat = Find(oldStats, key);
                var newStat = Find(newStats, key);
                float oldValue = oldStat?.value ?? 0f;
                float newValue = newStat?.value ?? 0f;
                byte format = newStat?.format ?? oldStat?.format ?? FormatFlat;
                bool higher = newStat?.higherBetter ?? oldStat?.higherBetter ?? true;

                // Обе стороны нулевые — характеристика не участвует, строку не занимаем.
                if (Mathf.Abs(oldValue) < 0.0005f && Mathf.Abs(newValue) < 0.0005f) continue;

                float delta = newValue - oldValue;
                string sign = Mathf.Abs(delta) < 0.0005f ? "=" : delta > 0f ? "+" : "-";
                string deltaText = sign == "=" ? "=" : sign + Format(Mathf.Abs(delta), format);
                bool? better = sign == "=" ? (bool?)null : (delta > 0f) == higher;
                if (better == true) betterCount++;
                else if (better == false) worseCount++;

                table.Add(StatRow(key,
                    Format(oldValue, format),
                    Format(newValue, format),
                    deltaText, better));
            }

            // Итог одной строкой: при равном числе плюсов и минусов честно говорим «одинаково».
            string summary;
            string tone;
            if (betterCount == 0 && worseCount == 0)
            {
                summary = "характеристики совпадают";
                tone = string.Empty;
            }
            else if (betterCount > worseCount)
            {
                summary = "новое лучше: +" + betterCount + (worseCount > 0 ? " / −" + worseCount : string.Empty);
                tone = "is-better";
            }
            else if (worseCount > betterCount)
            {
                summary = "надетое лучше: +" + worseCount + (betterCount > 0 ? " / −" + betterCount : string.Empty);
                tone = "is-worse";
            }
            else
            {
                summary = "по сумме характеристик одинаково: +" + betterCount + " / −" + worseCount;
                tone = string.Empty;
            }

            var sum = CnStyle.Label(summary, "cn-cmp__sum");
            if (!string.IsNullOrEmpty(tone)) sum.AddToClassList(tone);
            table.Add(sum);

            return table;
        }

        private static VisualElement SoloTable(ItemData item)
        {
            var table = CnStyle.Box("cn-cmp");
            table.AddToClassList("is-solo");
            table.Add(Header("ЗНАЧЕНИЕ", null, null));

            var stats = Stats(item);
            bool any = false;
            for (int i = 0; i < stats.Count; i++)
            {
                var stat = stats[i];
                if (Mathf.Abs(stat.value) < 0.0005f) continue;
                any = true;
                var row = CnStyle.Row("cn-cmp__row");
                row.Add(CnStyle.Label(stat.key, "cn-cmp__k"));
                row.Add(CnStyle.Label(Format(stat.value, stat.format), "cn-cmp__v is-solo"));
                table.Add(row);
            }

            if (!any)
                table.Add(CnStyle.Label("характеристик в карточке предмета нет", "cn-cmp__empty"));

            return table;
        }

        private static VisualElement Header(string right, string next, string delta)
        {
            bool compare = next != null;
            var head = CnStyle.Row("cn-cmp__head");
            head.Add(CnStyle.Label("ПАРАМЕТР", "cn-cmp__hk"));
            head.Add(CnStyle.Label(right, "cn-cmp__hv"));
            if (compare)
            {
                head.Add(CnStyle.Label(next, "cn-cmp__hv"));
                head.Add(CnStyle.Label(delta, "cn-cmp__hd"));
            }
            return head;
        }

        private static VisualElement StatRow(string key, string oldValue, string newValue, string delta, bool? better)
        {
            var row = CnStyle.Row("cn-cmp__row");
            row.Add(CnStyle.Label(key, "cn-cmp__k"));
            row.Add(CnStyle.Label(oldValue, "cn-cmp__v is-worn"));
            row.Add(CnStyle.Label(newValue, "cn-cmp__v is-new"));
            var d = CnStyle.Label(delta, "cn-cmp__d");
            if (better.HasValue) d.AddToClassList(better.Value ? "is-better" : "is-worse");
            row.Add(d);
            return row;
        }

        // ------------------------------------------------------------------ характеристики ассетов

        private static List<Entry> Stats(ItemData def)
        {
            var list = new List<Entry>(10);
            if (def is ClothingItemData clothing)
            {
                Add(list, "Защита", clothing.armorDefense, FormatFlat, true);
                Add(list, "STR", clothing.strengthBonus, FormatFlat, true);
                Add(list, "DEX", clothing.dexterityBonus, FormatFlat, true);
                Add(list, "INT", clothing.intelligenceBonus, FormatFlat, true);
                Add(list, "STR %", clothing.strengthMultiplier, FormatPercent, true);
                Add(list, "DEX %", clothing.dexterityMultiplier, FormatPercent, true);
                Add(list, "INT %", clothing.intelligenceMultiplier, FormatPercent, true);
            }
            else if (def is ModuleItemData module)
            {
                switch (module.moduleType)
                {
                    case ModuleItemData.ModuleType.Sensor:
                        Add(list, "Сенсор, м", module.sensorRangeBonus, FormatDecimal, true);
                        break;
                    case ModuleItemData.ModuleType.Processor:
                        Add(list, "Крафт, %", module.craftingSpeedMultiplier, FormatPercent, true);
                        break;
                    case ModuleItemData.ModuleType.Weapon:
                        Add(list, "Урон модуля", module.weaponDamageBonus, FormatFlat, true);
                        break;
                }
                Add(list, "STR", module.strengthBonus, FormatFlat, true);
                Add(list, "DEX", module.dexterityBonus, FormatFlat, true);
                Add(list, "INT", module.intelligenceBonus, FormatFlat, true);
            }
            else if (def is WeaponItemData weapon)
            {
                float averageDice = ((int)weapon.damageDice + 1) * 0.5f;
                Add(list, "Урон", weapon.baseDamage + averageDice, FormatDecimal, true);
                Add(list, "Крит", weapon.critModifier, FormatFlat, true);
                Add(list, "Дистанция, м",
                    weapon.handling == WeaponHandling.Thrown ? weapon.throwRange : weapon.range, FormatDecimal, true);
            }

            if (def != null) Add(list, "Вес, кг", def.weightKg, FormatDecimal, false);
            return list;
        }

        private static void Add(List<Entry> list, string key, float value, byte format, bool higherBetter)
        {
            list.Add(new Entry { key = key, value = value, format = format, higherBetter = higherBetter });
        }

        private static List<string> MergeKeys(List<Entry> newStats, List<Entry> oldStats)
        {
            var keys = new List<string>(newStats.Count + oldStats.Count);
            for (int i = 0; i < newStats.Count; i++)
                if (!keys.Contains(newStats[i].key)) keys.Add(newStats[i].key);
            for (int i = 0; i < oldStats.Count; i++)
                if (!keys.Contains(oldStats[i].key)) keys.Add(oldStats[i].key);
            return keys;
        }

        private static Entry Find(List<Entry> list, string key)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].key == key) return list[i];
            return null;
        }

        private static string Format(float value, byte format)
        {
            switch (format)
            {
                case FormatDecimal: return value.ToString("0.0");
                case FormatPercent: return Mathf.RoundToInt(value * 100f) + "%";
                default: return Mathf.RoundToInt(value).ToString();
            }
        }

        private static string Short(string name)
        {
            if (string.IsNullOrEmpty(name)) return "—";
            return name.Length <= 18 ? name : name.Substring(0, 17) + "…";
        }
    }
}
