#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using ProjectC.Quests;

namespace ProjectC.Quests.Editor
{
    /// <summary>
    /// Экспорт всех NpcDefinition проекта в одну CSV-таблицу (npcId — ключ импорта NpcCsvImporter).
    /// Источник правды — AssetDatabase t:NpcDefinition по всему проекту (НЕ плоская папка и НЕ только
    /// QuestDatabase): пул вырос подпапками PrimumCrowd / PrimumFarmCrowd / GeneratedFarmCrowd (crowd),
    /// Merchants, Blacksmiths, Ships (капитаны), Q001 + корень (редкие именные/квестовые).
    /// Тип определяется прежде всего папкой ассета; флаги IsMerchant/IsBlacksmith пишутся отдельными
    /// колонками (кузнецы имеют торговую таблицу, Merchant_001 — двойной сервис).
    /// Заодно сверяет множество ассетов с QuestDatabase.npcs и пишет сводку *.summary.txt рядом с CSV.
    /// </summary>
    public static class NpcCsvExporter
    {
        public const string DefaultCsvPath = "Assets/_Project/Quests/Import/all_npcs.csv";

        private static readonly string[] Columns =
        {
            "npcId", "displayName", "type", "typeRu", "folder",
            "factionKey", "factionDisplayName", "factionLegacy",
            "services", "isMerchant", "isBlacksmith", "blacksmithTiers",
            "merchantTable", "blacksmithConfig", "sellAllForTesting",
            "dialogTree", "prefab", "portrait", "lootTable",
            "questOffers", "questTurnIns",
            "attitudeMin", "attitudeMax", "attitudeLinks",
            "interactionRadius", "showGreeting", "greetingText", "voicePrefix",
            "animatorTriggerPrefix", "assetPath", "inQuestDatabase"
        };

        public class ExportResult
        {
            public int total;
            public Dictionary<string, int> byType = new Dictionary<string, int>();
            public List<string> warnings = new List<string>();
            public int inQuestDatabase;
            public int questDatabaseTotal;
        }

        [MenuItem("Tools/Project C/Quests/Export All NPCs to CSV", priority = 104)]
        public static void ExportAllMenu()
        {
            var r = Export(DefaultCsvPath);
            var sb = new StringBuilder();
            sb.AppendLine($"[NpcCsvExporter] Экспортировано NPC: {r.total}");
            foreach (var kv in r.byType.OrderBy(k => k.Key))
                sb.AppendLine($"  {kv.Key}: {kv.Value}");
            sb.AppendLine($"  В QuestDatabase: {r.inQuestDatabase}/{r.total} (всего в базе: {r.questDatabaseTotal})");
            sb.AppendLine($"  Файл: {DefaultCsvPath}");
            sb.AppendLine($"  Сводка: {SummaryPathFor(DefaultCsvPath)}");
            if (r.warnings.Count > 0)
            {
                sb.AppendLine($"  Предупреждений: {r.warnings.Count}");
                foreach (var w in r.warnings.Take(20)) sb.AppendLine("  ! " + w);
                if (r.warnings.Count > 20) sb.AppendLine($"  ! ... и ещё {r.warnings.Count - 20} (см. summary.txt)");
            }
            Debug.Log(sb.ToString());
        }

        public static string SummaryPathFor(string csvPath)
        {
            if (string.IsNullOrEmpty(csvPath)) return "";
            string dir = Path.GetDirectoryName(csvPath);
            string name = Path.GetFileNameWithoutExtension(csvPath);
            return string.IsNullOrEmpty(dir) ? name + ".summary.txt" : Path.Combine(dir, name + ".summary.txt");
        }

