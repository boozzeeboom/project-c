using ProjectC.Player;
using ProjectC.Audio.Tools;
using ProjectC.Crafting;
using ProjectC.UI;
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// T-SOUND06: применяет AudioMixProfile при каждом запуске игры (в том числе в билде),
    /// чтобы громкости, сохранённые F11-тюнером, были дефолтом проекта.
    /// Там, где RuntimeAudioTuner существует (редактор, dev-билд), уступает ему:
    /// тюнер применяет пресет/профиль и несохранённые правки ползунков.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudioMixDefaultsApplier : MonoBehaviour
    {
        private const float ScanInterval = 0.5f;

        private AudioMixProfile _profile;
        private WorldAmbienceDirector _director;
        private UIManager _ui;
        private UIManager _uiApplied;
        private FootstepAudioController _steps;
        private PlayerVocalAudio _vocals;
        private ShipAltitudeAudio _altitude;
        private CraftingStationAudio _crafting;
        private bool _directorApplied;
        private bool _stepsApplied;
        private bool _vocalsApplied;
        private bool _altitudeApplied;
        private bool _craftingApplied;
        private float _nextScan;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private RuntimeAudioTuner _tuner;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindAnyObjectByType<AudioMixDefaultsApplier>() != null) return;
            var go = new GameObject("[AudioMixDefaultsApplier]");
            DontDestroyOnLoad(go);
            go.AddComponent<AudioMixDefaultsApplier>();
        }

        private void Awake()
        {
            _profile = AudioMixProfile.Load();
            if (_profile == null)
            {
                enabled = false;
                return;
            }
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + ScanInterval;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // В редакторе/дев-билде значения применяет RuntimeAudioTuner: у него есть
            // несохранённые правки ползунков, которые не должны перебиваться профилем.
            if (_tuner == null) _tuner = FindAnyObjectByType<RuntimeAudioTuner>();
            if (_tuner != null) return;
#endif

            ApplyDirector();
            ApplyUi();
            ApplyPlayer();
            ApplyAltitude();
            ApplyCrafting();
        }

        private void ApplyDirector()
        {
            if (_director == null) _director = WorldAmbienceDirector.Instance;
            if (_director == null)
            {
                _directorApplied = false;
                return;
            }

            // Музыка живёт с момента Start и применяется без ожидания полной сборки мира.
            _director.MenuMusicVolume = _profile.menuMusicVolume;
            _director.WorldMusicVolume = _profile.worldMusicVolume;

            if (!_director.Ready)
            {
                _directorApplied = false;
                return;
            }
            if (_directorApplied) return;

            _director.MixMaster = _profile.mixMaster;
            _director.WindBaseVolume = _profile.windBase;
            _director.WindGustVolume = _profile.windGust;
            _director.CityBedVolume = _profile.cityBed;
            _director.PortBedVolume = _profile.portBed;
            _director.CityZoneLoopGain = _profile.cityZoneLoop;
            _director.CityZoneOneShotGain = _profile.cityZoneOneShot;
            _director.PortZoneLoopGain = _profile.portZoneLoop;
            _director.CrowdVolume = _profile.crowdVolume;
            _director.ChimeVolume = _profile.chimeVolume;
            _director.DispatcherVolume = _profile.dispatcherVolume;
            _director.ClankGain = _profile.clankGain;
            _director.ScreechGain = _profile.screechGain;
            _director.EngineGain = _profile.engineGain;
            _director.AntiGravHumGain = _profile.humGain;
            _director.AntiGravThrusterGain = _profile.thrusterGain;
            _director.CityLifeVolume = _profile.cityLifeVolume;
            _director.FarmVolume = _profile.farmVolume;
            _director.MetalCityVolume = _profile.metalCityVolume;
            _director.MetalShipVolume = _profile.metalShipVolume;
            _directorApplied = true;
        }

        private void ApplyUi()
        {
            if (_ui == null) _ui = UIManager.Instance;
            if (_ui == null)
            {
                _uiApplied = null;
                return;
            }
            if (_uiApplied == _ui) return;

            _ui.UiVolume = _profile.uiVolume;
            _ui.HoverGain = _profile.hoverGain;
            _ui.PressGain = _profile.pressGain;
            _ui.ClickGain = _profile.clickGain;
            _ui.OpenGain = _profile.openGain;
            _ui.CloseGain = _profile.closeGain;
            _ui.TabGain = _profile.tabGain;
            _ui.SliderGain = _profile.sliderGain;
            _ui.ToggleGain = _profile.toggleGain;
            _ui.ErrorGain = _profile.errorGain;
            _uiApplied = _ui;
        }

        private void ApplyPlayer()
        {
            if (_steps == null)
            {
                _steps = FindLocalFootsteps();
                if (_steps != null)
                {
                    _steps.MasterVolume = _profile.stepsVolume;
                    _stepsApplied = true;
                }
            }
            else if (!_stepsApplied)
            {
                _steps.MasterVolume = _profile.stepsVolume;
                _stepsApplied = true;
            }

            if (_vocals == null)
            {
                _vocals = FindLocalPlayerAudio();
                if (_vocals != null) ApplyVocals();
            }
            else if (!_vocalsApplied)
            {
                ApplyVocals();
            }
        }

        private void ApplyVocals()
        {
            _vocals.EffortVolume = _profile.playerEffortVolume;
            _vocals.DamageVoiceVolume = _profile.playerDamageVolume;
            _vocals.SfxVolume = _profile.playerSfxVolume;
            _vocals.BreathVolume = _profile.playerBreathVolume;
            _vocalsApplied = true;
        }

        private void ApplyAltitude()
        {
            // Камера корабля появляется только с игроком — не ищем её в меню.
            if (_altitude == null && _steps == null && _vocals == null) return;
            if (_altitude == null)
            {
                _altitude = FindAnyObjectByType<ShipAltitudeAudio>();
                if (_altitude != null) ApplyAltitudeValues();
            }
            else if (!_altitudeApplied)
            {
                ApplyAltitudeValues();
            }
        }

        private void ApplyAltitudeValues()
        {
            _altitude.VoiceVolume = _profile.shipAltitudeVoiceVolume;
            _altitude.SfxVolume = _profile.shipAltitudeSfxVolume;
            _altitude.GrindVolume = _profile.shipAltitudeGrindVolume;
            _altitudeApplied = true;
        }

        private void ApplyCrafting()
        {
            if (_crafting == null)
            {
                _crafting = FindAnyObjectByType<CraftingStationAudio>();
                if (_crafting != null) ApplyCraftingValues();
            }
            else if (!_craftingApplied)
            {
                ApplyCraftingValues();
            }
        }

        private void ApplyCraftingValues()
        {
            _crafting.OpenVolume = _profile.craftingOpenVolume;
            _crafting.LoopVolume = _profile.craftingLoopVolume;
            _crafting.DoneVolume = _profile.craftingDoneVolume;
            _craftingApplied = true;
        }

        private static FootstepAudioController FindLocalFootsteps()
        {
            NetworkPlayer[] players = FindObjectsByType<NetworkPlayer>(FindObjectsInactive.Exclude);
            for (int i = 0; i < players.Length; i++)
            {
                NetworkPlayer player = players[i];
                if (player == null || !player.IsSpawned || !player.IsOwner) continue;
                FootstepAudioController steps = player.GetComponentInChildren<FootstepAudioController>();
                if (steps != null) return steps;
            }
            return null;
        }

        private static PlayerVocalAudio FindLocalPlayerAudio()
        {
            NetworkPlayer[] players = FindObjectsByType<NetworkPlayer>(FindObjectsInactive.Exclude);
            for (int i = 0; i < players.Length; i++)
            {
                NetworkPlayer player = players[i];
                if (player == null || !player.IsSpawned || !player.IsOwner) continue;
                PlayerVocalAudio audio = player.GetComponentInChildren<PlayerVocalAudio>();
                if (audio != null) return audio;
            }
            return null;
        }
    }
}
