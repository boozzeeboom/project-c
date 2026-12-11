#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using ProjectC.AI;
using ProjectC.Combat;
using ProjectC.Dialogue;
using ProjectC.Items;
using ProjectC.PeacefulShip.Crew;
using ProjectC.Quests;
using ProjectC.Ship;

namespace ProjectC.EditorTools.Npc
{
    /// <summary>
    /// T-CAPTAIN01: единый инструмент настройки капитанов кораблей.
    ///
    /// 1) Визуал: каждому captain-префабу ставится модель пилота из
    ///    Assets/Generated_Models_Rigged_NPC/01_Characters/Pilots (мужская/женская по полу).
    /// 2) Лут: LootTable с гарантированным ключом своего корабля + привязка к NpcTarget.
    /// 3) Диалог: DialogTree на каждого капитана + NpcDefinition.defaultDialogTree,
    ///    реестр QuestDatabase пополняется авто-сканером.
    /// 4) Проверка: палубный навмеш, якоря CrewAnchors, ShipDeckNav/ShipCrewSpawner.
    ///
    /// Меню: ProjectC → NPC → Captains.
    /// </summary>
    public static class CaptainSetupTool
    {
        private const string CaptainsDir = "Assets/_Project/Prefabs/NPC/Ships/Captains";
        private const string DefinitionsDir = "Assets/_Project/Quests/Data/Npcs/Ships";
        private const string DialogsDir = "Assets/_Project/Quests/Data/Dialogs/Captains";
        private const string LootDir = "Assets/_Project/Resources/Loot/Captains";
        private const string AnimationDir = "Assets/_Project/Animation/NPC";
        private const string PilotModelRoot = "Assets/Generated_Models_Rigged_NPC/01_Characters/Pilots";
        private const string ReportPath = "docs/dev/CAPTAINS_SETUP_REPORT.md";

        private const string MaleControllerPath = AnimationDir + "/CaptainNpc_Male.controller";
        private const string FemaleControllerPath = AnimationDir + "/CaptainNpc_Female.controller";

        private const string MaleIdle = "Assets/Kevin Iglesias/Human Animations/Animations/Male/Idles/HumanM@Idle01.fbx";
        private const string MaleWalk = "Assets/Kevin Iglesias/Human Animations/Animations/Male/Movement/Walk/HumanM@Walk01_Forward.fbx";
        private const string MaleAttack = "Assets/Kevin Iglesias/Human Animations/Animations/Male/Combat/1H/HumanM@Attack1H01_R.fbx";
        private const string MaleDeath = "Assets/Kevin Iglesias/Human Animations/Animations/Male/Combat/HumanM@Death01.fbx";

        private const string FemaleIdle = "Assets/Kevin Iglesias/Human Animations/Animations/Female/Idles/HumanF@Idle01.fbx";
        private const string FemaleWalk = "Assets/Kevin Iglesias/Human Animations/Animations/Female/Movement/Walk/HumanF@Walk01_Forward.fbx";
        private const string FemaleAttack = "Assets/Kevin Iglesias/Human Animations/Animations/Female/Combat/1H/HumanF@Attack1H01_R.fbx";
        private const string FemaleDeath = "Assets/Kevin Iglesias/Human Animations/Animations/Female/Combat/HumanF@Death01.fbx";

        private sealed class CaptainRow
        {
            public string Slug;
            public string ShipName;
            public string ShipPrefab;
            public string KeyItem;
            public string ModelFolder;
            public bool Female;
            public string DisplayName;

            public string CaptainName => Slug + "_Captain";
            public string CaptainPrefab => CaptainsDir + "/" + CaptainName + ".prefab";
            public string DefinitionPath => DefinitionsDir + "/" + CaptainName + ".asset";
            public string LootPath => LootDir + "/Loot_" + CaptainName + ".asset";
            public string DialogPath => DialogsDir + "/dlg_captain_" + Slug + ".asset";
            public string TreeId => "dlg_captain_" + Slug;
            public string ModelPath => PilotModelRoot + "/" + ModelFolder + "/" + ModelFolder + "_Rigged_NPC_Humanoid.fbx";
        }

