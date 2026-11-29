using UnityEditor;
using UnityEngine;

namespace ProjectC.Editor.Audio
{
    /// <summary>
    /// T-SOUND02: единые настройки импорта для эмбиента мира.
    /// Петли — Streaming/Vorbis 70 % (память), one-shot — Decompress On Load.
    /// Запуск: Tools/Project C/Audio/Apply Ambience Import Settings.
    /// </summary>
    public static class AmbientImportSettingsApplier
    {
        private const string AmbienceRoot = "Assets/_Project/Resources/Audio/Ambience";
        private const string UiRoot = "Assets/_Project/Resources/Audio/UI";

        private static readonly string[] LoopMarkers =
        {
            "Amb_City_Walla_Loop",
            "Amb_Port_Walla_Loop",
            "Amb_Wind_Loop",
            "Amb_Ship_Engine_Loop",
            "Amb_Ship_AntiGrav_Loop",
            "Amb_Ship_Thruster_Loop",
        };

        private static readonly string[] MonoMarkers =
        {
            "Amb_Port_Announce_",
            "Amb_Port_Clank_",
            "Amb_City_Chatter_",
            "Amb_Ship_Engine_Loop",
            "Amb_Ship_AntiGrav_Loop",
            "Amb_Ship_Thruster_Loop",
        };

        [MenuItem("Tools/Project C/Audio/Apply Ambience Import Settings")]
        public static void ApplyAll()
        {
            if (!AssetDatabase.IsValidFolder(AmbienceRoot))
            {
                Debug.LogWarning("[AmbientImport] Нет папки " + AmbienceRoot);
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { AmbienceRoot });
            int changed = 0;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".mp3")) continue;

                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;

                bool isLoop = ContainsAny(path, LoopMarkers);
                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.loadType = isLoop ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
                settings.quality = isLoop ? 0.7f : 0.8f;
                settings.preloadAudioData = !isLoop;

                importer.defaultSampleSettings = settings;
                importer.loadInBackground = isLoop;
                importer.forceToMono = ContainsAny(path, MonoMarkers);
                importer.SaveAndReimport();
                changed++;
            }

            Debug.Log("[AmbientImport] Обновлено клипов: " + changed);

            ApplyUi();
        }

        private static void ApplyUi()
        {
            if (!AssetDatabase.IsValidFolder(UiRoot)) return;

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { UiRoot });
            int changed = 0;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".mp3")) continue;

                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;

                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.quality = 0.8f;
                settings.preloadAudioData = true;

                importer.defaultSampleSettings = settings;
                importer.loadInBackground = false;
                importer.forceToMono = true;
                importer.SaveAndReimport();
                changed++;
            }

            Debug.Log("[AmbientImport] UI клипов: " + changed);
        }

        private static bool ContainsAny(string path, string[] markers)
        {
            for (int i = 0; i < markers.Length; i++)
            {
                if (path.Contains(markers[i])) return true;
            }
            return false;
        }
    }
}
