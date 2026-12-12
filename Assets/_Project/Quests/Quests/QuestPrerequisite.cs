// T-Q04: QuestPrerequisite — condition для доступности квеста.
// См. docs/NPC_quests/02_V2_ARCHITECTURE.md §2.3.4 (prerequisites sub-structure).
//
// Заменяет в composite-паттерне T-Q03: единичный atomic prerequisite на квест.
// Несколько prerequisite → QuestDefinition.prerequisites[] (AND на runtime).

using System;
using UnityEngine;
using ProjectC.Factions;

namespace ProjectC.Quests
{
    /// <summary>
    /// Top-level prerequisite types. Все atomic (без composite).
    /// </summary>
    public enum QuestPrerequisiteType : byte
    {
        /// <summary>Quest stringParam is Completed or TurnedIn.</summary>
        QuestCompleted = 0,
        /// <summary>Quest stringParam is in Active state (для квестов-цепочек).</summary>
        QuestActive = 1,
        /// <summary>Reputation с factionParam >= intParam.</summary>
        ReputationAtLeast = 2,
        /// <summary>NpcAttitude с NPC id stringParam >= intParam.</summary>
        NpcAttitudeAtLeast = 3,
        /// <summary>Player has itemTradeItemId in inventory (count >= requiredQuantity).</summary>
        HaveItem = 4,
        /// <summary>Global flag stringParam is set.</summary>
        FlagIsSet = 5,
        /// <summary>Player faction is stringParam (deprecated — usually use ReputationAtLeast).</summary>
        PlayerFaction = 6,
        /// <summary>T-MCN02 P12: завершено >= max(1,intParam) контрактов (lifetime, фильтры ниже).</summary>
        ContractCompleted = 7
    }

    /// <summary>
    /// Single atomic prerequisite. Multiple prerequisites AND-combine на server.
    /// </summary>
    [Serializable]
    public class QuestPrerequisite
    {
        public QuestPrerequisiteType type = QuestPrerequisiteType.QuestCompleted;

        [Tooltip("Primary string param: questId / npcId / itemId / flagId. Оставлено для CSV. requiredQuest приоритетнее.")]
        public string stringParam = "";

        [Tooltip("Quest reference (для QuestCompleted). Перетащи .asset из Data/Quests/. Приоритетнее stringParam.")]
        public QuestDefinition requiredQuest;

        [Tooltip("NPC reference (для NpcAttitudeAtLeast). Перетащи NpcDefinition. Приоритетнее stringParam.")]
        public NpcDefinition requiredNpc;

        [Tooltip("Numeric param: reputation / NpcAttitude threshold / item count.")]
        public int intParam = 0;

        [Tooltip("FactionDefinition reference (для ReputationAtLeast). Приоритетнее legacy factionParam.")]
        public FactionDefinition factionRef;

        [Tooltip("Legacy faction param (для ReputationAtLeast).")]
        public FactionId factionParam = FactionId.None;

        [Tooltip("T-MCN02 P12: локация отправления для ContractCompleted (пусто = любая).")]
        public string contractFromLocationId = "";

        [Tooltip("T-MCN02 P12: фильтр товара (Trade itemId, пусто = любой) для ContractCompleted.")]
        public string contractItemId = "";

        public int EffectiveFactionWireId => factionRef != null ? factionRef.EffectiveWireId : (int)factionParam;
    }
}
