// T-Q02: NpcDefinition ScriptableObject (v2-replacement for v1 NpcData).
// См. docs/NPC_quests/02_V2_ARCHITECTURE.md §2.3.3 + §2.3.3a (AttitudeLink)
// + §7.1 (пример Mira). T-Q02 добавляет attitudeLinks[] per 09_OPEN_QUESTIONS.md §G.
//
// T-QUEDIT v2: questOfferRefs / questTurnInRefs (QuestDefinition[]) для drag-and-drop
// поверх legacy questOffers / questTurnIns (string[]). GetQuestOfferIds() / GetQuestTurnInIds()
// возвращают IDs из refs (приоритет) или string-фолбэк.

using System;
using UnityEngine;
using ProjectC.Dialogue;
using ProjectC.Items;

namespace ProjectC.Quests
{
    /// <summary>
    /// Per-NPC cross-faction influence: improving or worsening relationship with
    /// this NPC drags the related faction's reputation up/down.
    /// MVA: storage is live, cross-calc is applied in <c>QuestWorld.ModifyNpcAttitude</c>
    /// (T-Q13). Full formula → v2.
    /// </summary>
    [Serializable]
    public class AttitudeLink
    {
        [Tooltip("Фракция, репутация с которой сдвигается при изменении отношений с этим NPC. Приоритетнее legacy targetFaction.")]
        public Factions.FactionDefinition targetFactionRef;

        [Tooltip("Legacy target faction. Используется как fallback для старых ассетов.")]
        public Factions.FactionId targetFaction = Factions.FactionId.None;

        public int EffectiveFactionWireId => targetFactionRef != null ? targetFactionRef.EffectiveWireId : (int)targetFaction;

        [Tooltip("Дельта для targetFaction, когда отношение с этим NPC улучшается (может быть отрицательной — \"прокачка с вражеским NPC бьёт по союзной фракции\")")]
        public int deltaOnLike = 0;

        [Tooltip("Дельта для targetFaction, когда отношение с этим NPC ухудшается (например +3 к враждебной фракции, когда ты ссоришься с нашим NPC)")]
        public int deltaOnDislike = 0;
    }

    /// <summary>
    /// Service flags an NPC can provide. Bit flags so multiple can be set.
    /// Drives <c>DialogueAction.OpenMarket</c> / <c>OpenService</c> availability.
    /// </summary>
    [Flags]
    public enum NpcService
    {
        None = 0,
        Trade = 1 << 0,      // торговец (artifact vendor, common vendor)
        Repair = 1 << 1,     // ремонт корабля / модулей
        Refuel = 1 << 2,     // заправка / пополнение расходников
        Restock = 1 << 3,    // пополнение стандартного ассортимента
        Banking = 1 << 4,    // (future) кредиты / escrow
        Healing = 1 << 5,    // (future) лечение / статус-effects
        Blacksmith = 1 << 6  // T-SMITH01: кузнец (улучшение любых pickable items)
    }

    /// <summary>
    /// Canonical v2 NPC data. Replaces v1 <c>ProjectC.World.Npc.NpcData</c>
    /// (kept for backward compat as v1, slated for deletion in T-Q19).
    /// </summary>
    /// <remarks>
    /// Backend wiring (<c>NpcEntity</c> NetworkBehaviour + scene placement +
    /// <c>ScenePlacedObjectSpawner</c>) lands in T-Q05. Until then this SO
    /// can be authored in the Inspector and saved — no runtime use.
    /// </remarks>
    [CreateAssetMenu(fileName = "Npc_", menuName = "ProjectC/NPC Definition", order = 100)]
    public class NpcDefinition : ScriptableObject
    {
        [Header("Identity")]
        [Tooltip("Уникальный ID NPC (например: 'mira_01', 'zoric_03'). Используется сервером как ключ в quest/attitude таблицах — НЕ МЕНЯТЬ после релиза.")]
        public string npcId = "";

        [Tooltip("Отображаемое имя (loc key в будущем)")]
        public string displayName = "Unknown NPC";

        [Tooltip("Фракция NPC как FactionDefinition reference. Приоритетнее legacy faction.")]
        public Factions.FactionDefinition factionRef;

        [Tooltip("Legacy enum faction. Используется как fallback для старых ассетов.")]
        public Factions.FactionId faction = Factions.FactionId.Neutral;

