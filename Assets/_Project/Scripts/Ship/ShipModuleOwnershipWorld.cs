// T-MODQ01: серверный реестр квестовых прав на бесплатную установку корабельных модулей.
// Паттерн скопирован с CraftingWorld._knownRecipes (per-client HashSet + немедленный persist),
// но семантика другая: право РАСХОДУЕМОЕ (не «знание»), consumed-записи хранятся как история.
// Правило владельца проекта: один грант одного moduleId на аккаунт за всё время; разные модули можно копить;
// право бессрочно; при снятии установленного модуля грант не возвращается (модуль сгорает).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.Ship
{
    /// <summary>Одно квестовое право на бесплатную установку модуля (runtime-запись, серверная).</summary>
    public class OwnedShipModuleGrant
    {
        public string grantId = "";
        public string moduleId = "";
        public string sourceQuestId = "";
        public long grantedAtUnix = 0;
        public bool consumed = false;
    }

    /// <summary>
    /// Server-only static facade. Единый источник прав хранится здесь, персист — через
    /// QuestWorld.SavePlayer в QuestSaveData.ownedShipModules (Build/Load ниже вызывается из QuestWorld).
    /// Установка модуля — только ShipModuleServer.rpc: он сам смотрит PeekActiveGrant по SenderClientId;
    /// клиентский кэш в UI — только подсказка для рендера.
    /// </summary>
    public static class ShipModuleOwnershipWorld
    {
        private static readonly Dictionary<ulong, List<OwnedShipModuleGrant>> _grantsByPlayer =
            new Dictionary<ulong, List<OwnedShipModuleGrant>>();

        private static List<OwnedShipModuleGrant> GetGrants(ulong clientId)
        {
            if (!_grantsByPlayer.TryGetValue(clientId, out var list))
            {
                list = new List<OwnedShipModuleGrant>();
                _grantsByPlayer[clientId] = list;
            }
            return list;
        }

        /// <summary>
        /// Выдать право на модуль. False (без изменений), если moduleId пуст или этот игрок уже
        /// получал право на тот же moduleId раньше (активное ИЛИ уже потреблённое — правило «1 раз на акк»).
        /// </summary>
        public static bool GrantShipModule(ulong clientId, string moduleId, string sourceQuestId)
        {
            if (string.IsNullOrEmpty(moduleId)) return false;

            var grants = GetGrants(clientId);
            for (int i = 0; i < grants.Count; i++)
            {
                if (grants[i].moduleId == moduleId)
                {
                    Debug.LogWarning($"[ShipModuleOwnershipWorld] Grant skipped: player={clientId} module='{moduleId}' " +
                                     $"уже выдавался ранее (гарант {grants[i].grantId}, consumed={grants[i].consumed}). T-MODQ01: 1 раз на аккаунт.");
                    return false;
                }
            }

            string questId = string.IsNullOrEmpty(sourceQuestId) ? "manual" : sourceQuestId;
            var grant = new OwnedShipModuleGrant
            {
                grantId = $"{questId}:{moduleId}",
                moduleId = moduleId,
                sourceQuestId = questId,
                grantedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                consumed = false,
            };
            grants.Add(grant);
            if (Debug.isDebugBuild)
                Debug.Log($"[ShipModuleOwnershipWorld] Grant: player={clientId} module='{moduleId}' quest='{questId}'");
            // T-MODQ01: сейв сразу — TryTurnIn ставит TurnedIn ДО ApplyQuestRewards,
            // краш между выдачей и обычным SavePlayer иначе теряет право молча.
            PersistOwnedModules(clientId);
            return true;
        }

        /// <summary>Активное (не потреблённое) право на модуль, или null. Только peek — не списывает.</summary>
        public static OwnedShipModuleGrant PeekActiveGrant(ulong clientId, string moduleId)
        {
            if (string.IsNullOrEmpty(moduleId)) return null;
            var grants = GetGrants(clientId);
            for (int i = 0; i < grants.Count; i++)
                if (!grants[i].consumed && grants[i].moduleId == moduleId)
                    return grants[i];
            return null;
        }

        public static bool HasActiveGrant(ulong clientId, string moduleId)
            => PeekActiveGrant(clientId, moduleId) != null;

        /// <summary>Списать право после успешной установки. Вызывать только после ReplaceModule == true.</summary>
        public static bool ConsumeGrant(ulong clientId, string grantId)
        {
            if (string.IsNullOrEmpty(grantId)) return false;
            var grants = GetGrants(clientId);
            for (int i = 0; i < grants.Count; i++)
            {
                if (grants[i].grantId == grantId && !grants[i].consumed)
                {
                    grants[i].consumed = true;
                    if (Debug.isDebugBuild)
                        Debug.Log($"[ShipModuleOwnershipWorld] Grant consumed: player={clientId} grant='{grantId}'");
                    PersistOwnedModules(clientId);
                    return true;
                }
            }
            return false;
        }

        /// <summary>moduleId всех активных прав игрока (для снапшота в RepairManagerWindow).</summary>
        public static List<string> GetActiveGrantModuleIds(ulong clientId)
        {
            var result = new List<string>();
            var grants = GetGrants(clientId);
            for (int i = 0; i < grants.Count; i++)
                if (!grants[i].consumed && !string.IsNullOrEmpty(grants[i].moduleId))
                    result.Add(grants[i].moduleId);
            return result;
        }

        /// <summary>Игроки с правами (для shutdown-flush в QuestWorld).</summary>
        public static List<ulong> GetPlayersWithOwnedModules()
        {
            var players = new List<ulong>();
            foreach (var kv in _grantsByPlayer)
                if (kv.Value != null && kv.Value.Count > 0)
                    players.Add(kv.Key);
            return players;
        }

        /// <summary>Build для персиста (вызывается из QuestWorld.BuildSaveData). Включает consumed — историю правила «1 раз».</summary>
        public static List<ProjectC.Quests.Persistence.OwnedShipModuleSaveEntry> BuildSave(ulong clientId)
        {
            var result = new List<ProjectC.Quests.Persistence.OwnedShipModuleSaveEntry>();
            var grants = GetGrants(clientId);
            for (int i = 0; i < grants.Count; i++)
            {
                result.Add(new ProjectC.Quests.Persistence.OwnedShipModuleSaveEntry
                {
                    grantId = grants[i].grantId ?? "",
                    moduleId = grants[i].moduleId ?? "",
                    sourceQuestId = grants[i].sourceQuestId ?? "",
                    grantedAtUnix = grants[i].grantedAtUnix,
                    consumed = grants[i].consumed,
                });
            }
            return result;
        }

        /// <summary>Load из персиста (вызывается из QuestWorld.LoadPlayer). Дубли moduleId режутся (первая запись).</summary>
        public static void Load(ulong clientId, List<ProjectC.Quests.Persistence.OwnedShipModuleSaveEntry> entries)
        {
            var grants = GetGrants(clientId);
            grants.Clear();
            if (entries != null)
            {
                var seen = new HashSet<string>();
                for (int i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    if (e == null || string.IsNullOrEmpty(e.moduleId)) continue;
                    if (!seen.Add(e.moduleId)) continue;
                    grants.Add(new OwnedShipModuleGrant
                    {
                        grantId = e.grantId ?? "",
                        moduleId = e.moduleId,
                        sourceQuestId = e.sourceQuestId ?? "",
                        grantedAtUnix = e.grantedAtUnix,
                        consumed = e.consumed,
                    });
                }
            }
            if (Debug.isDebugBuild)
                Debug.Log($"[ShipModuleOwnershipWorld] Load: player={clientId} grants={grants.Count}");
        }

        /// <summary>Новый игрок без сейва: не оставляем права от предыдущей сессии того же clientId (образец LoadRecipeKnowledge(null)).</summary>
        public static void ClearPlayer(ulong clientId)
        {
            _grantsByPlayer.Remove(clientId);
        }

        /// <summary>Немедленно записать на диск. No-op на клиенте и до инициализации QuestWorld (образец CraftingWorld).</summary>
        private static void PersistOwnedModules(ulong clientId)
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm != null && !nm.IsServer) return;
            try
            {
                ProjectC.Quests.QuestWorld.Instance?.SavePlayer(clientId);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ShipModuleOwnershipWorld] Persist failed for {clientId}: {ex.Message}");
            }
        }
    }
}
