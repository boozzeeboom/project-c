// T-NPC-QUESTS: генератор 900 NPC-квестов из авторских CSV (docs/dev/npc_quests).
// Читает quest_manifest.csv + quests_slice_*.csv, создаёт/обновляет:
//   - QuestDefinition (Data/Quests/NPCPool/npcq_*.asset): стадии, цели, награды (credits + rep + INT), пререквизиты;
//   - ItemData квестовых предметов (Resources/Items/QuestItems/item_<questId>.asset) + регистрация в ItemRegistry;
//   - ветки в существующих DialogTree NPC (префикс nodeId nq_): offer/accept, контакты, сдача (верный/неверный ответ),
//     свидетель-ловушка (Active/Completed); повторный запуск идемпотентен (снимает старые nq_* и добавляет заново);
//   - NpcDefinition.questOfferRefs / questTurnInRefs (+ legacy строки questOffers/questTurnIns);
//   - QuestDatabase.quests.
// Меню: Tools/Project C/Quests/Build NPC Quests From CSV  и  Validate NPC Quests.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using ProjectC.Dialogue;
using ProjectC.Factions;
using ProjectC.Items;
using ProjectC.Quests;
using ProjectC.Ship;

namespace ProjectC.Quests.Editor
{
    public static class NpcQuestBuilder
    {
        public const string SourceFolder = "docs/dev/npc_quests";
        public const string ManifestFile = "docs/dev/npc_quests/quest_manifest.csv";
        private const string QuestFolder = "Assets/_Project/Quests/Data/Quests/NPCPool";
        private const string ItemFolder = "Assets/_Project/Resources/Items/QuestItems";
        private const string ItemRegistryPath = "Assets/_Project/Resources/Items/Data/ItemRegistry.asset";
        private const string IconSourcePath = "Assets/_Project/Resources/Items/Q001/item_q001_sealed_note.asset";
        private const string NodePrefix = "nq_";
        private const string QuestIdPrefix = "npcq_";

        private static readonly string[] ContentColumns =
        {
            "title", "description", "offerText", "acceptText",
            "stage1Desc", "contact1Text", "stage2Desc", "contact2Text",
            "stage3Desc", "contact3Text", "stage4Desc", "contact4Text",
            "turnInText", "correctOption", "wrongOption", "failTurnInText", "doneText",
            "witnessOption", "witnessFailText", "itemName", "itemDescription"
        };

        public class BuildReport
        {
            public int manifestRows;
            public int contentRows;
            public int questsCreated;
            public int questsUpdated;
            public int itemsCreated;
            public int itemsUpdated;
            public int registryEntriesAdded;
            public int npcRefsUpdated;
            public int treesTouched;
            public int nodesRemoved;
            public int nodesAdded;
            public int edgesAdded;
            public List<string> errors = new List<string>();
            public List<string> warnings = new List<string>();
            public bool Ok => errors.Count == 0;
        }

        [MenuItem("Tools/Project C/Quests/Build NPC Quests From CSV", priority = 106)]
        public static void BuildAllMenu()
        {
            var r = Build(apply: true);
            var sb = new StringBuilder();
            sb.AppendLine("T-NPC-QUESTS build report");
            sb.AppendLine($"manifestRows={r.manifestRows} contentRows={r.contentRows} questsCreated={r.questsCreated} questsUpdated={r.questsUpdated}");
            sb.AppendLine($"itemsCreated={r.itemsCreated} itemsUpdated={r.itemsUpdated} registryEntriesAdded={r.registryEntriesAdded} npcRefsUpdated={r.npcRefsUpdated}");
            sb.AppendLine($"treesTouched={r.treesTouched} nodesRemoved={r.nodesRemoved} nodesAdded={r.nodesAdded} edgesAdded={r.edgesAdded}");
            sb.AppendLine($"errors={r.errors.Count} warnings={r.warnings.Count}");
            if (r.errors.Count > 0)
            {
                sb.AppendLine("\nERRORS:");
                foreach (var e in r.errors) sb.AppendLine("  - " + e);
            }
            if (r.warnings.Count > 0)
            {
                sb.AppendLine("\nWARNINGS:");
                foreach (var w in r.warnings) sb.AppendLine("  - " + w);
            }
            Directory.CreateDirectory(SourceFolder);
            File.WriteAllText(Path.Combine(SourceFolder, "BUILD_REPORT.txt"), sb.ToString(), new UTF8Encoding(true));
            if (r.errors.Count == 0) Debug.Log("[NpcQuestBuilder] OK: " + sb.ToString().Split('\n')[1] + " " + sb.ToString().Split('\n')[2]);
            else Debug.LogError("[NpcQuestBuilder] FAILED:\n" + sb);
        }

        [MenuItem("Tools/Project C/Quests/Validate NPC Quests", priority = 107)]
        public static void ValidateMenu()
        {
            var r = new BuildReport();
            ValidateAllInternal(r);
            var sb = new StringBuilder();
            sb.AppendLine("T-NPC-QUESTS validation report");
            sb.AppendLine($"manifestRows={r.manifestRows} questsTotal={r.questsUpdated} contentRows={r.contentRows}");
            sb.AppendLine($"errors={r.errors.Count} warnings={r.warnings.Count}");
            if (r.errors.Count > 0)
            {
                sb.AppendLine("\nERRORS:");
                foreach (var e in r.errors) sb.AppendLine("  - " + e);
            }
            if (r.warnings.Count > 0)
            {
                sb.AppendLine("\nWARNINGS:");
                foreach (var w in r.warnings) sb.AppendLine("  - " + w);
            }
            File.WriteAllText(Path.Combine(SourceFolder, "VALIDATION_REPORT.txt"), sb.ToString(), new UTF8Encoding(true));
            if (r.errors.Count == 0) Debug.Log("[NpcQuestBuilder] Validate OK: " + sb.ToString().Split('\n')[1]);
            else Debug.LogError("[NpcQuestBuilder] Validate FAILED:\n" + sb);
        }

        // ============================================================
        // Build
        // ============================================================

        public static BuildReport Build(bool apply)
        {
            var report = new BuildReport();
            var manifest = ReadCsvFile(ManifestFile, out var manifestHeader);
            report.manifestRows = manifest.Count;
            if (manifest.Count == 0)
            {
                report.errors.Add("Манифест пуст или не найден: " + ManifestFile);
                return report;
            }

            // Content CSV merge
            var contentByQid = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(SourceFolder))
            {
                var files = Directory.GetFiles(SourceFolder, "quests_slice_*.csv").OrderBy(p => p, StringComparer.Ordinal).ToArray();
                foreach (var f in files)
                {
                    var rows = ReadCsvFile(f, out _);
                    foreach (var row in rows)
                    {
                        string qid = Get(row, "questId").Trim();
                        if (string.IsNullOrEmpty(qid)) { report.errors.Add(Path.GetFileName(f) + ": пустой questId"); continue; }
                        if (contentByQid.ContainsKey(qid)) { report.errors.Add($"Дубль questId в контенте: {qid} ({Path.GetFileName(f)})"); continue; }
                        contentByQid[qid] = row;
                        report.contentRows++;
                    }
                }
            }
            else
            {
                report.errors.Add("Нет папки " + SourceFolder);
            }

            // ---- Validate inputs (content <-> manifest) before mutation ----
            ValidateContent(manifest, contentByQid, report);
            if (report.errors.Count > 0)
            {
                Debug.LogError("[NpcQuestBuilder] Валидация контента не пройдена, сборка отменена. Ошибок: " + report.errors.Count);
                return report;
            }
            if (!apply)
            {
                Debug.Log($"[NpcQuestBuilder] Dry-run OK: manifest={manifest.Count}, content={contentByQid.Count}");
                return report;
            }

            // ---- Load assets ----
            var allQuestsById = new Dictionary<string, QuestDefinition>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in AssetDatabase.FindAssets("t:QuestDefinition"))
            {
                var q = AssetDatabase.LoadAssetAtPath<QuestDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (q != null && !string.IsNullOrEmpty(q.questId) && !allQuestsById.ContainsKey(q.questId))
                    allQuestsById[q.questId] = q;
            }