        public int EffectiveFactionWireId => factionRef != null ? factionRef.EffectiveWireId : (int)faction;

        [Header("Visuals")]
        [Tooltip("Портрет для DialogWindow (256x256+ желательно)")]
        public Sprite portrait;

        [Tooltip("Префаб NPC (mesh + animator + collider). T-Q05: scene placement через NpcEntity.")]
        public GameObject prefab;

        [Tooltip("Префикс имён Animator-триггеров (T-Q05: NpcEntity использует при вызове SetTrigger). " +
                 "Один SO AnimatorConfig не создаём в T-Q02 — обходимся string prefix, миграция позже при необходимости.")]
        public string animatorTriggerPrefix = "";

        [Header("Dialogue")]
        [Tooltip("Default dialog tree. Можно свапнуть в runtime через DialogueAction.SwitchDialogTree.")]
        public DialogTree defaultDialogTree;

        [Header("Quests")]
        [Tooltip("QuestId, которые этот NPC может предложить (dialogue offer → QuestServer.TryOffer). Оставлено для CSV-импорта. questOfferRefs приоритетнее.")]
        public string[] questOffers = Array.Empty<string>();

        [Tooltip("Квесты, которые этот NPC может предложить. Перетащи .asset из Data/Quests/. Приоритетнее questOffers (string[]).")]
        public QuestDefinition[] questOfferRefs = Array.Empty<QuestDefinition>();

        [Tooltip("QuestId, которые этот NPC может принять как turn-in (objective 'return to <npcId>'). Оставлено для CSV-импорта. questTurnInRefs приоритетнее.")]
        public string[] questTurnIns = Array.Empty<string>();

        [Tooltip("Квесты, которые этот NPC может принять (turn-in). Перетащи .asset из Data/Quests/. Приоритетнее questTurnIns (string[]).")]
        public QuestDefinition[] questTurnInRefs = Array.Empty<QuestDefinition>();

        [Header("Loot (T-CAPTAIN01)")]
        [Tooltip("Дроп при смерти. NpcTarget берёт таблицу отсюда, если спавнер не задал свою " +
                 "(fixed crew корабля спавнится ShipCrewSpawner, а не NpcSpawner).")]
        public LootTable lootTable;

        /// <summary>
        /// Get all quest IDs that this NPC can offer. Object references take priority over string IDs.
        /// </summary>
        public string[] GetQuestOfferIds()
        {
            if (questOfferRefs != null && questOfferRefs.Length > 0)
            {
                var ids = new System.Collections.Generic.List<string>(questOfferRefs.Length);
                foreach (var q in questOfferRefs)
                    if (q != null && !string.IsNullOrEmpty(q.questId))
                        ids.Add(q.questId);
                if (ids.Count > 0) return ids.ToArray();
            }
            return questOffers ?? Array.Empty<string>();
        }

        /// <summary>
        /// Get all quest IDs that this NPC accepts as turn-ins. Object references take priority.
        /// </summary>
        public string[] GetQuestTurnInIds()
        {
            if (questTurnInRefs != null && questTurnInRefs.Length > 0)
            {
                var ids = new System.Collections.Generic.List<string>(questTurnInRefs.Length);
                foreach (var q in questTurnInRefs)
                    if (q != null && !string.IsNullOrEmpty(q.questId))
                        ids.Add(q.questId);
                if (ids.Count > 0) return ids.ToArray();
            }
            return questTurnIns ?? Array.Empty<string>();
        }

        [Header("Services")]
        [Tooltip("Какие сервисы NPC предоставляет (битовая маска). Определяет доступность OpenMarket/OpenService диалоговых action'ов.")]
        public NpcService services = NpcService.None;

        [Header("Merchant / Trade (T-MERCH01)")]
        [Tooltip("Личная таблица предметов для продажи у этого NPC (Create > ProjectC > Quests > NPC Merchant Table). Если назначена — правее диалога открывается магазин.")]
        public NpcMerchantTable merchantTable;

        [Tooltip("WARNING FOR TESTS ONLY: Если включено — этот NPC продаёт ВСЕ pickable-предметы из ItemRegistry (кроме корабельных ключей Key). Не оставлять включённым в продакшене!")]
        public bool sellAllItemsForTesting = false;

