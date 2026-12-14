#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using ProjectC.Dialogue;
using ProjectC.Quests;

namespace ProjectC.Quests.Editor
{
    /// <summary>
    /// T-NPC-DIALOGUE: генератор DialogTree из авторских CSV (docs/dev/npc_dialogue/dialogues_*.csv).
    /// Формат строки (README_TASK.md): npcId,displayName,farmCode,familyId,story,kinName,kinRelation,kinPlace,kinText,hookText,greetingNew
    /// - NPC без дерева (толпа): создаёт дерево dlg_<npcId> в подпапке Dialogs/ по папке пула и вешает на NpcDefinition.defaultDialogTree.
    /// - NPC с деревом (торговцы/кузнецы/капитаны/именные): ДОПИСЫВАЕТ ноды dlg_story/dlg_kin/dlg_hook и рёбра от корня,
    ///   существующие ноды/экшены (магазин, кузница) не трогает. Идемпотентно: повторный запуск ничего не дублирует.
    /// - Новые деревья регистрируются в QuestDatabase.dialogTrees.
    /// </summary>
    public static class NpcDialogueBuilder
    {
        public const string SourceFolder = "docs/dev/npc_dialogue";
        private const string DialogsRoot = "Assets/_Project/Quests/Data/Dialogs";
        private const string StoryNode = "dlg_story";
        private const string KinNode = "dlg_kin";
        private const string HookNode = "dlg_hook";

        public class BuildReport
        {
            public int rowsTotal;
            public int rowsApplied;
            public int treesCreated;
            public int treesUpdated;
            public int nodesAdded;
            public List<string> warnings = new List<string>();
            public List<string> unresolvedKin = new List<string>();
            public List<string> newCharacters = new List<string>();
        }

        [MenuItem("Tools/Project C/Quests/Build NPC Dialogues From CSV", priority = 105)]
        public static void BuildAllMenu()
        {
            var files = Directory.Exists(SourceFolder)
                ? Directory.GetFiles(SourceFolder, "dialogues_*.csv").OrderBy(p => p).ToArray()
                : Array.Empty<string>();
            var r = Build(files, apply: true);
            string msg = $"[NpcDialogueBuilder] строк={r.rowsTotal} применено={r.rowsApplied} новых деревьев={r.treesCreated} обновлено={r.treesUpdated} нод добавлено={r.nodesAdded} предупреждений={r.warnings.Count} kin-не-в-пуле={r.unresolvedKin.Count} NEW-персонажей={r.newCharacters.Count}";
            Debug.Log(msg);
            File.WriteAllText(Path.Combine(SourceFolder, "build_report.txt"), msg + "\n\nПредупреждения:\n" + string.Join("\n", r.warnings) + "\n\nKin вне пула / NEW:\n" + string.Join("\n", r.unresolvedKin.Concat(r.newCharacters)), new UTF8Encoding(true));
        }

