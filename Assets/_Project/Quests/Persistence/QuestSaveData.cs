// T-Q18: POCO для JSON-сериализации quest state. Single file per player.
// All fields сериализуются через UnityEngine.JsonUtility (см. JsonQuestStateRepository).

using System;
using System.Collections.Generic;

namespace ProjectC.Quests.Persistence
{
    /// <summary>Per-quest instance state (subset of QuestInstance, save-friendly).</summary>
    [Serializable]
    public class QuestSaveEntry
    {
        public string questId = "";
        public byte state = 0; // QuestState enum
        public string currentStageId = "";
        public long acceptedAtUnix = 0;
        public long completedAtUnix = 0;
        public bool isTracked = false;
        public List<ObjectiveSaveEntry> objectiveProgress = new List<ObjectiveSaveEntry>();
    }

    [Serializable]
    public class ObjectiveSaveEntry
    {
        public string objectiveId = "";
        public int currentCount = 0;
        public bool completed = false;
        // T-MCN02 P12: baseline контрактных целей (additive — старые сейвы дают -1 = захватить при первом evaluate).
        public int contractBaseline = -1;
    }

    [Serializable]
    public class FactionRepSaveEntry
    {
        public int factionId = 0; // Stable faction wireId; legacy saves 1..15 remain unchanged.
        public int value = 0;
    }

    [Serializable]
    public class NpcAttitudeSaveEntry
    {
        public string npcId = "";
        public int value = 0;
    }

    [Serializable]
    public class NpcTradeRepSaveEntry
    {
        public string npcId = "";
        public float remainder = 0f;
    }

    [Serializable]
    public class FactionTradeRepSaveEntry
    {
        public int factionId = 0;
        public float remainder = 0f;
    }

    [Serializable]
    public class BlacksmithUpgradedItemSaveEntry
    {
        public int itemId = 0;
        public int instanceId = 0;
        public int upgradedTier = 0; // BlacksmithUpgradeTier
        public long seed = 0;
        public string displayName = "";
        public string statsDiffSummary = "";
        public int finalPrice = 0;
        public ProjectC.Items.Variation.ItemVariationBaseStats finalStats;
    }

    [Serializable]
    public class StringSetSaveEntry
    {
        public string setName = ""; // "eventsOccurred" / "contractsCompleted" / "contractsAccepted" / "npcTalkedTo" / "worldFlags"
        public List<string> values = new List<string>();
    }

    /// <summary>T-KNFACT01: знание о заводе VEIL (снапшот на момент выдачи — authored-позиция,
    /// НЕ runtime: ребайз FO не должен ломать сохранённую точку).</summary>
    [Serializable]
    public class VeilFactoryKnowledgeEntry
    {
        public string factoryId = "";
        public string displayName = "";
        public int variant = 0;
        public string prefabName = "";
        public float authoredX, authoredY, authoredZ;
    }

    /// <summary>T-MODQ01: одно квестовое право на бесплатную установку корабельного модуля.
    /// consumed-записи сохраняются как история (правило «один грант одного moduleId на аккаунт»).</summary>
    [Serializable]
    public class OwnedShipModuleSaveEntry
    {
        public string grantId = "";
        public string moduleId = "";
        public string sourceQuestId = "";
        public long grantedAtUnix = 0;
        public bool consumed = false;
    }

    /// <summary>Full player state snapshot. Saved as one JSON file per clientId.</summary>
    [Serializable]
    public class QuestSaveData
    {
        public int version = 1;
        public long savedAtUnix = 0;

        public List<QuestSaveEntry> quests = new List<QuestSaveEntry>();
        public List<FactionRepSaveEntry> reputation = new List<FactionRepSaveEntry>();
        public List<NpcAttitudeSaveEntry> npcAttitude = new List<NpcAttitudeSaveEntry>();

        // Sets: eventsOccurred, contractsCompleted, contractsAccepted, npcTalkedTo, worldFlags.
        public List<StringSetSaveEntry> stringSets = new List<StringSetSaveEntry>();

        // === T-KNOW: Knowledge system ===
        public List<int> knownFactions = new List<int>();   // Stable faction wireIds for JsonUtility
        public List<string> knownNpcs = new List<string>();

        // === T-KNOWLEDGE-V3: Recipe knowledge (string keys) ===
        public List<string> knownRecipes = new List<string>();  // recipeId (string, V3 stable key)

        // === T-KNFACT01: знания о заводах VEIL (подгруппа «Заводы», смертью не теряются) ===
        public List<VeilFactoryKnowledgeEntry> knownFactories = new List<VeilFactoryKnowledgeEntry>();

        // === T-MERCH01: Дробные накопители репутации от торговли с NPC (+0.1 за 100 CR) ===
        public List<NpcTradeRepSaveEntry> npcTradeRepRemainders = new List<NpcTradeRepSaveEntry>();
        public List<FactionTradeRepSaveEntry> factionTradeRepRemainders = new List<FactionTradeRepSaveEntry>();

        // === T-SMITH01: Улучшенные у кузнеца предметы игрока (на базе ItemVariation) ===
        public List<BlacksmithUpgradedItemSaveEntry> upgradedInventoryItems = new List<BlacksmithUpgradedItemSaveEntry>();

        // === T-MODQ01: квестовые права на бесплатную установку корабельных модулей ===
        public List<OwnedShipModuleSaveEntry> ownedShipModules = new List<OwnedShipModuleSaveEntry>();
    }
}
