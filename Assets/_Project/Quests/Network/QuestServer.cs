// T-Q05: QuestServer — server-side NetworkBehaviour hub for NPC+Quest+Reputation+Dialogue.
// См. docs/NPC_quests/02_V2_ARCHITECTURE.md §2.4, contract: ContractServer.cs (reused pattern).
//
// T-Q05 scope:
//   - NetworkBehaviour skeleton (Instance singleton, OnNetworkSpawn/Despawn).
//   - QuestDatabase SO ref (T-Q09 fills it, T-Q05 just consumes the array).
//   - All RPCs declared (RequestTalkToNpc, RequestAdvanceDialogue, RequestAcceptQuest,
//     RequestTurnInQuest, RequestTrackQuest, RequestDiscoverQuest). Stub logic — real impl in T-Q06+.
//   - Rate limiting per-client (copy-paste from ContractServer).
//   - Place in BootstrapScene.unity via MCP; ScenePlacedObjectSpawner wires NetworkObject.
//
// T-Q06+: fill in actual QuestWorld calls (TryOffer, ModifyReputation, etc.),
//          DTO serialization, client senders.
// T-Q07+: add SendTo.Owner RPCs (DONE on NetworkPlayer side via ReceiveXxxTargetRpc).

using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using Unity.Profiling;
using ProjectC.Core;
using ProjectC.Quests.Dto;
using ProjectC.Dialogue;
using ProjectC.Items;
using ProjectC.Stats;
using NetworkPlayer = ProjectC.Player.NetworkPlayer;
using ProjectC.Knowledge;

namespace ProjectC.Quests
{
    /// <summary>
    /// Server hub for NPC + Quest + Reputation + Dialogue. Singleton, DontDestroyOnLoad
    /// (через NetworkManagerController.Awake bootstrap).
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class QuestServer : NetworkBehaviour
    {
        public static QuestServer Instance { get; private set; }
        private static readonly ProfilerMarker TalkKnowledgeMarker = new("Quest.Dialog.RecordKnowledge");
        private static readonly ProfilerMarker TalkBuildStepMarker = new("Quest.Dialog.BuildStep");
        private static readonly ProfilerMarker TalkServicesMarker = new("Quest.Dialog.InitialServices");

        [Header("Quest Database")]
        [Tooltip("T-Q09: QuestDatabase SO с auto-discovery. Содержит factions, npcs, dialog trees, quests.")]
        [SerializeField] private QuestDatabase questDatabase;

        [Header("Behavior")]
        [Tooltip("Макс активных квестов на игрока (для cap на Discover/Offer).")]
        [SerializeField] private int maxActiveQuestsPerPlayer = 20;

        [Tooltip("Debug mode: verbose logging в Console.")]
        [SerializeField] private bool debugMode = true;

        [Header("Rate Limiting")]
        [Tooltip("Макс операций в минуту на клиента (0 = без лимита).")]
        [SerializeField] private int maxOpsPerMinute = 30;

        // Per-client rate limiting
        private readonly Dictionary<ulong, List<float>> _opTimestamps = new Dictionary<ulong, List<float>>();
        private const int InitialQuestSnapshotMaxAttempts = 30;
        private const float InitialQuestSnapshotRetryIntervalSeconds = 0.1f;
        private readonly HashSet<ulong> _initialQuestSnapshotPending = new HashSet<ulong>();

        // ============================================================
        // LIFECYCLE
        // ============================================================

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (Instance == null) Instance = this;

            if (!IsServer)
            {
                // Клиент: server-only functionality disabled.
                enabled = false;
                return;
            }

            // Init QuestWorld
            // T-Q09: pass QuestDatabase.quests[] to QuestWorld (QuestDefinition[]).
            if (questDatabase == null)
            {
                Debug.LogError("[QuestServer] questDatabase is not assigned! Auto-discovery not yet completed or asset missing.");
                return;
            }
            QuestWorld.CreateAndInitialize(questDatabase.quests, questDatabase, maxActiveQuestsPerPlayer);

            // T-Q18: assign JSON repository (load on client connect, save on every state change).
            QuestWorld.Instance.SetRepository(new ProjectC.Quests.Persistence.JsonQuestStateRepository());

            // T-C7: keep only Mark*/Broadcast* bus subscribers (reputation/attitude/event/dialog).
            // Trigger-system Evaluate() removed — Attach() had 0 callers, Evaluate() was a no-op.
            _handleReputationChanged = OnReputationChanged;
            _handleNpcAttitudeChanged = OnNpcAttitudeChanged;
            _handleCustomEvent = OnCustomEvent;
            _handleDialogVisited = OnDialogVisited;
            WorldEventBus.Subscribe(_handleReputationChanged);
            WorldEventBus.Subscribe(_handleNpcAttitudeChanged);
            WorldEventBus.Subscribe(_handleCustomEvent);
            WorldEventBus.Subscribe(_handleDialogVisited);

            // T-Q20: subscribe to QuestWorld events (stage transitions + actions).
            QuestWorld.Instance.OnFireDialogActions += OnWorldFireDialogActions;
            QuestWorld.Instance.OnStageTransition += OnWorldStageTransition;
            QuestWorld.Instance.PlayerPositionProvider = GetPlayerPosition;

            // T-Q13: при коннекте нового клиента — push initial reputation + npcAttitude snapshot.
            _handleClientConnected = OnClientConnectedForSnapshot;
            NetworkManager.Singleton.OnClientConnectedCallback += _handleClientConnected;

            if (debugMode)
            {
                Debug.Log($"[QuestServer] OnNetworkSpawn — IsServer=true, questDatabase={questDatabase.quests?.Length ?? 0} quests, maxActive={maxActiveQuestsPerPlayer}, maxOps/min={maxOpsPerMinute}, tickInterval={QuestWorld.Instance.TickInterval}s");
            }
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            if (IsServer)
            {
                // T-C7: unsubscribe from bus
                if (_handleReputationChanged != null) WorldEventBus.Unsubscribe(_handleReputationChanged);
                if (_handleNpcAttitudeChanged != null) WorldEventBus.Unsubscribe(_handleNpcAttitudeChanged);
                if (_handleCustomEvent != null) WorldEventBus.Unsubscribe(_handleCustomEvent);
                if (_handleDialogVisited != null) WorldEventBus.Unsubscribe(_handleDialogVisited);

                // T-Q13: unsubscribe OnClientConnected
                if (_handleClientConnected != null && NetworkManager.Singleton != null)
                {
                    NetworkManager.Singleton.OnClientConnectedCallback -= _handleClientConnected;
                    _handleClientConnected = null;
                }

                // T-Q20: unsubscribe QuestWorld events
                if (QuestWorld.Instance != null)
                {
                    QuestWorld.Instance.OnFireDialogActions -= OnWorldFireDialogActions;
                    QuestWorld.Instance.OnStageTransition -= OnWorldStageTransition;
                    QuestWorld.Instance.PlayerPositionProvider = null;
                }

                if (QuestWorld.Instance != null)
                {
                    // T-Q18: SaveAll() before shutdown.
                    QuestWorld.Instance.Shutdown();
                }

                // T-RECIPE-PERSIST: кэш знаний рецептов чистим ТОЛЬКО после flush'а сейва —
                // иначе CraftingServer.OnNetworkDespawn (который идёт раньше) обнулял
                // _knownRecipes, и персист писал в файл пустой knownRecipes.
                ProjectC.Crafting.CraftingWorld.ClearKnowledgeCache();

                // T-Q28: destroy runtime fallback DialogTree ScriptableObject instances.
                DestroyFallbackTrees();
            }
            if (Instance == this) Instance = null;
        }

        // ============================================================
        // T-Q28: Runtime fallback DialogTree for NPCs without defaultDialogTree.
        // Builds a minimal in-memory tree from NpcDefinition.questOffers[] +
        // questTurnIns[] + greetingText. ScriptableObject instance with
        // HideAndDontSave (Editor-friendly, no asset file pollution).
        // Cache: одна tree per npcId per server lifetime.
        // ============================================================
        private readonly System.Collections.Generic.Dictionary<string, ProjectC.Dialogue.DialogTree> _runtimeFallbackTrees
            = new System.Collections.Generic.Dictionary<string, ProjectC.Dialogue.DialogTree>();

        /// <summary>
        /// T-CROWD-ID (10.12.2026): определение по id для диалога. Толпа PRIMUM регистрирует
        /// тела под УНИКАЛЬНЫМИ рантайм-id (базовый id definition один на много тел), поэтому
        /// прямой `questDatabase.GetNpc(npcId)` для них null. Резолв: база → тело в реестре → его
        /// базовый Definition. Для обычных NPC поведение не меняется (первая ветка).
        /// </summary>
        private NpcDefinition ResolveNpcDefinition(string npcId)
        {
            if (string.IsNullOrEmpty(npcId)) return null;
            var def = questDatabase != null ? questDatabase.GetNpc(npcId) : null;
            if (def != null) return def;
            var ctrl = NpcController.Find(npcId);
            return ctrl != null ? ctrl.Definition : null;
        }

        /// <summary>
        /// T-CROWD-ID: сессия и присланный id — одно лицо, если совпали как строки
        /// или как базовые определения (уникальные рантайм-id толпы vs базовый id спикера ноды).
        /// </summary>
        private bool DialogSessionNpcMatches(string sessionNpcId, string talkingToNpcId)
        {
            if (string.Equals(sessionNpcId, talkingToNpcId, System.StringComparison.Ordinal)) return true;
            var a = ResolveNpcDefinition(sessionNpcId);
            var b = ResolveNpcDefinition(talkingToNpcId);
            return a != null && b != null && string.Equals(a.npcId, b.npcId, System.StringComparison.Ordinal);
        }

        /// <summary>
        /// T-Q28: Get or build a runtime fallback DialogTree for the given NPC.
        /// Returns null only если у NPC нет ни questOffers, ни questTurnIns, ни greetingText
        /// (фактически dead-NPC). Caller must dispose via DestroyFallbackTree on shutdown.
        /// </summary>
        private ProjectC.Dialogue.DialogTree GetOrBuildFallbackTree(NpcDefinition npc, ulong clientId)
        {
            if (npc == null || string.IsNullOrEmpty(npc.npcId)) return null;
            string cacheKey = $"{npc.npcId}@{clientId}";  // T-Q28: per-player cache (state зависит от игрока)
            if (_runtimeFallbackTrees.TryGetValue(cacheKey, out var cached) && cached != null)
            {
                return cached;
            }
            var tree = BuildFallbackDialogTree(npc, clientId);
            if (tree != null)
            {
                _runtimeFallbackTrees[cacheKey] = tree;
            }
            return tree;
        }

        // T-QKN01: fallback-дерево устаревает (доступность квестов запечена в edges при
        // билде) — перед новым разговором кэшированную копию уничтожаем и пересобираем.
        // Вызывается только на пути старта нового диалога (старая сессия уже закрыта).
        private void DestroyFallbackTreeFor(NpcDefinition npc, ulong clientId)
        {
            if (npc == null || string.IsNullOrEmpty(npc.npcId)) return;
            string cacheKey = $"{npc.npcId}@{clientId}";
            if (_runtimeFallbackTrees.TryGetValue(cacheKey, out var cached))
            {
                _runtimeFallbackTrees.Remove(cacheKey);
                if (cached != null) Destroy(cached);
            }
        }

        /// <summary>
        /// T-Q28: Quest availability для NPC's questOffer/questTurnIn slot'а.
        /// Используется в BuildFallbackDialogTree для фильтрации кнопок.
        /// </summary>
        private enum TQ28QuestAvailability
        {
            Available,        // можно взять/сдать
            Locked,           // prereq/rep не выполнены — показываем серым
            AlreadyActive,     // уже взят (нельзя взять второй раз)
            AlreadyCompleted,  // oneShot=true, уже сдан
            Hidden             // вообще не показываем
        }

        /// <summary>
        /// T-Q28: проверка доступности квеста для игрока.
        /// Учитывает: prerequisites (prereqQuest), state игрока, oneShot.
        /// </summary>
        private TQ28QuestAvailability CheckQuestAvailability(ulong clientId, QuestDefinition def)
        {
            if (def == null) return TQ28QuestAvailability.Hidden;
            var state = QuestWorld.Instance.GetPlayerQuestState(clientId, def.questId);
            // Если в логе — фильтруем по state
            if (state.HasValue)
            {
                switch (state.Value)
                {
                    case QuestState.Discovered:
                    case QuestState.Offered:
                    case QuestState.Active:
                        return TQ28QuestAvailability.AlreadyActive;
                    case QuestState.Completed:
                    case QuestState.TurnedIn:
                        return def.oneShot ? TQ28QuestAvailability.AlreadyCompleted : TQ28QuestAvailability.AlreadyActive;
                    case QuestState.Failed:
                        return TQ28QuestAvailability.Hidden;
                }
            }
            // Не в логе — проверяем prerequisites
            var (met, _) = QuestWorld.Instance.ArePrerequisitesMet(clientId, def);
            return met ? TQ28QuestAvailability.Available : TQ28QuestAvailability.Locked;
        }

