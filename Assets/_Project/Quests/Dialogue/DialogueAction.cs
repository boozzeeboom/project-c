// T-Q03: DialogueAction — single-class atomic pattern.
// См. docs/NPC_quests/02_V2_ARCHITECTURE.md §2.3.11.
//
// Design choice: НЕТ composite (Sequence/Parallel children) в v1 —
// та же причина что в DialogueCondition (Unity serialization depth limit).
// Вместо этого: Edge.action — ОДИН atomic action. Для последовательности
// действий используется массив actions в QuestStage.onEnterActions/
// onCompleteActions (T-Q04) — они выполняются в порядке массива.
//
// Это компромисс: теряем Parallel (но в MMO quests он редок — почти
// всё линейно). Sequence эмулируется через упорядоченный массив.

using System;
using UnityEngine;
using ProjectC.Factions;
using ProjectC.Items;
using ProjectC.Quests;

namespace ProjectC.Dialogue
{
    /// <summary>
    /// Atomic action types. Каждое действие — single field, никакой рекурсии.
    /// Multiple actions на одном stage выполняются в порядке массива (Sequence).
    /// </summary>
    public enum DialogueActionType : byte
    {
        // ============ Quest (server) ============
        /// <summary>Server: QuestServer.TryOffer(playerId, questId=stringParam).</summary>
        OfferQuest = 10,
        /// <summary>Server: mark objective (questId=stringParam, objectiveId=stageIdParam) complete.</summary>
        CompleteObjective = 11,
        /// <summary>Server: fail quest (questId=stringParam, reason=stageIdParam).</summary>
        FailQuest = 12,
        /// <summary>Server: add quest to log in Discovered state (EventDriven, §K).</summary>
        DiscoverQuest = 13,
        /// <summary>Server: auto-accept quest (stringParam) — TryOffer+TryAccept. For dialog-driven immediate acceptance.</summary>
        AcceptQuest = 14,

        // ============ Inventory / Cargo ============
        /// <summary>Add intParam of item stringParam to character inventory.</summary>
        GiveItem = 20,
        /// <summary>Remove intParam of item stringParam from character inventory.</summary>
        TakeItem = 21,
        /// <summary>Add intParam of cargo item stringParam (TradeItemId) to active ship.</summary>
        GiveCargoItem = 22,
        /// <summary>Remove intParam of cargo item from active ship.</summary>
        TakeCargoItem = 23,

        // ============ Currency / Reputation / Attitude ============
        /// <summary>Add intParam credits to player wallet.</summary>
        GiveCredits = 30,
        /// <summary>Add intParam reputation delta with factionParam.</summary>
        AddReputation = 31,
        /// <summary>Add intParam NpcAttitude delta with NPC id stringParam.</summary>
        AddNpcAttitude = 32,

        // ============ Market / Service ============
        /// <summary>Open MarketWindow for zone stringParam. Sub-flow: dialog resumes on close.</summary>
        OpenMarket = 40,
        /// <summary>Open service UI (Repair/Refuel) at current zone. Sub-flow.</summary>
        OpenService = 41,

        // ============ World state ============
        /// <summary>Set global flag stringParam (server-side flag store).</summary>
        SetFlag = 50,
        /// <summary>Emit custom event stringParam через WorldEventBus (T-Q06).</summary>
        EmitEvent = 51,
        /// <summary>Switch active DialogTree (NPC.runtime.currentTree) to stringParam.</summary>
        SwitchDialogTree = 52,
        /// <summary>T-CRAFT-REV01: Открыть знание рецепта (recipeRef или stringParam = recipeId, либо "all" для всех рецептов).</summary>
        UnlockRecipe = 55,
        /// <summary>T-CRAFT-REV01: Сбросить (забыть) все известные рецепты для тестирования закрытости знаний.</summary>
        ResetRecipes = 56,
        /// <summary>T-KNFACT01: Выдать знание о заводе VEIL (stringParam = factoryId, можно список через запятую).
        /// NPC-версия будущей выдачи координат: «спроси меня про заводы» → действие в диалоге.</summary>
        UnlockVeilFactory = 57,
        /// <summary>Close the dialog window. No params. Use on edge with targetNodeId == "" as "Goodbye" option.</summary>
        EndConversation = 60
    }

