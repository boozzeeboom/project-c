using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// T-SOUND06: единый профиль громкостей, который используется билдом как
    /// дефолт звука. F11-тюнер пишет в него при «Сохранить пресет» (в редакторе),
    /// а AudioMixDefaultsApplier применяет значения при каждом запуске игры.
    /// </summary>
    [CreateAssetMenu(menuName = "Project C/Audio/Mix Profile", fileName = "AudioMixProfile")]
    public sealed class AudioMixProfile : ScriptableObject
    {
        public const string ResourceName = "AudioMixProfile";
        public const string AssetPath = "Assets/_Project/Resources/AudioMixProfile.asset";
        private const string ResourcesFolder = "Assets/_Project/Resources";

        [Header("Эмбиент / ветер")]
        // T-SOUND18: общая громкость AudioListener из F11. -1 = не задана (старые ассеты без поля).
        public float masterListenerVolume = -1f;
        public float mixMaster = 0.8f;
        public float windBase = 0.33f;
        public float windGust = 0.43f;
        public float cityBed = 0.07f;
        public float portBed = 0.18f;

        [Header("Зоны, город и порт")]
        public float cityZoneLoop = 1f;
        public float cityZoneOneShot = 1f;
        public float portZoneLoop = 1f;
        public float crowdVolume = 1f;
        public float chimeVolume = 0.4f;
        public float dispatcherVolume = 0.5f;
        public float clankGain = 1f;
        public float screechGain = 1f;

        [Header("Корабли")]
        public float engineGain = 0.77f;
        public float humGain = 0.17f;
        public float thrusterGain = 0.16f;

        [Header("Высота (камера корабля)")]
        public float shipAltitudeVoiceVolume = 0.9f;
        public float shipAltitudeSfxVolume = 0.9f;
        public float shipAltitudeGrindVolume = 0.6f;

        [Header("Музыка")]
        public float menuMusicVolume = 0.3f;
        public float worldMusicVolume = 0.35f;

        [Header("Быт, фермы и дальний металл")]
        public float cityLifeVolume = 1f;
        public float farmVolume = 1f;
        public float metalCityVolume = 1f;
        public float metalShipVolume = 1f;

        [Header("Игрок")]
        public float stepsVolume = 0.2544f;
        public float playerEffortVolume = 0.42f;
        public float playerDamageVolume = 0.5f;
        // Legacy: сохранён в старых профилях, больше не применяется.
        public float playerVoiceVolume = 0.55f;
        public float playerSfxVolume = 0.45f;
        public float playerBreathVolume = 0.18f;

        [Header("Крафт-столы (T-CRAFT-AUDIO01)")]
        public float craftingOpenVolume = 0.65f;
        public float craftingLoopVolume = 0.45f;
        public float craftingDoneVolume = 0.7f;

        [Header("Воксельная шахта (T-VOX32b)")]
        public float voxelMineVolume = 1f;

        [Header("Станции (F11 «Город», T-SOUND17)")]
        public float stationWindVolume = 1f;
        public float stationVeilVolume = 1f;
        public float stationAirVolume = 1f;
        public float stationWaterPurifierVolume = 1f;
        public float stationWaterStorageVolume = 1f;
        public float stationSatelliteVolume = 1f;
        public float stationCommTowerVolume = 1f;
        public float stationDockCraneVolume = 1f;
        public float stationLifeSupportVolume = 1f;

        [Header("Интерфейс")]
        public float uiVolume = 0.5f;
        public float hoverGain = 0.5f;
        public float pressGain = 0.7f;
        public float clickGain = 1f;
        public float openGain = 0.8f;
        public float closeGain = 0.7f;
        public float tabGain = 0.9f;
        public float sliderGain = 0.5f;
        public float toggleGain = 0.9f;
        public float errorGain = 1.2f;

        public static AudioMixProfile Load() => Resources.Load<AudioMixProfile>(ResourceName);

#if UNITY_EDITOR
        /// <summary>Загрузить профиль из проекта, создав ассет при первом сохранении.</summary>
        public static AudioMixProfile LoadOrCreateAsset()
        {
            AudioMixProfile profile = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioMixProfile>(AssetPath);
            if (profile != null) return profile;

            if (!UnityEditor.AssetDatabase.IsValidFolder(ResourcesFolder))
            {
                const string projectFolder = "Assets/_Project";
                if (!UnityEditor.AssetDatabase.IsValidFolder(projectFolder))
                    UnityEditor.AssetDatabase.CreateFolder("Assets", "_Project");
                UnityEditor.AssetDatabase.CreateFolder(projectFolder, "Resources");
            }

            profile = CreateInstance<AudioMixProfile>();
            UnityEditor.AssetDatabase.CreateAsset(profile, AssetPath);
            UnityEditor.AssetDatabase.SaveAssets();
            Debug.Log("[AudioMixProfile] Создан билд-профиль громкостей: " + AssetPath);
            return profile;
        }
#endif
    }
}