        /// <summary>
        /// T-Q28: Build a minimal dialog graph at runtime:
        ///   greeting (root) ──► "Взять квест: {name}" edges (OfferQuest, только Available) ──► accepted (terminal)
        ///                  ├──► "🔒 {reason}" edges (greyed, для Locked) — info-only
        ///                  ├──► "Сдать квест: {name}" edges (CompleteObjective) ──► turned_in (terminal)
        ///                  └──► "До свидания" (EndConversation)
        /// Each OfferQuest/CompleteObjective edge → separate terminal node с подтверждением.
        /// </summary>
        private ProjectC.Dialogue.DialogTree BuildFallbackDialogTree(NpcDefinition npc, ulong clientId)
        {
            // Empty-NPC: no questOffers, no questTurnIns, no greeting → nothing to show.
            var offerIds = npc.GetQuestOfferIds();
            var turnInIds = npc.GetQuestTurnInIds();
            int offerCount = offerIds.Length;
            int turnInCount = turnInIds.Length;
            string greeting = npc.showGreeting ? npc.greetingText : "";
            if (offerCount == 0 && turnInCount == 0 && string.IsNullOrEmpty(greeting) && !npc.IsMerchant && !npc.IsBlacksmith) return null;

            var w = QuestWorld.Instance;
            var nodes = new System.Collections.Generic.List<ProjectC.Dialogue.DialogueNode>();
            var greetingEdges = new System.Collections.Generic.List<ProjectC.Dialogue.DialogueEdge>();
            int shownOffers = 0, lockedShown = 0, hiddenOffers = 0, turnInsShown = 0, hiddenTurnIns = 0;

            // --- Per-offer branches ---
            // T-Q28: фильтрация по availability. Available → "Взять", Locked → "🔒 ...", остальное → скрыть.
            for (int i = 0; i < offerCount; i++)
            {
                string questId = offerIds[i];
                if (string.IsNullOrEmpty(questId)) continue;
                var def = w?.GetQuest(questId);
                if (def == null) { hiddenOffers++; continue; }
                var avail = CheckQuestAvailability(clientId, def);
                if (avail == TQ28QuestAvailability.Hidden || avail == TQ28QuestAvailability.AlreadyCompleted) { hiddenOffers++; continue; }
                if (avail == TQ28QuestAvailability.AlreadyActive)
                {
                    // Уже взят — НЕ показываем кнопку "Взять", но questTurnIns может его покрыть (если в TurnIns).
                    hiddenOffers++;
                    continue;
                }

                string questName = ResolveQuestDisplayName(questId);
                string acceptedNodeId = $"accepted_{i}";
                nodes.Add(new ProjectC.Dialogue.DialogueNode
                {
                    nodeId = acceptedNodeId,
                    speaker = new ProjectC.Dialogue.SpeakerRef { speakerKind = ProjectC.Dialogue.SpeakerRef.Kind.Npc, refId = npc.npcId },
                    text = $"Квест «{questName}» добавлен в журнал. Возвращайся, когда справишься.",
                    portraitEmotion = "neutral",
                    edges = new[]
                    {
                        new ProjectC.Dialogue.DialogueEdge
                        {
                            label = "Понятно",
                            targetNodeId = "greeting",
                            action = new ProjectC.Dialogue.DialogueAction { type = ProjectC.Dialogue.DialogueActionType.EndConversation }
                        }
                    }
                });
                if (avail == TQ28QuestAvailability.Available)
                {
                    greetingEdges.Add(new ProjectC.Dialogue.DialogueEdge
                    {
                        label = $"Взять квест: {questName}",
                        targetNodeId = acceptedNodeId,
                        action = new ProjectC.Dialogue.DialogueAction
                        {
                            type = ProjectC.Dialogue.DialogueActionType.OfferQuest,
                            stringParam = questId
                        }
                    });
                    shownOffers++;
                }
                else // Locked
                {
                    var (_, reason) = w.ArePrerequisitesMet(clientId, def);
                    greetingEdges.Add(new ProjectC.Dialogue.DialogueEdge
                    {
                        label = $"🔒 {reason ?? "Недоступно"} ({questName})",
                        targetNodeId = "",  // no-op target, но action OfferQuest всё равно сработает
                        hideIfUnavailable = false,  // показать серым (через label)
                        action = new ProjectC.Dialogue.DialogueAction
                        {
                            type = ProjectC.Dialogue.DialogueActionType.OfferQuest,
                            stringParam = questId
                        }
                    });
                    lockedShown++;
                }
            }

            // --- Per-turnIn branches: "Сдать квест: {questName}" → CompleteObjective → turned_in_node ---
            // T-Q28: фильтруем — показываем ТОЛЬКО для квестов, которые игрок может реально сдать
            // (state=Active или Discovered, и prereq выполнены, и квест существует).
            // oneShot=true и сдан → скрыть. Не в логе → скрыть.
            for (int i = 0; i < turnInCount; i++)
            {
                string questId = turnInIds[i];
                if (string.IsNullOrEmpty(questId)) continue;
                var def = w?.GetQuest(questId);
                if (def == null) { hiddenTurnIns++; continue; }
                var st = w.GetPlayerQuestState(clientId, questId);
                if (!st.HasValue) { hiddenTurnIns++; continue; }  // не в логе
                bool canTurnIn = st.Value == QuestState.Active || st.Value == QuestState.Discovered
                                 || st.Value == QuestState.Offered || st.Value == QuestState.Completed;
                if (!canTurnIn) { hiddenTurnIns++; continue; }
                if (st.Value == QuestState.Completed && def.oneShot) { hiddenTurnIns++; continue; }  // уже сдан
                string questName = ResolveQuestDisplayName(questId);
                string turnedInNodeId = $"turned_in_{i}";
                nodes.Add(new ProjectC.Dialogue.DialogueNode
                {
                    nodeId = turnedInNodeId,
                    speaker = new ProjectC.Dialogue.SpeakerRef { speakerKind = ProjectC.Dialogue.SpeakerRef.Kind.Npc, refId = npc.npcId },
                    text = $"Квест «{questName}» засчитан. Хорошая работа.",
                    portraitEmotion = "neutral",
                    edges = new[]
                    {
                        new ProjectC.Dialogue.DialogueEdge
                        {
                            label = "Спасибо",
                            targetNodeId = "greeting",
                            action = new ProjectC.Dialogue.DialogueAction { type = ProjectC.Dialogue.DialogueActionType.EndConversation }
                        }
                    }
                });
                greetingEdges.Add(new ProjectC.Dialogue.DialogueEdge
                {
                    label = $"Сдать квест: {questName}",
                    targetNodeId = turnedInNodeId,
                    action = new ProjectC.Dialogue.DialogueAction
                    {
                        type = ProjectC.Dialogue.DialogueActionType.CompleteObjective,
                        stringParam = questId
                    }
                });
                turnInsShown++;
            }

            // --- Goodbye edge (always last) ---
            greetingEdges.Add(new ProjectC.Dialogue.DialogueEdge
            {
                label = "До свидания",
                targetNodeId = "",  // EndConversation (empty targetNodeId)
                action = new ProjectC.Dialogue.DialogueAction { type = ProjectC.Dialogue.DialogueActionType.EndConversation }
            });

            // --- Greeting root node ---
            string greetingText = !string.IsNullOrEmpty(greeting) ? greeting : $"{npc.displayName}: чем могу помочь?";
            nodes.Add(new ProjectC.Dialogue.DialogueNode
            {
                nodeId = "greeting",
                speaker = new ProjectC.Dialogue.SpeakerRef { speakerKind = ProjectC.Dialogue.SpeakerRef.Kind.Npc, refId = npc.npcId },
                text = greetingText,
                portraitEmotion = "neutral",
                edges = greetingEdges.ToArray()
            });

            // --- Create runtime ScriptableObject ---
            var tree = ScriptableObject.CreateInstance<ProjectC.Dialogue.DialogTree>();
            tree.name = $"RuntimeFallback_{npc.npcId}";
            tree.hideFlags = HideFlags.HideAndDontSave;  // Editor: no save to scene, no leak warning
            tree.treeId = $"runtime_{npc.npcId}";
            tree.displayName = $"{npc.displayName} (runtime fallback)";
            tree.rootNodeId = "greeting";
            tree.nodes = nodes.ToArray();
            if (debugMode && ProjectC.Core.ProjectLog.Verbose)
            {
                Debug.Log($"[QuestServer] T-Q28: built fallback DialogTree for NPC '{npc.npcId}' clientId={clientId} " +
                          $"(offers: shown={shownOffers} locked={lockedShown} hidden={hiddenOffers} / " +
                          $"turnIns: shown={turnInsShown} hidden={hiddenTurnIns})");
            }
            return tree;
        }

        /// <summary>
        /// T-Q28: resolve quest display name from QuestDatabase. Falls back to questId если не найден.
        /// </summary>
        private string ResolveQuestDisplayName(string questId)
        {
            if (questDatabase != null)
            {
                var q = questDatabase.GetQuest(questId);
                if (q != null && !string.IsNullOrEmpty(q.displayName)) return q.displayName;
            }
            return questId;
        }

        // ============================================================
        // T-DCN01 P2: серверный контекст собеседника для шага диалога.
        // Клиент не имеет каталога QuestDatabase (удалённая сессия), поэтому фракция,
        // репутация, отношение и квесты NPC с наградами собираются здесь и едут в DTO.
        // ============================================================

        /// <summary>Собрать контекст NPC для шага. def может быть null (тогда контекст не строится).</summary>
        private NpcDialogContextDto BuildNpcDialogContext(NpcDefinition def, ulong clientId)
        {
            var ctx = new NpcDialogContextDto { quests = Array.Empty<NpcDialogQuestDto>() };
            if (def == null) return ctx;

            var w = QuestWorld.Instance;
            string baseNpcId = !string.IsNullOrEmpty(def.npcId) ? def.npcId : "";
            ctx.npcId = baseNpcId;
            ctx.displayName = ProjectC.Localization.Loc.Get(def.displayName ?? "", def.displayName ?? "");
            ctx.hasMerchant = def.IsMerchant;
            ctx.hasBlacksmith = def.IsBlacksmith;

            int wireId = def.EffectiveFactionWireId;
            ctx.factionWireId = wireId;
            if (wireId > 0)
            {
                var fDef = questDatabase != null ? questDatabase.GetFactionByWireId(wireId) : null;
                string fname = fDef != null && !string.IsNullOrEmpty(fDef.displayName)
                    ? fDef.displayName
                    : (def.factionRef != null && !string.IsNullOrEmpty(def.factionRef.displayName)
                        ? def.factionRef.displayName
                        : def.faction.ToString());
                ctx.factionDisplayName = ProjectC.Localization.Loc.Get(fname, fname);
                if (w != null) ctx.factionReputation = w.GetReputation(clientId, wireId);
            }
            if (w != null && !string.IsNullOrEmpty(baseNpcId))
                ctx.npcAttitude = w.GetNpcAttitude(clientId, baseNpcId);

            // Квесты NPC: выдача + приём (объединение без дублей, порядок: сначала выдача).
            var rows = new List<NpcDialogQuestDto>();
            var seen = new HashSet<string>();
            AppendNpcQuests(rows, seen, def.GetQuestOfferIds(), true, false, clientId);
            AppendNpcQuests(rows, seen, def.GetQuestTurnInIds(), false, true, clientId);
            ctx.quests = rows.ToArray();
            return ctx;
        }

        private void AppendNpcQuests(List<NpcDialogQuestDto> rows, HashSet<string> seen,
            string[] questIds, bool offersHere, bool turnsInHere, ulong clientId)
        {
            if (questIds == null) return;
            var w = QuestWorld.Instance;
            for (int i = 0; i < questIds.Length; i++)
            {
                string questId = questIds[i];
                if (string.IsNullOrEmpty(questId)) continue;
                bool isNew = seen.Add(questId);
                if (!isNew)
                {
                    // Уже добавили строкой выдачи — просто поднимаем флаг приёма.
                    for (int j = 0; j < rows.Count; j++)
                    {
                        if (rows[j].questId == questId && turnsInHere)
                        {
                            var row = rows[j];
                            row.turnsInHere = true;
                            rows[j] = row;
                        }
                    }
                    continue;
                }

                var qdef = w != null ? w.GetQuest(questId) : null;
                if (qdef == null && questDatabase != null) qdef = questDatabase.GetQuest(questId);
                if (qdef == null) continue; // мёртвая ссылка в данных NPC — строку не показываем

                var st = w != null ? w.GetPlayerQuestState(clientId, questId) : null;
                string lockedReason = "";
                if (!st.HasValue && w != null)
                {
                    var (met, reason) = w.ArePrerequisitesMet(clientId, qdef);
                    if (!met) lockedReason = reason ?? "Недоступно";
                }

                string qname = ResolveQuestDisplayName(questId);
                string qdesc = qdef.description ?? "";
                rows.Add(new NpcDialogQuestDto
                {
                    questId = questId,
                    displayName = ProjectC.Localization.Loc.Get(qname, qname),
                    description = ProjectC.Localization.Loc.Get(qdesc, qdesc),
                    state = st.HasValue ? (byte)st.Value : (byte)255,
                    offersHere = offersHere,
                    turnsInHere = turnsInHere,
                    lockedReason = lockedReason,
                    rewardsSummary = BuildQuestRewardsSummary(qdef)
                });
            }
        }