        [Tooltip("Базовая цена по умолчанию (CR) для предметов без собственной цены в режиме 'Продаёт всё' или без таблицы.")]
        [Min(1)]
        public int testModeDefaultPrice = 25;

        [Tooltip("Разрешить ли игроку продавать свои предметы этому NPC, если у NPC включён режим торговли без личной таблицы.")]
        public bool allowPlayerSellInTestMode = true;

        /// <summary>
        /// Является ли данный NPC торговцем (открывать ли правый блок магазина при нажатии E).
        /// </summary>
        public bool IsMerchant =>
            sellAllItemsForTesting ||
            merchantTable != null ||
            (services & NpcService.Trade) != 0;

        [Header("Blacksmith / Upgrade (T-SMITH01)")]
        [Tooltip("Включить сервис Кузнеца у этого NPC (улучшает любые pickable items игрока бронзой, сталью, композитом, антигравием).")]
        public bool enableBlacksmith = false;

        [Tooltip("Опциональный ассет тонкой настройки кузнеца (Create > ProjectC > Quests > NPC Blacksmith Config).")]
        public NpcBlacksmithConfig blacksmithConfig;

        [Tooltip("Какие тиры материалов может обрабатывать этот кузнец (если не переопределено в blacksmithConfig).")]
        public BlacksmithTierMask blacksmithAllowedTiers = BlacksmithTierMask.Bronze | BlacksmithTierMask.Steel;

        [Tooltip("WARNING FOR TESTS ONLY: Разрешить этому кузнецу обрабатывать ВСЕ тиры материалов (Бронза, Сталь, Композит, Антигравий) для тестов.")]
        public bool blacksmithAllowAllTiersForTesting = false;

        /// <summary>
        /// Является ли данный NPC кузнецом (открывать ли блок кузницы при нажатии E).
        /// </summary>
        public bool IsBlacksmith =>
            enableBlacksmith ||
            blacksmithAllowAllTiersForTesting ||
            blacksmithConfig != null ||
            (services & NpcService.Blacksmith) != 0;

        /// <summary>
        /// Итоговая маска доступных тиров улучшения у этого кузнеца.
        /// </summary>
        public BlacksmithTierMask EffectiveBlacksmithTiers
        {
            get
            {
                if (blacksmithAllowAllTiersForTesting)
                    return BlacksmithTierMask.All;
                if (blacksmithConfig != null && blacksmithConfig.allowedTiers != BlacksmithTierMask.None)
                    return blacksmithConfig.allowedTiers;
                return blacksmithAllowedTiers != BlacksmithTierMask.None
                    ? blacksmithAllowedTiers
                    : (BlacksmithTierMask.Bronze | BlacksmithTierMask.Steel);
            }
        }

        [Header("Interaction")]
        [Tooltip("Радиус interact в метрах (E-key pipeline, T-Q08)")]
        [Min(0.1f)]
        public float interactionRadius = 3f;

        [Tooltip("Показывать ли greeting (HUD tooltip) при подходе (T-Q08 — пока stub, в v1 v1-логика NpcInteraction.ShowGreeting — заменяется в T-Q10)")]
        public bool showGreeting = true;

        [Tooltip("Текст greeting'а (loc key в будущем). Если showGreeting=false — игнорируется.")]
        [TextArea(1, 2)]
        public string greetingText = "Greetings, traveler.";

        [Header("Attitude (per A3 + §G)")]
        [Tooltip("Cross-faction influence: изменение отношения с этим NPC двигает reputation у других фракций. " +
                 "MVA-stub в T-Q13 (storage live, cross-calc MVP), full formula → v2.")]
        public AttitudeLink[] attitudeLinks = Array.Empty<AttitudeLink>();

        [Tooltip("Минимальное значение NpcAttitude (default = -100, hostile)")]
        [Range(-100, 200)]
        public int personalAttitudeMin = -100;

        [Tooltip("Максимальное значение NpcAttitude (default = 200, revered)")]
        [Range(-100, 200)]
        public int personalAttitudeMax = 200;

        [Header("Audio (optional)")]
        [Tooltip("Voice line префикс для интеграции с локализацией (если оставлено пустым — voice lines не воспроизводятся)")]
        public string voicePrefix = "";
    }
}
