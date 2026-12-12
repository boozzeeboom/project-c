// Project C: Knowledge System V3
// KnowledgeManager: единый серверный фасад для открытия знаний всех типов.
// POCO-синглтон (паттерн SkillsWorld / QuestWorld).
// Design: docs/Character/Knowledges/07_KNOWLEDGE_SYSTEM_V3_INTEGRATION_PLAN.md §4 V3.1

using System.Collections.Generic;
using UnityEngine;
using ProjectC.Skills;
using ProjectC.Crafting;
using ProjectC.Quests;
using ProjectC.Factions;

namespace ProjectC.Knowledge
{
    public class KnowledgeManager
    {
        public static KnowledgeManager Instance { get; private set; }

        public KnowledgeManager()
        {
            if (Instance != null)
            {
                Debug.LogWarning("[KnowledgeManager] Replacing existing instance.");
            }
            Instance = this;
        }

        public static void Reset()
        {
            Instance = null;
        }

        /// <summary>T-KNFACT01: ленивое получение инстанса (раньше его создавал только SkillsServer —
        /// вызовы до его инициализации молча пропускали выдачу знаний).</summary>
        public static KnowledgeManager EnsureCreated()
        {
            return Instance ?? new KnowledgeManager();
        }

        /// <summary>
        /// T-KNFACT01: выдать знание о заводе VEIL по стабильному id (сервер).
        /// Точка входа будущих NPC-диалогов и клиентского proximity-сбора:
        /// резолв в серверном спавнере, при новом знании — INT-XP (как UnlockAll), сейв и снапшоты.
        /// false = спавнер/скан ещё не готовы или завод уже известен (вызывающий может повторить).
        /// </summary>
        public bool UnlockFactoryKnowledge(ulong clientId, string factoryId)
        {
            var qw = QuestWorld.Instance;
            if (qw == null) return false;
            if (!qw.UnlockFactoryKnowledge(clientId, factoryId)) return false;

            var stats = ProjectC.Stats.StatsServer.Instance;
            if (stats != null)
            {
                float mult = SocialSkillService.GetProfile(clientId).KnowledgeXpMult;
                stats.ApplyXpDirect(clientId, ProjectC.Stats.StatType.Intelligence, 2f * mult, out _);
            }

            qw.SavePlayer(clientId);
            SendSnapshots(clientId);
            return true;
        }

        /// <summary>
        /// Доменный unlock одного ассета (тип определяется сам). Возвращает true, если реально открыли новое.
        /// T-CB20/K18: ПРИВАТНЫЙ — публичный одиночный вызов был API-ловушкой: без батча UnlockAll
        /// не делается ни сейв, ни снапшот клиенту, ни INT-XP, знание «терялось» после рестарта.
        /// Внешним вызывающим — только UnlockAll / UnlockFactoryKnowledge.
        /// </summary>
        private bool TryUnlockDomain(ulong clientId, Object asset)
        {
            if (asset == null) return false;

            switch (asset)
            {
                case SkillNodeConfig skill:
                    return SkillsWorld.Instance?.UnlockSkillKnowledge(clientId, skill.skillId) ?? false;

                case RecipeData recipe:
                    if (string.IsNullOrEmpty(recipe.RecipeId))
                    {
                        Debug.LogWarning($"[KnowledgeManager] Recipe '{recipe.name}' has empty recipeId — skipping.");
                        return false;
                    }
                    return CraftingWorld.UnlockRecipeKnowledge(clientId, recipe.RecipeId);

                case NpcDefinition npc:
                {
                    // T-QKN01: честный «новое?» — раньше true всегда (даже если NPC и фракция
                    // уже были известны), и UnlockAll платил INT-XP за повторные открытия.
                    bool unlocked = false;
                    var qw = QuestWorld.Instance;
                    if (qw != null)
                    {
                        unlocked = qw.UnlockNpcKnowledge(clientId, npc.npcId);

                        // V3: консистентно с MarkNpcTalked — авто-открытие фракции NPC (Проблема 11)
                        if (npc.EffectiveFactionWireId > 0)
                        {
                            unlocked |= qw.UnlockFactionKnowledge(clientId, npc.EffectiveFactionWireId);
                        }
                    }
                    return unlocked;
                }

                case FactionDefinition factionDef:
                {
                    var qw = QuestWorld.Instance;
                    if (qw != null && factionDef.EffectiveWireId > 0)
                    {
                        return qw.UnlockFactionKnowledge(clientId, factionDef.EffectiveWireId);
                    }
                    return false;
                }

                default:
                    Debug.LogWarning($"[KnowledgeManager] Unsupported asset type: {asset.GetType().Name}");
                    return false;
            }
        }

        /// <summary>
        /// Batch-открытие знаний. Возвращает количество реально открытых.
        /// После всех изменений вызывает SavePlayer + рассылает снапшоты.
        /// </summary>
        public int UnlockAll(ulong clientId, Object[] assets)
        {
            if (assets == null || assets.Length == 0) return 0;

            int unlocked = 0;
            bool anyChanged = false;
            bool anySkill = false;

            foreach (var asset in assets)
            {
                if (asset == null) continue;
                if (TryUnlockDomain(clientId, asset))
                {
                    unlocked++;
                    anyChanged = true;
                    if (asset is SkillNodeConfig) anySkill = true;
                }
            }

            if (anyChanged)
            {
                // T-SOC-50: каждое новое знание даёт базовый INT XP, усиленный «Учёностью»,
                // «Слухами» и «Хранителем знаний» (KnowledgeXpMult).
                var stats = ProjectC.Stats.StatsServer.Instance;
                if (stats != null && unlocked > 0)
                {
                    float mult = SocialSkillService.GetProfile(clientId).KnowledgeXpMult;
                    stats.ApplyXpDirect(clientId, ProjectC.Stats.StatType.Intelligence, 2f * unlocked * mult, out _);
                }

                // V3.1: знания сохраняются сразу
                QuestWorld.Instance?.SavePlayer(clientId);
                // T-QKN01: навык-знания живут в отдельном character-файле и раньше
                // писались только на learn/forget/disconnect — краш после unlock
                // по триггеру/предмету терял знание, хотя рецепты уже были в сейве.
                if (anySkill) ProjectC.Stats.StatsServer.Instance?.SaveCharacter(clientId);

                // V3.7: рассылаем снапшоты существующими методами
                SendSnapshots(clientId);
            }

            return unlocked;
        }

        /// <summary>
        /// V3.7: после unlock — отправить все снапшоты клиенту.
        /// Используются существующие публичные методы серверов.
        /// </summary>
        private void SendSnapshots(ulong clientId)
        {
            // Skills snapshot
            var skillsServer = SkillsServer.Instance;
            if (skillsServer != null)
                skillsServer.SendSnapshotToOwner(clientId);

            // Recipe knowledge
            var craftingServer = CraftingServer.Instance;
            if (craftingServer != null)
                craftingServer.SendRecipeKnowledgeToClient(clientId);

            // Reputation + NPC knowledge (QuestServer.BroadcastKnowledgeChange)
            var questServer = ProjectC.Quests.QuestServer.Instance;
            if (questServer != null)
                questServer.BroadcastKnowledgeChange(clientId);
        }
    }
}