    /// <summary>
    /// A single atomic server-side effect. Multiple actions на stage/
    /// edge выполняются в порядке (Sequence, через массив в caller).
    /// </summary>
    [Serializable]
    public class DialogueAction
    {
        [Tooltip("Тип действия (atomic).")]
        public DialogueActionType type = DialogueActionType.EndConversation;

        [Tooltip("Primary string param: questId / itemName (legacy) / npcId / eventId / treeId / market zoneId / flag id. Оставлено для CSV.")]
        public string stringParam = "";

        [Tooltip("Quest reference (для OfferQuest, AcceptQuest, CompleteObjective, FailQuest, DiscoverQuest). Перетащи QuestDefinition.")]
        public QuestDefinition questRef;

        [Tooltip("NPC reference (для AddNpcAttitude). Перетащи NpcDefinition.")]
        public NpcDefinition npcRef;

        [Tooltip("DialogTree reference (для SwitchDialogTree). Перетащи DialogTree.")]
        public DialogTree dialogTreeRef;

        [Tooltip("Secondary string param: objectiveId / service id / dialog nodeId.")]
        public string stageIdParam = "";

        [Tooltip("Numeric param: quantity / credits / reputation delta / attitude delta.")]
        public int intParam = 0;

        [Tooltip("FactionDefinition reference (для AddReputation). Приоритетнее legacy factionParam.")]
        public FactionDefinition factionRef;

        [Tooltip("Legacy faction param (для AddReputation).")]
        public FactionId factionParam = FactionId.None;

        public int EffectiveFactionWireId => factionRef != null ? factionRef.EffectiveWireId : (int)factionParam;

        // T-Q27: explicit itemId for GiveItem/TakeItem (replaces fragile stringParam=name lookup).
        [Tooltip("T-Q27: explicit item id (для GiveItem/TakeItem). Если 0 — fallback на itemRef/stringParam name.")]
        public int itemId = 0;

        [Tooltip("Item reference (для GiveItem/TakeItem). Перетащи ItemData. Приоритетнее itemId.")]
        public ItemData itemRef;

        [Tooltip("Recipe reference (для UnlockRecipe). Перетащи RecipeData из Resources/Crafting/Recipes/.")]
        public ProjectC.Crafting.RecipeData recipeRef;

        [Tooltip("T-Q27: ItemType for GiveItem (по умолчанию Resources).")]
        public ItemType itemType = ItemType.Resources;

        // ── T-QUEDIT v2: resolution helpers (object-ref priority over string) ──

        /// <summary>Resolve questId: questRef приоритетнее stringParam.</summary>
        public string GetQuestId() => questRef != null ? questRef.questId : stringParam;

        /// <summary>Resolve npcId: npcRef приоритетнее stringParam.</summary>
        public string GetNpcId() => npcRef != null ? npcRef.npcId : stringParam;

        /// <summary>Resolve dialog tree id: dialogTreeRef приоритетнее stringParam.</summary>
        public string GetDialogTreeId() => dialogTreeRef != null ? dialogTreeRef.name : stringParam;

        /// <summary>Resolve item for GiveItem/TakeItem: itemRef приоритетнее itemId/stringParam.</summary>
        public ItemData GetItemRef() => itemRef;

        /// <summary>Resolve item id: itemRef (ItemData) → itemId (int) → stringParam (name lookup).</summary>
        public int GetResolvedItemId()
        {
            if (itemRef != null) return QuestWorld.ResolveItemId(null, itemRef);
            if (itemId != 0) return itemId;
            if (!string.IsNullOrEmpty(stringParam)) return QuestWorld.ResolveItemId(stringParam);
            return 0;
        }
    }
}