        /// <summary>
        /// Строка наград квеста для UI. Честно только то, что реально выдаёт TryTurnIn → ApplyQuestRewards:
        /// кредиты, pickup-предметы, репутация, рецепт-анлоки, права на модули корабля (T-MODQ01). Cargo-награды сервер пропускает с варнингом —
        /// не показываем. DialogTree/Zone анлоки только логируются — не показываем.
        /// </summary>
        private string BuildQuestRewardsSummary(QuestDefinition def)
        {
            if (def == null || def.rewards == null) return "";
            var parts = new List<string>();
            var r = def.rewards;
            if (r.credits > 0) parts.Add($"{r.credits} CR");
            if (r.intelligenceXp > 0) parts.Add($"INT +{r.intelligenceXp}");

            if (r.items != null)
            {
                for (int i = 0; i < r.items.Length; i++)
                {
                    var item = r.items[i];
                    if (item == null) continue;
                    string iname = item.pickupItem != null && !string.IsNullOrEmpty(item.pickupItem.itemName)
                        ? item.pickupItem.itemName
                        : item.tradeItemId;
                    if (string.IsNullOrEmpty(iname)) continue;
                    parts.Add(item.count > 1 ? $"{iname} ×{item.count}" : iname);
                }
            }

            // T-MODQ01: право на бесплатную установку модуля у дока (не предмет).
            if (r.shipModules != null)
            {
                for (int i = 0; i < r.shipModules.Length; i++)
                {
                    var shipModule = r.shipModules[i];
                    if (shipModule == null) continue;
                    string mname = !string.IsNullOrEmpty(shipModule.displayName) ? shipModule.displayName : shipModule.moduleId;
                    if (string.IsNullOrEmpty(mname)) continue;
                    parts.Add($"Модуль корабля: {mname}");
                }
            }

            if (r.reputation != null)
            {
                for (int i = 0; i < r.reputation.Length; i++)
                {
                    var rep = r.reputation[i];
                    if (rep == null || rep.value == 0) continue;
                    var fDef = questDatabase != null ? questDatabase.GetFactionByWireId(rep.EffectiveFactionWireId) : null;
                    string fname = fDef != null && !string.IsNullOrEmpty(fDef.displayName)
                        ? fDef.displayName
                        : rep.faction.ToString();
                    string signed = rep.value > 0 ? $"+{rep.value}" : rep.value.ToString();
                    parts.Add($"Репутация «{fname}» {signed}");
                }
            }

            if (r.unlocks != null)
            {
                for (int i = 0; i < r.unlocks.Length; i++)
                {
                    var u = r.unlocks[i];
                    if (u == null) continue;
                    if (u.unlockType == QuestUnlockType.Recipe && u.unlockRecipe != null)
                        parts.Add($"Рецепт: {u.unlockRecipe.name}");
                }
            }

            return string.Join(" · ", parts);
        }

        /// <summary>T-Q28: cleanup all runtime fallback trees (called from OnNetworkDespawn).</summary>
        private void DestroyFallbackTrees()
        {
            if (_runtimeFallbackTrees.Count == 0) return;
            foreach (var kvp in _runtimeFallbackTrees)
            {
                if (kvp.Value != null) Destroy(kvp.Value);
            }
            _runtimeFallbackTrees.Clear();
        }

        // ============================================================
        // T-Q20: Periodic tick (server-only)
        // ============================================================

        private void Update()
        {
            if (!IsServer) return;
            if (QuestWorld.Instance == null) return;
            QuestWorld.Instance.TickAll(Time.deltaTime);
        }

        /// <summary>T-Q20: server-side position provider for ReachLocation objective.</summary>
        private Vector3 GetPlayerPosition(ulong clientId)
        {
            var np = FindNetworkPlayer(clientId);
            if (np == null) return Vector3.zero;
            return np.GetEffectivePosition();
        }

        /// <summary>
        /// T-COMM-01: Проверяет, доступен ли NPC игроку для диалога/сервисов:
        /// 1) Обычный пеший подход (npcCtrl.IsWithinDistance)
        /// 2) Корабельная радиосвязь (игрок за штурвалом корабля, а NPC — капитан/экипаж судна в радиусе комм-связи).
        /// </summary>
        private bool IsPlayerWithinNpcOrRadioRange(ulong clientId, NpcController npcCtrl, string npcId)
        {
            Vector3 playerPos = GetPlayerPosition(clientId);
            if (npcCtrl != null && npcCtrl.IsWithinDistance(playerPos))
                return true;

            var np = FindNetworkPlayer(clientId);
            if (np != null && np.IsInShip && np.CurrentShip != null)
            {
                if (ProjectC.Docking.Client.ShipRadioScanner.IsPlayerWithinShipRadioRangeOfNpc(np.CurrentShip, npcCtrl, npcId))
                    return true;
            }

            // Если NpcController отсутствует в сцене (не спавнен физически) — разрешаем только если не было пешего контроллера
            return npcCtrl == null;
        }

        /// <summary>T-Q20: handler for QuestWorld.OnFireDialogActions (stage onComplete/onEnter actions).</summary>
        private void OnWorldFireDialogActions(ulong clientId, string npcIdHint, ProjectC.Dialogue.DialogueAction[] actions)
        {
            if (actions == null) return;
            for (int i = 0; i < actions.Length; i++)
            {
                if (actions[i] == null) continue;
                FireDialogAction(clientId, npcIdHint, actions[i]);
            }
        }

        /// <summary>T-Q20: handler for QuestWorld.OnStageTransition → push snapshot.</summary>
        private void OnWorldStageTransition(ulong clientId, string questId, string fromStage, string toStage)
        {
            if (QuestWorld.Instance != null) QuestWorld.Instance.SavePlayer(clientId);
            SendQuestSnapshotToClient(clientId);
        }

        // ============================================================
        // RATE LIMITING
        // ============================================================

        private bool CheckRateLimit(ulong clientId)
        {
            if (maxOpsPerMinute <= 0) return true;
            if (!_opTimestamps.TryGetValue(clientId, out var timestamps))
            {
                timestamps = new List<float>();
                _opTimestamps[clientId] = timestamps;
            }
            // Drop old (>60s ago)
            timestamps.RemoveAll(t => Time.time - t > 60f);
            if (timestamps.Count >= maxOpsPerMinute)
            {
                if (debugMode) Debug.LogWarning($"[QuestServer] Rate limit hit for client {clientId}");
                return false;
            }
            timestamps.Add(Time.time);
            return true;
        }

        // ============================================================
        // CLIENT → SERVER RPCs (T-Q05: stubs, full logic in T-Q06+)
        // ============================================================

        /// <summary>
        /// Player wants to start a dialog with NPC. Server validates (rate, dist) and
        /// returns first DialogStepDto. T-Q10 real impl.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestTalkToNpcRpc(string npcId, string treeIdHint, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) return;
            if (QuestWorld.Instance == null || questDatabase == null) return;
            if (string.IsNullOrEmpty(npcId)) return;

            // C4: server-side distance check — reject if player is too far from the NPC.
            var npcCtrl = NpcController.Find(npcId);
            if (!IsPlayerWithinNpcOrRadioRange(clientId, npcCtrl, npcId))
            {
                Vector3 playerPos = GetPlayerPosition(clientId);
                float dist = npcCtrl != null ? Vector3.Distance(npcCtrl.transform.position, playerPos) : -1f;
                float maxDist = npcCtrl != null ? npcCtrl.InteractionDistance : 0f;
                if (debugMode) Debug.LogWarning($"[QuestServer] RequestTalkToNpc: client {clientId} too far from NPC '{npcId}' (dist={dist:F2}m, max={maxDist:F2}m, not in ship radio range) — rejected");
                return;
            }

            if (debugMode && ProjectLog.Verbose) Debug.Log($"[QuestServer] RequestTalkToNpc client={clientId} npc={npcId} treeHint={treeIdHint}");

            // T-Q11c-fix: если сессия уже открыта (повторный E / stale state) — закрыть и открыть заново.
            // Иначе OpenDialog возвращает null и игрок видит "failed to open session".
            if (QuestWorld.Instance.GetDialogSession(clientId) != null)
            {
                if (debugMode) Debug.Log($"[QuestServer] RequestTalkToNpc: stale session detected, closing");
                QuestWorld.Instance.CloseDialog(clientId);
            }

            // Find NpcDefinition (T-CROWD-ID: уникальные рантайм-id толпы резолвятся в базовый def тела)
            var npc = ResolveNpcDefinition(npcId);
            if (npc == null)
            {
                if (debugMode) Debug.LogWarning($"[QuestServer] RequestTalkToNpc: npc '{npcId}' not found");
                return;
            }

            // Pick dialog tree: hint or default
            DialogTree tree = null;
            if (!string.IsNullOrEmpty(treeIdHint))
            {
                tree = questDatabase.GetDialogTree(treeIdHint);
            }
            if (tree == null)
            {
                tree = npc.defaultDialogTree;
            }
            if (tree == null)
            {
                // T-Q28: runtime fallback — build DialogTree from NpcDefinition.questOffers[]+
                // questTurnIns[]+greetingText. NPC can offer/turn-in квесты immediately after
                // being placed in the world, no manual DialogTree asset needed.
                // T-QKN01: не переиспользуем кэш — доступность моглась измениться со времён
                // первого разговора (квест взят/сдан), «Сдать» иначе не появится.
                DestroyFallbackTreeFor(npc, clientId);
                tree = GetOrBuildFallbackTree(npc, clientId);
            }
            if (tree == null)
            {
                if (debugMode) Debug.LogWarning($"[QuestServer] RequestTalkToNpc: NPC '{npcId}' has no dialog tree (no offers, no turnIns, no greeting)");
                return;
            }

            // Open dialog session in QuestWorld
            var session = QuestWorld.Instance.OpenDialog(clientId, npcId, tree);
            if (session == null)
            {
                if (debugMode) Debug.LogWarning($"[QuestServer] RequestTalkToNpc: failed to open session for client {clientId}");
                return;
            }

            // A valid dialog interaction is a transient TalkToNpc event.
            // Marking happens only after the session opens; failed/invalid dialog requests
            // must not satisfy quest objectives.
            using (TalkKnowledgeMarker.Auto())
            {
                // T-CROWD-ID: знание/цели пишем по БАЗОВОМУ id определения (у толпы рантайм-id
                // уникален на тело, а цели квестов ключируются базовым id). У обычных NPC npc.npcId == npcId.
                if (QuestWorld.Instance.MarkNpcTalked(clientId, npc.npcId))
                    BroadcastKnowledgeChange(clientId);
            }

            // Публикуем посещение стартовой ноды диалога (чтобы разговор с жителями, торговцами,
            // кузнецами и капитанами по E начислял уникальный INT XP через StatsServer.OnDialogVisited).
            WorldEventBus.Publish(new DialogVisitedEvent
            {
                PlayerId = clientId,
                TimestampUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                TreeId = tree.treeId ?? "",
                NodeId = session.currentNodeId ?? "greeting",
                NpcId = npcId
            });

            DialogStepDto step;
            using (TalkBuildStepMarker.Auto())
                step = BuildDialogStep(tree, session.currentNodeId, clientId);

