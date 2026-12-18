using ProjectC.Player;
using ProjectC.Audio.Tools;
using ProjectC.Crafting;
using ProjectC.UI;
using ProjectC.World.AirPurifier;
using ProjectC.World.CommTowers;
using ProjectC.World.Communications;
using ProjectC.World.DockCrane;
using ProjectC.World.LifeSupport;
using ProjectC.World.VeilFactory;
using ProjectC.World.WaterPurifier;
using ProjectC.World.WaterStorage;
using ProjectC.World.WindTurbine;
using ProjectC.World.VoxelMine;
using Unity.Netcode;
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
        private bool _stationsApplied;
        private bool _voxelMineApplied;
        private bool _masterApplied;
        private WorldAmbienceDirector _directorAppliedTo;
        private float _nextScan;
        // T-PERF42: FindAnyObjectByType по managed-типам стоит ~10 мс на 150k объектов.
        // Altitude/Crafting-компоненты появляются позже (посадка в корабль, станция),
        // поэтому их поиск разрежен до 2 с вместо общего скана каждые 0.5 с.
        private float _nextAltitudeSearchAt;
        private float _nextCraftingSearchAt;
        private const float HeavySearchInterval = 2f;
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
            ApplyStations();
            ApplyVoxelMine();
            ApplyMasterListener();
        }

        private void ApplyDirector()
        {
            if (_director == null) _director = WorldAmbienceDirector.Instance;
            if (_director == null)
            {
                _directorApplied = false;
                return;
            }

            // T-SOUND18: пересозданный директор (перезаход в мир) получает профиль заново.
            if (_directorAppliedTo != _director)
            {
                _directorAppliedTo = _director;
                _directorApplied = false;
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
                if (Time.unscaledTime < _nextAltitudeSearchAt) return;
                _nextAltitudeSearchAt = Time.unscaledTime + HeavySearchInterval;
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
                if (Time.unscaledTime < _nextCraftingSearchAt) return;
                _nextCraftingSearchAt = Time.unscaledTime + HeavySearchInterval;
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

        // T-SOUND17: статические множители станций — искать экземпляры не надо,
        // живые подхватят через реестр, будущие прочитают при старте.
        private void ApplyStations()
        {
            if (_stationsApplied) return;
            WindTurbineAudio.GlobalVolume = _profile.stationWindVolume;
            VeilFactoryAudio.GlobalVolume = _profile.stationVeilVolume;
            AirPurifierAudio.GlobalVolume = _profile.stationAirVolume;
            WaterPurifierAudio.GlobalVolume = _profile.stationWaterPurifierVolume;
            WaterStorageAudio.GlobalVolume = _profile.stationWaterStorageVolume;
            SatelliteDishAudio.GlobalVolume = _profile.stationSatelliteVolume;
            CommTowerAudio.GlobalVolume = _profile.stationCommTowerVolume;
            DockCraneAudio.GlobalVolume = _profile.stationDockCraneVolume;
            LifeSupportAudio.GlobalVolume = _profile.stationLifeSupportVolume;
            _stationsApplied = true;
        }

        // T-VOX32b: статический множитель звуков воксельной шахты (копка/разрушение/обвал/отказ).
        private void ApplyVoxelMine()
        {
            if (_voxelMineApplied) return;
            VoxelMineSfx.GlobalVolume = _profile.voxelMineVolume;
            _voxelMineApplied = true;
        }

        // T-SOUND18: мастер из F11 едет в билде через профиль, но только пока
        // пользователь сам не сохранил общую громкость (Esc) — дальше решает он.
        private void ApplyMasterListener()
        {
            if (_masterApplied) return;
            _masterApplied = true;
            if (_profile.masterListenerVolume < 0f) return;
            if (ProjectC.Core.SettingsManager.HasSavedMasterVolume) return;
            ProjectC.Core.SettingsManager.SetMasterVolume(_profile.masterListenerVolume);
        }

        private static FootstepAudioController FindLocalFootsteps()
        {
            NetworkPlayer player = FindLocalPlayer();
            if (player == null) return null;
            return player.GetComponentInChildren<FootstepAudioController>();
        }

        private static PlayerVocalAudio FindLocalPlayerAudio()
        {
            NetworkPlayer player = FindLocalPlayer();
            if (player == null) return null;
            return player.GetComponentInChildren<PlayerVocalAudio>();
        }

        /// <summary>
        /// T-PERF42: локальный игрок из NetworkManager, без глобального
        /// FindObjectsByType&lt;NetworkPlayer&gt; (~10 мс на 150k объектов),
        /// который этот компонент крутил каждые 0.5 с до первого спавна.
        /// </summary>
        private static NetworkPlayer FindLocalPlayer()
        {
            NetworkManager network = NetworkManager.Singleton;
            if (network == null || !network.IsListening) return null;

            NetworkObject playerObject = network.SpawnManager != null
                ? network.SpawnManager.GetLocalPlayerObject()
                : network.LocalClient != null ? network.LocalClient.PlayerObject : null;
            if (playerObject == null || !playerObject.TryGetComponent(out NetworkPlayer player)) return null;
            return player.IsSpawned && player.IsOwner ? player : null;
        }
    }
}