        private static readonly CaptainRow[] Rows =
        {
            Row("albatros", "Альбатрос", "Male_Composite", false),
            Row("bereg", "Берег", "Male_SteelFull", false),
            Row("citadel", "Цитадель", "Winter_Male_Himalayan", false),
            Row("gigant", "Гигант", "Winter_Male_Himalayan", false),
            Row("letuchiy", "Летучий", "Male_VioletJacket", false),
            Row("lorein", "Лорейн", "Female_VioletJacket", true),
            Row("mastodont", "Мастодонт", "Winter_Male_Andean", false),
            Row("npc_reference_ship", "NPC Reference Ship", "Male_Stripped", false, "Ключ корабля «Ship_Medium»"),
            Row("olimp", "Олимп", "Male_Composite", false),
            Row("peshchera", "Пещера", "Male_SteelFull", false),
            Row("reka", "Река", "Male_Stripped", false),
            Row("shmel", "Шмель", "Male_VioletJacket", false),
            Row("silfida", "Сильфида", "Female_Composite", true),
            Row("skat", "Скат", "Male_SteelFull", false),
            Row("strannik", "Странник", "Winter_Male_Andean", false),
            Row("torrens", "Торренс", "Male_Composite", false),
            Row("ugolshchik", "Угольщик", "Male_Stripped", false),
            Row("vavilon", "Вавилон", "Winter_Male_Andean", false),
            Row("vetrovorot", "Ветроворот", "Male_VioletJacket", false),
            Row("zhuk", "Жук", "Male_SteelFull", false),
        };

        private static CaptainRow Row(string slug, string shipName, string modelFolder, bool female, string keyItem = null)
        {
            return new CaptainRow
            {
                Slug = slug,
                ShipName = shipName,
                ShipPrefab = "Assets/_Project/Prefabs/Ships/" +
                             (slug == "npc_reference_ship" ? "DONT-DELETE-NPC REFERENCE SHIP" : shipName) + ".prefab",
                KeyItem = "Assets/_Project/Resources/Items/" + (keyItem ?? ("Key_" + shipName)) + ".asset",
                ModelFolder = "PC_Char_Pilot_" + modelFolder + "_APOSE_v01",
                Female = female,
                DisplayName = "Капитан " + shipName
            };
        }

        [MenuItem("ProjectC/NPC/Captains/1. Apply visuals", priority = 401)]
        public static void ApplyVisualsMenu()
        {
            EnsureCaptainControllers();
            var problems = ApplyVisuals();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[CaptainSetup] Visuals: {Rows.Length - problems.Count}/{Rows.Length} OK" +
                      (problems.Count > 0 ? "\n" + string.Join("\n", problems) : string.Empty));
        }

