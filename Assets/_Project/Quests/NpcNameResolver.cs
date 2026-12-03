// T-NAME01: единый резолвер отображаемого имени NPC.
// id остаётся ключом логики/сейвов, а UI (тост знаний, меню знаний и связей) показывает displayName.
// Источники по приоритету: серверный снапшот → локально заспавненный NPC → ассет (editor) → сокращённый id.

using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.Quests
{
    public static class NpcNameResolver
    {
        private static readonly Dictionary<string, string> RuntimeNames = new Dictionary<string, string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            RuntimeNames.Clear();
        }

        /// <summary>Регистрирует имя заспавненного NPC (вызывается из NpcController.SetDefinition).</summary>
        public static void Register(string npcId, string displayName)
        {
            if (string.IsNullOrEmpty(npcId) || string.IsNullOrEmpty(displayName)) return;
            RuntimeNames[npcId] = displayName;
        }

        public static string GetDisplayName(string npcId)
        {
            if (string.IsNullOrEmpty(npcId)) return "?";

            var state = ProjectC.Reputation.NpcAttitudeClientState.Instance;
            if (state != null && state.TryGetKnownNpcName(npcId, out var knownName) &&
                !string.IsNullOrEmpty(knownName))
                return knownName;

            if (RuntimeNames.TryGetValue(npcId, out var runtimeName) && !string.IsNullOrEmpty(runtimeName))
                return runtimeName;

            var controller = NpcController.Find(npcId);
            if (controller != null && controller.Definition != null &&
                !string.IsNullOrEmpty(controller.Definition.displayName))
                return controller.Definition.displayName;

#if UNITY_EDITOR
            var editorDefinition = LoadEditorDefinition(npcId);
            if (editorDefinition != null && !string.IsNullOrEmpty(editorDefinition.displayName))
                return editorDefinition.displayName;
#endif

            try
            {
                var resourceDefinition = Resources.Load<NpcDefinition>("Data/Npcs/" + npcId);
                if (resourceDefinition != null && !string.IsNullOrEmpty(resourceDefinition.displayName))
                    return resourceDefinition.displayName;
            }
            catch
            {
                // Resources может быть не настроен — это не ошибка резолва имени.
            }

            return ShortFallback(npcId);
        }

        private static string ShortFallback(string npcId)
        {
            int cut = npcId.LastIndexOf('_');
            string tail = cut >= 0 && cut + 1 < npcId.Length ? npcId.Substring(cut + 1) : npcId;
            return "NPC " + tail;
        }

#if UNITY_EDITOR
        private static NpcDefinition LoadEditorDefinition(string npcId)
        {
            string[] folders =
            {
                "Assets/_Project/Quests/Data/Npcs/",
                "Assets/_Project/Quests/Data/Npcs/PrimumCrowd/",
                "Assets/_Project/Quests/Data/Npcs/PrimumFarmCrowd/",
                "Assets/_Project/Quests/Data/Npcs/Captains/"
            };

            for (int i = 0; i < folders.Length; i++)
            {
                var def = UnityEditor.AssetDatabase.LoadAssetAtPath<NpcDefinition>(folders[i] + npcId + ".asset");
                if (def != null) return def;
            }

            // Последний шанс в редакторе: ищем по npcId среди определений (только вне Play Mode).
            if (!UnityEngine.Application.isPlaying)
            {
                var guids = UnityEditor.AssetDatabase.FindAssets("t:NpcDefinition", new[] { "Assets/_Project/Quests/Data/Npcs" });
                for (int i = 0; i < guids.Length; i++)
                {
                    var path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[i]);
                    var def = UnityEditor.AssetDatabase.LoadAssetAtPath<NpcDefinition>(path);
                    if (def != null && def.npcId == npcId) return def;
                }
            }

            return null;
        }
#endif
    }
}