        /// <summary>Экспорт + проверка полноты. Возвращает счётчики; детали — в summary.txt и warnings.</summary>
        public static ExportResult Export(string csvPath)
        {
            var result = new ExportResult();
            var npcs = FindAllNpcDefinitions();
            var dbIds = FindQuestDatabaseNpcPaths();

            // Сверка с QuestDatabase: расхождение = NPC не попадёт в runtime-базу, это надо видеть.
            var notInDb = new List<string>();
            foreach (var e in npcs)
            {
                if (dbIds.Contains(e.path)) result.inQuestDatabase++;
                else notInDb.Add(e.npc.npcId + " (" + e.path + ")");
            }
            result.questDatabaseTotal = dbIds.Count;
            foreach (var s in notInDb.Take(50))
                result.warnings.Add("Нет в QuestDatabase: " + s);
            if (notInDb.Count > 50) result.warnings.Add($"Нет в QuestDatabase: ...и ещё {notInDb.Count - 50}");
            foreach (var p in dbIds.Where(p => !npcs.Any(e => e.path == p)).Take(20))
                result.warnings.Add("В QuestDatabase есть путь без живого NpcDefinition: " + p);

            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", Columns.Select(QuoteCsv)));

            foreach (var e in npcs)
            {
                var npc = e.npc;
                if (string.IsNullOrEmpty(npc.npcId)) result.warnings.Add("Пустой npcId: " + e.path);
                else if (!seenIds.Add(npc.npcId)) result.warnings.Add("Дубль npcId: " + npc.npcId + " (" + e.path + ")");
                if (string.IsNullOrEmpty(npc.displayName)) result.warnings.Add("Пустое displayName: " + npc.npcId + " (" + e.path + ")");

                string type = Classify(e.path, npc, out string typeRu);
                result.byType[type] = result.byType.TryGetValue(type, out var c) ? c + 1 : 1;
                result.total++;

                sb.AppendLine(string.Join(",", new[]
                {
                    Q(npc.npcId), Q(npc.displayName), Q(type), Q(typeRu), Q(e.folder),
                    Q(FactionKey(npc)), Q(FactionDisplay(npc)), Q(npc.faction.ToString()),
                    Q(DecodeServices(npc.services)),
                    Q(npc.IsMerchant ? "y" : "n"), Q(npc.IsBlacksmith ? "y" : "n"),
                    Q(npc.IsBlacksmith ? npc.EffectiveBlacksmithTiers.ToString() : ""),
                    Q(AssetName(npc.merchantTable)), Q(AssetName(npc.blacksmithConfig)),
                    Q(npc.sellAllItemsForTesting ? "y" : "n"),
                    Q(AssetName(npc.defaultDialogTree)), Q(AssetName(npc.prefab)), Q(AssetName(npc.portrait)), Q(AssetName(npc.lootTable)),
                    Q(string.Join(";", npc.GetQuestOfferIds())), Q(string.Join(";", npc.GetQuestTurnInIds())),
                    Q(npc.personalAttitudeMin.ToString()), Q(npc.personalAttitudeMax.ToString()), Q(AttitudeLinks(npc)),
                    Q(npc.interactionRadius.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    Q(npc.showGreeting ? "y" : "n"), Q(npc.greetingText), Q(npc.voicePrefix),
                    Q(npc.animatorTriggerPrefix), Q(e.path), Q(dbIds.Contains(e.path) ? "y" : "n")
                }));
            }

            string dir = Path.GetDirectoryName(csvPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            // UTF8 с BOM: русские имена/приветствия читаются в Excel без кракозябр.
            File.WriteAllText(csvPath, sb.ToString(), new UTF8Encoding(true));
            WriteSummary(SummaryPathFor(csvPath), csvPath, result, npcs.Count);
            AssetDatabase.Refresh();
            return result;
        }

        private class Entry
        {
            public NpcDefinition npc;
            public string path;
            public string folder;
        }

        private static List<Entry> FindAllNpcDefinitions()
        {
            var list = new List<Entry>();
            foreach (var guid in AssetDatabase.FindAssets("t:NpcDefinition"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid).Replace("\\", "/");
                var npc = AssetDatabase.LoadAssetAtPath<NpcDefinition>(path);
                if (npc == null) continue;
                list.Add(new Entry { npc = npc, path = path, folder = FolderOf(path) });
            }
            // Стабильный порядок для чтения глазами: тип пула -> npcId.
            list.Sort((a, b) =>
            {
                int t = TypeOrder(Classify(a)).CompareTo(TypeOrder(Classify(b)));
                return t != 0 ? t : string.Compare(npcIdOf(a), npcIdOf(b), StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        private static HashSet<string> FindQuestDatabaseNpcPaths()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in AssetDatabase.FindAssets("t:QuestDatabase"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid).Replace("\\", "/");
                var db = AssetDatabase.LoadAssetAtPath<QuestDatabase>(path);
                if (db == null || db.npcs == null) continue;
                foreach (var n in db.npcs)
                {
                    if (n == null) continue;
                    string p = AssetDatabase.GetAssetPath(n);
                    if (!string.IsNullOrEmpty(p)) set.Add(p.Replace("\\", "/"));
                }
            }
            return set;
        }

        private static string npcIdOf(Entry e) => e.npc != null ? (e.npc.npcId ?? "") : "";

        // Папка непосредственно под .../Npcs/ (или "(root)" для корня пула).
        private static string FolderOf(string assetPath)
        {
            const string marker = "/Npcs/";
            int i = assetPath.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return "(other)";
            string rest = assetPath.Substring(i + marker.Length);
            int s = rest.IndexOf('/');
            return s < 0 ? "(root)" : rest.Substring(0, s);
        }

        private static int TypeOrder(string type) => type switch
        {
            "Crowd" => 0, "Merchant" => 1, "Blacksmith" => 2, "Captain" => 3, "Named" => 4, _ => 5
        };

        private static string Classify(Entry e) { Classify(e.path, e.npc, out _); return Classify(e.path, e.npc, out _); }

        /// <summary>Первичный тип пула — по папке ассета (флаги/сервисы могут пересекаться, см. колонки isMerchant/isBlacksmith).</summary>
        public static string Classify(string assetPath, NpcDefinition npc, out string typeRu)
        {
            string folder = FolderOf(assetPath ?? "");
            switch (folder)
            {
                case "PrimumCrowd":
                case "PrimumFarmCrowd":
                case "GeneratedFarmCrowd":
                    typeRu = "Crowd (толпа)"; return "Crowd";
                case "Merchants":
                    typeRu = "Торговец"; return "Merchant";
                case "Blacksmiths":
                    typeRu = "Кузнец"; return "Blacksmith";
                case "Ships":
                    typeRu = "Капитан корабля"; return "Captain";
                case "Q001":
                case "(root)":
                    typeRu = "Именной (редкий/квестовый)"; return "Named";
            }
            // Фолбэк вне пула Npcs/: по сервисам и id.
            string id = npc != null ? (npc.npcId ?? "") : "";
            if (npc != null && npc.IsBlacksmith && folder.IndexOf("smith", StringComparison.OrdinalIgnoreCase) >= 0)
            { typeRu = "Кузнец"; return "Blacksmith"; }
            if (id.IndexOf("captain", StringComparison.OrdinalIgnoreCase) >= 0)
            { typeRu = "Капитан корабля"; return "Captain"; }
            if (npc != null && npc.IsMerchant) { typeRu = "Торговец"; return "Merchant"; }
            if (npc != null && npc.IsBlacksmith) { typeRu = "Кузнец"; return "Blacksmith"; }
            typeRu = "Именной (редкий/квестовый)"; return "Named";
        }

        private static string FactionKey(NpcDefinition npc)
        {
            if (npc.factionRef != null && !string.IsNullOrEmpty(npc.factionRef.EffectiveFactionKey))
                return npc.factionRef.EffectiveFactionKey;
            return npc.faction.ToString();
        }

        private static string FactionDisplay(NpcDefinition npc)
        {
            if (npc.factionRef != null && !string.IsNullOrWhiteSpace(npc.factionRef.displayName))
                return npc.factionRef.displayName;
            return "";
        }

        private static string DecodeServices(NpcService services)
        {
            if (services == NpcService.None) return "";
            var parts = new List<string>();
            foreach (NpcService v in Enum.GetValues(typeof(NpcService)))
            {
                if (v == NpcService.None) continue;
                if ((services & v) == v) parts.Add(v.ToString());
            }
            // services=-1 (Mira/Zipun legacy): покажем как есть, чтобы не терять бит
            return parts.Count > 0 ? string.Join(";", parts) : services.ToString();
        }

        private static string AttitudeLinks(NpcDefinition npc)
        {
            if (npc.attitudeLinks == null || npc.attitudeLinks.Length == 0) return "";
            return string.Join(";", npc.attitudeLinks.Select(l =>
                (l.targetFactionRef != null ? l.targetFactionRef.EffectiveFactionKey : l.targetFaction.ToString())
                + ":" + l.deltaOnLike + "/" + l.deltaOnDislike));
        }

        private static string AssetName(UnityEngine.Object o) => o != null ? o.name : "";

        private static void WriteSummary(string summaryPath, string csvPath, ExportResult r, int foundCount)
        {
            var sb = new StringBuilder();
            sb.AppendLine("NPC export summary");
            sb.AppendLine("CSV: " + csvPath);
            sb.AppendLine("Найдено NpcDefinition (AssetDatabase t:NpcDefinition): " + foundCount);
            sb.AppendLine("Строк в CSV (без заголовка): " + r.total);
            sb.AppendLine("По типам пула:");
            foreach (var kv in r.byType.OrderBy(k => TypeOrder(k.Key)))
                sb.AppendLine($"  {kv.Key}: {kv.Value}");
            sb.AppendLine($"В QuestDatabase: {r.inQuestDatabase}/{r.total}; всего записей в QuestDatabase.npcs: {r.questDatabaseTotal}");
            sb.AppendLine("Предупреждений: " + r.warnings.Count);
            foreach (var w in r.warnings) sb.AppendLine("  ! " + w);
            string dir = Path.GetDirectoryName(summaryPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(summaryPath, sb.ToString(), new UTF8Encoding(true));
        }

        private static string Q(string v) => QuoteCsv(v ?? "");

        private static string QuoteCsv(string value)
        {
            if (value.Contains(",") || value.Contains("\"") || value.Contains("\n") || value.Contains("\r"))
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            return value;
        }
    }
}
#endif
