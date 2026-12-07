// CommTowerContactsBuilder.cs (T-COMMT10)
// Меню: ProjectC/Stations/Comm Towers/6. Create Contact Config
// Создаёт/обновляет ассет контактов башен (позывные, частоты, NPC-диалоги,
// точки перехода) и переносит CommTowerWorldConfig на актуальные дефолты.

#if UNITY_EDITOR
using System.IO;
using ProjectC.World.CommTowers;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Stations.CommTowers
{
    public static class CommTowerContactsBuilder
    {
        private const string Folder = "Assets/_Project/Resources/World/CommTowers";
        private const string ContactsPath = Folder + "/CommTowerContacts.asset";
        private const string ConfigPath = Folder + "/CommTowerWorldConfig.asset";

        [MenuItem("ProjectC/Stations/Comm Towers/6. Create Contact Config", false, 356)]
        public static void CreateOrRefresh()
        {
            var config = AssetDatabase.LoadAssetAtPath<CommTowerWorldConfig>(ConfigPath);
            if (config != null)
            {
                config.EnsureVersion();
                EditorUtility.SetDirty(config);
            }

            var contacts = AssetDatabase.LoadAssetAtPath<CommTowerContactsConfig>(ContactsPath);
            bool created = contacts == null;
            if (created)
            {
                EnsureFolder(Folder);
                contacts = ScriptableObject.CreateInstance<CommTowerContactsConfig>();
                AssetDatabase.CreateAsset(contacts, ContactsPath);
            }

            if (contacts.entries == null || contacts.entries.Length == 0)
                contacts.entries = CommTowerContactsConfig.CreateDefaultEntries();

            EditorUtility.SetDirty(contacts);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[CommTowers] Контакты башен: {ContactsPath} " +
                      $"({(created ? "создан" : "обновлён")}, записей {contacts.entries.Length}).");
        }

        /// <summary>Кнопка в инспекторе ассета контактов — вернуть дефолты.</summary>
        [MenuItem("CONTEXT/CommTowerContactsConfig/Fill Defaults")]
        private static void FillDefaults(MenuCommand command)
        {
            var contacts = command.context as CommTowerContactsConfig;
            if (contacts == null) return;
            contacts.entries = CommTowerContactsConfig.CreateDefaultEntries();
            EditorUtility.SetDirty(contacts);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