            if (!step.isEnd && step.speakerNpcId == npcId && (step.hasMerchant || step.hasBlacksmith))
            {
                StartCoroutine(SendInitialDialogWithServices(clientId, npc, session, step));
                return;
            }
            SendDialogStepToClient(clientId, step);
        }

        private System.Collections.IEnumerator SendInitialDialogWithServices(ulong clientId, NpcDefinition npc, QuestWorld.DialogSession session, DialogStepDto step)
        {
            yield return null;
            if (!IsSpawned || !IsServer || !ReferenceEquals(QuestWorld.Instance?.GetDialogSession(clientId), session) ||
                session.currentNodeId != step.nodeId) yield break;

            using (TalkServicesMarker.Auto())
            {
                if (step.hasMerchant)
                    SendMerchantShopSnapshotToClient(clientId, npc);
                if (step.hasBlacksmith)
                    SendBlacksmithShopSnapshotToClient(clientId, npc);
            }
            SendDialogStepToClient(clientId, step);
        }

        /// <summary>
        /// Player picked an option in dialog. Server validates option index, fires action,
        /// returns next DialogStepDto (or end marker). T-Q10 real impl.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestAdvanceDialogueRpc(string dialogTreeId, string currentNodeId, int optionIndex, string talkingToNpcId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) return;
            if (QuestWorld.Instance == null || questDatabase == null) return;
            if (debugMode && ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[QuestServer] RequestAdvanceDialogue client={clientId} tree={dialogTreeId} node={currentNodeId} option={optionIndex}");

            // Validate session. T-CROWD-ID: клиент шлёт speakerNpcId ноды (БАЗОВЫЙ id определения),
            // а сессия толпы открыта под УНИКАЛЬНЫМ рантайм-id тела — строгое равенство резало все
            // клики опций толпы (в т.ч. «До свидания»: диалог не закрывался, замер 07-41-12/09-31-48).
            // Совпадение по базовому определению считаем той же сессией.
            var session = QuestWorld.Instance.GetDialogSession(clientId);
            if (session == null || session.tree.treeId != dialogTreeId || !DialogSessionNpcMatches(session.npcId, talkingToNpcId))
            {
                if (debugMode) Debug.LogWarning($"[QuestServer] RequestAdvanceDialogue: no matching session for client {clientId}");
                return;
            }

            // Find current node
            var node = session.tree.GetNode(currentNodeId);
            if (node == null)
            {
                if (debugMode) Debug.LogWarning($"[QuestServer] RequestAdvanceDialogue: node '{currentNodeId}' not found");
                return;
            }

            // Find option. T-Q21: use session.visibleEdges (filtered by hideIfUnavailable).
            if (optionIndex < 0 || session.visibleEdges == null || optionIndex >= session.visibleEdges.Count)
            {
                if (debugMode) Debug.LogWarning($"[QuestServer] RequestAdvanceDialogue: option {optionIndex} out of range (visibleEdges={session.visibleEdges?.Count ?? 0})");
                return;
            }
            var edge = session.visibleEdges[optionIndex];

            // Check conditions (server-side authoritative)
            if (!EvaluateConditions(edge, clientId))
            {
                if (debugMode) Debug.Log($"[QuestServer] RequestAdvanceDialogue: conditions not met for option {optionIndex}");
                // Send same step back (with unavailable reason)
                var sameStep = BuildDialogStep(session.tree, currentNodeId, clientId);
                SendDialogStepToClient(clientId, sameStep);
                return;
            }

            // Fire action (if any)
            if (edge.action != null)
            {
                FireDialogAction(clientId, talkingToNpcId, edge.action);
            }

            // Publish DialogVisitedEvent (для TalkedToNpcTrigger)
            WorldEventBus.Publish(new DialogVisitedEvent
            {
                PlayerId = clientId,
                TimestampUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                TreeId = dialogTreeId,
                NodeId = currentNodeId,
                NpcId = talkingToNpcId
            });

            // Advance to target node
            var nextNode = session.tree.GetNode(edge.targetNodeId);
            if (nextNode == null)
            {
                // End dialog
                session.currentNodeId = "";
                QuestWorld.Instance.CloseDialog(clientId);
                SendDialogStepToClient(clientId, new DialogStepDto { treeId = dialogTreeId, nodeId = "", isEnd = true });
                return;
            }
            session.currentNodeId = nextNode.nodeId;

            // Публикуем посещение новой целевой ноды диалога (для уникального INT XP за новую ветку разговора)
            WorldEventBus.Publish(new DialogVisitedEvent
            {
                PlayerId = clientId,
                TimestampUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                TreeId = dialogTreeId,
                NodeId = nextNode.nodeId,
                NpcId = talkingToNpcId
            });

            // M11 fix: fire onEnterActions of the target node (reputation, attitude, complete objective, etc.)
            if (nextNode.onEnterActions != null)
            {
                for (int i = 0; i < nextNode.onEnterActions.Length; i++)
                {
                    if (nextNode.onEnterActions[i] != null)
                        FireDialogAction(clientId, talkingToNpcId, nextNode.onEnterActions[i]);
                }
            }
            var step = BuildDialogStep(session.tree, nextNode.nodeId, clientId);
            SendDialogStepToClient(clientId, step);
        }

        /// <summary>
        /// T-Q11b-fix: player closes dialog via ESC. Server-side session must be cleaned up,
        /// otherwise subsequent RequestTalkToNpc returns "failed to open session" (already-in-dialog).
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestEndConversationRpc(RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (QuestWorld.Instance == null) return;
            var session = QuestWorld.Instance.GetDialogSession(clientId);
            if (session == null) return;
            if (debugMode && ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[QuestServer] RequestEndConversation client={clientId}");
            QuestWorld.Instance.CloseDialog(clientId);
        }

        // ============================================================
        // T-MERCH01: Merchant Shop RPCs (server-authoritative NPC trading)
        // ============================================================

        /// <summary>
        /// Клиент запрашивает актуальный снимок магазина NPC.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestMerchantShopRpc(string npcId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) return;
            if (QuestWorld.Instance == null || questDatabase == null) return;
            if (string.IsNullOrEmpty(npcId)) return;

            var npc = questDatabase.GetNpc(npcId);
            if (npc == null || !npc.IsMerchant) return;

            var npcCtrl = NpcController.Find(npcId);
            if (!IsPlayerWithinNpcOrRadioRange(clientId, npcCtrl, npcId))
                return;

            SendMerchantShopSnapshotToClient(clientId, npc);
        }

        /// <summary>
        /// Клиент покупает quantity штук предмета itemId у NPC-торговца.
        /// Все проверки (дистанция, сток, слоты, кредиты) и начисление +0.1 репутации за 100 CR — на сервере.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestMerchantBuyRpc(string npcId, int itemId, int quantity, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId))
            {
                SendMerchantTradeResultToClient(clientId, new MerchantTradeResultDto
                {
                    code = (byte)MerchantTradeResultCode.RateLimited,
                    isBuy = true,
                    npcId = npcId ?? "",
                    itemId = itemId,
                    quantity = quantity,
                    message = "Слишком частые запросы, подождите"
                });
                return;
            }
            if (QuestWorld.Instance == null || questDatabase == null || string.IsNullOrEmpty(npcId)) return;

            var npc = questDatabase.GetNpc(npcId);
            if (npc == null)
            {
                SendMerchantTradeResultToClient(clientId, new MerchantTradeResultDto
                {
                    code = (byte)MerchantTradeResultCode.NpcNotFound,
                    isBuy = true,
                    npcId = npcId,
                    itemId = itemId,
                    quantity = quantity,
                    message = "NPC не найден"
                });
                return;
            }

            var npcCtrl = NpcController.Find(npcId);
            if (!IsPlayerWithinNpcOrRadioRange(clientId, npcCtrl, npcId))
            {
                SendMerchantTradeResultToClient(clientId, new MerchantTradeResultDto
                {
                    code = (byte)MerchantTradeResultCode.TooFarFromNpc,
                    isBuy = true,
                    npcId = npcId,
                    itemId = itemId,
                    quantity = quantity,
                    message = "Вы слишком далеко от торговца"
                });
                return;
            }

            var result = QuestWorld.Instance.TryMerchantBuy(clientId, npc, itemId, quantity);
            if (result.IsSuccess)
            {
                WorldEventBus.Publish(new MarketTradedEvent
                {
                    PlayerId = clientId,
                    Op = "buy",
                    ItemId = itemId,
                    Quantity = quantity,
                    NewCredits = Mathf.RoundToInt(result.newCredits),
                    TimestampUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                });
                if (ProjectC.Items.Network.InventoryServer.Instance != null)
                    ProjectC.Items.Network.InventoryServer.Instance.PushSnapshot(clientId);
                if (ProjectC.Trade.Network.ContractServer.Instance != null)
                    ProjectC.Trade.Network.ContractServer.Instance.PushPlayerSnapshot(clientId);
                BroadcastBothChange(clientId);
            }

            SendMerchantShopSnapshotToClient(clientId, npc);
            if (npc.IsBlacksmith)
                SendBlacksmithShopSnapshotToClient(clientId, npc);
            SendMerchantTradeResultToClient(clientId, result);
        }

        /// <summary>
        /// Клиент продаёт quantity штук предмета itemId из своего инвентаря торговцу NPC.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestMerchantSellRpc(string npcId, int itemId, int quantity, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId))
            {
                SendMerchantTradeResultToClient(clientId, new MerchantTradeResultDto
                {
                    code = (byte)MerchantTradeResultCode.RateLimited,
                    isBuy = false,
                    npcId = npcId ?? "",
                    itemId = itemId,
                    quantity = quantity,
                    message = "Слишком частые запросы, подождите"
                });
                return;
            }
            if (QuestWorld.Instance == null || questDatabase == null || string.IsNullOrEmpty(npcId)) return;

            var npc = questDatabase.GetNpc(npcId);
            if (npc == null)
            {
                SendMerchantTradeResultToClient(clientId, new MerchantTradeResultDto
                {
                    code = (byte)MerchantTradeResultCode.NpcNotFound,
                    isBuy = false,
                    npcId = npcId,
                    itemId = itemId,
                    quantity = quantity,
                    message = "NPC не найден"
                });
                return;
            }

            var npcCtrl = NpcController.Find(npcId);
            if (!IsPlayerWithinNpcOrRadioRange(clientId, npcCtrl, npcId))
            {
                SendMerchantTradeResultToClient(clientId, new MerchantTradeResultDto
                {
                    code = (byte)MerchantTradeResultCode.TooFarFromNpc,
                    isBuy = false,
                    npcId = npcId,
                    itemId = itemId,
                    quantity = quantity,
                    message = "Вы слишком далеко от торговца"
                });
                return;
            }

            var result = QuestWorld.Instance.TryMerchantSell(clientId, npc, itemId, quantity);
            if (result.IsSuccess)
            {
                WorldEventBus.Publish(new MarketTradedEvent
                {
                    PlayerId = clientId,
                    Op = "sell",
                    ItemId = itemId,
                    Quantity = quantity,
                    NewCredits = Mathf.RoundToInt(result.newCredits),
                    TimestampUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                });
                if (ProjectC.Items.Network.InventoryServer.Instance != null)
                    ProjectC.Items.Network.InventoryServer.Instance.PushSnapshot(clientId);
                if (ProjectC.Trade.Network.ContractServer.Instance != null)
                    ProjectC.Trade.Network.ContractServer.Instance.PushPlayerSnapshot(clientId);
            }

            SendMerchantShopSnapshotToClient(clientId, npc);
            if (npc.IsBlacksmith)
                SendBlacksmithShopSnapshotToClient(clientId, npc);
            SendMerchantTradeResultToClient(clientId, result);
        }

        // ============================================================
        // T-SMITH01: Blacksmith Upgrade RPCs (server-authoritative NPC blacksmith)
        // ============================================================

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestBlacksmithShopRpc(string npcId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) return;
            if (QuestWorld.Instance == null || questDatabase == null || string.IsNullOrEmpty(npcId)) return;

            var npc = questDatabase.GetNpc(npcId);
            if (npc == null || !npc.IsBlacksmith) return;

            var npcCtrl = NpcController.Find(npcId);
            if (!IsPlayerWithinNpcOrRadioRange(clientId, npcCtrl, npcId))
                return;

            SendBlacksmithShopSnapshotToClient(clientId, npc);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestBlacksmithUpgradeRpc(string npcId, int targetItemId, byte targetTierByte, byte paymentModeByte, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId))
            {
                SendBlacksmithUpgradeResultToClient(clientId, new BlacksmithUpgradeResultDto
                {
                    code = (byte)BlacksmithUpgradeResultCode.RateLimited,
                    npcId = npcId ?? "",
                    itemId = targetItemId,
                    upgradedToTier = targetTierByte,
                    paymentMode = paymentModeByte,
                    message = "Слишком частые запросы, подождите"
                });
                return;
            }
            if (QuestWorld.Instance == null || questDatabase == null || string.IsNullOrEmpty(npcId)) return;

            var npc = questDatabase.GetNpc(npcId);
            if (npc == null)
            {
                SendBlacksmithUpgradeResultToClient(clientId, new BlacksmithUpgradeResultDto
                {
                    code = (byte)BlacksmithUpgradeResultCode.NpcNotFound,
                    npcId = npcId,
                    itemId = targetItemId,
                    upgradedToTier = targetTierByte,
                    paymentMode = paymentModeByte,
                    message = "NPC не найден"
                });
                return;
            }

            var npcCtrl = NpcController.Find(npcId);
            if (!IsPlayerWithinNpcOrRadioRange(clientId, npcCtrl, npcId))
            {
                SendBlacksmithUpgradeResultToClient(clientId, new BlacksmithUpgradeResultDto
                {
                    code = (byte)BlacksmithUpgradeResultCode.TooFarFromNpc,
                    npcId = npcId,
                    itemId = targetItemId,
                    upgradedToTier = targetTierByte,
                    paymentMode = paymentModeByte,
                    message = "Вы слишком далеко от кузнеца"
                });
                return;
            }

            var tier = (BlacksmithUpgradeTier)Mathf.Clamp(targetTierByte, 0, 3);
            var mode = (BlacksmithPaymentMode)Mathf.Clamp(paymentModeByte, 0, 1);
            var result = QuestWorld.Instance.TryBlacksmithUpgrade(clientId, npc, targetItemId, tier, mode);
            if (result.IsSuccess)
            {
                WorldEventBus.Publish(new CraftingCompletedEvent
                {
                    PlayerId = clientId,
                    StationNetId = 0,
                    RecipeId = $"blacksmith_{npcId}_{targetItemId}_{targetTierByte}",
                    ResultItemName = result.message ?? "",
                    Quantity = 1,
                    TimestampUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                });
                if (ProjectC.Items.Network.InventoryServer.Instance != null)
                    ProjectC.Items.Network.InventoryServer.Instance.PushSnapshot(clientId);
                if (ProjectC.Trade.Network.ContractServer.Instance != null)
                    ProjectC.Trade.Network.ContractServer.Instance.PushPlayerSnapshot(clientId);
                BroadcastBothChange(clientId);
            }

            SendBlacksmithShopSnapshotToClient(clientId, npc);
            if (npc.IsMerchant)
                SendMerchantShopSnapshotToClient(clientId, npc);
            SendBlacksmithUpgradeResultToClient(clientId, result);
        }
        /// <summary>
        /// Player explicitly accepts a quest (either via dialog OfferQuest action or
        /// CharacterWindow "Accept" button на Discovered квесте).
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestAcceptQuestRpc(string questId, string fromNpcId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) { SendRateLimitedResult(clientId, questId); return; }
            if (QuestWorld.Instance == null) return;
            if (debugMode) Debug.Log($"[QuestServer] RequestAcceptQuest client={clientId} quest={questId} fromNpc={fromNpcId}");

            // T-Q15: real impl — call QuestWorld.TryAccept.
            // T-QKN01: снапшот РАНЬШЕ результата — тост результата резолвит имя квеста из снапшота.
            var result = QuestWorld.Instance.TryAccept(clientId, questId, fromNpcId ?? "");
            if (result.code == (byte)QuestResultCode.Ok)
            {
                // Push fresh snapshot so client sees new Active quest in their log.
                SendQuestSnapshotToClient(clientId);
            }
            SendQuestResultToClient(clientId, result);
        }

        /// <summary>
        /// Player turns in a Completed quest at the right NPC.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestTurnInQuestRpc(string questId, string toNpcId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) { SendRateLimitedResult(clientId, questId); return; }
            if (QuestWorld.Instance == null) return;
            if (debugMode) Debug.Log($"[QuestServer] RequestTurnInQuest client={clientId} quest={questId} toNpc={toNpcId}");

            // C3 fix: turn-in must target a specific NPC. Empty toNpcId would bypass the
            // "this NPC accepts this quest" validation in TryTurnIn.
            if (string.IsNullOrEmpty(toNpcId))
            {
                if (debugMode) Debug.LogWarning($"[QuestServer] RequestTurnInQuest: empty toNpcId from client {clientId} — rejected");
                SendQuestResultToClient(clientId, new QuestResultDto
                {
                    code = (byte)QuestResultCode.InvalidState,
                    questId = questId ?? "",
                    message = "Missing turn-in NPC"
                });
                return;
            }

            // T-Q15: real impl — call QuestWorld.TryTurnIn.
            // T-QKN01: награды долетают клиентам сразу; снапшот раньше результата (имя в тосте).
            var result = QuestWorld.Instance.TryTurnIn(clientId, questId, toNpcId);
            if (result.code == (byte)QuestResultCode.Ok)
            {
                BroadcastAfterTurnIn(clientId);
                SendQuestSnapshotToClient(clientId);
            }
            SendQuestResultToClient(clientId, result);
        }

        /// <summary>
        /// Player toggles tracker pin (HUD shows this quest in top-right).
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestTrackQuestRpc(string questId, bool track, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) { SendRateLimitedResult(clientId, questId); return; }
            if (QuestWorld.Instance == null) return;
            if (debugMode) Debug.Log($"[QuestServer] RequestTrackQuest client={clientId} quest={questId} track={track}");

            // T-Q15: real impl — call QuestWorld.SetTracked.
            // T-QKN01: снапшот раньше результата (порядок как в accept).
            var result = QuestWorld.Instance.SetTracked(clientId, questId, track);
            if (result.code == (byte)QuestResultCode.Ok)
            {
                SendQuestSnapshotToClient(clientId);
            }
            SendQuestResultToClient(clientId, result);
        }



        /// <summary>
        /// Server tells client about a newly Discovered quest (triggered by EventDriven objective).
        /// S→C notification. Not a client request.
        /// </summary>
        [Rpc(SendTo.Server)]
        public void NotifyQuestDiscoveredRpc(string questId, RpcParams rpcParams = default)
        {
            // Used by server-pushed notifications (EventDriven). T-Q06/T-Q11.
            if (debugMode) Debug.Log($"[QuestServer] NotifyQuestDiscovered (server-internal call)");
        }

        // ============================================================
        // T-C7: WorldEventBus subscribers → Mark*/Broadcast* side-effects only
        // (trigger-system Evaluate() removed as dead code).
        // ============================================================

        // Cached delegate fields (so Unsubscribe can find same instance).
        private System.Action<ReputationChangedEvent> _handleReputationChanged;
        private System.Action<NpcAttitudeChangedEvent> _handleNpcAttitudeChanged;
        private System.Action<CustomEvent> _handleCustomEvent;
        private System.Action<DialogVisitedEvent> _handleDialogVisited;
        private System.Action<ulong> _handleClientConnected; // T-Q13

        private void OnReputationChanged(ReputationChangedEvent ev)
        {
            // T-CNPC-01: push snapshot so UI (CharacterWindow tab) updates immediately.
            BroadcastReputationChange(ev.PlayerId);
        }

        private void OnNpcAttitudeChanged(NpcAttitudeChangedEvent ev)
        {
            // T-CNPC-01: push snapshot so DialogWindow badge updates immediately after combat penalty.
            BroadcastNpcAttitudeChange(ev.PlayerId);
        }

        private void OnCustomEvent(CustomEvent ev)
        {
            // C8: mark event occurred (consumed by polling path for WaitForEvent/EventDriven objectives).
            if (QuestWorld.Instance == null) return;
            QuestWorld.Instance.MarkEventOccurred(ev.PlayerId, ev.EventId);
        }

        private void OnDialogVisited(DialogVisitedEvent ev)
        {
            // T-Q22: mark NPC as talked-to (consumed by polling path for TalkToNpc objectives).
            if (QuestWorld.Instance == null) return;
            if (QuestWorld.Instance.MarkNpcTalked(ev.PlayerId, ev.NpcId))
                BroadcastKnowledgeChange(ev.PlayerId);
        }

        // ============================================================
        // T-Q07: Snapshot builders + TargetRpc senders
        // ============================================================

        private QuestSnapshotDto BuildQuestSnapshot(ulong clientId)
        {
            var w = QuestWorld.Instance;
            if (w == null) return new QuestSnapshotDto { quests = null, newlyDiscoveredQuestIds = null };
            var playerQuests = w.GetPlayerQuests(clientId);
            var list = new List<QuestProgressDto>(playerQuests.Count);
            for (int i = 0; i < playerQuests.Count; i++)
            {
                var inst = playerQuests[i];
                var def = w.GetQuest(inst.questId);
                // S5: скрыть не-discoverable квест, пока он в Discovered (до accept).
                if (inst.state == QuestState.Discovered && def != null && !def.discoverable)
                    continue;
                // Build objective progress
                int objCount = inst.objectiveProgress != null ? inst.objectiveProgress.Count : 0;
                var objArr = new ObjectiveProgressDto[objCount];
                for (int j = 0; j < objCount; j++)
                {
                    var op = inst.objectiveProgress[j];
                    string desc = "";
                    int reqQty = 1;  // T-Q21: default 1 (TalkToNpc, DeliverItem, etc.)
                    // Look up description AND requiredQuantity from current stage's objective
                    if (def != null && !string.IsNullOrEmpty(inst.currentStageId))
                    {
                        var st = def.GetStage(inst.currentStageId);
                        if (st != null)
                        {
                            for (int k = 0; k < st.objectives.Length; k++)
                            {
                                if (st.objectives[k] != null && st.objectives[k].objectiveId == op.objectiveId)
                                {
                                    desc = st.objectives[k].description;
                                    reqQty = st.objectives[k].requiredQuantity;
                                    break;
                                }
                            }
                        }
                    }
                    objArr[j] = new ObjectiveProgressDto
                    {
                        objectiveId = op.objectiveId,
                        description = desc,
                        completed = op.completed,
                        currentValue = op.currentCount,
                        requiredQuantity = reqQty
                    };
                    if (ProjectLog.Verbose) Debug.Log($"[QuestServer] BuildQuestSnapshot: quest={inst.questId} obj={op.objectiveId} desc='{desc}' reqQty={reqQty} curVal={op.currentCount} completed={op.completed}");
                }
                list.Add(new QuestProgressDto
                {
                    questId = inst.questId,
                    displayName = def != null ? def.displayName : "",
                    state = (byte)inst.state,
                    currentStageId = inst.currentStageId ?? "",
                    isTracked = inst.isTracked,
                    objectives = objArr
                });
            }
            return new QuestSnapshotDto
            {
                quests = list.ToArray(),
                newlyDiscoveredQuestIds = null  // T-Q11: populate on EventDriven
            };
        }

        private ReputationSnapshotDto BuildReputationSnapshot(ulong clientId)
        {
            var w = QuestWorld.Instance;
            if (w == null) return new ReputationSnapshotDto { entries = null };

            var arr = new System.Collections.Generic.List<ReputationEntryDto>();
            var knownList = new System.Collections.Generic.List<byte>();
            var catalog = FactionCatalog.Instance;
            if (catalog == null)
            {
                new FactionCatalog();
                catalog = FactionCatalog.Instance;
            }

            // Iterate registered faction assets, never the legacy enum.
            foreach (var definition in catalog.Definitions)
            {
                if (definition == null) continue;
                int wireId = definition.EffectiveWireId;
                if (wireId <= 0 || wireId > byte.MaxValue) continue;

                int v = w.GetReputation(clientId, wireId);
                arr.Add(new ReputationEntryDto { faction = (byte)wireId, value = v });
                if (w.IsFactionKnown(clientId, wireId))
                    knownList.Add((byte)wireId);
            }
            return new ReputationSnapshotDto
            {
                entries = arr.ToArray(),
                knownFactionIds = knownList.ToArray()
            };
        }

        private NpcAttitudeSnapshotDto BuildNpcAttitudeSnapshot(ulong clientId)
        {
            var w = QuestWorld.Instance;
            if (w == null) return new NpcAttitudeSnapshotDto { entries = null };
            // S6: discover known NPC ids from questDatabase.npcs (registered NpcDefinitions),
            // not from quest objectives (objectives may miss NPCs or reference unregistered ids).
            using var idLease = UnityEngine.Pool.HashSetPool<string>.Get(out var allNpcIds);
            if (w.Database != null && w.Database.npcs != null)
            {
                for (int i = 0; i < w.Database.npcs.Length; i++)
                {
                    var npc = w.Database.npcs[i];
                    if (npc != null && !string.IsNullOrEmpty(npc.npcId))
                        allNpcIds.Add(npc.npcId);
                }
            }

            // T-KNOW: build entries + knownNpcIds filtering
            var entries = new NpcAttitudeEntryDto[allNpcIds.Count];
            using var knownLease = UnityEngine.Pool.ListPool<string>.Get(out var knownNpcList);
            using var nameLease = UnityEngine.Pool.ListPool<string>.Get(out var knownNpcNameList);
            int index = 0;
            foreach (var npcId in allNpcIds)
            {
                int v = w.GetNpcAttitude(clientId, npcId);
                entries[index++] = new NpcAttitudeEntryDto { npcId = npcId, value = v };
                if (w.IsNpcKnown(clientId, npcId))
                {
                    knownNpcList.Add(npcId);
                    // T-NAME01: клиенту для тоста/меню нужно имя; id остаётся ключом.
                    var def = w.Database != null ? w.Database.GetNpc(npcId) : null;
                    knownNpcNameList.Add(def != null && !string.IsNullOrEmpty(def.displayName)
                        ? def.displayName
                        : npcId);
                }
            }

            return new NpcAttitudeSnapshotDto
            {
                entries = entries,
                knownNpcIds = knownNpcList.ToArray(),
                knownNpcNames = knownNpcNameList.ToArray()
            };
        }

        // -------- Senders --------

        private void SendQuestSnapshotToClient(ulong clientId, QuestSnapshotDto snapshot)
        {
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null)
            {
                if (debugMode) Debug.LogWarning($"[QuestServer] SendQuestSnapshotToClient: no NetworkPlayer for client {clientId}");
                return;
            }
            netPlayer.ReceiveQuestSnapshotTargetRpc(snapshot);
            if (debugMode) Debug.Log($"[QuestServer] SendQuestSnapshotToClient: client={clientId} quests={snapshot.quests?.Length ?? 0}");
        }

        // T-Q15: overload — build snapshot inline (используется после Accept/TurnIn/Track).
        private void SendQuestSnapshotToClient(ulong clientId)
        {
            SendQuestSnapshotToClient(clientId, BuildQuestSnapshot(clientId));
        }

        // T-QKN01: после успешной сдачи квеста награды (кредиты/предметы/репутация/
        // отношение) должны долететь до клиента сразу. Раньше ApplyQuestRewards писал
        // репутацию silent:true (событие подавлено) — HUD устаревал до следующего события.
        private void BroadcastAfterTurnIn(ulong clientId)
        {
            BroadcastReputationChange(clientId);
            BroadcastNpcAttitudeChange(clientId);
            if (ProjectC.Trade.Network.ContractServer.Instance != null)
                ProjectC.Trade.Network.ContractServer.Instance.PushPlayerSnapshot(clientId);
            if (ProjectC.Items.Network.InventoryServer.Instance != null)
                ProjectC.Items.Network.InventoryServer.Instance.PushSnapshot(clientId);
        }

        // T-QKN01: rate-limit больше не молчит — клиент показывает тост отказа.
        private void SendRateLimitedResult(ulong clientId, string questId)
        {
            SendQuestResultToClient(clientId, new QuestResultDto
            {
                code = (byte)QuestResultCode.RateLimit,
                questId = questId ?? "",
                message = "Слишком много запросов — подождите секунду"
            });
        }

        // T-Q15: send QuestResult (Ok/Fail with code+message) to client.
        private void SendQuestResultToClient(ulong clientId, QuestResultDto result)
        {
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null) return;
            netPlayer.ReceiveQuestResultTargetRpc(result);
        }

        private void SendReputationSnapshotToClient(ulong clientId, ReputationSnapshotDto snapshot)
        {
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null) return;
            netPlayer.ReceiveReputationSnapshotTargetRpc(snapshot);
        }

        private void SendNpcAttitudeSnapshotToClient(ulong clientId, NpcAttitudeSnapshotDto snapshot)
        {
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null) return;
            netPlayer.ReceiveNpcAttitudeSnapshotTargetRpc(snapshot);
        }

        // ============================================================
        // T-Q13: Broadcast helpers (после server-side Modify* через dialogue/reward/quest)
        // + OnClientConnected snapshot push.
        // ============================================================

        /// <summary>T-Q13: вызывается из любого server-side кода после изменения reputation. Push snapshot клиенту.</summary>
        public void BroadcastReputationChange(ulong clientId)
        {
            if (!IsServer) return;
            var snapshot = BuildReputationSnapshot(clientId);
            SendReputationSnapshotToClient(clientId, snapshot);
            if (debugMode && ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[QuestServer] BroadcastReputationChange: client={clientId} factions={snapshot.entries?.Length ?? 0}");
        }

        /// <summary>T-Q13: вызывается из любого server-side кода после изменения npcAttitude. Push snapshot клиенту.</summary>
        public void BroadcastNpcAttitudeChange(ulong clientId)
        {
            if (!IsServer) return;
            var snapshot = BuildNpcAttitudeSnapshot(clientId);
            SendNpcAttitudeSnapshotToClient(clientId, snapshot);
            if (debugMode && ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[QuestServer] BroadcastNpcAttitudeChange: client={clientId} npcs={snapshot.entries?.Length ?? 0}");
        }

        /// <summary>T-Q13: push и reputation, и npcAttitude snapshot'ы. Удобно для cross-fallback (attitude → faction тоже).</summary>
        public void BroadcastBothChange(ulong clientId)
        {
            BroadcastReputationChange(clientId);
            BroadcastNpcAttitudeChange(clientId);
        }

        /// <summary>T-KNOW: отправляем свежий reputation + npcAttitude snapshot (с known-фильтрами) клиенту после изменения knowledge.</summary>
        public void BroadcastKnowledgeChange(ulong clientId)
        {
            if (!IsServer) return;
            var snapshot = BuildReputationSnapshot(clientId);
            SendReputationSnapshotToClient(clientId, snapshot);
            var npcSnapshot = BuildNpcAttitudeSnapshot(clientId);
            SendNpcAttitudeSnapshotToClient(clientId, npcSnapshot);
            // T-KNFACT01: заводы едут тем же knowledge-каналом (UnlockFactoryKnowledge шлёт отсюда).
            BroadcastFactoryKnowledgeChange(clientId);
            if (debugMode && ProjectLog.Verbose) Debug.Log($"[QuestServer] BroadcastKnowledgeChange: client={clientId}");
        }

        // ============ T-KNFACT01: знания о заводах VEIL ============

        private FactoryKnowledgeSnapshotDto BuildFactoryKnowledgeSnapshot(ulong clientId)
        {
            var w = QuestWorld.Instance;
            if (w == null) return new FactoryKnowledgeSnapshotDto { entries = null };
            var known = w.GetKnownFactories(clientId);
            var arr = new FactoryKnowledgeEntryDto[known.Count];
            for (int i = 0; i < known.Count; i++)
            {
                var e = known[i];
                arr[i] = new FactoryKnowledgeEntryDto
                {
                    factoryId = e.factoryId ?? "",
                    displayName = e.displayName ?? e.factoryId ?? "",
                    variant = (byte)Mathf.Clamp(e.variant, 0, 255),
                    prefabName = e.prefabName ?? "",
                    authoredX = e.authoredX,
                    authoredY = e.authoredY,
                    authoredZ = e.authoredZ,
                };
            }
            return new FactoryKnowledgeSnapshotDto { entries = arr };
        }

        private void SendFactoryKnowledgeToClient(ulong clientId, FactoryKnowledgeSnapshotDto snapshot)
        {
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null) return;
            netPlayer.ReceiveFactoryKnowledgeTargetRpc(snapshot);
        }

        /// <summary>T-KNFACT01: push завод-снапшота одному клиенту (выдача знания / initial sync).</summary>
        public void BroadcastFactoryKnowledgeChange(ulong clientId)
        {
            if (!IsServer) return;
            SendFactoryKnowledgeToClient(clientId, BuildFactoryKnowledgeSnapshot(clientId));
            if (debugMode && ProjectLog.Verbose) Debug.Log($"[QuestServer] BroadcastFactoryKnowledgeChange: client={clientId}");
        }

        /// <summary>
        /// T-KNFACT01: клиент просит выдать знание о заводе рядом с игроком (proximity-сбор).
        /// Сервер авторитетно проверяет: завод существует в реестре спавнера И игрок в радиусе.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestUnlockFactoryKnowledgeRpc(string factoryId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) { SendRateLimitedResult(clientId, ""); return; }
            if (QuestWorld.Instance == null) return;
            if (string.IsNullOrEmpty(factoryId)) return;
            if (QuestWorld.Instance.IsFactoryKnown(clientId, factoryId)) return;

            var spawner = ProjectC.World.VeilFactory.VeilFactoryWorldSpawner.Instance;
            if (spawner == null || !spawner.ScanFinished) return; // watcher повторит позже
            if (!spawner.TryGetFactory(factoryId, out var info)) return;

            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null) return;
            Vector3 playerPos = netPlayer.GetEffectivePosition();
            Vector3 sitePos = spawner.GetRuntimePosition(info);
            if (Vector3.Distance(playerPos, sitePos) > ProjectC.Knowledge.VeilFactoryDiscoveryWatcher.DiscoveryRadius)
            {
                if (debugMode && ProjectLog.Verbose)
                    Debug.Log($"[QuestServer] RequestUnlockFactoryKnowledge: client {clientId} too far from '{factoryId}' — rejected");
                return;
            }

            ProjectC.Knowledge.KnowledgeManager.EnsureCreated().UnlockFactoryKnowledge(clientId, factoryId);
        }

        /// <summary>T-Q13: NetworkManager.OnClientConnectedCallback handler. Push initial snapshots новому клиенту.
        /// Player object spawn'ится раньше client connect callback, поэтому netPlayer должен быть жив.</summary>
        private void OnClientConnectedForSnapshot(ulong clientId)
        {
            if (!IsServer) return;
            if (debugMode) Debug.Log($"[QuestServer] OnClientConnectedForSnapshot: client={clientId}");

            // T-Q18: load player state from disk → populate QuestWorld dictionaries.
            // No-op если нет save (new player) или Repository == null.
            if (QuestWorld.Instance != null)
            {
                QuestWorld.Instance.LoadPlayer(clientId);
            }

            // T-KNOWLEDGE-V2: push initial recipe knowledge after load
            if (Crafting.CraftingServer.Instance != null)
                Crafting.CraftingServer.Instance.SendRecipeKnowledgeToClient(clientId);

            // Небольшая задержка не нужна — SendTo.Owner RPC дождётся готовности client'а.
            BroadcastBothChange(clientId);
            // T-Q15 fix: defer the initial quest snapshot until the explicit server-side
            // player factory has assigned ConnectedClients[clientId].PlayerObject.
            QueueInitialQuestSnapshot(clientId);
        }

        private void QueueInitialQuestSnapshot(ulong clientId)
        {
            if (!_initialQuestSnapshotPending.Add(clientId)) return;
            StartCoroutine(SendInitialQuestSnapshotWhenPlayerReady(clientId));
        }

        private System.Collections.IEnumerator SendInitialQuestSnapshotWhenPlayerReady(ulong clientId)
        {
            for (int attempt = 0; attempt < InitialQuestSnapshotMaxAttempts; attempt++)
            {
                if (!IsServer || NetworkManager == null || !NetworkManager.ConnectedClients.ContainsKey(clientId))
                {
                    _initialQuestSnapshotPending.Remove(clientId);
                    yield break;
                }

                if (FindNetworkPlayer(clientId) != null)
                {
                    SendQuestSnapshotToClient(clientId);
                    if (ProjectC.Crafting.CraftingServer.Instance != null)
                        ProjectC.Crafting.CraftingServer.Instance.SendRecipeKnowledgeToClient(clientId);
                    // T-KNOWLEDGE-FIX: knownNpcIds/knownFactions доезжают до клиента только когда
                    // PlayerObject уже есть; ранний вызов из OnClientConnectedForSnapshot терялся.
                    BroadcastBothChange(clientId);
                    BroadcastFactoryKnowledgeChange(clientId); // T-KNFACT01
                    // T-CB20/K08: skills-снапшот в том же deferred-retry. Раньше ранний вызов
                    // SendSnapshotToOwner терялся навсегда (retry покрывал рецепты/заводы, не скиллы).
                    if (ProjectC.Skills.SkillsServer.Instance != null)
                        ProjectC.Skills.SkillsServer.Instance.SendSnapshotToOwner(clientId);
                    _initialQuestSnapshotPending.Remove(clientId);
                    yield break;
                }

                yield return new WaitForSeconds(InitialQuestSnapshotRetryIntervalSeconds);
            }

            _initialQuestSnapshotPending.Remove(clientId);
            if (debugMode)
            {
                Debug.LogWarning($"[QuestServer] Initial quest snapshot timed out: no NetworkPlayer for client {clientId} after {InitialQuestSnapshotMaxAttempts} attempts");
            }
        }

        /// <summary>Find NetworkPlayer for clientId (server-side). null если player object не spawned.</summary>
        private NetworkPlayer FindNetworkPlayer(ulong clientId)
        {
            if (NetworkManager == null) return null;
            if (!NetworkManager.ConnectedClients.TryGetValue(clientId, out var cc)) return null;
            return cc.PlayerObject != null ? cc.PlayerObject.GetComponent<NetworkPlayer>() : null;
        }

        // ============================================================
        // T-Q10: Dialog step builder + condition/action evaluators
        // ============================================================

        private DialogStepDto BuildDialogStep(DialogTree tree, string nodeId, ulong clientId)
        {
            try
            {
            if (tree == null || string.IsNullOrEmpty(nodeId))
            {
                return new DialogStepDto { treeId = tree != null ? tree.treeId : "", nodeId = "", isEnd = true };
            }
            var node = tree.GetNode(nodeId);
            if (node == null)
            {
                return new DialogStepDto { treeId = tree.treeId, nodeId = "", isEnd = true };
            }

            // Build options: each edge → option (label, available, reason).
            // T-Q21: filter out edges where hideIfUnavailable && !available — они невидимы для клиента.
            // Store visibleEdges in DialogSession for RequestAdvanceDialogue index mapping.
            var edges = node.edges ?? Array.Empty<DialogueEdge>();
            var visibleEdges = new System.Collections.Generic.List<DialogueEdge>();
            var visibleOptions = new System.Collections.Generic.List<DialogOptionDto>();
            for (int i = 0; i < edges.Length; i++)
            {
                var edge = edges[i];
                if (edge == null) continue;
                bool available = EvaluateConditions(edge, clientId);
                if (!available && edge.hideIfUnavailable)
                {
                    // Skip completely — invisible option.
                    continue;
                }
                visibleOptions.Add(new DialogOptionDto
                {
                    index = i,
                    label = ProjectC.Localization.Loc.Get(edge.label ?? "", edge.label ?? ""),
                    available = available,
                    unavailableReason = available ? "" : "Условие не выполнено"
                });
                visibleEdges.Add(edge);
            }
            var options = visibleOptions.ToArray();
            // Store for RequestAdvanceDialogue index mapping
            var w = ProjectC.Quests.QuestWorld.Instance;
            QuestWorld.DialogSession activeSession = null;
            if (w != null)
            {
                activeSession = w.GetDialogSession(clientId);
                if (activeSession != null) activeSession.visibleEdges = visibleEdges;
            }

            // Resolve speaker
            string speakerNpcId = "";
            string speakerDisplayName = "";
            string speakerText = "";
            if (node.speaker != null && node.speaker.speakerKind == SpeakerRef.Kind.Npc)
            {
                string resolvedNpcId = node.speaker.GetResolvedNpcId();
                if (!string.IsNullOrEmpty(resolvedNpcId))
                {
                    speakerNpcId = resolvedNpcId;
                    // S10: resolve display name on server, so client UI doesn't do lookups.
                    if (questDatabase != null)
                    {
                        var npcDef = questDatabase.GetNpc(resolvedNpcId);
                        if (npcDef != null) speakerDisplayName = ProjectC.Localization.Loc.Get(npcDef.displayName, npcDef.displayName ?? "");
                    }
                }
            }
            if (string.IsNullOrEmpty(speakerNpcId) && activeSession != null && !string.IsNullOrEmpty(activeSession.npcId))
            {
                speakerNpcId = activeSession.npcId;
                if (questDatabase != null)
                {
                    var npcDef = ResolveNpcDefinition(speakerNpcId); // T-CROWD-ID: сессия толпы несёт рантайм-id
                    if (npcDef != null && string.IsNullOrEmpty(speakerDisplayName))
                        speakerDisplayName = ProjectC.Localization.Loc.Get(npcDef.displayName, npcDef.displayName ?? "");
                }
            }
            speakerText = ProjectC.Localization.Loc.Get(node.text ?? "", node.text ?? "");

            string merchantNpcId = activeSession != null && !string.IsNullOrEmpty(activeSession.npcId)
                ? activeSession.npcId
                : speakerNpcId;
            var merchantNpcDef = questDatabase != null && !string.IsNullOrEmpty(merchantNpcId)
                ? ResolveNpcDefinition(merchantNpcId) // T-CROWD-ID
                : null;
            bool hasMerchant = merchantNpcDef != null && merchantNpcDef.IsMerchant;
            bool hasBlacksmith = merchantNpcDef != null && merchantNpcDef.IsBlacksmith;

            // T-DCN01 P2: контекст собеседника (фракция/реп/отношение/квесты) — для рамки диалога и CN.
            bool hasContext = merchantNpcDef != null;
            var dialogContext = hasContext
                ? BuildNpcDialogContext(merchantNpcDef, clientId)
                : default(NpcDialogContextDto);

            return new DialogStepDto
            {
                treeId = tree.treeId,
                nodeId = node.nodeId,
                speakerNpcId = speakerNpcId,
                speakerDisplayName = speakerDisplayName,
                speakerText = speakerText,
                options = options,
                isEnd = false,
                hasMerchant = hasMerchant,
                hasBlacksmith = hasBlacksmith,
                hasContext = hasContext,
                context = dialogContext
            };
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[QuestServer] BuildDialogStep NRE/CSE: tree={tree?.treeId ?? "NULL"} nodeId='{nodeId}' clientId={clientId}: {e.Message}\n{e.StackTrace}");
                return new DialogStepDto { treeId = tree != null ? tree.treeId : "", nodeId = "", isEnd = true };
            }
        }

        /// <summary>Evaluate all conditions (atomic AND) for edge. T-Q06: TriggerId-based convention.</summary>
        private bool EvaluateConditions(DialogueEdge edge, ulong clientId)
        {
            if (edge == null) return true;
            // Single condition (legacy)
            if (edge.condition != null)
            {
                if (!EvaluateSingleCondition(edge.condition, clientId)) return false;
            }
            // Multiple conditions (AND)
            if (edge.conditions != null)
            {
                for (int i = 0; i < edge.conditions.Length; i++)
                {
                    if (edge.conditions[i] == null) continue;
                    if (!EvaluateSingleCondition(edge.conditions[i], clientId)) return false;
                }
            }
            return true;
        }

        private bool EvaluateSingleCondition(DialogueCondition c, ulong clientId)
        {
            if (c == null) return true;
            var w = QuestWorld.Instance;
            if (w == null) return true;
            switch (c.type)
            {
                case DialogueConditionType.HasItem:
                {
                    int itemId = 0;
                    // Priority: requiredItem (ItemData ref) → stringParam (numeric/name)
                    if (c.requiredItem != null)
                        itemId = QuestWorld.ResolveItemId(null, c.requiredItem);
                    if (itemId == 0 && !string.IsNullOrEmpty(c.stringParam))
                        int.TryParse(c.stringParam, out itemId);
                    return InventoryWorld.Instance != null
                        && InventoryWorld.Instance.CountOf(clientId, itemId) >= c.intParam;
                }
                case DialogueConditionType.QuestStateEquals:
                {
                    // Real impl: check quest state by questId and questStateParam.
                    string questId = c.GetResolvedQuestId();
                    var quests = w.GetPlayerQuests(clientId);
                    if (quests == null || string.IsNullOrEmpty(questId)) return true; // unknown questId → allow (stub)
                    for (int i = 0; i < quests.Count; i++)
                    {
                        if (quests[i].questId == questId)
                            return (byte)quests[i].state == (byte)c.questStateParam;
                    }
                    return false; // quest not in player log → not in this state → edge hidden via hideIfUnavailable
                }
                case DialogueConditionType.ReputationAtLeast:
                    return w.GetReputation(clientId, c.EffectiveFactionWireId) >= c.intParam;
                case DialogueConditionType.FlagIsSet:
                    return w.GetFlag(clientId, c.stringParam);
                case DialogueConditionType.TimeOfDayIn:
                {
                    var ctrl = DayNightController.Instance;
                    if (ctrl == null) ctrl = UnityEngine.Object.FindAnyObjectByType<DayNightController>();
                    return ctrl != null && ctrl.CurrentPhase != null && ctrl.CurrentPhase.phaseName == c.stringParam;
                }
                case DialogueConditionType.QuestStageEquals:
                {
                    string questId = c.GetResolvedQuestId();
                    if (string.IsNullOrEmpty(questId)) return false;
                    var quests = w.GetPlayerQuests(clientId);
                    if (quests == null) return false;
                    for (int i = 0; i < quests.Count; i++)
                    {
                        if (quests[i].questId == questId)
                            return string.Equals(quests[i].currentStageId, c.stageIdParam, StringComparison.Ordinal);
                    }
                    return false;
                }
                case DialogueConditionType.QuestCompleted:
                {
                    var st = w.GetPlayerQuestState(clientId, c.GetResolvedQuestId());
                    return st.HasValue && (st.Value == QuestState.Completed || st.Value == QuestState.TurnedIn);
                }
                case DialogueConditionType.QuestDiscovered:
                    return w.GetPlayerQuestState(clientId, c.GetResolvedQuestId()) == QuestState.Discovered;
                case DialogueConditionType.ReputationAtMost:
                    return w.GetReputation(clientId, c.EffectiveFactionWireId) <= c.intParam;
                case DialogueConditionType.NpcAttitudeAtLeast:
                    return w.GetNpcAttitude(clientId, c.GetResolvedNpcId()) >= c.intParam;
                // C6: ещё не реализованы — честно false вместо молчаливого true.
                case DialogueConditionType.CargoHasItem:
                case DialogueConditionType.PlayerInZone:
                case DialogueConditionType.WasNodeVisited:
                    Debug.LogWarning($"[QuestServer] DialogueCondition {c.type} not implemented — evaluating false (was silently true)");
                    return false;
                default:
                    Debug.LogWarning($"[QuestServer] DialogueCondition {c.type} unknown — evaluating false");
                    return false;
            }
        }

        /// <summary>Fire dialog action (server-side). T-Q10: minimal — OfferQuest emits event, others stub.</summary>
        private void FireDialogAction(ulong clientId, string npcId, DialogueAction action)
        {
            if (action == null) return;
            var w = QuestWorld.Instance;
            if (w == null) return;
            switch (action.type)
            {
                case DialogueActionType.OfferQuest:
                    {
                        // T-Q15: real impl — QuestWorld.TryOffer (Discovered → Offered).
                        var qwOffer = QuestWorld.Instance;
                        if (qwOffer == null) break;
                        string offerQuestId = action.GetQuestId();
                        var resultOffer = qwOffer.TryOffer(clientId, offerQuestId);
                        if (debugMode) Debug.Log($"[QuestServer] FireDialogAction: OfferQuest {offerQuestId} to client {clientId} → code={resultOffer.code} msg={resultOffer.message}");
                        // C5 fix: Discovered (code=7) — это УСПЕХ (новый квест в журнале).
                        // Ok (0) — уже был в логе (idempotent). Оба → snapshot push + success=true.
                        bool offerSuccess = resultOffer.code == (byte)QuestResultCode.Ok
                                            || resultOffer.code == (byte)QuestResultCode.Discovered;
                        if (offerSuccess)
                        {
                            SendQuestSnapshotToClient(clientId);
                        }
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = offerSuccess,
                            resultData = resultOffer.message
                        });
                    }
                    break;
                case DialogueActionType.AcceptQuest:
                    {
                        // M11: auto-accept quest — TryOffer + TryAccept (no manual P accept needed).
                        string acceptQuestId = action.GetQuestId();
                        if (string.IsNullOrEmpty(acceptQuestId))
                        {
                            SendDialogActionResultToClient(clientId, new DialogActionResultDto { actionType = (byte)action.type, success = false, resultData = "missing questId" });
                            break;
                        }
                        var qwAccept = QuestWorld.Instance;
                        if (qwAccept == null)
                        {
                            SendDialogActionResultToClient(clientId, new DialogActionResultDto { actionType = (byte)action.type, success = false, resultData = "QuestWorld null" });
                            break;
                        }
                        qwAccept.TryOffer(clientId, acceptQuestId);
                        var acceptResult = qwAccept.TryAccept(clientId, acceptQuestId, npcId);
                        if (debugMode) Debug.Log($"[QuestServer] FireDialogAction: AcceptQuest {acceptQuestId} → code={acceptResult.code} {acceptResult.message}");
                        SendQuestSnapshotToClient(clientId);
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = acceptResult.code == (byte)QuestResultCode.Ok,
                            resultData = acceptResult.message
                        });
                    }
                    break;
                case DialogueActionType.OpenMarket:
                    {
                        // T-Q17: OpenMarket — close dialog + call MarketInteractor.TryOpenMarket.
                        // Edge action: stringParam = zoneId (опционально, hint). Если пусто — local player zone.
                        // TryOpenMarket — client-side, request ContractServer.RequestListRpc RPC.
                        if (debugMode) Debug.Log($"[QuestServer] FireDialogAction: OpenMarket zone='{action.stringParam}'");
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = true,
                            resultData = action.stringParam
                        });
                    }
                    break;
                case DialogueActionType.OpenService:
                    {
                        // T-Q17: OpenService — stub (ServiceUI не существует; только PriceFormula helpers).
                        // Edge action: stringParam = serviceId (опционально).
                        // T-QKN01: честно false (клиент по успеху закрывал диалог в никуда).
                        if (debugMode) Debug.Log($"[QuestServer] FireDialogAction: OpenService serviceId='{action.stringParam}' (T-Q17 stub — ServiceUI TBD)");
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = false,
                            resultData = "service unavailable"
                        });
                    }
                    break;
                case DialogueActionType.DiscoverQuest:
                    {
                        // C8: add quest to log in Discovered state (EventDriven, §K). Same as OfferQuest.
                        string discoverQuestId = action.GetQuestId();
                        if (string.IsNullOrEmpty(discoverQuestId))
                        {
                            SendDialogActionResultToClient(clientId, new DialogActionResultDto { actionType = (byte)action.type, success = false, resultData = "missing questId" });
                            break;
                        }
                        var resultDiscover = w.TryOffer(clientId, discoverQuestId);
                        bool discoverSuccess = resultDiscover.code == (byte)QuestResultCode.Ok
                                               || resultDiscover.code == (byte)QuestResultCode.Discovered;
                        if (discoverSuccess) SendQuestSnapshotToClient(clientId);
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = discoverSuccess,
                            resultData = resultDiscover.message
                        });
                    }
                    break;
                case DialogueActionType.EmitEvent:
                    {
                        // C8: emit custom event → MarkEventOccurred + Publish CustomEvent (WorldEventBus).
                        string eventId = action.stringParam;
                        if (string.IsNullOrEmpty(eventId))
                        {
                            Debug.LogWarning("[QuestServer] FireDialogAction: EmitEvent skipped — eventId empty");
                            SendDialogActionResultToClient(clientId, new DialogActionResultDto { actionType = (byte)action.type, success = false, resultData = "missing eventId" });
                            break;
                        }
                        w.MarkEventOccurred(clientId, eventId);
                        WorldEventBus.Publish(new CustomEvent { PlayerId = clientId, EventId = eventId });
                        if (debugMode) Debug.Log($"[QuestServer] FireDialogAction: EmitEvent '{eventId}' for client {clientId}");
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto { actionType = (byte)action.type, success = true, resultData = eventId });
                    }
                    break;
                case DialogueActionType.FailQuest:
                    {
                        // C8: real Active→Failed (also Discovered/Offered→Failed).
                        string failQuestId = action.GetQuestId();
                        if (string.IsNullOrEmpty(failQuestId))
                        {
                            SendDialogActionResultToClient(clientId, new DialogActionResultDto { actionType = (byte)action.type, success = false, resultData = "missing questId" });
                            break;
                        }
                        var failResult = w.TryFailQuest(clientId, failQuestId, action.stageIdParam);
                        if (debugMode) Debug.Log($"[QuestServer] FireDialogAction: FailQuest {failQuestId} → code={failResult.code} {failResult.message}");
                        if (failResult.code == (byte)QuestResultCode.Ok) SendQuestSnapshotToClient(clientId);
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = failResult.code == (byte)QuestResultCode.Ok,
                            resultData = failResult.message
                        });
                    }
                    break;
                case DialogueActionType.CompleteObjective:
                    {
                        string completeQuestId = action.GetQuestId();
                        if (string.IsNullOrEmpty(completeQuestId))
                        {
                            Debug.LogWarning("[QuestServer] FireDialogAction: CompleteObjective skipped — questId empty");
                            SendDialogActionResultToClient(clientId, new DialogActionResultDto
                            {
                                actionType = (byte)action.type,
                                success = false,
                                resultData = "missing questId"
                            });
                            break;
                        }
                        var sw = ProjectC.Quests.QuestWorld.Instance;
                        bool turnOk = false;
                        if (sw != null)
                        {
                            var playerQuests = sw.GetPlayerQuests(clientId);
                            bool questFound = false;
                            if (playerQuests != null)
                            {
                                foreach (var p in playerQuests)
                                {
                                    if (p.questId == completeQuestId) { questFound = true; break; }
                                }
                            }
                            if (questFound)
                            {
                                if (debugMode) Debug.Log($"[QuestServer] FireDialogAction: CompleteObjective quest={completeQuestId} → TryTurnIn");
                                var turnRes = sw.TryTurnIn(clientId, completeQuestId, npcId);
                                turnOk = turnRes.code == (byte)QuestResultCode.Ok;
                                if (turnOk)
                                {
                                    // T-QKN01: награды клиенту сразу (silent-reputation в ApplyQuestRewards события не даёт).
                                    BroadcastAfterTurnIn(clientId);
                                    SendQuestSnapshotToClient(clientId);
                                }
                            }
                            else if (debugMode)
                            {
                                Debug.Log($"[QuestServer] FireDialogAction: CompleteObjective quest={completeQuestId} — not in player log, stub");
                            }
                        }
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = turnOk,
                            resultData = completeQuestId
                        });
                    }
                    break;
                case DialogueActionType.SetFlag:
                    {
                        // T-QKN01: реализован (раньше стаб success=true, а FlagIsSet-пререквизиты
                        // никогда не становились true). Флаг пишется в worldFlags + сейв.
                        string flagId = action.stringParam ?? "";
                        bool ok = !string.IsNullOrEmpty(flagId) && QuestWorld.Instance != null;
                        if (ok) QuestWorld.Instance.SetFlag(clientId, flagId, true);
                        if (debugMode) Debug.Log($"[QuestServer] FireDialogAction: SetFlag '{flagId}' ok={ok}");
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = ok,
                            resultData = flagId
                        });
                    }
                    break;
                case DialogueActionType.SwitchDialogTree:
                    {
                        // T-QKN01: честно false до реализации (раньше success=true врал дизайнеру).
                        if (debugMode) Debug.LogWarning($"[QuestServer] FireDialogAction: SwitchDialogTree '{action.stringParam}' — не реализован");
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = false,
                            resultData = "switch dialog tree unavailable"
                        });
                    }
                    break;
                case DialogueActionType.EndConversation:
                    {
                        // T-Q15: закрытие сессии делает клиентский Close/EndConversation-flow.
                        if (debugMode && ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[QuestServer] FireDialogAction: {action.type} (handled by client flow)");
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = true
                        });
                    }
                    break;
                case DialogueActionType.GiveItem:
                case DialogueActionType.TakeItem:
                    {
                        // T-Q15: route to InventoryServer. ItemType сериализуется как byte в DTO
                        // (для будущего GiveCargoItem будет ItemType.Cargo).
                        // T-Q27: prefer action.itemId (explicit) over action.stringParam (legacy name).
                        var itemType = action.itemType;
                        // Default to Resources если явно None (== 0 enum default).
                        if ((int)itemType == 0) itemType = ProjectC.Items.ItemType.Resources;
                        bool ok;
                        if (action.type == DialogueActionType.GiveItem)
                        {
                            // T-QUEDIT v2: resolve itemId — prefer action.itemRef (ItemData) → action.itemId → stringParam.
                            int itemId = action.GetResolvedItemId();
                            if (itemId <= 0)
                            {
                                Debug.LogWarning($"[QuestServer] FireDialogAction: GiveItem skipped — invalid itemId='{action.stringParam}' (itemId field={action.itemId})");
                                SendDialogActionResultToClient(clientId, new DialogActionResultDto
                                {
                                    actionType = (byte)action.type,
                                    success = false,
                                    resultData = $"invalid itemId='{action.stringParam}'"
                                });
                                break;
                            }
                            // S1 fix: honour quantity (intParam). AddItemDirect adds ONE item per call → loop.
                            int giveCount = action.intParam > 0 ? action.intParam : 1;
                            var invGive = ProjectC.Items.InventoryWorld.Instance;
                            if (invGive != null)
                            {
                                var resolvedDefinition = invGive.GetItemDefinition(itemId);
                                if (resolvedDefinition != null && resolvedDefinition.itemType == ProjectC.Items.ItemType.Key)
                                    itemType = ProjectC.Items.ItemType.Key;
                                ok = true;
                                for (int n = 0; n < giveCount; n++)
                                {
                                    var r = itemType == ProjectC.Items.ItemType.Key
                                        ? invGive.AddKeyItemDirect(clientId, itemId)
                                        : invGive.AddItemDirect(clientId, itemId, itemType);
                                    if (!r.IsSuccess)
                                    {
                                        ok = false;
                                        if (debugMode) Debug.Log($"[QuestServer] FireDialogAction: GiveItem id={itemId} x{giveCount} → fail at {n + 1}/{giveCount}: {r.code} ({r.message})");
                                        break;
                                    }
                                }
                                if (debugMode && ok) Debug.Log($"[QuestServer] FireDialogAction: GiveItem id={itemId} x{giveCount} → ok");
                            }
                            else { ok = false; }
                        }
                        else
                        {
                            // T-QUEDIT v2: resolve itemId — itemRef → itemId → stringParam.
                            int itemId = action.GetResolvedItemId();
                            if (itemId <= 0)
                            {
                                Debug.LogWarning($"[QuestServer] FireDialogAction: TakeItem skipped — invalid itemId='{action.stringParam}' (itemId field={action.itemId})");
                                SendDialogActionResultToClient(clientId, new DialogActionResultDto
                                {
                                    actionType = (byte)action.type,
                                    success = false,
                                    resultData = $"invalid itemId='{action.stringParam}'"
                                });
                                break;
                            }
                            // TryRemove (T-Q14): server-remove from inventory.
                            if (ProjectC.Items.Network.InventoryServer.Instance != null)
                            {
                                ok = ProjectC.Items.Network.InventoryServer.Instance.TryRemove(clientId, itemId, itemType, action.intParam);
                                if (debugMode) Debug.Log($"[QuestServer] FireDialogAction: TakeItem id={itemId} x{action.intParam} → {ok}");
                            }
                            else { ok = false; }
                        }
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = ok,
                            resultData = action.stringParam
                        });
                    }
                    break;
                case DialogueActionType.GiveCredits:
                    {
                        // T-Q16: server-side modify credits via TradeWorld.Repository.
                        if (action.intParam == 0)
                        {
                            // No-op (можно использовать как тестовая action).
                            if (debugMode) Debug.Log($"[QuestServer] FireDialogAction: GiveCredits 0 (no-op)");
                            SendDialogActionResultToClient(clientId, new DialogActionResultDto
                            {
                                actionType = (byte)action.type,
                                success = true,
                                resultData = "0"
                            });
                            break;
                        }
                        var repo = ProjectC.Trade.Core.TradeWorld.Instance != null ? ProjectC.Trade.Core.TradeWorld.Instance.Repository : null;
                        if (repo == null)
                        {
                            Debug.LogWarning("[QuestServer] FireDialogAction: GiveCredits — TradeWorld.Repository == null");
                            SendDialogActionResultToClient(clientId, new DialogActionResultDto
                            {
                                actionType = (byte)action.type,
                                success = false,
                                resultData = "no repository"
                            });
                            break;
                        }
                        float currentCredits = repo.GetCredits(clientId);
                        float newCredits = Mathf.Max(0f, currentCredits + action.intParam);
                        repo.SetCredits(clientId, newCredits);
                        if (debugMode) Debug.Log($"[QuestServer] FireDialogAction: GiveCredits delta={action.intParam} {currentCredits:F0}→{newCredits:F0}");
                        // T-Q16 fix: push fresh contract snapshot so ContractClientState.credits updates UI.
                        if (ProjectC.Trade.Network.ContractServer.Instance != null)
                            ProjectC.Trade.Network.ContractServer.Instance.PushPlayerSnapshot(clientId);
                        // M11 fix: push inventory snapshot with updated credits (InventorySnapshotDto.credits now reads from Repository).
                        if (ProjectC.Items.Network.InventoryServer.Instance != null)
                            ProjectC.Items.Network.InventoryServer.Instance.PushSnapshot(clientId);
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = true,
                            resultData = action.intParam.ToString(),
                            intParam = action.intParam  // T-Q25
                        });
                    }
                    break;
                case DialogueActionType.AddReputation:
                    {
                        // T-Q16: server-side modify reputation via QuestWorld (T-Q13).
                        if (QuestWorld.Instance == null) break;
                        int delta = action.intParam;
                        int factionWireId = action.EffectiveFactionWireId;
                        string factionLabel = action.factionRef != null
                            ? action.factionRef.EffectiveFactionKey
                            : action.factionParam.ToString();
                        if (factionWireId <= 0)
                        {
                            Debug.LogWarning($"[QuestServer] FireDialogAction: AddReputation skipped — faction=None");
                            SendDialogActionResultToClient(clientId, new DialogActionResultDto
                            {
                                actionType = (byte)action.type,
                                success = false,
                                resultData = "faction=None"
                            });
                            break;
                        }
                        int newValue = QuestWorld.Instance.ModifyReputation(clientId, factionWireId, delta);
                        if (debugMode) Debug.Log($"[QuestServer] FireDialogAction: AddReputation faction={factionLabel} wireId={factionWireId} delta={delta} newValue={newValue}");
                        // M11 fix: push reputation snapshot to client so CharacterWindow updates.
                        BroadcastReputationChange(clientId);
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = true,
                            resultData = $"{factionLabel}:{newValue}",
                            intParam = delta  // T-Q25
                        });
                    }
                    break;
                case DialogueActionType.AddNpcAttitude:
                    {
                        // T-Q16: server-side modify npc attitude via QuestWorld (T-Q13).
                        if (QuestWorld.Instance == null) break;
                        string targetNpcId = action.GetNpcId();
                        if (string.IsNullOrEmpty(targetNpcId))
                        {
                            Debug.LogWarning($"[QuestServer] FireDialogAction: AddNpcAttitude skipped — npcId empty");
                            SendDialogActionResultToClient(clientId, new DialogActionResultDto
                            {
                                actionType = (byte)action.type,
                                success = false,
                                resultData = "npcId empty"
                            });
                            break;
                        }
                        int delta = action.intParam;
                        int newAttitude = QuestWorld.Instance.ModifyNpcAttitude(clientId, targetNpcId, delta);
                        if (debugMode) Debug.Log($"[QuestServer] FireDialogAction: AddNpcAttitude npc={targetNpcId} delta={delta} newValue={newAttitude}");
                        // M11 fix: push npc attitude snapshot so dialog badge updates.
                        BroadcastNpcAttitudeChange(clientId);
                        // ModifyNpcAttitude already publishes NpcAttitudeChangedEvent + broadcast + cross-faction.
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = true,
                            resultData = $"{targetNpcId}:{newAttitude}",
                            intParam = delta  // T-Q25
                        });
                    }
                    break;
                case DialogueActionType.GiveCargoItem:
                case DialogueActionType.TakeCargoItem:
                    // T-QKN01: честно false (груз корабля диалог-действиями пока не выдаётся).
                    if (debugMode) Debug.LogWarning($"[QuestServer] FireDialogAction: {action.type} — не реализован");
                    SendDialogActionResultToClient(clientId, new DialogActionResultDto
                    {
                        actionType = (byte)action.type,
                        success = false,
                        resultData = "cargo actions unavailable"
                    });
                    break;
                case DialogueActionType.UnlockRecipe:
                    {
                        string recipeKey = action.recipeRef != null && !string.IsNullOrEmpty(action.recipeRef.RecipeId)
                            ? action.recipeRef.RecipeId
                            : action.stringParam;
                        bool unlockedAny = false;
                        // T-GT01R1: массовый unlock ("all"/"*") убран из диалогов — знания открываются
                        // чертежами станций и поименными unlock-действиями; UnlockAllRecipes остаётся
                        // только debug-инструментом CraftingWorld, не диалог-действием.
                        if (!string.IsNullOrEmpty(recipeKey) &&
                            !string.Equals(recipeKey, "all", System.StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(recipeKey, "*", System.StringComparison.OrdinalIgnoreCase))
                        {
                            // Поддержка списка recipeId через запятую или точку с запятой (для пакетов рецептов по категориям)
                            var parts = recipeKey.Split(new[] { ',', ';' }, System.StringSplitOptions.RemoveEmptyEntries);
                            for (int pi = 0; pi < parts.Length; pi++)
                            {
                                string rid = parts[pi].Trim();
                                if (!string.IsNullOrEmpty(rid) && ProjectC.Crafting.CraftingWorld.UnlockRecipeKnowledge(clientId, rid))
                                    unlockedAny = true;
                            }
                        }
                        QuestWorld.Instance?.SavePlayer(clientId);
                        ProjectC.Crafting.CraftingServer.Instance?.SendRecipeKnowledgeToClient(clientId);
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = unlockedAny,
                            resultData = recipeKey ?? ""
                        });
                    }
                    break;
                case DialogueActionType.UnlockVeilFactory:
                    {
                        // T-KNFACT01: NPC выдаёт знание о заводе(ах) — stringParam = factoryId
                        // (список через запятую допустим, как у UnlockRecipe). Тост придёт
                        // diff'ом KnowledgeToast по снапшоту; здесь — только результат действия.
                        string keys = action.stringParam ?? "";
                        bool unlockedAny = false;
                        var names = new System.Collections.Generic.List<string>();
                        if (!string.IsNullOrEmpty(keys))
                        {
                            var parts = keys.Split(new[] { ',', ';' }, System.StringSplitOptions.RemoveEmptyEntries);
                            var km = ProjectC.Knowledge.KnowledgeManager.EnsureCreated();
                            for (int pi = 0; pi < parts.Length; pi++)
                            {
                                string fid = parts[pi].Trim();
                                if (string.IsNullOrEmpty(fid)) continue;
                                if (km.UnlockFactoryKnowledge(clientId, fid))
                                {
                                    unlockedAny = true;
                                    var entry = QuestWorld.Instance != null
                                        ? QuestWorld.Instance.GetKnownFactories(clientId).Find(e => e.factoryId == fid)
                                        : null;
                                    names.Add(entry != null && !string.IsNullOrEmpty(entry.displayName) ? entry.displayName : fid);
                                }
                            }
                        }
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = unlockedAny,
                            resultData = string.Join(", ", names)
                        });
                    }
                    break;
                case DialogueActionType.ResetRecipes:
                    {
                        int cleared = ProjectC.Crafting.CraftingWorld.ClearAllRecipeKnowledge(clientId);
                        QuestWorld.Instance?.SavePlayer(clientId);
                        ProjectC.Crafting.CraftingServer.Instance?.SendRecipeKnowledgeToClient(clientId);
                        SendDialogActionResultToClient(clientId, new DialogActionResultDto
                        {
                            actionType = (byte)action.type,
                            success = true,
                            resultData = $"cleared:{cleared}",
                            intParam = cleared
                        });
                    }
                    break;
            }
        }

        private void SendDialogStepToClient(ulong clientId, DialogStepDto step)
        {
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null)
            {
                if (debugMode) Debug.LogWarning($"[QuestServer] SendDialogStepToClient: no NetworkPlayer for client {clientId}");
                return;
            }
            netPlayer.ReceiveDialogStepTargetRpc(step);
        }
        private void SendDialogActionResultToClient(ulong clientId, DialogActionResultDto result)
        {
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null) return;
            netPlayer.ReceiveDialogActionResultTargetRpc(result);
        }

        private void SendMerchantShopSnapshotToClient(ulong clientId, NpcDefinition npc)
        {
            if (QuestWorld.Instance == null || npc == null) return;
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null) return;
            var snap = QuestWorld.Instance.BuildMerchantShopSnapshot(clientId, npc);
            netPlayer.ReceiveMerchantShopSnapshotTargetRpc(snap);
        }

        private void SendMerchantTradeResultToClient(ulong clientId, MerchantTradeResultDto result)
        {
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null) return;
            netPlayer.ReceiveMerchantTradeResultTargetRpc(result);
        }

        private void SendBlacksmithShopSnapshotToClient(ulong clientId, NpcDefinition npc)
        {
            if (QuestWorld.Instance == null || npc == null) return;
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null) return;
            var snap = QuestWorld.Instance.BuildBlacksmithShopSnapshot(clientId, npc);
            netPlayer.ReceiveBlacksmithShopSnapshotTargetRpc(snap);
        }

        private void SendBlacksmithUpgradeResultToClient(ulong clientId, BlacksmithUpgradeResultDto result)
        {
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null) return;
            netPlayer.ReceiveBlacksmithUpgradeResultTargetRpc(result);
        }
    }
}