        [MenuItem("ProjectC/NPC/Captains/2. Setup loot", priority = 402)]
        public static void SetupLootMenu()
        {
            var problems = SetupLoot();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[CaptainSetup] Loot: {Rows.Length - problems.Count}/{Rows.Length} OK" +
                      (problems.Count > 0 ? "\n" + string.Join("\n", problems) : string.Empty));
        }

        [MenuItem("ProjectC/NPC/Captains/3. Setup dialogs", priority = 403)]
        public static void SetupDialogsMenu()
        {
            var problems = SetupDialogs();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ProjectC.Quests.Editor.QuestDatabaseAutoDiscover.Rescan();
            Debug.Log($"[CaptainSetup] Dialogs: {Rows.Length - problems.Count}/{Rows.Length} OK" +
                      (problems.Count > 0 ? "\n" + string.Join("\n", problems) : string.Empty));
        }

        [MenuItem("ProjectC/NPC/Captains/4. Verify deck + wiring", priority = 404)]
        public static void VerifyMenu()
        {
            Verify(writeReport: true);
        }

        [MenuItem("ProjectC/NPC/Captains/Apply all (visuals + loot + dialogs)", priority = 405)]
        public static void ApplyAllMenu()
        {
            EnsureCaptainControllers();
            ApplyVisuals();
            SetupLoot();
            SetupDialogs();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ProjectC.Quests.Editor.QuestDatabaseAutoDiscover.Rescan();
            Verify(writeReport: true);
        }

        // ------------------------------------------------------------------ visuals

        private static List<string> ApplyVisuals()
        {
            var problems = new List<string>();
            EnsureFolder(CaptainsDir);

            foreach (var row in Rows)
            {
                if (!File.Exists(row.CaptainPrefab)) { problems.Add(row.Slug + ": нет префаба " + row.CaptainPrefab); continue; }
                if (!File.Exists(row.ModelPath)) { problems.Add(row.Slug + ": нет модели " + row.ModelPath); continue; }

                var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(row.ModelPath);
                var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(row.Female ? FemaleControllerPath : MaleControllerPath);
                if (modelAsset == null) { problems.Add(row.Slug + ": FBX не загрузился " + row.ModelPath); continue; }
                if (controller == null) { problems.Add(row.Slug + ": нет контроллера " + (row.Female ? FemaleControllerPath : MaleControllerPath)); continue; }

                var root = PrefabUtility.LoadPrefabContents(row.CaptainPrefab);
                try
                {
                    var oldVisual = root.transform.Find("Visual");
                    if (oldVisual != null)
                    {
                        UnityEngine.Object.DestroyImmediate(oldVisual.gameObject);
                        if (root.transform.Find("Visual") != null)
                        {
                            var leftover = root.transform.Find("Visual");
                            leftover.gameObject.SetActive(false);
                            leftover.name = "Visual_Base_Disabled";
                        }
                    }

                    var visualRoot = new GameObject("Visual");
                    visualRoot.transform.SetParent(root.transform, false);
                    visualRoot.transform.localPosition = Vector3.zero;
                    visualRoot.transform.localRotation = Quaternion.identity;
                    visualRoot.transform.localScale = Vector3.one;

                    var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visualRoot.transform);
                    model.name = "Model";
                    model.transform.localPosition = Vector3.zero;
                    model.transform.localRotation = Quaternion.identity;
                    model.transform.localScale = Vector3.one;

                    AlignModelToGround(visualRoot.transform, model);

                    var animator = model.GetComponentInChildren<Animator>(true);
                    if (animator == null)
                    {
                        problems.Add(row.Slug + ": у модели нет Animator");
                    }
                    else
                    {
                        animator.applyRootMotion = false;
                        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                        animator.runtimeAnimatorController = controller;
                    }

                    PrefabUtility.SaveAsPrefabAsset(root, row.CaptainPrefab);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return problems;
        }

        private static void AlignModelToGround(Transform visualRoot, GameObject model)
        {
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;

            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            if (bounds.size.sqrMagnitude <= 0.0001f) return;

            Vector3 a = visualRoot.InverseTransformPoint(bounds.min);
            Vector3 b = visualRoot.InverseTransformPoint(bounds.max);
            float bottom = Mathf.Min(a.y, b.y);
            model.transform.localPosition = new Vector3(0f, -bottom, 0f);
        }

        private static void EnsureCaptainControllers()
        {
            EnsureFolder(AnimationDir);
            EnsureController(FemaleControllerPath, FemaleIdle, FemaleWalk, FemaleAttack, FemaleDeath);
            EnsureController(MaleControllerPath, MaleIdle, MaleWalk, MaleAttack, MaleDeath);
        }

        private static void EnsureController(string path, string idleFbx, string walkFbx, string attackFbx, string deathFbx)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null && HasCaptainParameters(existing)) return;
            if (existing != null) AssetDatabase.DeleteAsset(path);

            var idle = LoadClip(idleFbx);
            var walk = LoadClip(walkFbx);
            if (idle == null || walk == null)
            {
                Debug.LogError($"[CaptainSetup] Не найдены клипы Idle/Walk для {path}");
                return;
            }

            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsAttacking", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
            controller.AddParameter("SkillSpeed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Death", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Surrender", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Skill", AnimatorControllerParameterType.Trigger);

            var sm = controller.layers[0].stateMachine;
            var tree = new BlendTree
            {
                name = "Locomotion",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Speed",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(tree, controller);
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, 1f);

            var loco = sm.AddState("Locomotion", new Vector3(300, 120, 0));
            loco.motion = tree;
            sm.defaultState = loco;

            var deathClip = LoadClip(deathFbx);
            if (deathClip != null)
            {
                var death = sm.AddState("Death", new Vector3(300, 320, 0));
                death.motion = deathClip;
                var anyDeath = sm.AddAnyStateTransition(death);
                anyDeath.hasExitTime = false;
                anyDeath.duration = 0.1f;
                anyDeath.AddCondition(AnimatorConditionMode.If, 0f, "Death");
            }

            var attackClip = LoadClip(attackFbx);
            if (attackClip != null)
            {
                var attack = sm.AddState("Attack", new Vector3(560, 120, 0));
                attack.motion = attackClip;
                var anyAttack = sm.AddAnyStateTransition(attack);
                anyAttack.hasExitTime = false;
                anyAttack.duration = 0.1f;
                anyAttack.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                var back = attack.AddTransition(loco);
                back.hasExitTime = true;
                back.exitTime = 0.9f;
                back.duration = 0.2f;
            }

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
        }

        private static bool HasCaptainParameters(AnimatorController controller)
        {
            bool speed = false, death = false, grounded = false, attacking = false;
            foreach (var p in controller.parameters)
            {
                if (p.name == "Speed") speed = true;
                if (p.name == "Death") death = true;
                if (p.name == "IsGrounded") grounded = true;
                if (p.name == "IsAttacking") attacking = true;
            }
            return speed && death && grounded && attacking;
        }

        private static AnimationClip LoadClip(string fbxPath)
        {
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            {
                if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                    return clip;
            }
            return null;
        }

        // ------------------------------------------------------------------ loot

        private static List<string> SetupLoot()
        {
            var problems = new List<string>();
            EnsureFolder(LootDir);

            foreach (var row in Rows)
            {
                try
                {
                    var keyItem = AssetDatabase.LoadAssetAtPath<ItemData>(row.KeyItem);
                    if (keyItem == null) { problems.Add(row.Slug + ": нет ключа " + row.KeyItem); continue; }

                    var table = AssetDatabase.LoadAssetAtPath<LootTable>(row.LootPath);
                    if (table == null)
                    {
                        table = ScriptableObject.CreateInstance<LootTable>();
                        AssetDatabase.CreateAsset(table, row.LootPath);
                    }

                    if (table.entries == null) table.entries = new List<LootEntry>();
                    else table.entries.Clear();
                    if (table.guaranteedItems == null) table.guaranteedItems = new List<ItemData>();
                    else table.guaranteedItems.Clear();
                    table.guaranteedItems.Add(keyItem);
                    table.minCredits = 0;
                    table.maxCredits = 0;
                    EditorUtility.SetDirty(table);

                    var definition = AssetDatabase.LoadAssetAtPath<NpcDefinition>(row.DefinitionPath);
                    if (definition == null) { problems.Add(row.Slug + ": нет NpcDefinition"); continue; }
                    definition.lootTable = table;
                    EditorUtility.SetDirty(definition);
                }
                catch (Exception ex)
                {
                    problems.Add(row.Slug + ": " + ex.GetType().Name + " " + ex.Message);
                    Debug.LogException(ex);
                }
            }

            return problems;
        }

        // ------------------------------------------------------------------ dialogs

        private static List<string> SetupDialogs()
        {
            var problems = new List<string>();
            EnsureFolder(DialogsDir);

            foreach (var row in Rows)
            {
                var definition = AssetDatabase.LoadAssetAtPath<NpcDefinition>(row.DefinitionPath);
                if (definition == null) { problems.Add(row.Slug + ": нет NpcDefinition"); continue; }

                var tree = AssetDatabase.LoadAssetAtPath<DialogTree>(row.DialogPath);
                if (tree == null)
                {
                    tree = ScriptableObject.CreateInstance<DialogTree>();
                    AssetDatabase.CreateAsset(tree, row.DialogPath);
                }

                BuildCaptainTree(tree, definition, row);
                EditorUtility.SetDirty(tree);

                definition.defaultDialogTree = tree;
                definition.interactionRadius = 3f;
                definition.greetingText = "Капитан " + row.ShipName + ": «Добро пожаловать на борт.»";
                EditorUtility.SetDirty(definition);
            }

            return problems;
        }

        private static void BuildCaptainTree(DialogTree tree, NpcDefinition definition, CaptainRow row)
        {
            tree.treeId = row.TreeId;
            tree.displayName = "Капитан " + row.ShipName;
            tree.rootNodeId = "root";
            tree.nodes = new[]
            {
                Node("root", definition, row,
                    "Капитан " + row.ShipName + " стоит у штурвала «" + row.ShipName +
                    "»: «Добро пожаловать на борт. Спрашивай, пока я не поднял паруса.»",
                    Edge("О корабле", "about"),
                    Edge("Чем я могу помочь?", "work"),
                    Edge("До свидания.", "", EndConversation())),

                Node("about", definition, row,
                    "«" + row.ShipName + " держит курс по небесным течениям. Палуба — не место для праздных прогулок: держись поручней и не мешай команде.»",
                    Edge("Ещё вопросы.", "root"),
                    Edge("До свидания.", "", EndConversation())),

                Node("work", definition, row,
                    "«Работа найдётся всегда: палубные обходы, погрузка, вахта у шлюза. Если готов — задержишься на борту дольше обычного.»",
                    Edge("Я помогу, чем смогу.", "thanks", HelpAction(definition)),
                    Edge("Позже.", "root"),
                    Edge("До свидания.", "", EndConversation())),

                Node("thanks", definition, row,
                    "«Вот это разговор. Заходи, когда понадобится место или попутный ветер.»",
                    Edge("До свидания.", "", EndConversation())),
            };
        }

        private static DialogueNode Node(string id, NpcDefinition definition, CaptainRow row, string text, params DialogueEdge[] edges)
        {
            return new DialogueNode
            {
                nodeId = id,
                speaker = new SpeakerRef
                {
                    speakerKind = SpeakerRef.Kind.Npc,
                    refId = definition.npcId,
                    speakerNpc = definition
                },
                text = text,
                portraitEmotion = "neutral",
                edges = edges ?? Array.Empty<DialogueEdge>(),
                onEnterActions = Array.Empty<DialogueAction>()
            };
        }

        private static DialogueEdge Edge(string label, string targetNodeId, DialogueAction action = null)
        {
            return new DialogueEdge
            {
                label = label,
                targetNodeId = targetNodeId,
                action = action,
                conditions = Array.Empty<DialogueCondition>()
            };
        }

        private static DialogueAction EndConversation()
        {
            return new DialogueAction { type = DialogueActionType.EndConversation };
        }

        private static DialogueAction HelpAction(NpcDefinition definition)
        {
            return new DialogueAction
            {
                type = DialogueActionType.AddNpcAttitude,
                npcRef = definition,
                stringParam = definition.npcId,
                intParam = 5
            };
        }

        // ------------------------------------------------------------------ verify

        private static void Verify(bool writeReport)
        {
            var lines = new List<string>();
            var problems = new List<string>();

            lines.Add("# Капитаны кораблей — проверка (T-CAPTAIN01)");
            lines.Add("");
            lines.Add("| Корабль | Модель | Ключ | Диалог | Палубный навмеш | Якорей на меше | Проблемы |");
            lines.Add("|---|---|---|---|---|---|---|");

            foreach (var row in Rows)
            {
                var rowProblems = new List<string>();

                var captainPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(row.CaptainPrefab);
                var definition = AssetDatabase.LoadAssetAtPath<NpcDefinition>(row.DefinitionPath);
                if (captainPrefab == null)
                {
                    rowProblems.Add("нет captain-префаба");
                }
                else
                {
                    var ctrl = captainPrefab.GetComponent<NpcController>();
                    if (ctrl == null || ctrl.Definition != definition) rowProblems.Add("NpcController.Definition");

                    if (definition != null && definition.prefab != captainPrefab)
                        rowProblems.Add("definition.prefab не указывает на captain-префаб");

                    var agent = captainPrefab.GetComponent<NavMeshAgent>();
                    if (agent == null) rowProblems.Add("нет NavMeshAgent");
                    else if (agent.agentTypeID != 0) rowProblems.Add("NavMeshAgent.agentTypeID=" + agent.agentTypeID);
                    if (agent != null && (agent.radius < 0.2f || agent.radius > 1f))
                        rowProblems.Add("NavMeshAgent.radius=" + agent.radius);

                    var visual = captainPrefab.transform.Find("Visual");
                    var model = visual != null ? visual.Find("Model") : null;
                    var skinned = model != null ? model.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
                    var animator = model != null ? model.GetComponentInChildren<Animator>(true) : null;

                    if (skinned == null) rowProblems.Add("визуал: нет SkinnedMeshRenderer");
                    if (animator == null || animator.runtimeAnimatorController == null)
                        rowProblems.Add("визуал: нет Animator/контроллера");

                    var label = captainPrefab.GetComponentInChildren<TextMeshPro>(true);
                    if (label != null && !string.IsNullOrEmpty(row.DisplayName) && label.text != row.DisplayName)
                        rowProblems.Add("нейм-плейт '" + label.text + "'");

                    if (definition == null || definition.lootTable == null)
                        rowProblems.Add("лут: LootTable не назначен");
                }

                bool dialogOk = definition != null && definition.defaultDialogTree != null;
                if (!dialogOk) rowProblems.Add("диалог: defaultDialogTree пуст");

                var manifest = AssetDatabase.LoadAssetAtPath<ShipCrewManifest>(
                    "Assets/_Project/Resources/PeacefulShip/ShipCrewManifest_" + row.Slug + ".asset");
                if (manifest == null) rowProblems.Add("нет ShipCrewManifest");
                else
                {
                    var entry = manifest.members != null
                        ? Array.Find(manifest.members, m => m != null && m.role == ShipCrewRole.Captain)
                        : null;
                    if (entry == null) rowProblems.Add("в манифесте нет Captain");
                    else
                    {
                        if (entry.prefab != captainPrefab) rowProblems.Add("манифест: другой prefab");
                        if (entry.npcDefinition != definition) rowProblems.Add("манифест: другая definition");
                    }
                }

                var shipProblems = new List<string>();
                var deck = CheckShip(row, shipProblems);
                bool referenceOnly = row.Slug == "npc_reference_ship";
                if (!referenceOnly) rowProblems.AddRange(shipProblems);

                lines.Add("| " + row.ShipName + " | " + row.ModelFolder.Replace("PC_Char_Pilot_", "").Replace("_APOSE_v01", "") +
                          " | " + Path.GetFileNameWithoutExtension(row.KeyItem) +
                          " | " + (dialogOk ? "есть" : "нет") +
                          " | " + (referenceOnly ? "reference (не ставится в сцены)" : (deck.NavOk ? "OK" : "НЕТ")) +
                          " | " + (referenceOnly ? "—" : deck.AnchorsOnMesh + "/" + deck.AnchorCount) +
                          " | " + (rowProblems.Count == 0 ? "—" : string.Join("; ", rowProblems)) + " |");

                problems.AddRange(rowProblems.ConvertAll(p => row.Slug + ": " + p));
            }

            lines.Add("");
            lines.Add(problems.Count == 0 ? "Проблем не найдено." : "Проблемы: " + problems.Count);
            foreach (var p in problems) lines.Add("- " + p);

            var report = string.Join("\n", lines);
            Debug.Log("[CaptainSetup] Verify\n" + report);

            if (writeReport)
            {
                EnsureFolder(Path.GetDirectoryName(ReportPath).Replace('\\', '/'));
                File.WriteAllText(ReportPath, report + "\n", new UTF8Encoding(false));
                AssetDatabase.Refresh();
            }
        }

        private sealed class DeckCheck
        {
            public bool NavOk;
            public int AnchorCount;
            public int AnchorsOnMesh;
        }

        private static DeckCheck CheckShip(CaptainRow row, List<string> problems)
        {
            var result = new DeckCheck();
            var ship = AssetDatabase.LoadAssetAtPath<GameObject>(row.ShipPrefab);
            if (ship == null) { problems.Add("нет ship-префаба " + row.ShipPrefab); return result; }

            var deckNav = ship.GetComponent<ShipDeckNav>() ?? ship.GetComponentInChildren<ShipDeckNav>(true);
            if (deckNav == null) { problems.Add("нет ShipDeckNav"); return result; }

            var deckSo = new SerializedObject(deckNav);
            var navData = deckSo.FindProperty("_deckNavMeshData").objectReferenceValue as NavMeshData;
            bool serverOnly = deckSo.FindProperty("_registerServerOnly").boolValue;
            bool underShip = deckSo.FindProperty("_registerUnderShip").boolValue;
            if (navData == null) problems.Add("ShipDeckNav без NavMeshData");
            if (!serverOnly) problems.Add("ShipDeckNav: _registerServerOnly=false");
            if (!underShip) problems.Add("ShipDeckNav: _registerUnderShip=false");

            var surface = ship.GetComponentInChildren<NavMeshSurface>(true);
            if (surface != null)
            {
                if (surface.agentTypeID != 0) problems.Add("NavMeshSurface.agentTypeID=" + surface.agentTypeID);
                if ((surface.layerMask.value & ((1 << 0) | (1 << 6))) != ((1 << 0) | (1 << 6)))
                    problems.Add("NavMeshSurface.layerMask=" + surface.layerMask.value);
                if (surface.enabled) problems.Add("NavMeshSurface включён в префабе");
                if (surface.transform.localPosition.sqrMagnitude > 0.0001f)
                    problems.Add("DeckNavSurface.localPosition=" + surface.transform.localPosition);
            }

            var spawner = ship.GetComponent<ShipCrewSpawner>();
            if (spawner == null) problems.Add("нет ShipCrewSpawner");
            else
            {
                var so = new SerializedObject(spawner);
                var manifest = so.FindProperty("manifest").objectReferenceValue as ShipCrewManifest;
                if (manifest == null) problems.Add("ShipCrewSpawner.manifest пуст");
            }

            var crewRoot = ship.transform.Find("CrewAnchors");
            if (crewRoot == null) { problems.Add("нет CrewAnchors"); return result; }

            var anchorNames = new[] { "CaptainSpawn", "CaptainSeatStand", "Patrol_01", "Patrol_02", "Patrol_03" };
            var anchors = new List<Transform>();
            foreach (var name in anchorNames)
            {
                var anchor = crewRoot.Find(name);
                if (anchor == null) problems.Add("нет якоря " + name);
                else anchors.Add(anchor);
            }

            result.AnchorCount = anchorNames.Length;
            result.NavOk = navData != null && serverOnly && underShip && surface != null;
            if (navData == null) return result;

            var instance = NavMesh.AddNavMeshData(navData, Vector3.zero, Quaternion.identity);
            try
            {
                foreach (var anchor in anchors)
                {
                    Vector3 local = crewRoot.localPosition + anchor.localPosition;
                    if (NavMesh.SamplePosition(local, out var hit, 1.5f, NavMesh.AllAreas) &&
                        Vector3.Distance(hit.position, local) <= 0.6f)
                        result.AnchorsOnMesh++;
                }

                var seat = ship.transform.Find("PilotSeat");
                var spawn = crewRoot.Find("CaptainSpawn");
                if (seat != null && spawn != null)
                {
                    float xz = Vector2.Distance(new Vector2(seat.position.x, seat.position.z),
                                                new Vector2(spawn.position.x, spawn.position.z));
                    if (xz > 3f) problems.Add("CaptainSpawn в " + xz.ToString("F1") + " м от PilotSeat");
                }
            }
            finally
            {
                NavMesh.RemoveNavMeshData(instance);
            }

            return result;
        }

        // ------------------------------------------------------------------ utils

        private static void EnsureFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
#endif