        /// <summary>apply=false — только проверки (ничего не пишет). onlyNpcId — один NPC для точечного теста.</summary>
        public static BuildReport Build(string[] csvFiles, bool apply, string onlyNpcId = null)
        {
            var report = new BuildReport();
            var byId = BuildNpcIndex(out var displayNames, out var sharedTrees);
            var touchedTrees = new List<DialogTree>();

            foreach (var file in csvFiles ?? Array.Empty<string>())
            {
                if (!File.Exists(file)) { report.warnings.Add("Нет файла: " + file); continue; }
                var rows = ParseCsv(File.ReadAllText(file, Encoding.UTF8));
                foreach (var row in rows)
                {
                    report.rowsTotal++;
                    string npcId = Get(row, "npcId").Trim();
                    if (string.IsNullOrEmpty(npcId)) { report.warnings.Add(file + ": пустой npcId, строка пропущена"); continue; }
                    if (!string.IsNullOrEmpty(onlyNpcId) && !string.Equals(npcId, onlyNpcId, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!byId.TryGetValue(npcId, out var npc))
                    {
                        report.warnings.Add($"NPC '{npcId}' не найден в пуле ({file})");
                        continue;
                    }

                    string kinNameRaw = Get(row, "kinName").Trim();
                    bool kinIsNew = kinNameRaw.StartsWith("NEW:");
                    string kinName = kinIsNew ? kinNameRaw.Substring(4).Trim() : kinNameRaw;
                    if (!string.IsNullOrEmpty(kinName) && !kinIsNew && !displayNames.Contains(kinName) && byId.Keys.All(k => !string.Equals(k, kinName, StringComparison.OrdinalIgnoreCase)))
                    {
                        report.unresolvedKin.Add($"{npcId}: kin '{kinName}' нет в пуле");
                        report.warnings.Add($"{npcId}: kinName '{kinName}' не найден среди displayName пула");
                    }
                    if (kinIsNew && !string.IsNullOrEmpty(kinName)) report.newCharacters.Add($"{npcId}: NEW '{kinName}' ({Get(row, "kinRelation")} / {Get(row, "kinPlace")})");

                    bool changed = ApplyRow(npc, row, apply, touchedTrees, report, sharedTrees);
                    if (changed) report.rowsApplied++;
                }
            }

            if (apply && touchedTrees.Count > 0) RegisterInQuestDatabase(touchedTrees);
            if (apply) AssetDatabase.SaveAssets();
            return report;
        }

        private static bool ApplyRow(NpcDefinition npc, Dictionary<string, string> row, bool apply, List<DialogTree> touchedTrees, BuildReport report, HashSet<DialogTree> sharedTrees)
        {
            string story = Get(row, "story").Trim();
            string kinText = Get(row, "kinText").Trim();
            string hookText = Get(row, "hookText").Trim();
            string greetingNew = Get(row, "greetingNew").Trim();
            if (string.IsNullOrEmpty(story) && string.IsNullOrEmpty(kinText) && string.IsNullOrEmpty(hookText) && string.IsNullOrEmpty(greetingNew))
            {
                report.warnings.Add(npc.npcId + ": пустые story/kin/hook/greetingNew");
                return false;
            }

            DialogTree tree = npc.defaultDialogTree;
            if (tree != null && sharedTrees != null && sharedTrees.Contains(tree))
            {
                // Общее дерево на нескольких NPC (напр. MiraDefault у Миры и Зипуна): ветки одного попадут другому.
                report.warnings.Add(npc.npcId + ": defaultDialogTree общий с другим NPC (" + tree.name + ") — пропуск, нужно своё дерево");
                return false;
            }
            bool created = false;
            if (tree == null)
            {
                if (!apply) return true; // dry-run: дерево только создалось бы
                tree = CreateTreeFor(npc, row, greetingNew);
                created = true;
                report.treesCreated++;
            }

            var nodes = tree.nodes != null ? new List<DialogueNode>(tree.nodes) : new List<DialogueNode>();
            DialogueNode root = FindRoot(tree, nodes);
            if (root == null)
            {
                report.warnings.Add(npc.npcId + ": в дереве нет корневой ноды, пропуск");
                return false;
            }

            bool changed = created;
            var edges = root.edges != null ? new List<DialogueEdge>(root.edges) : new List<DialogueEdge>();

            void AddBranch(string nodeId, string edgeLabel, string text)
            {
                if (string.IsNullOrEmpty(text)) return;
                var existing = nodes.FirstOrDefault(n => n != null && n.nodeId == nodeId);
                if (existing == null)
                {
                    nodes.Add(MakeNode(nodeId, npc, text, root.nodeId));
                    report.nodesAdded++;
                    changed = true;
                }
                else if ((existing.text ?? "") != text)
                {
                    if (apply) existing.text = text; // правка текста после ревизии: перезаписываем ноду (не в dry-run!)
                    changed = true;
                }
                if (edges.All(e => e != null && e.targetNodeId != nodeId))
                {
                    edges.Add(new DialogueEdge { label = edgeLabel, targetNodeId = nodeId, hideIfUnavailable = true });
                    changed = true;
                }
            }

            AddBranch(StoryNode, "Расскажи о себе", story);
            AddBranch(KinNode, "А родня у тебя есть?", kinText);
            AddBranch(HookNode, "Что слышно?", hookText);

            if (!changed) return false;
            if (!apply) return true; // dry-run: дерево не мутируем (иначе узлы оседают в памяти редактора)
            root.edges = edges.ToArray();
            tree.nodes = nodes.ToArray();
            EditorUtility.SetDirty(tree);
            if (created)
            {
                npc.defaultDialogTree = tree;
                EditorUtility.SetDirty(npc);
            }
            if (!touchedTrees.Contains(tree)) touchedTrees.Add(tree);
            if (!created) report.treesUpdated++;
            return true;
        }

        private static DialogTree CreateTreeFor(NpcDefinition npc, Dictionary<string, string> row, string greetingNew)
        {
            string npcPath = AssetDatabase.GetAssetPath(npc).Replace("\\", "/");
            string folder = FolderUnderNpcs(npcPath);
            string dir = DialogsRoot + "/" + folder;
            EnsureFolder(dir);
            string assetPath = dir + "/dlg_" + npc.npcId + ".asset";
            var tree = AssetDatabase.LoadAssetAtPath<DialogTree>(assetPath) ?? ScriptableObject.CreateInstance<DialogTree>();
            tree.treeId = "dlg_" + npc.npcId;
            string farm = Get(row, "farmCode").Trim();
            tree.displayName = npc.displayName + (string.IsNullOrEmpty(farm) ? "" : " (" + farm + ")");
            tree.rootNodeId = "greeting";

            string greetingText = !string.IsNullOrEmpty(greetingNew) ? greetingNew : npc.greetingText;
            if (!string.IsNullOrEmpty(greetingNew) && npc.greetingText != greetingNew)
            {
                npc.greetingText = greetingNew; // толпа без дерева живёт ещё и fallback-ом QuestServer (T-Q28)
                EditorUtility.SetDirty(npc);
            }
            var greeting = MakeNode("greeting", npc, greetingText, "greeting");
            greeting.edges = new[]
            {
                new DialogueEdge { label = "До свидания", targetNodeId = "", hideIfUnavailable = true,
                    action = new DialogueAction { type = DialogueActionType.EndConversation } }
            };
            tree.nodes = new[] { greeting };

            if (AssetDatabase.LoadAssetAtPath<DialogTree>(assetPath) == null)
                AssetDatabase.CreateAsset(tree, assetPath);
            EditorUtility.SetDirty(tree);
            return tree;
        }

        private static DialogueNode MakeNode(string nodeId, NpcDefinition npc, string text, string rootNodeId)
        {
            var node = new DialogueNode
            {
                nodeId = nodeId,
                speaker = new SpeakerRef { speakerKind = SpeakerRef.Kind.Npc, refId = npc.npcId, speakerNpc = npc },
                text = text ?? "",
                portraitEmotion = "neutral",
                edges = Array.Empty<DialogueEdge>(),
                onEnterActions = Array.Empty<DialogueAction>()
            };
            if (nodeId != "greeting")
            {
                node.edges = new[]
                {
                    new DialogueEdge { label = "Понятно", targetNodeId = rootNodeId, hideIfUnavailable = true },
                    new DialogueEdge { label = "До свидания", targetNodeId = "", hideIfUnavailable = true,
                        action = new DialogueAction { type = DialogueActionType.EndConversation } }
                };
            }
            return node;
        }

        private static DialogueNode FindRoot(DialogTree tree, List<DialogueNode> nodes)
        {
            var byId = nodes.FirstOrDefault(n => n != null && n.nodeId == tree.rootNodeId);
            if (byId != null) return byId;
            return nodes.FirstOrDefault(n => n != null && n.nodeId == "greeting") ?? nodes.FirstOrDefault(n => n != null);
        }

        private static void RegisterInQuestDatabase(List<DialogTree> trees)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:QuestDatabase"))
            {
                var db = AssetDatabase.LoadAssetAtPath<QuestDatabase>(AssetDatabase.GUIDToAssetPath(guid));
                if (db == null) continue;
                var list = db.dialogTrees != null ? new List<DialogTree>(db.dialogTrees) : new List<DialogTree>();
                int before = list.Count;
                foreach (var t in trees) if (t != null && !list.Contains(t)) list.Add(t);
                if (list.Count != before)
                {
                    db.dialogTrees = list.ToArray();
                    EditorUtility.SetDirty(db);
                }
            }
        }

