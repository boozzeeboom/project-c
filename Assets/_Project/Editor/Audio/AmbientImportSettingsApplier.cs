using UnityEditor;
using UnityEngine;

namespace ProjectC.Editor.Audio
{
    /// <summary>
    /// T-SOUND02: единые настройки импорта для эмбиента мира.
    /// Петли — Streaming/Vorbis 70 % (память), one-shot — Decompress On Load.
    /// T-SOUND04: Normalize выключен у всех клипов. Unity Normalize поднимает каждый файл
    /// до 0 dBFS по пику, из-за чего тихий ветер получал +15 dB и звучал громче голосов.
    /// Громкость выставляем в коде по реальной LUFS-нормализации файлов.
    /// Папка Barks — CompressedInMemory (120 коротких реплик толпы).
    /// Запуск: Tools/Project C/Audio/Apply Ambience Import Settings.
    /// </summary>
    public static class AmbientImportSettingsApplier
    {
        private const string AmbienceRoot = "Assets/_Project/Resources/Audio/Ambience";
        private const string UiRoot = "Assets/_Project/Resources/Audio/UI";
        private const string MusicRoot = "Assets/_Project/Resources/Audio/Music";
        private const string PlayerRoot = "Assets/_Project/Resources/Audio/Player";
        private const string ShipAltitudeRoot = "Assets/_Project/Resources/Audio/Ship/Altitude/EN";
        private const string BarkFolderMarker = "/Barks/";
        private const string VoiceFolderMarker = "/Voices/";
        private const string MetalFolderMarker = "/Metal/";

        private static readonly string[] LoopMarkers =
        {
            "Amb_City_Walla_Loop",
            "Amb_Port_Walla_Loop",
            "Amb_Port_StationHum_Loop",
            "Amb_Wind_Loop",
            "Amb_Ship_Engine_Loop",
            "Amb_Ship_AntiGrav_Loop",
            "Amb_Ship_Thruster_Loop",
            "Amb_House_Coffee_Loop",
            "Amb_House_Indoor_Loop",
        };

        private static readonly string[] MonoMarkers =
        {
            "Amb_Port_Announce_",
            "Amb_Port_Dispatch_",
            "Amb_Port_Clank_",
            "Amb_City_Chatter_",
            "Amb_Ship_Engine_Loop",
            "Amb_Ship_AntiGrav_Loop",
            "Amb_Ship_Thruster_Loop",
        };

        [MenuItem("Tools/Project C/Audio/Apply Ambience Import Settings")]
        public static void ApplyAll()
        {
            ApplyPlayer();
            ApplyShipAltitude();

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
                // T-SOUND10: /Voices/ — короткие реплики толпы и ферм, грузятся как Barks.
                bool isBark = path.Contains(BarkFolderMarker) || path.Contains("/BarksNight/") ||
                              path.Contains(VoiceFolderMarker) || path.Contains(MetalFolderMarker);
                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.loadType = isLoop
                    ? AudioClipLoadType.Streaming
                    : (isBark ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad);
                settings.quality = isLoop || isBark ? 0.7f : 0.8f;
                settings.preloadAudioData = !isLoop && !isBark;

                importer.defaultSampleSettings = settings;
                importer.loadInBackground = isLoop;
                importer.forceToMono = isBark || isLoop || ContainsAny(path, MonoMarkers);
                DisableNormalize(importer);
                importer.SaveAndReimport();
                changed++;
            }

            Debug.Log("[AmbientImport] Обновлено клипов: " + changed);

            ApplyUi();
            ApplyMusic();
        }

        /// <summary>
        /// T-SOUND14: короткие частые звуки персонажа. DecompressOnLoad + preload:
        /// банк маленький, а PlayOneShot не должен впервые читать файл в бою.
        /// </summary>
        public static void ApplyPlayer()
        {
            if (!AssetDatabase.IsValidFolder(PlayerRoot)) return;

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { PlayerRoot });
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
                DisableNormalize(importer);
                importer.SaveAndReimport();
                changed++;
            }

            Debug.Log("[AmbientImport] Звуки персонажа: " + changed + " -> DecompressOnLoad, preload, mono");
        }

        /// <summary>
        /// T-ALT03: короткий банк высотных предупреждений и петли скрежета.
        /// DecompressOnLoad + preload: маленький банк, первый PlayOneShot не читает файл.
        /// </summary>
        [MenuItem("Tools/Project C/Audio/Apply Ship Altitude Import Settings")]
        public static void ApplyShipAltitude()
        {
            if (!AssetDatabase.IsValidFolder(ShipAltitudeRoot))
            {
                Debug.LogWarning("[AmbientImport] Нет папки " + ShipAltitudeRoot);
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { ShipAltitudeRoot });
            int changed = 0;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".wav") && !path.EndsWith(".mp3")) continue;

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
                DisableNormalize(importer);
                importer.SaveAndReimport();
                changed++;
            }

            Debug.Log("[AmbientImport] Корабль: высота " + changed +
                      " клип(ов) -> DecompressOnLoad, preload, Vorbis 0.8, mono");
        }

        /// <summary>
        /// T-SOUND07: музыка — длинные треки (2–8 минут), поэтому Streaming: в памяти
        /// держится только буфер. Stereo и без Normalize — громкость уже выровнена LUFS.
        /// </summary>
        private static void ApplyMusic()
        {
            if (!AssetDatabase.IsValidFolder(MusicRoot))
            {
                Debug.Log("[AmbientImport] Нет папки " + MusicRoot + " — музыка не настроена.");
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { MusicRoot });
            int changed = 0;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".mp3")) continue;

                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;

                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.loadType = AudioClipLoadType.Streaming;
                settings.quality = 0.85f;
                settings.preloadAudioData = false;

                importer.defaultSampleSettings = settings;
                importer.loadInBackground = true;
                importer.forceToMono = false;
                DisableNormalize(importer);
                importer.SaveAndReimport();
                changed++;
            }

            Debug.Log("[AmbientImport] Музыка: " + changed + " трек(ов) -> Streaming, Normalize off");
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
                DisableNormalize(importer);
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

        /// <summary>
        /// Unity 6 убрал AudioImporter.normalize из C# API, но сериализованное поле осталось
        /// и по умолчанию поднимает каждый клип до 0 dBFS. Правим его через SerializedObject.
        /// </summary>
        private static void DisableNormalize(AudioImporter importer)
        {
            var serialized = new SerializedObject(importer);
            SerializedProperty normalize = serialized.FindProperty("m_Normalize")
                ?? serialized.FindProperty("normalize")
                ?? serialized.FindProperty("defaultSettings.normalize");
            if (normalize == null) return;
            normalize.boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
