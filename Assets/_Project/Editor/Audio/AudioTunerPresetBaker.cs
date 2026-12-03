using ProjectC.Audio;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectC.Editor.Audio
{
    /// <summary>
    /// T-SOUND06: переносит сохранённый в F11-тюнере пресет в ассеты проекта.
    /// Все ручки пишутся в AudioMixProfile (Resources), который применяется при запуске игры;
    /// Мастер-микс пишется в WorldAmbience на BootstrapScene, громкость шагов — в оба
    /// префаба игрока, UI/высота — в их компоненты.
    /// </summary>
    public static class AudioTunerPresetBaker
    {
        private const string Prefix = "AudioTuner.";
        private const float StepVolume = 0.2544f;
        private const string CameraPrefab = "Assets/_Project/Prefabs/ThirdPersonCamera.prefab";

        private static readonly string[] StepPrefabs =
        {
            "Assets/_Project/Prefabs/NetworkPlayer.prefab",
            "Assets/_Project/Prefabs/FloatingOrigin/NetworkPlayer_GlobalPilot.prefab",
        };

        [MenuItem("Tools/Project C/Audio/Bake F11 Preset to Assets")]
        public static void Bake()
        {
            if (PlayerPrefs.GetInt(Prefix + "exists", 0) == 0)
            {
                Debug.LogWarning("[AudioBake] Пресет F11 не сохранён — сначала нажмите «Сохранить пресет» в тюнере.");
                return;
            }

            BakeProfileFromPrefs();

            float mix = PlayerPrefs.GetFloat(Prefix + "mixMaster", 0.8f);
            float menuMusic = PlayerPrefs.GetFloat(Prefix + "menuMusicVolume", 0.30f);
            float worldMusic = PlayerPrefs.GetFloat(Prefix + "worldMusicVolume", 0.35f);
            float cityLife = PlayerPrefs.GetFloat(Prefix + "cityLifeVolume", 1f);
            float farm = PlayerPrefs.GetFloat(Prefix + "farmVolume", 1f);
            float metalCity = PlayerPrefs.GetFloat(Prefix + "metalCityVolume", 1f);
            float metalShip = PlayerPrefs.GetFloat(Prefix + "metalShipVolume", 1f);
            float steps = PlayerPrefs.GetFloat(Prefix + "stepsVolume", StepVolume);
            float legacyVoice = PlayerPrefs.GetFloat(Prefix + "playerVoiceVolume", 0.55f);
            float playerEffort = PlayerPrefs.GetFloat(Prefix + "playerEffortVolume", legacyVoice);
            float playerDamage = PlayerPrefs.GetFloat(Prefix + "playerDamageVolume", legacyVoice);
            float playerSfx = PlayerPrefs.GetFloat(Prefix + "playerSfxVolume", 0.45f);
            float playerBreath = PlayerPrefs.GetFloat(Prefix + "playerBreathVolume", 0.18f);
            float altitudeVoice = PlayerPrefs.GetFloat(Prefix + "shipAltitudeVoiceVolume", 0.9f);
            float altitudeSfx = PlayerPrefs.GetFloat(Prefix + "shipAltitudeSfxVolume", 0.9f);
            float altitudeGrind = PlayerPrefs.GetFloat(Prefix + "shipAltitudeGrindVolume", 0.6f);

            WorldAmbienceDirector director = Object.FindAnyObjectByType<WorldAmbienceDirector>();
            if (director != null)
            {
                var serialized = new SerializedObject(director);
                SerializedProperty property = serialized.FindProperty("_masterVolume");
                if (property != null)
                {
                    property.floatValue = mix;
                }
                SerializedProperty menuProperty = serialized.FindProperty("_menuMusicVolume");
                if (menuProperty != null) menuProperty.floatValue = menuMusic;
                SerializedProperty worldProperty = serialized.FindProperty("_worldMusicVolume");
                if (worldProperty != null) worldProperty.floatValue = worldMusic;
                SerializedProperty lifeProperty = serialized.FindProperty("_cityLifeVolume");
                if (lifeProperty != null) lifeProperty.floatValue = cityLife;
                SerializedProperty farmProperty = serialized.FindProperty("_farmVolume");
                if (farmProperty != null) farmProperty.floatValue = farm;
                SerializedProperty metalCityProperty = serialized.FindProperty("_metalCityVolume");
                if (metalCityProperty != null) metalCityProperty.floatValue = metalCity;
                SerializedProperty metalShipProperty = serialized.FindProperty("_metalShipVolume");
                if (metalShipProperty != null) metalShipProperty.floatValue = metalShip;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                EditorSceneManager.MarkSceneDirty(director.gameObject.scene);
                Debug.Log("[AudioBake] WorldAmbience._masterVolume = " + mix.ToString("0.000") +
                          ", menuMusic = " + menuMusic.ToString("0.000") +
                          ", worldMusic = " + worldMusic.ToString("0.000") +
                          ", cityLife = " + cityLife.ToString("0.000") +
                          ", farm = " + farm.ToString("0.000") +
                          ", metalCity = " + metalCity.ToString("0.000") +
                          ", metalShip = " + metalShip.ToString("0.000") +
                          "; сцена помечена изменённой (Ctrl+S).");
            }
            else
            {
                Debug.LogWarning("[AudioBake] WorldAmbience не найден в открытой сцене — откройте BootstrapScene.");
            }

            int baked = 0;
            foreach (string path in StepPrefabs)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;

                FootstepAudioController[] controllers =
                    prefab.GetComponentsInChildren<FootstepAudioController>(true);
                foreach (FootstepAudioController controller in controllers)
                {
                    var serialized = new SerializedObject(controller);
                    SerializedProperty property = serialized.FindProperty("_masterVolume");
                    if (property == null) continue;
                    property.floatValue = steps;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(controller);
                    baked++;
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[AudioBake] Шаги: " + baked + " компонент(ов) -> " + steps.ToString("0.000"));

            int vocals = 0;
            foreach (string path in StepPrefabs)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;

                PlayerVocalAudio[] audios = prefab.GetComponentsInChildren<PlayerVocalAudio>(true);
                foreach (PlayerVocalAudio audio in audios)
                {
                    var serialized = new SerializedObject(audio);
                    SerializedProperty effort = serialized.FindProperty("_effortVolume");
                    SerializedProperty damage = serialized.FindProperty("_damageVoiceVolume");
                    SerializedProperty sfx = serialized.FindProperty("_sfxVolume");
                    SerializedProperty breath = serialized.FindProperty("_breathVolume");
                    if (effort != null) effort.floatValue = playerEffort;
                    if (damage != null) damage.floatValue = playerDamage;
                    if (sfx != null) sfx.floatValue = playerSfx;
                    if (breath != null) breath.floatValue = playerBreath;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(audio);
                    vocals++;
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[AudioBake] Персонаж: " + vocals + " компонент(ов) -> усилие " +
                      playerEffort.ToString("0.000") + ", урон/смерть " + playerDamage.ToString("0.000") +
                      ", физика " + playerSfx.ToString("0.000") +
                      ", дыхание " + playerBreath.ToString("0.000"));

            GameObject cameraPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CameraPrefab);
            int altitude = 0;
            if (cameraPrefab != null)
            {
                ShipAltitudeAudio[] audios = cameraPrefab.GetComponentsInChildren<ShipAltitudeAudio>(true);
                foreach (ShipAltitudeAudio audio in audios)
                {
                    var serialized = new SerializedObject(audio);
                    SerializedProperty voice = serialized.FindProperty("_voiceVolume");
                    SerializedProperty sfx = serialized.FindProperty("_sfxVolume");
                    SerializedProperty grind = serialized.FindProperty("_grindVolume");
                    if (voice != null) voice.floatValue = altitudeVoice;
                    if (sfx != null) sfx.floatValue = altitudeSfx;
                    if (grind != null) grind.floatValue = altitudeGrind;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(audio);
                    altitude++;
                }
                AssetDatabase.SaveAssets();
            }
            Debug.Log("[AudioBake] Высота: " + altitude + " компонент(ов) -> голос " +
                      altitudeVoice.ToString("0.000") + ", тревога " + altitudeSfx.ToString("0.000") +
                      ", скрежет " + altitudeGrind.ToString("0.000"));

            Debug.Log("[AudioBake] Слойные значения пресета для констант:\n" + DescribePreset());
        }

        [MenuItem("Tools/Project C/Audio/Clear F11 Preset")]
        public static void Clear()
        {
            string[] keys =
            {
                "exists", "masterListener", "mixMaster", "windBase", "windGust", "cityBed", "portBed",
                "cityZoneLoop", "cityZoneOneShot", "portZoneLoop", "crowdVolume", "chimeVolume",
                "dispatcherVolume", "clankGain", "screechGain", "engineGain", "humGain", "thrusterGain",
                "shipAltitudeVoiceVolume", "shipAltitudeSfxVolume", "shipAltitudeGrindVolume",
                "menuMusicVolume", "worldMusicVolume", "cityLifeVolume", "farmVolume",
                "metalCityVolume", "metalShipVolume",
                "stepsVolume", "playerVoiceVolume", "playerEffortVolume", "playerDamageVolume",
                "playerSfxVolume", "playerBreathVolume",
                "uiVolume", "hoverGain", "pressGain", "clickGain", "openGain", "closeGain",
                "tabGain", "sliderGain", "toggleGain", "errorGain",
            };
            foreach (string key in keys) PlayerPrefs.DeleteKey(Prefix + key);
            PlayerPrefs.Save();
            Debug.Log("[AudioBake] Пресет F11 очищен; F11 будет показывать значения из билд-профиля.");
        }

        /// <summary>T-SOUND06: все ручки F11 переносятся в билд-профиль, применяемый при запуске игры.</summary>
        private static void BakeProfileFromPrefs()
        {
            AudioMixProfile profile = AudioMixProfile.LoadOrCreateAsset();
            if (profile == null) return;

            profile.mixMaster = GetPref("mixMaster", profile.mixMaster);
            profile.windBase = GetPref("windBase", profile.windBase);
            profile.windGust = GetPref("windGust", profile.windGust);
            profile.cityBed = GetPref("cityBed", profile.cityBed);
            profile.portBed = GetPref("portBed", profile.portBed);
            profile.cityZoneLoop = GetPref("cityZoneLoop", profile.cityZoneLoop);
            profile.cityZoneOneShot = GetPref("cityZoneOneShot", profile.cityZoneOneShot);
            profile.portZoneLoop = GetPref("portZoneLoop", profile.portZoneLoop);
            profile.crowdVolume = GetPref("crowdVolume", profile.crowdVolume);
            profile.chimeVolume = GetPref("chimeVolume", profile.chimeVolume);
            profile.dispatcherVolume = GetPref("dispatcherVolume", profile.dispatcherVolume);
            profile.clankGain = GetPref("clankGain", profile.clankGain);
            profile.screechGain = GetPref("screechGain", profile.screechGain);
            profile.engineGain = GetPref("engineGain", profile.engineGain);
            profile.humGain = GetPref("humGain", profile.humGain);
            profile.thrusterGain = GetPref("thrusterGain", profile.thrusterGain);
            profile.shipAltitudeVoiceVolume = GetPref("shipAltitudeVoiceVolume", profile.shipAltitudeVoiceVolume);
            profile.shipAltitudeSfxVolume = GetPref("shipAltitudeSfxVolume", profile.shipAltitudeSfxVolume);
            profile.shipAltitudeGrindVolume = GetPref("shipAltitudeGrindVolume", profile.shipAltitudeGrindVolume);
            profile.menuMusicVolume = GetPref("menuMusicVolume", profile.menuMusicVolume);
            profile.worldMusicVolume = GetPref("worldMusicVolume", profile.worldMusicVolume);
            profile.cityLifeVolume = GetPref("cityLifeVolume", profile.cityLifeVolume);
            profile.farmVolume = GetPref("farmVolume", profile.farmVolume);
            profile.metalCityVolume = GetPref("metalCityVolume", profile.metalCityVolume);
            profile.metalShipVolume = GetPref("metalShipVolume", profile.metalShipVolume);
            profile.stepsVolume = GetPref("stepsVolume", profile.stepsVolume);
            profile.playerVoiceVolume = GetPref("playerVoiceVolume", profile.playerVoiceVolume);
            profile.playerSfxVolume = GetPref("playerSfxVolume", profile.playerSfxVolume);
            profile.playerBreathVolume = GetPref("playerBreathVolume", profile.playerBreathVolume);
            profile.uiVolume = GetPref("uiVolume", profile.uiVolume);
            profile.hoverGain = GetPref("hoverGain", profile.hoverGain);
            profile.pressGain = GetPref("pressGain", profile.pressGain);
            profile.clickGain = GetPref("clickGain", profile.clickGain);
            profile.openGain = GetPref("openGain", profile.openGain);
            profile.closeGain = GetPref("closeGain", profile.closeGain);
            profile.tabGain = GetPref("tabGain", profile.tabGain);
            profile.sliderGain = GetPref("sliderGain", profile.sliderGain);
            profile.toggleGain = GetPref("toggleGain", profile.toggleGain);
            profile.errorGain = GetPref("errorGain", profile.errorGain);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            Debug.Log("[AudioBake] Билд-профиль обновлён: " + AudioMixProfile.AssetPath);
        }

        private static float GetPref(string key, float fallback) => PlayerPrefs.GetFloat(Prefix + key, fallback);

        private static string DescribePreset()
        {
            return "windBase=" + Get("windBase") + " windGust=" + Get("windGust") +
                   " cityBed=" + Get("cityBed") + " portBed=" + Get("portBed") +
                   "\nchime=" + Get("chimeVolume") + " dispatcher=" + Get("dispatcherVolume") +
                   " clankGain=" + Get("clankGain") + " screechGain=" + Get("screechGain") +
                   "\nengineGain=" + Get("engineGain") + " humGain=" + Get("humGain") +
                   " thrusterGain=" + Get("thrusterGain") +
                   " shipAltitudeVoice=" + Get("shipAltitudeVoiceVolume") +
                   " shipAltitudeSfx=" + Get("shipAltitudeSfxVolume") +
                   " shipAltitudeGrind=" + Get("shipAltitudeGrindVolume") +
                   " menuMusic=" + Get("menuMusicVolume") + " worldMusic=" + Get("worldMusicVolume") +
                   " cityLife=" + Get("cityLifeVolume") +
                   " farm=" + Get("farmVolume") +
                   " metalCity=" + Get("metalCityVolume") + " metalShip=" + Get("metalShipVolume") +
                   " steps=" + Get("stepsVolume") +
                   " effort=" + Get("playerEffortVolume") + " damage=" + Get("playerDamageVolume") +
                   " playerSfx=" + Get("playerSfxVolume") +
                   " playerBreath=" + Get("playerBreathVolume") +
                   "\nuiVolume=" + Get("uiVolume") + " hover=" + Get("hoverGain") +
                   " press=" + Get("pressGain") + " click=" + Get("clickGain") +
                   " open=" + Get("openGain") + " close=" + Get("closeGain") +
                   " tab=" + Get("tabGain") + " slider=" + Get("sliderGain") +
                   " toggle=" + Get("toggleGain") + " error=" + Get("errorGain");
        }

        private static string Get(string key) =>
            PlayerPrefs.GetFloat(Prefix + key, -999f).ToString("0.000");
    }
}