            var npcsById = new Dictionary<string, NpcDefinition>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in AssetDatabase.FindAssets("t:NpcDefinition"))
            {
                var npc = AssetDatabase.LoadAssetAtPath<NpcDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (npc == null || string.IsNullOrEmpty(npc.npcId)) continue;
                if (!npcsById.ContainsKey(npc.npcId)) npcsById[npc.npcId] = npc;
            }

            var factionsByKey = new Dictionary<string, FactionDefinition>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in AssetDatabase.FindAssets("t:FactionDefinition"))
            {
                var f = AssetDatabase.LoadAssetAtPath<FactionDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (f == null) continue;
                string key = f.EffectiveFactionKey;
                if (!string.IsNullOrEmpty(key) && !factionsByKey.ContainsKey(key)) factionsByKey[key] = f;
            }

            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(ItemRegistryPath);
            if (registry == null)
            {
                var rguid = AssetDatabase.FindAssets("t:ItemRegistry").FirstOrDefault();
                if (!string.IsNullOrEmpty(rguid))
                    registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(AssetDatabase.GUIDToAssetPath(rguid));
            }
            if (registry == null)
            {
                report.errors.Add("ItemRegistry не найден (" + ItemRegistryPath + ")");
                return report;
            }
            var iconSrc = AssetDatabase.LoadAssetAtPath<ItemData>(IconSourcePath);
            Sprite iconSprite = iconSrc != null ? iconSrc.icon : null;

            // item lookup: asset -> id
            var itemIdByAsset = new Dictionary<ItemData, int>();
            var usedItemIds = new HashSet<int>();
            int maxItemId = 0;
            foreach (var e in registry.GetEntries())
            {
                if (e.item != null && !itemIdByAsset.ContainsKey(e.item)) itemIdByAsset[e.item] = e.id;
                usedItemIds.Add(e.id);
                if (e.id > maxItemId) maxItemId = e.id;
            }
            int nextItemId = Mathf.Max(maxItemId + 1, 1);

            var registrySO = new SerializedObject(registry);
            var registryEntriesProp = registrySO.FindProperty("entries");
            if (registryEntriesProp == null)
            {
                report.errors.Add("ItemRegistry: не найдено сериализуемое поле entries");
                return report;
            }
            int registryEntriesAdded = 0;

            EnsureFolder(QuestFolder);
            EnsureFolder(ItemFolder);

            // ---- Pass 1: items for item quests ----
            var itemByQuest = new Dictionary<string, ItemData>(StringComparer.OrdinalIgnoreCase);
            var itemIdByQuest = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in manifest)
            {
                string qid = Get(row, "questId").Trim();
                if (!string.Equals(Get(row, "itemRequired").Trim(), "y", StringComparison.OrdinalIgnoreCase)) continue;
                var content = contentByQid[qid];
                string itemName = Get(content, "itemName").Trim();
                string itemDesc = Get(content, "itemDescription").Trim();
                string itemPath = ItemFolder + "/item_" + qid + ".asset";
                var item = AssetDatabase.LoadAssetAtPath<ItemData>(itemPath);
                if (item == null)
                {
                    item = ScriptableObject.CreateInstance<ItemData>();
                    item.itemName = itemName;
                    item.description = itemDesc;
                    item.itemType = ItemType.Resources;
                    item.icon = iconSprite;
                    item.maxStack = 1;
                    item.weightKg = 0.1f;
                    item.basePrice = 60;
                    AssetDatabase.CreateAsset(item, itemPath);
                    report.itemsCreated++;
                }
                else
                {
                    bool changed = false;
                    if (item.itemName != itemName) { item.itemName = itemName; changed = true; }
                    if (item.description != itemDesc) { item.description = itemDesc; changed = true; }
                    if (item.icon == null && iconSprite != null) { item.icon = iconSprite; changed = true; }
                    if (item.itemType != ItemType.Resources) { item.itemType = ItemType.Resources; changed = true; }
                    if (changed) { EditorUtility.SetDirty(item); report.itemsUpdated++; }
                }
                itemByQuest[qid] = item;

                if (!itemIdByAsset.TryGetValue(item, out int itemId))
                {
                    itemId = nextItemId++;
                    while (usedItemIds.Contains(itemId)) itemId = nextItemId++;
                    usedItemIds.Add(itemId);
                    int idx = registryEntriesProp.arraySize;
                    registryEntriesProp.arraySize = idx + 1;
                    var el = registryEntriesProp.GetArrayElementAtIndex(idx);
                    el.FindPropertyRelative("id").intValue = itemId;
                    el.FindPropertyRelative("item").objectReferenceValue = item;
                    itemIdByAsset[item] = itemId;
                    registryEntriesAdded++;
                }
                itemIdByQuest[qid] = itemId;
            }
            if (registryEntriesAdded > 0)
            {
                registrySO.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(registry);
                report.registryEntriesAdded = registryEntriesAdded;
            }

            // ---- Pass 2: ensure all QuestDefinition assets exist ----
            var questByQid = new Dictionary<string, QuestDefinition>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in manifest)
            {
                string qid = Get(row, "questId").Trim();
                string path = QuestFolder + "/" + qid + ".asset";
                var def = AssetDatabase.LoadAssetAtPath<QuestDefinition>(path);
                if (def == null)
                {
                    def = ScriptableObject.CreateInstance<QuestDefinition>();
                    def.questId = qid;
                    AssetDatabase.CreateAsset(def, path);
                    report.questsCreated++;
                }
                else
                {
                    report.questsUpdated++;
                }
                questByQid[qid] = def;
                allQuestsById[qid] = def;
            }

            // ---- Pass 3: populate QuestDefinitions ----
            foreach (var row in manifest)
            {
                string qid = Get(row, "questId").Trim();
                var def = questByQid[qid];
                var content = contentByQid[qid];
                string guildKey = Get(row, "guildKey").Trim();
                FactionDefinition guildDef = null;
                factionsByKey.TryGetValue(guildKey, out guildDef);
                if (guildDef == null)
                {
                    report.errors.Add($"{qid}: фракция '{guildKey}' не найдена среди FactionDefinition");
                    continue;
                }
                int stageCount = ParseInt(Get(row, "stageCount"), 1);
                string turnInNpcId = Get(row, "turnInNpcId").Trim();
                NpcDefinition turnInNpc = null;
                npcsById.TryGetValue(turnInNpcId, out turnInNpc);
                bool itemQuest = string.Equals(Get(row, "itemRequired").Trim(), "y", StringComparison.OrdinalIgnoreCase);
                ItemData itemData = null;
                int itemId = 0;
                if (itemQuest)
                {
                    itemByQuest.TryGetValue(qid, out itemData);
                    itemIdByQuest.TryGetValue(qid, out itemId);
                }

                def.questId = qid;
                def.displayName = Get(content, "title").Trim();
                def.description = Get(content, "description").Trim();
                def.factionRef = guildDef;
                def.faction = guildDef.factionId;
                def.minReputation = 0;
                def.oneShot = true;
                def.discoverable = true;

                var stages = new List<QuestStage>();
                for (int i = 1; i <= stageCount; i++)
                {
                    string stageId = "s" + i;
                    string type = Get(row, "stage" + i + "Type").Trim();
                    string npcId = Get(row, "stage" + i + "NpcId").Trim();
                    NpcDefinition targetNpc = null;
                    npcsById.TryGetValue(npcId, out targetNpc);
                    string stageDesc = Get(content, "stage" + i + "Desc").Trim();

                    var obj = new QuestObjective
                    {
                        objectiveId = "o" + i,
                        description = stageDesc,
                        requiredQuantity = 1,
                        required = true,
                        optional = false
                    };
                    var onEnter = new List<DialogueAction>();
                    if (string.Equals(type, "TalkToNpc", StringComparison.Ordinal))
                    {
                        obj.objectiveType = QuestObjectiveType.TalkToNpc;
                        obj.targetNpcId = npcId;
                        obj.targetNpc = targetNpc;
                    }
                    else if (string.Equals(type, "DeliverItem", StringComparison.Ordinal))
                    {
                        obj.objectiveType = QuestObjectiveType.DeliverItem;
                        obj.targetNpcId = turnInNpcId;
                        obj.targetNpc = turnInNpc;
                        obj.pickupItem = itemData;
                        obj.itemTradeItemId = itemData != null ? itemData.itemName : "";
                        if (itemData != null)
                        {
                            onEnter.Add(new DialogueAction
                            {
                                type = DialogueActionType.GiveItem,
                                stringParam = itemData.itemName,
                                itemRef = itemData,
                                itemId = itemId,
                                itemType = itemData.itemType,
                                intParam = 1
                            });
                        }
                    }
                    else
                    {
                        report.errors.Add($"{qid}: неизвестный тип стадии {i}: '{type}'");
                    }

                    stages.Add(new QuestStage
                    {
                        stageId = stageId,
                        description = stageDesc,
                        objectives = new[] { obj },
                        onEnterActions = onEnter.ToArray(),
                        onCompleteActions = Array.Empty<DialogueAction>(),
                        nextStageId = i < stageCount ? "s" + (i + 1) : ""
                    });
                }
                def.stages = stages.ToArray();

                var prereqList = new List<QuestPrerequisite>();
                foreach (var pid in SplitSemicolon(Get(row, "prerequisites")))
                {
                    QuestDefinition pdef;
                    questByQid.TryGetValue(pid, out pdef);
                    if (pdef == null) allQuestsById.TryGetValue(pid, out pdef);
                    prereqList.Add(new QuestPrerequisite
                    {
                        type = QuestPrerequisiteType.QuestCompleted,
                        stringParam = pid,
                        requiredQuest = pdef
                    });
                }
                def.prerequisites = prereqList.ToArray();

                def.rewards = new QuestReward
                {
                    credits = ParseInt(Get(row, "rewardCredits"), 0),
                    intelligenceXp = ParseInt(Get(row, "rewardInt"), 0),
                    items = Array.Empty<QuestRewardItem>(),
                    cargoItems = Array.Empty<QuestRewardItem>(),
                    shipModules = Array.Empty<ShipModule>(),
                    unlocks = Array.Empty<QuestRewardUnlock>(),
                    reputation = new[]
                    {
                        new QuestRewardReputation
                        {
                            factionRef = guildDef,
                            faction = guildDef.factionId,
                            value = ParseInt(Get(row, "rewardRep"), 0)
                        }
                    }
                };
                EditorUtility.SetDirty(def);
            }

            // ---- Pass 4: NPC refs ----
            var offerRefs = new Dictionary<NpcDefinition, List<QuestDefinition>>();
            var turnInRefs = new Dictionary<NpcDefinition, List<QuestDefinition>>();
            foreach (var row in manifest)
            {
                string qid = Get(row, "questId").Trim();
                var def = questByQid[qid];
                NpcDefinition giver, turnin;
                if (!npcsById.TryGetValue(Get(row, "giverNpcId").Trim(), out giver) || giver == null) { report.errors.Add($"{qid}: гивер не найден"); continue; }
                if (!npcsById.TryGetValue(Get(row, "turnInNpcId").Trim(), out turnin) || turnin == null) { report.errors.Add($"{qid}: NPC сдачи не найден"); continue; }
                if (!offerRefs.TryGetValue(giver, out var ol)) { ol = new List<QuestDefinition>(); offerRefs[giver] = ol; }
                ol.Add(def);
                if (!turnInRefs.TryGetValue(turnin, out var tl)) { tl = new List<QuestDefinition>(); turnInRefs[turnin] = tl; }
                tl.Add(def);
            }
            var touchedNpcs = new HashSet<NpcDefinition>(offerRefs.Keys);
            foreach (var k in turnInRefs.Keys) touchedNpcs.Add(k);
            foreach (var npc in touchedNpcs)
            {
                bool changed = false;
                List<QuestDefinition> offers = MergeNpcRefs(npc.questOfferRefs, npc.questOffers, allQuestsById, offerRefs.TryGetValue(npc, out var addO) ? addO : null, true);
                if (!SameRefs(npc.questOfferRefs, offers))
                {
                    npc.questOfferRefs = offers.ToArray();
                    npc.questOffers = BuildLegacyIdList(npc.questOffers, offers);
                    changed = true;
                }
                List<QuestDefinition> turnins = MergeNpcRefs(npc.questTurnInRefs, npc.questTurnIns, allQuestsById, turnInRefs.TryGetValue(npc, out var addT) ? addT : null, false);
                if (!SameRefs(npc.questTurnInRefs, turnins))
                {
                    npc.questTurnInRefs = turnins.ToArray();
                    npc.questTurnIns = BuildLegacyIdList(npc.questTurnIns, turnins);
                    changed = true;
                }
                if (changed) { EditorUtility.SetDirty(npc); report.npcRefsUpdated++; }
            }

            // ---- Pass 5: dialog trees ----
            // Load all existing nq_ nodes cleanup + collect working lists per tree.
            var workNodes = new Dictionary<DialogTree, List<DialogueNode>>();
            var workRootEdges = new Dictionary<DialogTree, List<DialogueEdge>>();
            var workRoot = new Dictionary<DialogTree, DialogueNode>();
            var workTouched = new HashSet<DialogTree>();

            List<DialogueNode> GetNodes(DialogTree tree)
            {
                if (workNodes.TryGetValue(tree, out var list)) return list;
                list = new List<DialogueNode>();
                var existingEdges = new List<DialogueEdge>();
                DialogueNode rootNode = null;
                if (tree.nodes != null)
                {
                    foreach (var n in tree.nodes)
                    {
                        if (n == null) continue;
                        if (!string.IsNullOrEmpty(n.nodeId) && n.nodeId.StartsWith(NodePrefix, StringComparison.Ordinal))
                        {
                            report.nodesRemoved++;
                            workTouched.Add(tree);
                            continue;
                        }
                        list.Add(n);
                        if (rootNode == null && n.nodeId == tree.rootNodeId) rootNode = n;
                    }
                }
                if (rootNode == null) rootNode = list.FirstOrDefault(n => n.nodeId == "greeting") ?? list.FirstOrDefault();
                if (rootNode != null && rootNode.edges != null)
                {
                    foreach (var e in rootNode.edges)
                    {
                        if (e == null) continue;
                        if (!string.IsNullOrEmpty(e.targetNodeId) && e.targetNodeId.StartsWith(NodePrefix, StringComparison.Ordinal))
                        {
                            report.nodesRemoved++;
                            workTouched.Add(tree);
                            continue;
                        }
                        existingEdges.Add(e);
                    }
                }
                workNodes[tree] = list;
                workRootEdges[tree] = existingEdges;
                workRoot[tree] = rootNode;
                return list;
            }

            foreach (var row in manifest)
            {
                string qid = Get(row, "questId").Trim();
                var def = questByQid[qid];
                var content = contentByQid[qid];
                string title = Get(content, "title").Trim();
                string giverId = Get(row, "giverNpcId").Trim();
                string turnInId = Get(row, "turnInNpcId").Trim();
                string witnessId = Get(row, "witnessNpcId").Trim();
                FactionDefinition guildDef = factionsByKey[Get(row, "guildKey").Trim()];
                bool itemQuest = string.Equals(Get(row, "itemRequired").Trim(), "y", StringComparison.OrdinalIgnoreCase);
                ItemData itemData = itemQuest ? itemByQuest[qid] : null;
                int itemId = itemQuest ? itemIdByQuest[qid] : 0;
                int failRep = ParseInt(Get(row, "failRepPenalty"), 0);
                int failAtt = ParseInt(Get(row, "failAttitudePenalty"), 0);

                NpcDefinition giver = npcsById[giverId];
                NpcDefinition turnin = npcsById[turnInId];
                NpcDefinition witness = npcsById[witnessId];

                // ----- Giver tree: offer + accept -----
                {
                    var tree = giver.defaultDialogTree;
                    if (tree == null) { report.errors.Add($"{qid}: у гивера {giverId} нет defaultDialogTree"); continue; }
                    var nodes = GetNodes(tree);
                    var root = workRoot[tree];
                    if (root == null) { report.errors.Add($"{qid}: в дереве гивера {giverId} нет корневой ноды"); continue; }
                    workTouched.Add(tree);

                    string offerNodeId = NodePrefix + qid + "_offer";
                    string acceptNodeId = NodePrefix + qid + "_accept";
                    if (nodes.Any(n => n.nodeId == offerNodeId || n.nodeId == acceptNodeId))
                    { report.errors.Add($"{qid}: коллизия nodeId в дереве гивера {giverId}"); continue; }

                    var acceptNode = MakeNode(acceptNodeId, giver, Get(content, "acceptText").Trim(), root.nodeId);
                    var offerNode = MakeNode(offerNodeId, giver, Get(content, "offerText").Trim(), root.nodeId);
                    var offerEdges = new List<DialogueEdge>();
                    offerEdges.Add(MakeEdge("Взяться за дело", acceptNodeId,
                        MakeAction(DialogueActionType.AcceptQuest, qid, def),
                        new[] { MakeCondQuestState(qid, def, QuestStateMirror.Discovered) }));
                    offerEdges.Add(MakeEdge("Позже", root.nodeId, null, null));
                    offerEdges.Add(MakeEdge("До свидания", "", MakeEndAction(), null));
                    offerNode.edges = offerEdges.ToArray();
                    nodes.Add(offerNode);
                    nodes.Add(acceptNode);
                    report.nodesAdded += 2;
                    report.edgesAdded += offerEdges.Count;

                    // root edge -> offer (conditions = prereqs)
                    var self = workRootEdges[tree];
                    var prereqConds = new List<DialogueCondition>();
                    foreach (var pid in SplitSemicolon(Get(row, "prerequisites")))
                    {
                        QuestDefinition pdef;
                        questByQid.TryGetValue(pid, out pdef);
                        prereqConds.Add(new DialogueCondition
                        {
                            type = DialogueConditionType.QuestCompleted,
                            stringParam = pid,
                            requiredQuest = pdef,
                            intParam = 0
                        });
                    }
                    self.Add(MakeEdge("Спросить о деле: " + title, offerNodeId,
                        MakeAction(DialogueActionType.OfferQuest, qid, def),
                        prereqConds.Count > 0 ? prereqConds.ToArray() : null));
                    report.edgesAdded++;
                }

                // ----- Contact nodes (TalkToNpc stages) -----
                int stageCount = ParseInt(Get(row, "stageCount"), 1);
                for (int i = 1; i <= stageCount; i++)
                {
                    string type = Get(row, "stage" + i + "Type").Trim();
                    if (!string.Equals(type, "TalkToNpc", StringComparison.Ordinal)) continue;
                    string contactId = Get(row, "stage" + i + "NpcId").Trim();
                    NpcDefinition contact;
                    if (!npcsById.TryGetValue(contactId, out contact) || contact == null) { report.errors.Add($"{qid}: контакт {contactId} не найден"); continue; }
                    var tree = contact.defaultDialogTree;
                    if (tree == null) { report.errors.Add($"{qid}: у контакта {contactId} нет defaultDialogTree"); continue; }
                    var nodes = GetNodes(tree);
                    var root = workRoot[tree];
                    if (root == null) { report.errors.Add($"{qid}: в дереве контакта {contactId} нет корневой ноды"); continue; }
                    workTouched.Add(tree);

                    string contactNodeId = NodePrefix + qid + "_c" + i;
                    if (nodes.Any(n => n.nodeId == contactNodeId)) { report.errors.Add($"{qid}: коллизия nodeId {contactNodeId}"); continue; }
                    var cn = MakeNode(contactNodeId, contact, Get(content, "contact" + i + "Text").Trim(), root.nodeId);
                    nodes.Add(cn);
                    report.nodesAdded++;
                    workRootEdges[tree].Add(MakeEdge("Спросить о деле: " + title, contactNodeId, null,
                        new[] { MakeCondQuestState(qid, def, QuestStateMirror.Active) }));
                    report.edgesAdded++;
                }

                // ----- Turn-in tree -----
                {
                    var tree = turnin.defaultDialogTree;
                    if (tree == null) { report.errors.Add($"{qid}: у NPC сдачи {turnInId} нет defaultDialogTree"); continue; }
                    var nodes = GetNodes(tree);
                    var root = workRoot[tree];
                    if (root == null) { report.errors.Add($"{qid}: в дереве NPC сдачи {turnInId} нет корневой ноды"); continue; }
                    workTouched.Add(tree);

                    string turninNodeId = NodePrefix + qid + "_turnin";
                    string doneNodeId = NodePrefix + qid + "_done";
                    string failTiNodeId = NodePrefix + qid + "_fail_ti";
                    if (nodes.Any(n => n.nodeId == turninNodeId || n.nodeId == doneNodeId || n.nodeId == failTiNodeId))
                    { report.errors.Add($"{qid}: коллизия nodeId в дереве сдачи {turnInId}"); continue; }

                    var doneNode = MakeNode(doneNodeId, turnin, Get(content, "doneText").Trim(), root.nodeId);
                    var failTiNode = MakeNode(failTiNodeId, turnin, Get(content, "failTurnInText").Trim(), root.nodeId);
                    var failActions = BuildFailActions(qid, def, guildDef, failRep, turnin, failAtt, itemQuest, itemData, itemId, "wrong_answer");
                    failTiNode.onEnterActions = failActions.ToArray();

                    var turninNode = MakeNode(turninNodeId, turnin, Get(content, "turnInText").Trim(), root.nodeId);
                    var tiEdges = new List<DialogueEdge>();
                    tiEdges.Add(MakeEdge(Get(content, "correctOption").Trim(), doneNodeId,
                        MakeAction(DialogueActionType.CompleteObjective, qid, def), null));
                    tiEdges.Add(MakeEdge(Get(content, "wrongOption").Trim(), failTiNodeId, null, null));
                    tiEdges.Add(MakeEdge("Я ещё не готов", root.nodeId, null, null));
                    tiEdges.Add(MakeEdge("До свидания", "", MakeEndAction(), null));
                    turninNode.edges = tiEdges.ToArray();
                    nodes.Add(turninNode);
                    nodes.Add(doneNode);
                    nodes.Add(failTiNode);
                    report.nodesAdded += 3;
                    report.edgesAdded += tiEdges.Count;

                    workRootEdges[tree].Add(MakeEdge("Отчитаться: " + title, turninNodeId, null,
                        new[] { MakeCondQuestState(qid, def, QuestStateMirror.Completed) }));
                    report.edgesAdded++;
                }

                // ----- Witness trap tree -----
                {
                    var tree = witness.defaultDialogTree;
                    if (tree == null) { report.errors.Add($"{qid}: у свидетеля {witnessId} нет defaultDialogTree"); continue; }
                    var nodes = GetNodes(tree);
                    var root = workRoot[tree];
                    if (root == null) { report.errors.Add($"{qid}: в дереве свидетеля {witnessId} нет корневой ноды"); continue; }
                    workTouched.Add(tree);

                    string failWNodeId = NodePrefix + qid + "_fail_w";
                    if (nodes.Any(n => n.nodeId == failWNodeId)) { report.errors.Add($"{qid}: коллизия nodeId {failWNodeId}"); continue; }
                    var failWNode = MakeNode(failWNodeId, witness, Get(content, "witnessFailText").Trim(), root.nodeId);
                    failWNode.onEnterActions = BuildFailActions(qid, def, guildDef, failRep, giver, failAtt, itemQuest, itemData, itemId, "spilled_secret").ToArray();
                    nodes.Add(failWNode);
                    report.nodesAdded++;

                    string witnessOption = Get(content, "witnessOption").Trim();
                    workRootEdges[tree].Add(MakeEdge(witnessOption, failWNodeId, null,
                        new[] { MakeCondQuestState(qid, def, QuestStateMirror.Active) }));
                    workRootEdges[tree].Add(MakeEdge(witnessOption, failWNodeId, null,
                        new[] { MakeCondQuestState(qid, def, QuestStateMirror.Completed) }));
                    report.edgesAdded += 2;
                }
            }

            // save trees
            foreach (var tree in workTouched)
            {
                if (tree == null) continue;
                var nodes = workNodes[tree];
                var root = workRoot[tree];
                if (root == null) continue;
                var edges = workRootEdges[tree];
                root.edges = edges.ToArray();
                tree.nodes = nodes.ToArray();
                EditorUtility.SetDirty(tree);
                report.treesTouched++;
            }

            // ---- Register in QuestDatabase ----
            foreach (var guid in AssetDatabase.FindAssets("t:QuestDatabase"))
            {
                var db = AssetDatabase.LoadAssetAtPath<QuestDatabase>(AssetDatabase.GUIDToAssetPath(guid));
                if (db == null) continue;
                var existing = new List<QuestDefinition>();
                if (db.quests != null)
                {
                    foreach (var q in db.quests)
                    {
                        if (q == null) continue;
                        if (q.questId != null && q.questId.StartsWith(QuestIdPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                        existing.Add(q);
                    }
                }
                foreach (var row in manifest)
                {
                    string qid = Get(row, "questId").Trim();
                    existing.Add(questByQid[qid]);
                }
                // dedupe by questId
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var final = new List<QuestDefinition>();
                foreach (var q in existing)
                    if (q != null && seen.Add(q.questId ?? "")) final.Add(q);
                db.quests = final.ToArray();
                EditorUtility.SetDirty(db);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // ---- Validate after build ----
            var vrep = new BuildReport();
            ValidateAllInternal(vrep);
            report.errors.AddRange(vrep.errors);
            report.warnings.AddRange(vrep.warnings);
            return report;
        }

        // ============================================================
        // Validation of built assets
        // ============================================================

        public static BuildReport ValidateAll()
        {
            var r = new BuildReport();
            ValidateAllInternal(r);
            return r;
        }

        private static void ValidateAllInternal(BuildReport r)
        {
            var manifest = ReadCsvFile(ManifestFile, out _);
            r.manifestRows = manifest.Count;
            var contentByQid = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(SourceFolder))
            {
                foreach (var f in Directory.GetFiles(SourceFolder, "quests_slice_*.csv").OrderBy(p => p))
                {
                    foreach (var row in ReadCsvFile(f, out _))
                    {
                        string qid = Get(row, "questId").Trim();
                        if (!string.IsNullOrEmpty(qid)) contentByQid[qid] = row;
                    }
                }
            }
            r.contentRows = contentByQid.Count;

            var questsById = new Dictionary<string, QuestDefinition>(StringComparer.OrdinalIgnoreCase);
            int npcQuests = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:QuestDefinition"))
            {
                var q = AssetDatabase.LoadAssetAtPath<QuestDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (q == null) continue;
                questsById[q.questId] = q;
                if (!string.IsNullOrEmpty(q.questId) && q.questId.StartsWith(QuestIdPrefix, StringComparison.OrdinalIgnoreCase)) npcQuests++;
            }
            r.questsUpdated = npcQuests;
            if (npcQuests != 900) r.errors.Add($"Ожидалось 900 ассетов npcq_*, найдено {npcQuests}");

            var npcsById = new Dictionary<string, NpcDefinition>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in AssetDatabase.FindAssets("t:NpcDefinition"))
            {
                var npc = AssetDatabase.LoadAssetAtPath<NpcDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (npc != null && !string.IsNullOrEmpty(npc.npcId) && !npcsById.ContainsKey(npc.npcId)) npcsById[npc.npcId] = npc;
            }

            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(ItemRegistryPath);
            if (registry == null)
            {
                var rguid = AssetDatabase.FindAssets("t:ItemRegistry").FirstOrDefault();
                if (!string.IsNullOrEmpty(rguid)) registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(AssetDatabase.GUIDToAssetPath(rguid));
            }
            if (registry == null) { r.errors.Add("ItemRegistry не найден"); return; }

            var treesById = new Dictionary<string, DialogTree>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in AssetDatabase.FindAssets("t:DialogTree"))
            {
                var t = AssetDatabase.LoadAssetAtPath<DialogTree>(AssetDatabase.GUIDToAssetPath(guid));
                if (t == null) continue;
                treesById[!string.IsNullOrEmpty(t.treeId) ? t.treeId : t.name] = t;
            }

            var touchedTrees = new HashSet<DialogTree>();
            var tiers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in manifest)
                tiers[Get(row, "questId").Trim()] = Get(row, "tier").Trim().ToLowerInvariant();

            int low = 0, med = 0, high = 0, itemQuests = 0;
            foreach (var row in manifest)
            {
                string qid = Get(row, "questId").Trim();
                string tier = Get(row, "tier").Trim().ToLowerInvariant();
                if (tier == "low") low++; else if (tier == "medium") med++; else if (tier == "high") high++;
                if (!contentByQid.TryGetValue(qid, out var content)) { r.errors.Add($"{qid}: нет строки контента"); continue; }
                QuestDefinition def;
                if (!questsById.TryGetValue(qid, out def) || def == null) { r.errors.Add($"{qid}: QuestDefinition не найден"); continue; }

                if (string.IsNullOrEmpty(def.displayName) || string.IsNullOrEmpty(def.description))
                    r.errors.Add($"{qid}: пустые displayName/description");
                if (def.stages == null || def.stages.Length == 0) { r.errors.Add($"{qid}: нет стадий"); continue; }
                if (def.GetUnreachableStages().Length > 0) r.errors.Add($"{qid}: недостижимые стадии: {string.Join(",", def.GetUnreachableStages())}");
                if (def.rewards == null) { r.errors.Add($"{qid}: rewards == null"); }
                else
                {
                    if (def.rewards.credits <= 0) r.errors.Add($"{qid}: credits <= 0");
                    if (def.rewards.intelligenceXp <= 0) r.errors.Add($"{qid}: intelligenceXp <= 0");
                    if (def.rewards.reputation == null || def.rewards.reputation.Length == 0 || def.rewards.reputation[0].factionRef == null)
                        r.errors.Add($"{qid}: нет награды репутации гильдии");
                }
                if (!def.oneShot) r.errors.Add($"{qid}: oneShot должен быть true");

                // prereqs
                var expectedPrereqs = SplitSemicolon(Get(row, "prerequisites"));
                var actualPrereqs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (def.prerequisites != null)
                    foreach (var p in def.prerequisites)
                        if (p != null && p.type == QuestPrerequisiteType.QuestCompleted)
                        {
                            string pid = p.requiredQuest != null ? p.requiredQuest.questId : p.stringParam;
                            actualPrereqs.Add(pid ?? "");
                            if (!tiers.ContainsKey(pid ?? "")) r.errors.Add($"{qid}: пререквизит '{pid}' не существует");
                            else
                            {
                                string pt = tiers[pid];
                                if (tier == "medium" && !(pt == "low" || pt == "medium")) r.errors.Add($"{qid}: средний квест ссылается на {pt} '{pid}'");
                                if (tier == "high" && pt != "medium") r.errors.Add($"{qid}: высший квест ссылается на {pt} '{pid}'");
                            }
                        }
                if (actualPrereqs.Count != expectedPrereqs.Count || !expectedPrereqs.All(p => actualPrereqs.Contains(p)))
                    r.errors.Add($"{qid}: пререквизиты не совпадают с манифестом ({string.Join(";", actualPrereqs)} vs {string.Join(";", expectedPrereqs)})");

                // stages & objectives
                int stageCount = ParseInt(Get(row, "stageCount"), 1);
                if (def.stages.Length != stageCount) r.errors.Add($"{qid}: стадий {def.stages.Length}, ожидалось {stageCount}");
                bool itemQuest = string.Equals(Get(row, "itemRequired").Trim(), "y", StringComparison.OrdinalIgnoreCase);
                if (itemQuest) itemQuests++;
                ItemData expectedItem = null; int expectedItemId = 0;
                if (itemQuest)
                {
                    string itemPath = ItemFolder + "/item_" + qid + ".asset";
                    expectedItem = AssetDatabase.LoadAssetAtPath<ItemData>(itemPath);
                    if (expectedItem == null) r.errors.Add($"{qid}: нет ассета предмета " + itemPath);
                    else
                    {
                        if (expectedItem.itemName != Get(content, "itemName").Trim()) r.errors.Add($"{qid}: itemName не совпадает с CSV");
                        if (expectedItem.description != Get(content, "itemDescription").Trim()) r.errors.Add($"{qid}: itemDescription не совпадает с CSV");
                        bool regFound = false;
                        foreach (var e in registry.GetEntries())
                        {
                            if (e.item == expectedItem) { regFound = true; expectedItemId = e.id; break; }
                        }
                        if (!regFound || expectedItemId <= 0) r.errors.Add($"{qid}: предмет не зарегистрирован в ItemRegistry");
                    }
                }

                string turnInNpcId = Get(row, "turnInNpcId").Trim();
                for (int si = 0; si < def.stages.Length && si < stageCount; si++)
                {
                    var st = def.stages[si];
                    if (st == null) { r.errors.Add($"{qid}: stage[{si}] == null"); continue; }
                    string expectedStageId = "s" + (si + 1);
                    if (st.stageId != expectedStageId) r.errors.Add($"{qid}: stageId '{st.stageId}' != '{expectedStageId}'");
                    if (st.objectives == null || st.objectives.Length != 1) { r.errors.Add($"{qid}/{st.stageId}: ожидалась 1 цель"); continue; }
                    var obj = st.objectives[0];
                    string type = Get(row, "stage" + (si + 1) + "Type").Trim();
                    string npcId = Get(row, "stage" + (si + 1) + "NpcId").Trim();
                    if (!obj.required || obj.optional) r.errors.Add($"{qid}/{st.stageId}: цель должна быть required=true, optional=false");
                    if (type == "TalkToNpc")
                    {
                        if (obj.objectiveType != QuestObjectiveType.TalkToNpc) r.errors.Add($"{qid}/{st.stageId}: тип цели не TalkToNpc");
                        if (obj.targetNpc == null || obj.targetNpcId != npcId) r.errors.Add($"{qid}/{st.stageId}: targetNpc не совпадает с {npcId}");
                    }
                    else if (type == "DeliverItem")
                    {
                        if (obj.objectiveType != QuestObjectiveType.DeliverItem) r.errors.Add($"{qid}/{st.stageId}: тип цели не DeliverItem");
                        if (obj.targetNpcId != turnInNpcId || obj.targetNpc == null || obj.targetNpc.npcId != turnInNpcId)
                            r.errors.Add($"{qid}/{st.stageId}: DeliverItem targetNpc должен быть turnInNpc {turnInNpcId}");
                        if (expectedItem != null && obj.pickupItem != expectedItem) r.errors.Add($"{qid}/{st.stageId}: DeliverItem pickupItem != item-ассет");
                        if (obj.requiredQuantity != 1) r.errors.Add($"{qid}/{st.stageId}: DeliverItem qty != 1");
                        bool hasGive = false;
                        if (st.onEnterActions != null)
                            foreach (var a in st.onEnterActions)
                                if (a != null && a.type == DialogueActionType.GiveItem && a.itemRef == expectedItem && a.itemId == expectedItemId && a.intParam == 1 && expectedItemId > 0)
                                    hasGive = true;
                        if (!hasGive) r.errors.Add($"{qid}/{st.stageId}: нет GiveItem(itemRef/itemId/intParam=1) в onEnterActions");
                    }
                    else r.errors.Add($"{qid}/{st.stageId}: неизвестный тип '{type}'");
                }

                // NPC refs
                NpcDefinition giver, turnin, witness;
                npcsById.TryGetValue(Get(row, "giverNpcId").Trim(), out giver);
                npcsById.TryGetValue(turnInNpcId, out turnin);
                npcsById.TryGetValue(Get(row, "witnessNpcId").Trim(), out witness);
                if (giver == null) r.errors.Add($"{qid}: гивер не найден");
                if (turnin == null) r.errors.Add($"{qid}: NPC сдачи не найден");
                if (witness == null) r.errors.Add($"{qid}: свидетель не найден");
                if (giver == null || turnin == null || witness == null) continue;
                if (!giver.GetQuestOfferIds().Contains(qid)) r.errors.Add($"{qid}: гивер {giver.npcId} не содержит квест в questOfferRefs");
                if (!turnin.GetQuestTurnInIds().Contains(qid)) r.errors.Add($"{qid}: NPC сдачи {turnin.npcId} не содержит квест в questTurnInRefs");

                var gt = giver.defaultDialogTree;
                var tt = turnin.defaultDialogTree;
                var wt = witness.defaultDialogTree;
                if (gt == null || tt == null || wt == null) { r.errors.Add($"{qid}: у одного из NPC нет defaultDialogTree"); continue; }
                touchedTrees.Add(gt); touchedTrees.Add(tt); touchedTrees.Add(wt);

                string offerId = NodePrefix + qid + "_offer";
                string acceptId = NodePrefix + qid + "_accept";
                var offerNode = gt.GetNode(offerId);
                var acceptNode = gt.GetNode(acceptId);
                if (offerNode == null) r.errors.Add($"{qid}: нет узла {offerId}");
                if (acceptNode == null) r.errors.Add($"{qid}: нет узла {acceptId}");
                var gRoot = gt.GetNode(gt.rootNodeId);
                if (gRoot == null) r.errors.Add($"{qid}: нет корня дерева гивера");
                else
                {
                    var er = FindEdge(gRoot, offerId);
                    if (er == null) r.errors.Add($"{qid}: у корня гивера нет ребра на offer");
                    else
                    {
                        if (er.action == null || er.action.type != DialogueActionType.OfferQuest || er.action.GetQuestId() != qid)
                            r.errors.Add($"{qid}: ребро offer без действия OfferQuest({qid})");
                        if (expectedPrereqs.Count > 0 && !HasAllCompletedConds(er, expectedPrereqs))
                            r.errors.Add($"{qid}: ребро offer не содержит условий QuestCompleted по всем пререквизитам");
                    }
                }
                if (offerNode != null)
                {
                    var ea = FindEdge(offerNode, acceptId);
                    if (ea == null) r.errors.Add($"{qid}: у offer нет ребра на accept");
                    else
                    {
                        if (ea.action == null || ea.action.type != DialogueActionType.AcceptQuest || ea.action.GetQuestId() != qid)
                            r.errors.Add($"{qid}: ребро accept без AcceptQuest({qid})");
                        if (!HasCond(ea, DialogueConditionType.QuestStateEquals, qid, QuestStateMirror.Discovered, null))
                            r.errors.Add($"{qid}: ребро accept без условия QuestStateEquals(Discovered)");
                    }
                }

                // contacts
                for (int i = 1; i <= stageCount; i++)
                {
                    if (!string.Equals(Get(row, "stage" + i + "Type").Trim(), "TalkToNpc", StringComparison.Ordinal)) continue;
                    string cid = Get(row, "stage" + i + "NpcId").Trim();
                    NpcDefinition contact;
                    if (!npcsById.TryGetValue(cid, out contact) || contact == null) { r.errors.Add($"{qid}: контакт {cid} не найден"); continue; }
                    var ct = contact.defaultDialogTree;
                    if (ct == null) { r.errors.Add($"{qid}: у контакта {cid} нет дерева"); continue; }
                    touchedTrees.Add(ct);
                    string cnid = NodePrefix + qid + "_c" + i;
                    if (ct.GetNode(cnid) == null) r.errors.Add($"{qid}: нет узла контакта {cnid} в дереве {contact.npcId}");
                    var croot = ct.GetNode(ct.rootNodeId);
                    if (croot == null) r.errors.Add($"{qid}: нет корня дерева контакта {contact.npcId}");
                    else
                    {
                        var ec = FindEdge(croot, cnid);
                        if (ec == null) r.errors.Add($"{qid}: у корня контакта {contact.npcId} нет ребра на {cnid}");
                        else if (!HasCond(ec, DialogueConditionType.QuestStateEquals, qid, QuestStateMirror.Active, null))
                            r.errors.Add($"{qid}: ребро контакта {contact.npcId} без условия QuestStateEquals(Active)");
                    }
                }

                // turnin
                string tiId = NodePrefix + qid + "_turnin";
                string doneId = NodePrefix + qid + "_done";
                string failTiId = NodePrefix + qid + "_fail_ti";
                var tiNode = tt.GetNode(tiId);
                if (tiNode == null) r.errors.Add($"{qid}: нет узла {tiId} в дереве сдачи {turnin.npcId}");
                if (tt.GetNode(doneId) == null) r.errors.Add($"{qid}: нет узла {doneId}");
                var failTiNode = tt.GetNode(failTiId);
                if (failTiNode == null) r.errors.Add($"{qid}: нет узла {failTiId}");
                var troot = tt.GetNode(tt.rootNodeId);
                if (troot == null) r.errors.Add($"{qid}: нет корня дерева сдачи");
                else
                {
                    var et = FindEdge(troot, tiId);
                    if (et == null) r.errors.Add($"{qid}: у корня сдачи {turnin.npcId} нет ребра на {tiId}");
                    else if (!HasCond(et, DialogueConditionType.QuestStateEquals, qid, QuestStateMirror.Completed, null))
                        r.errors.Add($"{qid}: ребро сдачи {turnin.npcId} без условия QuestStateEquals(Completed)");
                }
                if (tiNode != null)
                {
                    var ec = FindEdge(tiNode, doneId);
                    if (ec == null || ec.action == null || ec.action.type != DialogueActionType.CompleteObjective || ec.action.GetQuestId() != qid)
                        r.errors.Add($"{qid}: у turnin нет ребра correctOption -> CompleteObjective({qid}) -> done");
                    var ew = FindEdge(tiNode, failTiId);
                    if (ew == null) r.errors.Add($"{qid}: у turnin нет ребра wrongOption -> fail_ti");
                    if (!string.Equals(Get(content, "correctOption").Trim(), SafeLabel(ec), StringComparison.Ordinal))
                        r.errors.Add($"{qid}: correctOption не совпадает с label ребра");
                    if (!string.Equals(Get(content, "wrongOption").Trim(), SafeLabel(ew), StringComparison.Ordinal))
                        r.errors.Add($"{qid}: wrongOption не совпадает с label ребра");
                }
                if (failTiNode != null) CheckFailActions(r, qid + "/fail_ti", failTiNode, giver, turnin, itemQuest, expectedItem, expectedItemId);

                // witness
                string failWId = NodePrefix + qid + "_fail_w";
                var failWNode = wt.GetNode(failWId);
                if (failWNode == null) r.errors.Add($"{qid}: нет узла {failWId} в дереве свидетеля {witness.npcId}");
                var wroot = wt.GetNode(wt.rootNodeId);
                if (wroot == null) r.errors.Add($"{qid}: нет корня дерева свидетеля");
                else
                {
                    int activeEdges = CountRootEdges(wroot, failWId, qid, QuestStateMirror.Active);
                    int completedEdges = CountRootEdges(wroot, failWId, qid, QuestStateMirror.Completed);
                    if (activeEdges < 1) r.errors.Add($"{qid}: у свидетеля {witness.npcId} нет ребра на fail_w с условием Active");
                    if (completedEdges < 1) r.errors.Add($"{qid}: у свидетеля {witness.npcId} нет ребра на fail_w с условием Completed");
                }
                if (failWNode != null) CheckFailActions(r, qid + "/fail_w", failWNode, giver, giver, itemQuest, expectedItem, expectedItemId);
            }

            if (low != 500 || med != 300 || high != 100) r.errors.Add($"Неверная сетка тиров: low={low}, medium={med}, high={high}");
            if (itemQuests != 300) r.errors.Add($"Ожидалось 300 предметных квестов, получено {itemQuests}");

            // Graph checks for touched trees
            int treesUnreachable = 0, dangling = 0, dupNodes = 0;
            foreach (var tree in touchedTrees)
            {
                if (tree == null) continue;
                var ids = new HashSet<string>();
                if (tree.nodes != null)
                    foreach (var n in tree.nodes)
                        if (n != null && !string.IsNullOrEmpty(n.nodeId) && !ids.Add(n.nodeId)) dupNodes++;
                if (tree.GetUnreachableNodes().Length > 0) treesUnreachable++;
                if (tree.nodes != null)
                    foreach (var n in tree.nodes)
                    {
                        if (n == null || n.edges == null) continue;
                        foreach (var e in n.edges)
                            if (e != null && !string.IsNullOrEmpty(e.targetNodeId) && !ids.Contains(e.targetNodeId)) dangling++;
                    }
            }
            if (treesUnreachable > 0) r.errors.Add($"Затронутых деревьев с недостижимыми узлами: {treesUnreachable}");
            if (dangling > 0) r.errors.Add($"Висячих рёбер в затронутых деревьях: {dangling}");
            if (dupNodes > 0) r.errors.Add($"Дублей nodeId в затронутых деревьях: {dupNodes}");

            // QuestDatabase
            foreach (var guid in AssetDatabase.FindAssets("t:QuestDatabase"))
            {
                var db = AssetDatabase.LoadAssetAtPath<QuestDatabase>(AssetDatabase.GUIDToAssetPath(guid));
                if (db == null) continue;
                int nulls = 0, have = 0;
                if (db.quests != null)
                {
                    foreach (var q in db.quests)
                    {
                        if (q == null) { nulls++; continue; }
                        if (!string.IsNullOrEmpty(q.questId) && q.questId.StartsWith(QuestIdPrefix, StringComparison.OrdinalIgnoreCase)) have++;
                    }
                }
                if (nulls > 0) r.errors.Add($"QuestDatabase.quests содержит null: {nulls}");
                if (have != 900) r.errors.Add($"QuestDatabase.quests содержит npcq_*: {have}, ожидалось 900");
            }
        }

        private static void CheckFailActions(BuildReport r, string label, DialogueNode node, NpcDefinition attitudeNpcExpected1, NpcDefinition attitudeNpcExpected2,
            bool itemQuest, ItemData expectedItem, int expectedItemId)
        {
            bool hasFail = false, hasRep = false, hasAtt = false, hasTake = false;
            if (node.onEnterActions != null)
            {
                foreach (var a in node.onEnterActions)
                {
                    if (a == null) continue;
                    if (a.type == DialogueActionType.FailQuest) hasFail = true;
                    if (a.type == DialogueActionType.AddReputation && a.factionRef != null && a.intParam < 0) hasRep = true;
                    if (a.type == DialogueActionType.AddNpcAttitude && (a.npcRef == attitudeNpcExpected1 || a.npcRef == attitudeNpcExpected2) && a.intParam < 0) hasAtt = true;
                    if (a.type == DialogueActionType.TakeItem && a.itemRef == expectedItem && a.itemId == expectedItemId && a.intParam == 1) hasTake = true;
                }
            }
            if (!hasFail) r.errors.Add(label + ": нет FailQuest в onEnterActions");
            if (!hasRep) r.errors.Add(label + ": нет AddReputation(-) в onEnterActions");
            if (!hasAtt) r.errors.Add(label + ": нет AddNpcAttitude(-) в onEnterActions");
            if (itemQuest && !hasTake) r.errors.Add(label + ": нет TakeItem предмета в onEnterActions");
        }

        private static int CountRootEdges(DialogueNode root, string targetId, string qid, QuestStateMirror state)
        {
            int n = 0;
            if (root == null || root.edges == null) return 0;
            foreach (var e in root.edges)
            {
                if (e == null || e.targetNodeId != targetId) continue;
                if (HasCond(e, DialogueConditionType.QuestStateEquals, qid, state, null)) n++;
            }
            return n;
        }

        private static bool HasCond(DialogueEdge e, DialogueConditionType type, string qid, QuestStateMirror state, string stageId)
        {
            if (e == null || e.conditions == null) return false;
            foreach (var c in e.conditions)
            {
                if (c == null || c.type != type) continue;
                if (!string.Equals(c.GetResolvedQuestId(), qid, StringComparison.OrdinalIgnoreCase)) continue;
                if (type == DialogueConditionType.QuestStateEquals && c.questStateParam != state) continue;
                if (type == DialogueConditionType.QuestStageEquals && c.stageIdParam != stageId) continue;
                return true;
            }
            return false;
        }

        private static bool HasAllCompletedConds(DialogueEdge e, List<string> expected)
        {
            if (e == null || e.conditions == null) return expected.Count == 0;
            var got = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in e.conditions)
                if (c != null && c.type == DialogueConditionType.QuestCompleted)
                    got.Add(c.GetResolvedQuestId() ?? "");
            return expected.All(p => got.Contains(p));
        }

        private static DialogueEdge FindEdge(DialogueNode node, string targetId)
        {
            if (node == null || node.edges == null) return null;
            foreach (var e in node.edges)
                if (e != null && e.targetNodeId == targetId) return e;
            return null;
        }

        private static string SafeLabel(DialogueEdge e) => e != null ? (e.label ?? "") : "";

        // ============================================================
        // Content validation
        // ============================================================

        private static void ValidateContent(List<Dictionary<string, string>> manifest, Dictionary<string, Dictionary<string, string>> contentByQid, BuildReport r)
        {
            var manifestIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var itemNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in manifest)
            {
                string qid = Get(row, "questId").Trim();
                if (string.IsNullOrEmpty(qid)) { r.errors.Add("Манифест: пустой questId"); continue; }
                if (!manifestIds.Add(qid)) { r.errors.Add("Манифест: дубль questId " + qid); continue; }
                if (!contentByQid.TryGetValue(qid, out var c)) { r.errors.Add($"Нет строки контента для {qid}"); continue; }
                int stageCount = ParseInt(Get(row, "stageCount"), 1);
                bool itemQuest = string.Equals(Get(row, "itemRequired").Trim(), "y", StringComparison.OrdinalIgnoreCase);

                foreach (var col in new[] { "title", "description", "offerText", "acceptText", "turnInText", "correctOption", "wrongOption", "failTurnInText", "doneText", "witnessOption", "witnessFailText" })
                    if (string.IsNullOrWhiteSpace(Get(c, col))) r.errors.Add($"{qid}: пустое поле {col}");

                string title = Get(c, "title").Trim();
                if (!string.IsNullOrEmpty(title))
                {
                    if (titles.TryGetValue(title, out var other)) r.errors.Add($"{qid}: дубль title '{title}' (уже у {other})");
                    else titles[title] = qid;
                }
                for (int i = 1; i <= 4; i++)
                {
                    string type = i <= stageCount ? Get(row, "stage" + i + "Type").Trim() : "";
                    string sdesc = Get(c, "stage" + i + "Desc").Trim();
                    string ctext = Get(c, "contact" + i + "Text").Trim();
                    if (i <= stageCount)
                    {
                        if (string.IsNullOrEmpty(sdesc)) r.errors.Add($"{qid}: пустое stage{i}Desc");
                        if (type == "TalkToNpc" && string.IsNullOrEmpty(ctext)) r.errors.Add($"{qid}: пустое contact{i}Text для TalkToNpc");
                        if (type == "DeliverItem" && !string.IsNullOrEmpty(ctext)) r.errors.Add($"{qid}: contact{i}Text должен быть пуст для DeliverItem");
                    }
                    else
                    {
                        if (!string.IsNullOrEmpty(sdesc)) r.errors.Add($"{qid}: stage{i}Desc заполнен сверх stageCount");
                        if (!string.IsNullOrEmpty(ctext)) r.errors.Add($"{qid}: contact{i}Text заполнен сверх stageCount");
                    }
                }
                if (itemQuest)
                {
                    string itemName = Get(c, "itemName").Trim();
                    string itemDesc = Get(c, "itemDescription").Trim();
                    if (string.IsNullOrEmpty(itemName)) r.errors.Add($"{qid}: пустое itemName");
                    if (string.IsNullOrEmpty(itemDesc)) r.errors.Add($"{qid}: пустое itemDescription");
                    if (!string.IsNullOrEmpty(itemName))
                    {
                        if (itemNames.TryGetValue(itemName, out var otherItem)) r.errors.Add($"{qid}: дубль itemName '{itemName}' (уже у {otherItem})");
                        else itemNames[itemName] = qid;
                    }
                    string itemGiverId = Get(row, "itemGiverNpcId").Trim();
                    bool mentionsItem = false;
                    for (int i = 1; i <= stageCount; i++)
                    {
                        if (string.Equals(Get(row, "stage" + i + "NpcId").Trim(), itemGiverId, StringComparison.OrdinalIgnoreCase))
                        {
                            string ct = Get(c, "contact" + i + "Text");
                            if (!string.IsNullOrEmpty(itemName) && ct.IndexOf(itemName, StringComparison.OrdinalIgnoreCase) >= 0) mentionsItem = true;
                        }
                        // T-NPC-QUESTS: stageDesc может склонять название предмета
                        // («Отнести пробу…»); точная привязка предмета — в pickupItem/objective.
                        if (string.IsNullOrWhiteSpace(Get(c, "stage" + i + "Desc")))
                            r.errors.Add($"{qid}: пустое stage{i}Desc (DeliverItem)");
                    }
                    if (!string.IsNullOrEmpty(itemName) && !mentionsItem)
                        r.errors.Add($"{qid}: contact*Text у itemGiver ({itemGiverId}) не содержит itemName '{itemName}'");
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(Get(c, "itemName")) || !string.IsNullOrWhiteSpace(Get(c, "itemDescription")))
                        r.errors.Add($"{qid}: itemName/itemDescription должны быть пусты (itemRequired=n)");
                }
            }
            foreach (var kv in contentByQid)
                if (!manifestIds.Contains(kv.Key)) r.errors.Add("Лишний questId в контенте (нет в манифесте): " + kv.Key);
        }

        // ============================================================
        // Helper builders
        // ============================================================

        private static DialogueNode MakeNode(string nodeId, NpcDefinition npc, string text, string rootNodeId)
        {
            return new DialogueNode
            {
                nodeId = nodeId,
                speaker = new SpeakerRef { speakerKind = SpeakerRef.Kind.Npc, refId = npc.npcId, speakerNpc = npc },
                text = text ?? "",
                portraitEmotion = "neutral",
                edges = new[]
                {
                    MakeEdge("Понятно", rootNodeId, null, null),
                    MakeEdge("До свидания", "", MakeEndAction(), null)
                },
                onEnterActions = Array.Empty<DialogueAction>()
            };
        }

        private static DialogueEdge MakeEdge(string label, string targetNodeId, DialogueAction action, DialogueCondition[] conditions)
        {
            return new DialogueEdge
            {
                label = label ?? "",
                targetNodeId = targetNodeId ?? "",
                condition = null,
                conditions = conditions ?? Array.Empty<DialogueCondition>(),
                action = action,
                hideIfUnavailable = true
            };
        }

        private static DialogueAction MakeEndAction() => new DialogueAction { type = DialogueActionType.EndConversation };

        private static DialogueAction MakeAction(DialogueActionType type, string questId, QuestDefinition def)
        {
            return new DialogueAction { type = type, stringParam = questId, questRef = def };
        }

        private static DialogueCondition MakeCondQuestState(string questId, QuestDefinition def, QuestStateMirror state)
        {
            return new DialogueCondition
            {
                type = DialogueConditionType.QuestStateEquals,
                stringParam = questId,
                requiredQuest = def,
                questStateParam = state
            };
        }

        private static List<DialogueAction> BuildFailActions(string qid, QuestDefinition def, FactionDefinition guildDef, int failRep,
            NpcDefinition attitudeNpc, int failAtt, bool itemQuest, ItemData itemData, int itemId, string reason)
        {
            var list = new List<DialogueAction>();
            if (failRep != 0)
            {
                list.Add(new DialogueAction
                {
                    type = DialogueActionType.FailQuest,
                    stringParam = qid,
                    questRef = def,
                    stageIdParam = reason
                });
            }
            else
            {
                list.Add(new DialogueAction { type = DialogueActionType.FailQuest, stringParam = qid, questRef = def, stageIdParam = reason });
            }
            list.Add(new DialogueAction
            {
                type = DialogueActionType.AddReputation,
                factionRef = guildDef,
                factionParam = guildDef != null ? guildDef.factionId : FactionId.None,
                stringParam = guildDef != null ? guildDef.EffectiveFactionKey : "",
                intParam = -Mathf.Abs(failRep)
            });
            list.Add(new DialogueAction
            {
                type = DialogueActionType.AddNpcAttitude,
                npcRef = attitudeNpc,
                stringParam = attitudeNpc != null ? attitudeNpc.npcId : "",
                intParam = -Mathf.Abs(failAtt)
            });
            if (itemQuest && itemData != null)
            {
                list.Add(new DialogueAction
                {
                    type = DialogueActionType.TakeItem,
                    stringParam = itemData.itemName,
                    itemRef = itemData,
                    itemId = itemId,
                    itemType = itemData.itemType,
                    intParam = 1
                });
            }
            return list;
        }

        private static List<QuestDefinition> MergeNpcRefs(QuestDefinition[] currentRefs, string[] legacyIds,
            Dictionary<string, QuestDefinition> allQuests, List<QuestDefinition> add, bool isOffer)
        {
            var list = new List<QuestDefinition>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (currentRefs != null)
            {
                foreach (var q in currentRefs)
                {
                    if (q == null) continue;
                    if (!string.IsNullOrEmpty(q.questId) && q.questId.StartsWith(QuestIdPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (seen.Add(q.questId ?? "")) list.Add(q);
                }
            }
            if (list.Count == 0 && legacyIds != null)
            {
                foreach (var id in legacyIds)
                {
                    if (string.IsNullOrEmpty(id)) continue;
                    if (id.StartsWith(QuestIdPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (allQuests.TryGetValue(id, out var q) && q != null && seen.Add(id)) list.Add(q);
                }
            }
            if (add != null)
                foreach (var q in add)
                    if (q != null && seen.Add(q.questId ?? "")) list.Add(q);
            return list;
        }

        private static bool SameRefs(QuestDefinition[] current, List<QuestDefinition> desired)
        {
            if (current == null) return desired.Count == 0;
            var cur = current.Where(x => x != null).Select(x => x.questId).ToList();
            return cur.Count == desired.Count && cur.SequenceEqual(desired.Select(x => x.questId));
        }

        private static string[] BuildLegacyIdList(string[] current, List<QuestDefinition> desired)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (current != null)
                foreach (var id in current)
                    if (!string.IsNullOrEmpty(id) && !id.StartsWith(QuestIdPrefix, StringComparison.OrdinalIgnoreCase) && seen.Add(id)) list.Add(id);
            foreach (var q in desired)
                if (q != null && !string.IsNullOrEmpty(q.questId) && seen.Add(q.questId)) list.Add(q.questId);
            return list.ToArray();
        }

        // ============================================================
        // CSV / utility
        // ============================================================

        private static List<Dictionary<string, string>> ReadCsvFile(string path, out string[] header)
        {
            header = Array.Empty<string>();
            if (!File.Exists(path)) return new List<Dictionary<string, string>>();
            var table = ParseCsvTable(File.ReadAllText(path, Encoding.UTF8));
            var rows = new List<Dictionary<string, string>>();
            if (table.Count == 0) return rows;
            header = table[0].Select(h => h.Trim()).ToArray();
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
            if (table.Count > 0 && table[0].Length > 0) table[0][0] = table[0][0].TrimStart('\uFEFF');
            return table;
        }

        private static string Get(Dictionary<string, string> row, string col)
            => row != null && row.TryGetValue(col, out var v) && v != null ? v : "";

        private static int ParseInt(string s, int def)
            => int.TryParse((s ?? "").Trim(), out var v) ? v : def;

        private static List<string> SplitSemicolon(string s)
        {
            var res = new List<string>();
            if (string.IsNullOrWhiteSpace(s)) return res;
            foreach (var part in s.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = part.Trim();
                if (!string.IsNullOrEmpty(p)) res.Add(p);
            }
            return res;
        }

        private static void EnsureFolder(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder)) return;
            string parent = Path.GetDirectoryName(assetFolder)?.Replace("\\", "/");
            string leaf = Path.GetFileName(assetFolder);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            if (!string.IsNullOrEmpty(parent)) AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