        private static Dictionary<string, NpcDefinition> BuildNpcIndex(out HashSet<string> displayNames, out HashSet<DialogTree> sharedTrees)
        {
            var map = new Dictionary<string, NpcDefinition>(StringComparer.OrdinalIgnoreCase);
            displayNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var treeRefs = new Dictionary<DialogTree, int>();
            foreach (var guid in AssetDatabase.FindAssets("t:NpcDefinition"))
            {
                var npc = AssetDatabase.LoadAssetAtPath<NpcDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (npc == null || string.IsNullOrEmpty(npc.npcId)) continue;
                if (!map.ContainsKey(npc.npcId)) map.Add(npc.npcId, npc);
                if (!string.IsNullOrEmpty(npc.displayName)) displayNames.Add(npc.displayName.Trim());
                if (npc.defaultDialogTree != null)
                    treeRefs[npc.defaultDialogTree] = treeRefs.TryGetValue(npc.defaultDialogTree, out var c) ? c + 1 : 1;
            }
            sharedTrees = new HashSet<DialogTree>();
            foreach (var kv in treeRefs) if (kv.Value > 1) sharedTrees.Add(kv.Key);
            return map;
        }

        private static string FolderUnderNpcs(string assetPath)
        {
            const string marker = "/Npcs/";
            int i = assetPath.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return "Crowd";
            string rest = assetPath.Substring(i + marker.Length);
            int s = rest.IndexOf('/');
            if (s < 0) return "Named";
            string f = rest.Substring(0, s);
            return string.IsNullOrEmpty(f) ? "Named" : f;
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = Path.GetDirectoryName(assetPath)?.Replace("\\", "/");
            string leaf = Path.GetFileName(assetPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            if (!string.IsNullOrEmpty(parent)) AssetDatabase.CreateFolder(parent, leaf);
        }

        private static string Get(Dictionary<string, string> row, string col)
            => row != null && row.TryGetValue(col, out var v) && v != null ? v : "";

        // --- Минимальный RFC4180-парсер (кавычки, запятые, переводы строк внутри полей) ---
        private static List<Dictionary<string, string>> ParseCsv(string text)
        {
            var rows = new List<Dictionary<string, string>>();
            var table = ParseCsvTable(text);
            if (table.Count == 0) return rows;
            var header = table[0].Select(h => h.Trim()).ToArray();
            for (int i = 1; i < table.Count; i++)
            {
                if (table[i].Length == 1 && string.IsNullOrWhiteSpace(table[i][0])) continue;
                var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int c = 0; c < header.Length && c < table[i].Length; c++) row[header[c]] = table[i][c];
                rows.Add(row);
            }
            return rows;
        }

        private static List<string[]> ParseCsvTable(string text)
        {
            var table = new List<string[]>();
            var row = new List<string>();
            var field = new StringBuilder();
            bool inQuotes = false;
            void EndField() { row.Add(field.ToString()); field.Clear(); }
            void EndRow() { EndField(); table.Add(row.ToArray()); row.Clear(); }
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (inQuotes)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                        else inQuotes = false;
                    }
                    else field.Append(ch);
                }
                else if (ch == '"') inQuotes = true;
                else if (ch == ',') EndField();
                else if (ch == '\n') EndRow();
                else if (ch != '\r') field.Append(ch);
            }
            if (field.Length > 0 || row.Count > 0) EndRow();
            return table;
        }
    }
}
#endif
