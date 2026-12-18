using ProjectC.Core;
using ProjectC.Player;
using ProjectC.UI;
using ProjectC.Crafting;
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
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectC.Audio.Tools
{
    /// <summary>
    /// T-SOUND05: runtime-панель настройки звука (F11). Открывается поверх игры,
    /// разблокирует курсор, но не останавливает движение — можно бегать по городу
    /// и слушать каждый слой. Значения применяются сразу; «Сохранить пресет» пишет
    /// пресет игрока в PlayerPrefs и билд-профиль AudioMixProfile (в редакторе).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RuntimeAudioTuner : MonoBehaviour
    {
        private const string Prefix = "AudioTuner.";
        private const int WindowId = 0x5A0D1;
        private const int SliderReadoutSteps = 300;
        private const float ReadoutInterval = 0.1f;
        private static readonly ProfilerMarker _drawMarker = new("Audio.Tuner.DrawWindow");
        private static readonly GUILayoutOption[] _sliderLabelLayout = { GUILayout.Width(190f) };
        private static readonly GUILayoutOption[] _sliderLayout = { GUILayout.MinWidth(160f) };
        private static readonly GUILayoutOption[] _sliderReadoutLayout = { GUILayout.Width(44f) };
        private static readonly GUILayoutOption[] _meterLayout = { GUILayout.ExpandWidth(true) };

        [SerializeField] private Key _toggleKey = Key.F11;

        // Мастер.
        private float _masterListener = 1f;
        private float _mixMaster = 0.8f;

        // Ветер и постели.
        private float _windBase = 0.33f;
        private float _windGust = 0.43f;
        private float _cityBed = 0.2f;
        private float _portBed = 0.18f;

        // Город/порт.
        private float _cityZoneLoop = 1f;
        private float _cityZoneOneShot = 1f;
        private float _portZoneLoop = 1f;
        private float _crowdVolume = 1f;
        private float _chimeVolume = 0.4f;
        private float _dispatcherVolume = 0.5f;
        private float _clankGain = 1f;
        private float _screechGain = 1f;

        // Корабли.
        private float _engineGain = 0.77f;
        private float _humGain = 0.17f;
        private float _thrusterGain = 0.16f;

        // T-ALT03: высотные предупреждения/скрежет корабля.
        private float _shipAltitudeVoiceVolume = 0.9f;
        private float _shipAltitudeSfxVolume = 0.9f;
        private float _shipAltitudeGrindVolume = 0.6f;
        private bool _shipAltitudeCaptured;
        private ShipAltitudeAudio _shipAltitude;

        // Музыка (меню и мир отдельно), T-SOUND07.
        private float _menuMusicVolume = 0.30f;
        private float _worldMusicVolume = 0.35f;

        // Быт города (дома, кафе, стекло, админздание), T-SOUND08.
        private float _cityLifeVolume = 1f;
        private float _farmVolume = 1f;
        private float _metalCityVolume = 1f;
        private float _metalShipVolume = 1f;

        // T-SOUND17: станции (пул Prefabs/Stations), раздел «Город».
        private float _stationWindVolume = 1f;
        private float _stationVeilVolume = 1f;
        private float _stationAirVolume = 1f;
        private float _stationWaterPurifierVolume = 1f;
        private float _stationWaterStorageVolume = 1f;
        private float _stationSatelliteVolume = 1f;
        private float _stationCommTowerVolume = 1f;
        private float _stationDockCraneVolume = 1f;
        private float _stationLifeSupportVolume = 1f;

        // Шаги.
        private float _stepsVolume = 0.25f;
        private bool _stepsCaptured;
        private FootstepAudioController _steps;

        // T-SOUND14: голос/физика/дыхание персонажа.
        private float _playerEffortVolume = 0.42f;
        private float _playerDamageVolume = 0.5f;
        private float _playerSfxVolume = 0.45f;
        private float _playerBreathVolume = 0.18f;
        private bool _playerAudioCaptured;
        private PlayerVocalAudio _playerAudio;

        // T-CRAFT-AUDIO01: крафт-столы.
        private float _craftingOpenVolume = 0.65f;
        private float _craftingLoopVolume = 0.45f;
        private float _craftingDoneVolume = 0.7f;
        private bool _craftingCaptured;
        private CraftingStationAudio _craftingAudio;

        // T-VOX32b: громкость звуков воксельной шахты (копка/разрушение/обвал/отказ).
        private float _voxelMineVolume = 1f;

        // UI.
        private float _uiVolume = 0.5f;
        private float _hoverGain = 0.5f;
        private float _pressGain = 0.7f;
        private float _clickGain = 1f;
        private float _openGain = 0.8f;
        private float _closeGain = 0.7f;
        private float _tabGain = 0.9f;
        private float _sliderGain = 0.5f;
        private float _toggleGain = 0.9f;
        private float _errorGain = 1.2f;

        private bool _visible;
        private bool _muteAmbience;
        private bool _hasPreset;
        // T-SOUND18: были несохранённые правки ползунков — автосейв при закрытии/уничтожении.
        private bool _presetDirty;
        private bool _captured;
        private bool _wasReady;
        private float _nextFind;
        // T-PERF42: ShipAltitudeAudio появляется только с посадкой в корабль —
        // FindAnyObjectByType по managed-типу (~10 мс) не чаще раза в 2 с.
        private float _nextAltitudeSearchAt;
        private Vector2 _scroll;
        private Rect _windowRect = new Rect(24f, 56f, 470f, 720f);
        private WorldAmbienceDirector _director;
        private UIManager _ui;
        private UIManager _uiApplied;
        private CursorLockMode _cursorLockBefore;
        private bool _cursorVisibleBefore;
        private GUIStyle _sectionStyle;
        private GUIStyle _hintStyle;
        private string _toast;
        private float _toastUntil;
        private readonly float[] _meterSamples = new float[256];
        private float _meterDb = -80f;
        private float _nextReadout;
        private bool _controlsChanged;
        private GUI.WindowFunction _windowFunction;
        private string[] _sliderReadouts;
        private GUILayoutOption[] _scrollLayout;
        private int _scrollLayoutScreenHeight;
        private string _meterReadout = "Выход: -80 dB RMS";
        private string _musicReadout = "музыка: ждём WorldAmbience";
        private string _cityReadout = "быт: ждём мир";
        private string _metalReadout = "металл: ждём мир";
        private string _stationReadout = "станции: ждём мир";
        private string _shipAltitudeReadout = "высота: ждём корабль";
        private string _directorReadout = "director: <нет>";
        private string _profileReadout = "билд-профиль: <нет>";
        private AudioMixProfile _profile;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
            return;
#else
            if (FindAnyObjectByType<RuntimeAudioTuner>() != null) return;
            var go = new GameObject("[RuntimeAudioTuner]");
            DontDestroyOnLoad(go);
            go.AddComponent<RuntimeAudioTuner>();
#endif
        }

        private void Awake()
        {
            useGUILayout = _visible;
            _masterListener = SettingsManager.MasterVolume;
            float x = PlayerPrefs.GetFloat(Prefix + "winX", _windowRect.x);
            float y = PlayerPrefs.GetFloat(Prefix + "winY", _windowRect.y);
            _windowRect.x = x;
            _windowRect.y = y;
            _profile = AudioMixProfile.Load();
            if (_profile != null)
            {
                LoadFromProfile(_profile);
                // Профиль — источник дефолтов: применяем его, а не снимаем значения с компонентов.
                _stepsCaptured = true;
                _playerAudioCaptured = true;
                _shipAltitudeCaptured = true;
                _craftingCaptured = true;
            }
            RefreshProfileReadout();
            LoadPreset(false);
            ApplyStations();
            ApplyVoxelMine();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            var toggle = keyboard != null ? keyboard[_toggleKey] : null;
            if (toggle != null && toggle.wasPressedThisFrame) SetVisible(!_visible);

            if (Time.unscaledTime >= _nextFind)
            {
                _nextFind = Time.unscaledTime + 0.5f;
                if (_director == null) _director = WorldAmbienceDirector.Instance;
                if (_ui == null) _ui = UIManager.Instance;
                if (_ui != null && _uiApplied != _ui)
                {
                    ApplyUi();
                    _uiApplied = _ui;
                }
                if (_steps == null)
                {
                    _steps = FindLocalFootsteps();
                    if (_steps != null)
                    {
                        if (_stepsCaptured) _steps.MasterVolume = _stepsVolume;
                        else _stepsVolume = _steps.MasterVolume;
                        _stepsCaptured = true;
                    }
                }
                if (_playerAudio == null)
                {
                    _playerAudio = FindLocalPlayerAudio();
                    if (_playerAudio != null)
                    {
                        if (_playerAudioCaptured)
                        {
                            ApplyPlayerAudio();
                        }
                        else
                        {
                            _playerEffortVolume = _playerAudio.EffortVolume;
                            _playerDamageVolume = _playerAudio.DamageVoiceVolume;
                            _playerSfxVolume = _playerAudio.SfxVolume;
                            _playerBreathVolume = _playerAudio.BreathVolume;
                        }
                        _playerAudioCaptured = true;
                    }
                }
                if (_shipAltitude == null && Time.unscaledTime >= _nextAltitudeSearchAt)
                {
                    _nextAltitudeSearchAt = Time.unscaledTime + 2f;
                    _shipAltitude = FindAnyObjectByType<ShipAltitudeAudio>();
                    if (_shipAltitude != null)
                    {
                        if (_shipAltitudeCaptured)
                        {
                            ApplyShipAltitude();
                        }
                        else
                        {
                            _shipAltitudeVoiceVolume = _shipAltitude.VoiceVolume;
                            _shipAltitudeSfxVolume = _shipAltitude.SfxVolume;
                            _shipAltitudeGrindVolume = _shipAltitude.GrindVolume;
                        }
                        _shipAltitudeCaptured = true;
                    }
                }
                if (_craftingAudio == null)
                {
                    _craftingAudio = CraftingStationAudio.Instance;
                    if (_craftingAudio != null)
                    {
                        if (_craftingCaptured)
                        {
                            ApplyCraftingAudio();
                        }
                        else
                        {
                            _craftingOpenVolume = _craftingAudio.OpenVolume;
                            _craftingLoopVolume = _craftingAudio.LoopVolume;
                            _craftingDoneVolume = _craftingAudio.DoneVolume;
                        }
                        _craftingCaptured = true;
                    }
                }
            }

            bool ready = _director != null && _director.Ready;
            if (ready && !_wasReady)
            {
                if (!_captured)
                {
                    if (_hasPreset) LoadPreset(true);
                    else if (_profile != null) LoadFromProfile(_profile);
                    else CaptureFromRuntime();
                    _captured = true;
                }
                ApplyDirector();
                ApplyStations();
                ApplyVoxelMine();
                AudioListener.volume = Mathf.Clamp01(_masterListener);
            }
            _wasReady = ready;
            if (_visible && Time.unscaledTime >= _nextReadout)
            {
                _nextReadout = Time.unscaledTime + ReadoutInterval;
                ApplyDirector();
                RefreshReadout();
            }
        }

        /// <summary>RMS общего выхода AudioListener — видно, насколько «горячо» сейчас.</summary>
        private void UpdateMeter()
        {
            AudioListener.GetOutputData(_meterSamples, 0);
            double sum = 0d;
            for (int i = 0; i < _meterSamples.Length; i++) sum += _meterSamples[i] * (double)_meterSamples[i];
            float rms = Mathf.Sqrt((float)(sum / _meterSamples.Length));
            _meterDb = 20f * Mathf.Log10(Mathf.Max(rms, 1e-5f));
        }

        private void RefreshReadout()
        {
            UpdateMeter();
            _meterReadout = "Выход: " + _meterDb.ToString("0") + " dB RMS";
            _musicReadout = _director != null
                ? "треков: меню " + _director.MenuTrackCount + ", мир " + _director.WorldTrackCount +
                  "  ·  сейчас " + (_director.MusicInWorld ? "мир" : "меню")
                : "музыка: ждём WorldAmbience";
            _cityReadout = _director != null
                ? "домов: " + _director.CityHouseCount + ", эмиттеров " + _director.CityLifeAssigned +
                  ", STW " + _director.SteamworksAudioCount +
                  "  ·  ферм " + _director.FarmCount + "/" + _director.FarmActiveCount +
                  "  ·  банков " + _director.CrowdBankCount + "/" + _director.CrowdNightBankCount +
                  "  ·  ночь " + (_director.NightFactor * 100f).ToString("0") + "%"
                : "быт: ждём мир";
            _metalReadout = _director != null
                ? "клипов: город " + _director.MetalCityClipCount + ", корабли " + _director.MetalShipClipCount +
                  "  ·  якорей " + _director.MetalAnchorCount
                : "металл: ждём мир";
            _stationReadout = "станций живых: мельницы " + WindTurbineAudio.LiveCount +
                ", VEIL " + VeilFactoryAudio.LiveCount +
                ", воздух " + AirPurifierAudio.LiveCount +
                ", вода-оч. " + WaterPurifierAudio.LiveCount +
                ", вода-нак. " + WaterStorageAudio.LiveCount +
                ", тарелка " + SatelliteDishAudio.LiveCount +
                ", башни " + CommTowerAudio.LiveCount +
                ", краны " + DockCraneAudio.LiveCount +
                ", жизнеобесп. " + LifeSupportAudio.LiveCount;
            _shipAltitudeReadout = _shipAltitude != null
                ? "клипов " + _shipAltitude.LoadedClipCount + ", статус " + _shipAltitude.StatusText +
                  ", grind " + (_shipAltitude.IsGrindActive ? "on" : "off")
                : "высота: ждём корабль";
            _directorReadout = _director != null
                ? "director: ready=" + _director.Ready + ", zones=" + _director.ZoneCount +
                  ", реплик=" + _director.CrowdBarkCount + ", линий PA=" + _director.DispatcherLineCount
                : "director: <нет>";
        }

        private void SetVisible(bool visible)
        {
            if (visible == _visible) return;
            _visible = visible;
            useGUILayout = _visible;

            if (visible)
            {
                _cursorLockBefore = Cursor.lockState;
                _cursorVisibleBefore = Cursor.visible;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                _director = WorldAmbienceDirector.Instance;
                _ui = UIManager.Instance;
                _nextReadout = 0f;
            }
            else
            {
                // T-SOUND18: закрытие F11 не должно терять несохранённые правки.
                if (_presetDirty) WritePlayerPreset();
                bool panelOpen = _ui != null && _ui.GetTopPanel() != null;
                Cursor.lockState = panelOpen ? CursorLockMode.None : _cursorLockBefore;
                Cursor.visible = panelOpen || _cursorVisibleBefore;
                PlayerPrefs.SetFloat(Prefix + "winX", _windowRect.x);
                PlayerPrefs.SetFloat(Prefix + "winY", _windowRect.y);
                PlayerPrefs.Save();
            }
        }

        // T-SOUND18: выход из Play Mode / перезагрузка редактора не теряют правки.
        // SettingsManager при teardown не трогаем — мастер уже лежит в пресете тюнера.
        private void OnDestroy()
        {
            if (_presetDirty) WritePlayerPreset(false);
        }

        private void CaptureFromRuntime()
        {
            if (_director == null) return;
            _mixMaster = _director.MixMaster;
            _windBase = _director.WindBaseVolume;
            _windGust = _director.WindGustVolume;
            _cityBed = _director.CityBedVolume;
            _portBed = _director.PortBedVolume;
            _cityZoneLoop = _director.CityZoneLoopGain;
            _cityZoneOneShot = _director.CityZoneOneShotGain;
            _portZoneLoop = _director.PortZoneLoopGain;
            if (_director.CrowdBarkCount > 0) _crowdVolume = _director.CrowdVolume;
            if (_director.DispatcherLineCount > 0)
            {
                _chimeVolume = _director.ChimeVolume;
                _dispatcherVolume = _director.DispatcherVolume;
            }
            _clankGain = _director.ClankGain;
            _screechGain = _director.ScreechGain;
            _engineGain = _director.EngineGain;
            _humGain = _director.AntiGravHumGain;
            _thrusterGain = _director.AntiGravThrusterGain;
            if (_shipAltitude != null)
            {
                _shipAltitudeVoiceVolume = _shipAltitude.VoiceVolume;
                _shipAltitudeSfxVolume = _shipAltitude.SfxVolume;
                _shipAltitudeGrindVolume = _shipAltitude.GrindVolume;
                _shipAltitudeCaptured = true;
            }
            _menuMusicVolume = _director.MenuMusicVolume;
            _worldMusicVolume = _director.WorldMusicVolume;
            _cityLifeVolume = _director.CityLifeVolume;
            _farmVolume = _director.FarmVolume;
            _metalCityVolume = _director.MetalCityVolume;
            _metalShipVolume = _director.MetalShipVolume;
            _voxelMineVolume = VoxelMineSfx.GlobalVolume;
            if (_craftingAudio != null)
            {
                _craftingOpenVolume = _craftingAudio.OpenVolume;
                _craftingLoopVolume = _craftingAudio.LoopVolume;
                _craftingDoneVolume = _craftingAudio.DoneVolume;
                _craftingCaptured = true;
            }
            if (_ui != null)
            {
                _uiVolume = _ui.UiVolume;
                _hoverGain = _ui.HoverGain;
                _pressGain = _ui.PressGain;
                _clickGain = _ui.ClickGain;
                _openGain = _ui.OpenGain;
                _closeGain = _ui.CloseGain;
                _tabGain = _ui.TabGain;
                _sliderGain = _ui.SliderGain;
                _toggleGain = _ui.ToggleGain;
                _errorGain = _ui.ErrorGain;
            }
        }

        private void ApplyDirector()
        {
            if (_director == null) return;
            _director.MixMaster = _muteAmbience ? 0f : _mixMaster;
            _director.WindBaseVolume = _windBase;
            _director.WindGustVolume = _windGust;
            _director.CityBedVolume = _cityBed;
            _director.PortBedVolume = _portBed;
            _director.CityZoneLoopGain = _cityZoneLoop;
            _director.CityZoneOneShotGain = _cityZoneOneShot;
            _director.PortZoneLoopGain = _portZoneLoop;
            _director.CrowdVolume = _crowdVolume;
            _director.ChimeVolume = _chimeVolume;
            _director.DispatcherVolume = _dispatcherVolume;
            _director.ClankGain = _clankGain;
            _director.ScreechGain = _screechGain;
            _director.EngineGain = _engineGain;
            _director.AntiGravHumGain = _humGain;
            _director.AntiGravThrusterGain = _thrusterGain;
            _director.MenuMusicVolume = _menuMusicVolume;
            _director.WorldMusicVolume = _worldMusicVolume;
            _director.CityLifeVolume = _cityLifeVolume;
            _director.FarmVolume = _farmVolume;
            _director.MetalCityVolume = _metalCityVolume;
            _director.MetalShipVolume = _metalShipVolume;
        }

        private void ApplyShipAltitude()
        {
            if (_shipAltitude == null) return;
            _shipAltitude.VoiceVolume = _shipAltitudeVoiceVolume;
            _shipAltitude.SfxVolume = _shipAltitudeSfxVolume;
            _shipAltitude.GrindVolume = _shipAltitudeGrindVolume;
        }

        private void ApplyUi()
        {
            if (_ui == null) return;
            _ui.UiVolume = _uiVolume;
            _ui.HoverGain = _hoverGain;
            _ui.PressGain = _pressGain;
            _ui.ClickGain = _clickGain;
            _ui.OpenGain = _openGain;
            _ui.CloseGain = _closeGain;
            _ui.TabGain = _tabGain;
            _ui.SliderGain = _sliderGain;
            _ui.ToggleGain = _toggleGain;
            _ui.ErrorGain = _errorGain;
        }

        private static FootstepAudioController FindLocalFootsteps()
        {
            NetworkPlayer player = FindLocalPlayer();
            return player != null ? player.GetComponentInChildren<FootstepAudioController>() : null;
        }

        private static PlayerVocalAudio FindLocalPlayerAudio()
        {
            NetworkPlayer player = FindLocalPlayer();
            return player != null ? player.GetComponentInChildren<PlayerVocalAudio>() : null;
        }

        /// <summary>
        /// T-PERF42: локальный игрок из NetworkManager (O(1)) вместо
        /// FindObjectsByType&lt;NetworkPlayer&gt; (~10 мс на 150k объектов),
        /// который тюнер крутил каждые 0.5 с до первого спавна.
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

        private void ApplyPlayerAudio()
        {
            if (_playerAudio == null) return;
            _playerAudio.EffortVolume = _playerEffortVolume;
            _playerAudio.DamageVoiceVolume = _playerDamageVolume;
            _playerAudio.SfxVolume = _playerSfxVolume;
            _playerAudio.BreathVolume = _playerBreathVolume;
        }

        private void ApplyCraftingAudio()
        {
            if (_craftingAudio == null) return;
            _craftingAudio.OpenVolume = _craftingOpenVolume;
            _craftingAudio.LoopVolume = _craftingLoopVolume;
            _craftingAudio.DoneVolume = _craftingDoneVolume;
        }

        // T-SOUND17: статические множители станций — живые экземпляры подхватят
        // через свои реестры, будущие прочитают при старте петель.
        private void ApplyStations()
        {
            WindTurbineAudio.GlobalVolume = _stationWindVolume;
            VeilFactoryAudio.GlobalVolume = _stationVeilVolume;
            AirPurifierAudio.GlobalVolume = _stationAirVolume;
            WaterPurifierAudio.GlobalVolume = _stationWaterPurifierVolume;
            WaterStorageAudio.GlobalVolume = _stationWaterStorageVolume;
            SatelliteDishAudio.GlobalVolume = _stationSatelliteVolume;
            CommTowerAudio.GlobalVolume = _stationCommTowerVolume;
            DockCraneAudio.GlobalVolume = _stationDockCraneVolume;
            LifeSupportAudio.GlobalVolume = _stationLifeSupportVolume;
        }

        // T-VOX32b: живой множитель звуков шахты — следующий удар/обвал подхватит сразу.
        private void ApplyVoxelMine()
        {
            VoxelMineSfx.GlobalVolume = Mathf.Clamp(_voxelMineVolume, 0f, 2f);
        }

        private void OnGUI()
        {
            if (!_visible)
            {
                if (useGUILayout) useGUILayout = false;
                return;
            }

            EnsureStyles();
            _windowRect.height = Mathf.Min(720f, Mathf.Max(240f, Screen.height - 72f));
            _windowRect.x = Mathf.Clamp(_windowRect.x, 0f, Mathf.Max(0f, Screen.width - 120f));
            _windowRect.y = Mathf.Clamp(_windowRect.y, 0f, Mathf.Max(0f, Screen.height - 80f));
            _windowFunction ??= DrawWindow;
            _windowRect = GUI.Window(WindowId, _windowRect, _windowFunction, "AUDIO TUNER  ·  F11");
        }

        private void DrawWindow(int id)
        {
            using var drawScope = _drawMarker.Auto();
            _controlsChanged = false;
            GUILayout.BeginVertical();
            GUILayout.Label("Курсор свободен, WASD работают. Значения применяются сразу.", _hintStyle);
            DrawMeter();

            int height = Screen.height;
            if (_scrollLayout == null || _scrollLayoutScreenHeight != height)
            {
                _scrollLayoutScreenHeight = height;
                _scrollLayout = new[] { GUILayout.Height(Mathf.Clamp(height - 210f, 180f, 560f)) };
            }
            _scroll = GUILayout.BeginScrollView(_scroll, _scrollLayout);

            Section("МАСТЕР");
            _masterListener = Slider("Общая (AudioListener)", _masterListener, 0f, 1f);
            _mixMaster = Slider("Эмбиент (mix)", _mixMaster, 0f, 1.5f);
            bool mute = GUILayout.Toggle(_muteAmbience, " Mute эмбиента (A/B)");
            _controlsChanged |= mute != _muteAmbience;
            _muteAmbience = mute;

            Section("ВЕТЕР");
            _windBase = Slider("База", _windBase, 0f, 1.5f);
            _windGust = Slider("Порывы", _windGust, 0f, 1.5f);

            Section("МУЗЫКА");
            _menuMusicVolume = Slider("Меню", _menuMusicVolume, 0f, 1f);
            _worldMusicVolume = Slider("В игре (дальняя)", _worldMusicVolume, 0f, 1f);
            GUILayout.Label(_musicReadout, _hintStyle);

            Section("ГОРОД");
            _cityBed = Slider("Постель 2D", _cityBed, 0f, 1f);
            _cityLifeVolume = Slider("Быт домов ×", _cityLifeVolume, 0f, 2f);
            _farmVolume = Slider("Фермы ×", _farmVolume, 0f, 2f);
            _cityZoneLoop = Slider("Зоны: петли ×", _cityZoneLoop, 0f, 3f);
            _cityZoneOneShot = Slider("Зоны: разговоры ×", _cityZoneOneShot, 0f, 3f);
            _crowdVolume = Slider("Реплики NPC ×", _crowdVolume, 0f, 3f);
            GUILayout.Label(_cityReadout, _hintStyle);
            // T-SOUND17: станции из пула Prefabs/Stations.
            _stationWindVolume = Slider("Станции: мельницы ×", _stationWindVolume, 0f, 2f);
            _stationVeilVolume = Slider("Станции: заводы VEIL ×", _stationVeilVolume, 0f, 2f);
            _stationAirVolume = Slider("Станции: воздухоочистители ×", _stationAirVolume, 0f, 2f);
            _stationWaterPurifierVolume = Slider("Станции: водоочистители ×", _stationWaterPurifierVolume, 0f, 2f);
            _stationWaterStorageVolume = Slider("Станции: водонакопители ×", _stationWaterStorageVolume, 0f, 2f);
            _stationSatelliteVolume = Slider("Станции: тарелка спутника ×", _stationSatelliteVolume, 0f, 2f);
            _stationCommTowerVolume = Slider("Станции: башни связи ×", _stationCommTowerVolume, 0f, 2f);
            _stationDockCraneVolume = Slider("Станции: доковые краны ×", _stationDockCraneVolume, 0f, 2f);
            _stationLifeSupportVolume = Slider("Станции: жизнеобеспечение ×", _stationLifeSupportVolume, 0f, 2f);
            GUILayout.Label(_stationReadout, _hintStyle);

            Section("ПОРТ");
            _portBed = Slider("Постель 2D", _portBed, 0f, 1f);
            _portZoneLoop = Slider("Зона + гул станции ×", _portZoneLoop, 0f, 3f);
            _chimeVolume = Slider("Гонг", _chimeVolume, 0f, 1f);
            _dispatcherVolume = Slider("Диспетчер", _dispatcherVolume, 0f, 1f);
            _clankGain = Slider("Металл падов/парома ×", _clankGain, 0f, 2f);
            _screechGain = Slider("Скрежет платформ ×", _screechGain, 0f, 2f);

            Section("КОРАБЛИ");
            _engineGain = Slider("Двигатель пролёта ×", _engineGain, 0f, 3f);
            _humGain = Slider("Антигравий: гул ×", _humGain, 0f, 3f);
            _thrusterGain = Slider("Антигравий: Q/E ×", _thrusterGain, 0f, 3f);

            Section("КОРАБЛЬ: ВЫСОТА");
            _shipAltitudeVoiceVolume = Slider("Голос (предупреждения)", _shipAltitudeVoiceVolume, 0f, 1f);
            _shipAltitudeSfxVolume = Slider("Тревога/перегрузка", _shipAltitudeSfxVolume, 0f, 1f);
            _shipAltitudeGrindVolume = Slider("Скрежет металла", _shipAltitudeGrindVolume, 0f, 1f);
            GUILayout.Label(_shipAltitudeReadout, _hintStyle);

            Section("ДАЛЬНИЙ МЕТАЛЛ");
            _metalCityVolume = Slider("Город/фермы ×", _metalCityVolume, 0f, 2f);
            _metalShipVolume = Slider("Корабли ×", _metalShipVolume, 0f, 2f);
            GUILayout.Label(_metalReadout, _hintStyle);

            Section("ШАГИ ИГРОКА");
            float steps = Slider("Громкость шагов", _stepsVolume, 0f, 1f);
            if (steps != _stepsVolume) _stepsCaptured = true;
            _stepsVolume = steps;
            GUILayout.Label(_steps != null ? "FootstepAudioController: найден" : "FootstepAudioController: ждём игрока", _hintStyle);

            Section("ПЕРСОНАЖ");
            _playerEffortVolume = Slider("Усилие (прыжок/приземление/удар)", _playerEffortVolume, 0f, 1f);
            _playerDamageVolume = Slider("Урон/смерть", _playerDamageVolume, 0f, 1f);
            _playerBreathVolume = Slider("Дыхание (бег/покой)", _playerBreathVolume, 0f, 1f);
            _playerSfxVolume = Slider("Физика (свист/тело/замах)", _playerSfxVolume, 0f, 1f);
            GUILayout.Label(_playerAudio != null
                ? "PlayerVocalAudio: " + _playerAudio.ActiveBodyType +
                  ", голос " + _playerAudio.VoiceClipCount +
                  ", физика " + _playerAudio.SfxClipCount +
                  ", дыхание " + _playerAudio.BreathClipCount
                : "PlayerVocalAudio: ждём игрока", _hintStyle);

            GUILayout.Label("Прослушать: голос и дыхание текущего тела", _hintStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Прыжок")) _playerAudio?.Preview(PlayerVocalAudio.PreviewKind.Jump);
            if (GUILayout.Button("Приземление")) _playerAudio?.Preview(PlayerVocalAudio.PreviewKind.Land);
            if (GUILayout.Button("Вдох")) _playerAudio?.Preview(PlayerVocalAudio.PreviewKind.BreathIn);
            if (GUILayout.Button("Выдох")) _playerAudio?.Preview(PlayerVocalAudio.PreviewKind.BreathOut);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Удар")) _playerAudio?.Preview(PlayerVocalAudio.PreviewKind.Attack);
            if (GUILayout.Button("Урон")) _playerAudio?.Preview(PlayerVocalAudio.PreviewKind.Hurt);
            if (GUILayout.Button("Смерть")) _playerAudio?.Preview(PlayerVocalAudio.PreviewKind.Death);
            if (GUILayout.Button("Респавн")) _playerAudio?.Preview(PlayerVocalAudio.PreviewKind.Respawn);
            GUILayout.EndHorizontal();

            Section("КРАФТ-СТОЛЫ");
            _craftingOpenVolume = Slider("Открытие стола", _craftingOpenVolume, 0f, 1f);
            _craftingLoopVolume = Slider("Рабочий цикл (петля)", _craftingLoopVolume, 0f, 1f);
            _craftingDoneVolume = Slider("Завершение / отказ", _craftingDoneVolume, 0f, 1f);
            GUILayout.Label(_craftingAudio != null
                ? "CraftingStationAudio: готов, клипы по типу стола"
                : "CraftingStationAudio: ждём инициализации", _hintStyle);
            GUILayout.Label("Прослушать: открытие/цикл выбранного типа стола", _hintStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Верстак")) _craftingAudio?.PreviewOpen(StationType.CraftingTable);
            if (GUILayout.Button("Кузня")) _craftingAudio?.PreviewOpen(StationType.Forge);
            if (GUILayout.Button("Портной")) _craftingAudio?.PreviewOpen(StationType.Loom);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Тех-лаб")) _craftingAudio?.PreviewOpen(StationType.Alchemy);
            if (GUILayout.Button("Верфь")) _craftingAudio?.PreviewOpen(StationType.Shipyard);
            if (GUILayout.Button("Готово")) _craftingAudio?.PreviewComplete();
            if (GUILayout.Button("Отказ")) _craftingAudio?.PreviewDenied();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Цикл: верстак")) _craftingAudio?.PreviewWork(StationType.CraftingTable);
            if (GUILayout.Button("Цикл: кузня")) _craftingAudio?.PreviewWork(StationType.Forge);
            if (GUILayout.Button("Цикл: тех-лаб")) _craftingAudio?.PreviewWork(StationType.Alchemy);
            GUILayout.EndHorizontal();

            Section("ВОКСЕЛЬНАЯ ШАХТА");
            _voxelMineVolume = Slider("Шахта: общая громкость ×", _voxelMineVolume, 0f, 2f);
            GUILayout.Label(GatherSfxController.Instance != null
                ? "GatherSfxController: пул готов (SFX-миксер, 3D 4..60 м)"
                : "GatherSfxController: ждём NetworkManager", _hintStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Удар (камень)")) PreviewVoxelMine(0);
            if (GUILayout.Button("Разрушение")) PreviewVoxelMine(1);
            if (GUILayout.Button("Обвал")) PreviewVoxelMine(2);
            if (GUILayout.Button("Отказ")) PreviewVoxelMine(3);
            GUILayout.EndHorizontal();

            Section("ИНТЕРФЕЙС");
            _uiVolume = Slider("Общая UI", _uiVolume, 0f, 1f);
            _hoverGain = Slider("Hover ×", _hoverGain, 0f, 2f);
            _pressGain = Slider("Press ×", _pressGain, 0f, 2f);
            _clickGain = Slider("Click ×", _clickGain, 0f, 2f);
            _openGain = Slider("Open ×", _openGain, 0f, 2f);
            _closeGain = Slider("Close ×", _closeGain, 0f, 2f);
            _tabGain = Slider("Tab ×", _tabGain, 0f, 2f);
            _sliderGain = Slider("Slider tick ×", _sliderGain, 0f, 2f);
            _toggleGain = Slider("Toggle ×", _toggleGain, 0f, 2f);
            _errorGain = Slider("Error ×", _errorGain, 0f, 2f);

            Section("ТЕСТ ЗВУКОВ");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Hover")) PlayUiSound(_ui != null ? _ui.HoverSound : null);
            if (GUILayout.Button("Press")) PlayUiSound(_ui != null ? _ui.PressSound : null);
            if (GUILayout.Button("Click")) PlayUiSound(_ui != null ? _ui.ClickSound : null);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Open")) PlayUiSound(_ui != null ? _ui.OpenSound : null);
            if (GUILayout.Button("Close")) PlayUiSound(_ui != null ? _ui.CloseSound : null);
            if (GUILayout.Button("Error")) PlayUiSound(_ui != null ? _ui.ErrorSound : null);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Tab")) PlayUiSound(_ui != null ? _ui.TabSound : null);
            if (GUILayout.Button("Slider")) PlayUiSound(_ui != null ? _ui.SliderSound : null);
            if (GUILayout.Button("Toggle")) PlayUiSound(_ui != null ? _ui.ToggleSound : null);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Объявление в порту") && _director != null) _director.AnnounceNow();
            GUILayout.EndHorizontal();

            Section("ДИАГНОСТИКА");
            GUILayout.Label(_directorReadout, _hintStyle);
            GUILayout.Label(_ui != null ? "UIManager: есть" : "UIManager: <нет>", _hintStyle);

            GUILayout.Space(8f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Сохранить пресет")) SavePreset();
            if (GUILayout.Button("Загрузить")) LoadPreset(true);
            if (GUILayout.Button("Сброс")) ResetDefaults();
            GUILayout.EndHorizontal();
            GUILayout.Label(_hasPreset ? "Пресет: сохранён в PlayerPrefs" : "Пресет: используется текущий", _hintStyle);
            GUILayout.Label("Закрытие F11 автосохраняет пресет игрока. В билд значения пишет только «Сохранить пресет» (редактор → билд-профиль).", _hintStyle);
            GUILayout.Label(_profileReadout, _hintStyle);

            if (!string.IsNullOrEmpty(_toast) && Time.unscaledTime < _toastUntil)
                GUILayout.Label(_toast, _hintStyle);

            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 22f));

            if (_controlsChanged)
            {
                _presetDirty = true;
                ApplyDirector();
                ApplyUi();
                ApplyPlayerAudio();
                ApplyShipAltitude();
                ApplyCraftingAudio();
                ApplyStations();
                ApplyVoxelMine();
                AudioListener.volume = Mathf.Clamp01(_masterListener);
                if (_steps != null) _steps.MasterVolume = _stepsVolume;
            }
        }

        private static void PreviewVoxelMine(int kind)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 pos = cam.transform.position;
            switch (kind)
            {
                case 0: VoxelMineSfx.PlayHit(pos, VoxelBlockId.Stone); break;
                case 1: VoxelMineSfx.PlayBreak(pos, VoxelBlockId.Stone); break;
                case 2: VoxelMineSfx.PlayCollapse(pos); break;
                default: VoxelMineSfx.PlayDenied(pos); break;
            }
        }

        private void PlayUiSound(AudioClip clip)
        {
            if (_ui == null || clip == null) return;
            _ui.PlaySound(clip, _ui.UiVolume);
        }

        private void DrawMeter()
        {
            Rect bar = GUILayoutUtility.GetRect(10f, 14f, _meterLayout);
            GUI.Box(bar, GUIContent.none);
            float norm = Mathf.InverseLerp(-60f, 0f, _meterDb);
            var fill = new Rect(bar.x + 1f, bar.y + 1f, Mathf.Max(0f, (bar.width - 2f) * norm), bar.height - 2f);
            Color previous = GUI.color;
            GUI.color = norm > 0.9f ? new Color(1f, 0.35f, 0.3f)
                : norm > 0.7f ? new Color(1f, 0.85f, 0.3f)
                : new Color(0.4f, 0.9f, 0.5f);
            GUI.DrawTexture(fill, Texture2D.whiteTexture);
            GUI.color = previous;
            GUILayout.Label(_meterReadout, _hintStyle);
        }

        private float Slider(string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _sliderLabelLayout);
            float result = GUILayout.HorizontalSlider(value, min, max, _sliderLayout);
            _controlsChanged |= result != value;
            _sliderReadouts ??= new string[SliderReadoutSteps + 1];
            int readoutIndex = Mathf.Clamp(Mathf.RoundToInt(result * 100f), 0, SliderReadoutSteps);
            string readout = _sliderReadouts[readoutIndex] ??= (readoutIndex / 100f).ToString("0.00");
            GUILayout.Label(readout, _sliderReadoutLayout);
            GUILayout.EndHorizontal();
            return result;
        }

        private void Section(string title)
        {
            GUILayout.Space(8f);
            GUILayout.Label(title, _sectionStyle);
        }

        private void EnsureStyles()
        {
            if (_sectionStyle != null) return;
            _sectionStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 12,
                normal = { textColor = new Color(0.55f, 0.85f, 1f) }
            };
            _hintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                wordWrap = true,
                normal = { textColor = new Color(0.75f, 0.78f, 0.82f) }
            };
        }

        // T-SOUND18: запись пресета игрока (PlayerPrefs). Билд-профиль пишет только SavePreset.
        private void WritePlayerPreset(bool includeSettingsMaster = true)
        {
            PlayerPrefs.SetInt(Prefix + "exists", 1);
            Set("masterListener", _masterListener);
            Set("mixMaster", _mixMaster);
            Set("windBase", _windBase);
            Set("windGust", _windGust);
            Set("cityBed", _cityBed);
            Set("portBed", _portBed);
            Set("cityZoneLoop", _cityZoneLoop);
            Set("cityZoneOneShot", _cityZoneOneShot);
            Set("portZoneLoop", _portZoneLoop);
            Set("crowdVolume", _crowdVolume);
            Set("chimeVolume", _chimeVolume);
            Set("dispatcherVolume", _dispatcherVolume);
            Set("clankGain", _clankGain);
            Set("screechGain", _screechGain);
            Set("engineGain", _engineGain);
            Set("humGain", _humGain);
            Set("thrusterGain", _thrusterGain);
            Set("shipAltitudeVoiceVolume", _shipAltitudeVoiceVolume);
            Set("shipAltitudeSfxVolume", _shipAltitudeSfxVolume);
            Set("shipAltitudeGrindVolume", _shipAltitudeGrindVolume);
            Set("menuMusicVolume", _menuMusicVolume);
            Set("worldMusicVolume", _worldMusicVolume);
            Set("cityLifeVolume", _cityLifeVolume);
            Set("farmVolume", _farmVolume);
            Set("metalCityVolume", _metalCityVolume);
            Set("metalShipVolume", _metalShipVolume);
            Set("stationWindVolume", _stationWindVolume);
            Set("stationVeilVolume", _stationVeilVolume);
            Set("stationAirVolume", _stationAirVolume);
            Set("stationWaterPurifierVolume", _stationWaterPurifierVolume);
            Set("stationWaterStorageVolume", _stationWaterStorageVolume);
            Set("stationSatelliteVolume", _stationSatelliteVolume);
            Set("stationCommTowerVolume", _stationCommTowerVolume);
            Set("stationDockCraneVolume", _stationDockCraneVolume);
            Set("stationLifeSupportVolume", _stationLifeSupportVolume);
            Set("voxelMineVolume", _voxelMineVolume);
            Set("stepsVolume", _stepsVolume);
            Set("playerEffortVolume", _playerEffortVolume);
            Set("playerDamageVolume", _playerDamageVolume);
            Set("playerSfxVolume", _playerSfxVolume);
            Set("playerBreathVolume", _playerBreathVolume);
            Set("craftingOpenVolume", _craftingOpenVolume);
            Set("craftingLoopVolume", _craftingLoopVolume);
            Set("craftingDoneVolume", _craftingDoneVolume);
            Set("uiVolume", _uiVolume);
            Set("hoverGain", _hoverGain);
            Set("pressGain", _pressGain);
            Set("clickGain", _clickGain);
            Set("openGain", _openGain);
            Set("closeGain", _closeGain);
            Set("tabGain", _tabGain);
            Set("sliderGain", _sliderGain);
            Set("toggleGain", _toggleGain);
            Set("errorGain", _errorGain);
            PlayerPrefs.Save();
            if (includeSettingsMaster) SettingsManager.SetMasterVolume(_masterListener);
            _hasPreset = true;
            _presetDirty = false;
        }

        private void SavePreset()
        {
            WritePlayerPreset();
            bool baked = BakeBuildProfile();
            Toast(baked ? "Сохранено: пресет игрока + билд-профиль" : "Пресет сохранён (только игрок)");
        }

        private void LoadPreset(bool apply)
        {
            if (PlayerPrefs.GetInt(Prefix + "exists", 0) == 0)
            {
                _hasPreset = false;
                return;
            }

            _masterListener = Get("masterListener", _masterListener);
            _mixMaster = Get("mixMaster", _mixMaster);
            _windBase = Get("windBase", _windBase);
            _windGust = Get("windGust", _windGust);
            _cityBed = Get("cityBed", _cityBed);
            _portBed = Get("portBed", _portBed);
            _cityZoneLoop = Get("cityZoneLoop", _cityZoneLoop);
            _cityZoneOneShot = Get("cityZoneOneShot", _cityZoneOneShot);
            _portZoneLoop = Get("portZoneLoop", _portZoneLoop);
            _crowdVolume = Get("crowdVolume", _crowdVolume);
            _chimeVolume = Get("chimeVolume", _chimeVolume);
            _dispatcherVolume = Get("dispatcherVolume", _dispatcherVolume);
            _clankGain = Get("clankGain", _clankGain);
            _screechGain = Get("screechGain", _screechGain);
            _engineGain = Get("engineGain", _engineGain);
            _humGain = Get("humGain", _humGain);
            _thrusterGain = Get("thrusterGain", _thrusterGain);
            _shipAltitudeVoiceVolume = Get("shipAltitudeVoiceVolume", _shipAltitudeVoiceVolume);
            _shipAltitudeSfxVolume = Get("shipAltitudeSfxVolume", _shipAltitudeSfxVolume);
            _shipAltitudeGrindVolume = Get("shipAltitudeGrindVolume", _shipAltitudeGrindVolume);
            _menuMusicVolume = Get("menuMusicVolume", _menuMusicVolume);
            _worldMusicVolume = Get("worldMusicVolume", _worldMusicVolume);
            _cityLifeVolume = Get("cityLifeVolume", _cityLifeVolume);
            _farmVolume = Get("farmVolume", _farmVolume);
            _metalCityVolume = Get("metalCityVolume", _metalCityVolume);
            _metalShipVolume = Get("metalShipVolume", _metalShipVolume);
            _stationWindVolume = Get("stationWindVolume", _stationWindVolume);
            _stationVeilVolume = Get("stationVeilVolume", _stationVeilVolume);
            _stationAirVolume = Get("stationAirVolume", _stationAirVolume);
            _stationWaterPurifierVolume = Get("stationWaterPurifierVolume", _stationWaterPurifierVolume);
            _stationWaterStorageVolume = Get("stationWaterStorageVolume", _stationWaterStorageVolume);
            _stationSatelliteVolume = Get("stationSatelliteVolume", _stationSatelliteVolume);
            _stationCommTowerVolume = Get("stationCommTowerVolume", _stationCommTowerVolume);
            _stationDockCraneVolume = Get("stationDockCraneVolume", _stationDockCraneVolume);
            _stationLifeSupportVolume = Get("stationLifeSupportVolume", _stationLifeSupportVolume);
            _voxelMineVolume = Get("voxelMineVolume", _voxelMineVolume);
            _stepsVolume = Get("stepsVolume", _stepsVolume);
            _playerEffortVolume = Get("playerEffortVolume", Get("playerVoiceVolume", _playerEffortVolume));
            _playerDamageVolume = Get("playerDamageVolume", Get("playerVoiceVolume", _playerDamageVolume));
            _playerSfxVolume = Get("playerSfxVolume", _playerSfxVolume);
            _playerBreathVolume = Get("playerBreathVolume", _playerBreathVolume);
            _craftingOpenVolume = Get("craftingOpenVolume", _craftingOpenVolume);
            _craftingLoopVolume = Get("craftingLoopVolume", _craftingLoopVolume);
            _craftingDoneVolume = Get("craftingDoneVolume", _craftingDoneVolume);
            _uiVolume = Get("uiVolume", _uiVolume);
            _hoverGain = Get("hoverGain", _hoverGain);
            _pressGain = Get("pressGain", _pressGain);
            _clickGain = Get("clickGain", _clickGain);
            _openGain = Get("openGain", _openGain);
            _closeGain = Get("closeGain", _closeGain);
            _tabGain = Get("tabGain", _tabGain);
            _sliderGain = Get("sliderGain", _sliderGain);
            _toggleGain = Get("toggleGain", _toggleGain);
            _errorGain = Get("errorGain", _errorGain);
            _hasPreset = true;
            _craftingCaptured = true;

            if (apply)
            {
                _stepsCaptured = true;
                if (_steps != null) _steps.MasterVolume = _stepsVolume;
                _playerAudioCaptured = true;
                ApplyPlayerAudio();
                _shipAltitudeCaptured = true;
                ApplyShipAltitude();
                _craftingCaptured = true;
                ApplyCraftingAudio();
                ApplyStations();
                ApplyVoxelMine();
                ApplyDirector();
                ApplyUi();
                AudioListener.volume = Mathf.Clamp01(_masterListener);
                _presetDirty = false;
                Toast("Пресет загружен");
            }
        }

        private void ResetDefaults()
        {
            _masterListener = SettingsManager.MasterVolume;
            if (_profile != null)
            {
                LoadFromProfile(_profile);
            }
            else
            {
                _mixMaster = 0.8f;
                _windBase = 0.33f;
                _windGust = 0.43f;
                _cityBed = 0.07f;
                _portBed = 0.18f;
                _cityZoneLoop = 1f;
                _cityZoneOneShot = 1f;
                _portZoneLoop = 1f;
                _crowdVolume = 1f;
                _chimeVolume = 0.4f;
                _dispatcherVolume = 0.5f;
                _clankGain = 1f;
                _screechGain = 1f;
                _engineGain = 0.77f;
                _humGain = 0.17f;
                _thrusterGain = 0.16f;
                _shipAltitudeVoiceVolume = 0.9f;
                _shipAltitudeSfxVolume = 0.9f;
                _shipAltitudeGrindVolume = 0.6f;
                _menuMusicVolume = 0.30f;
                _worldMusicVolume = 0.35f;
                _cityLifeVolume = 1f;
                _farmVolume = 1f;
                _metalCityVolume = 1f;
                _metalShipVolume = 1f;
                _stationWindVolume = 1f;
                _stationVeilVolume = 1f;
                _stationAirVolume = 1f;
                _stationWaterPurifierVolume = 1f;
                _stationWaterStorageVolume = 1f;
                _stationSatelliteVolume = 1f;
                _stationCommTowerVolume = 1f;
                _stationDockCraneVolume = 1f;
                _stationLifeSupportVolume = 1f;
                _voxelMineVolume = 1f;
                _stepsVolume = 0.2544f;
                _playerEffortVolume = 0.42f;
                _playerDamageVolume = 0.5f;
                _playerSfxVolume = 0.45f;
                _playerBreathVolume = 0.18f;
                _craftingOpenVolume = 0.65f;
                _craftingLoopVolume = 0.45f;
                _craftingDoneVolume = 0.7f;
                _uiVolume = 0.5f;
                _hoverGain = 0.5f;
                _pressGain = 0.7f;
                _clickGain = 1f;
                _openGain = 0.8f;
                _closeGain = 0.7f;
                _tabGain = 0.9f;
                _sliderGain = 0.5f;
                _toggleGain = 0.9f;
                _errorGain = 1.2f;
            }
            _stepsCaptured = true;
            if (_steps != null) _steps.MasterVolume = _stepsVolume;
            _playerAudioCaptured = true;
            ApplyPlayerAudio();
            _shipAltitudeCaptured = true;
            ApplyShipAltitude();
            _craftingCaptured = true;
            ApplyCraftingAudio();
            ApplyStations();
            ApplyVoxelMine();
            ApplyDirector();
            ApplyUi();
            AudioListener.volume = Mathf.Clamp01(_masterListener);
            // T-SOUND18: иначе следующий запуск снова поднимет старый PlayerPrefs-пресет поверх сброса.
            _presetDirty = true;
            Toast(_profile != null ? "Сброшено к билд-профилю" : "Сброшено к значениям проекта");
        }

        private void LoadFromProfile(AudioMixProfile profile)
        {
            if (profile == null) return;
            if (profile.masterListenerVolume >= 0f) _masterListener = Mathf.Clamp01(profile.masterListenerVolume);
            _mixMaster = profile.mixMaster;
            _windBase = profile.windBase;
            _windGust = profile.windGust;
            _cityBed = profile.cityBed;
            _portBed = profile.portBed;
            _cityZoneLoop = profile.cityZoneLoop;
            _cityZoneOneShot = profile.cityZoneOneShot;
            _portZoneLoop = profile.portZoneLoop;
            _crowdVolume = profile.crowdVolume;
            _chimeVolume = profile.chimeVolume;
            _dispatcherVolume = profile.dispatcherVolume;
            _clankGain = profile.clankGain;
            _screechGain = profile.screechGain;
            _engineGain = profile.engineGain;
            _humGain = profile.humGain;
            _thrusterGain = profile.thrusterGain;
            _shipAltitudeVoiceVolume = profile.shipAltitudeVoiceVolume;
            _shipAltitudeSfxVolume = profile.shipAltitudeSfxVolume;
            _shipAltitudeGrindVolume = profile.shipAltitudeGrindVolume;
            _menuMusicVolume = profile.menuMusicVolume;
            _worldMusicVolume = profile.worldMusicVolume;
            _cityLifeVolume = profile.cityLifeVolume;
            _farmVolume = profile.farmVolume;
            _metalCityVolume = profile.metalCityVolume;
            _metalShipVolume = profile.metalShipVolume;
            _stationWindVolume = profile.stationWindVolume;
            _stationVeilVolume = profile.stationVeilVolume;
            _stationAirVolume = profile.stationAirVolume;
            _stationWaterPurifierVolume = profile.stationWaterPurifierVolume;
            _stationWaterStorageVolume = profile.stationWaterStorageVolume;
            _stationSatelliteVolume = profile.stationSatelliteVolume;
            _stationCommTowerVolume = profile.stationCommTowerVolume;
            _stationDockCraneVolume = profile.stationDockCraneVolume;
            _stationLifeSupportVolume = profile.stationLifeSupportVolume;
            _voxelMineVolume = profile.voxelMineVolume;
            _stepsVolume = profile.stepsVolume;
            _playerEffortVolume = profile.playerEffortVolume;
            _playerDamageVolume = profile.playerDamageVolume;
            _playerSfxVolume = profile.playerSfxVolume;
            _playerBreathVolume = profile.playerBreathVolume;
            _craftingOpenVolume = profile.craftingOpenVolume;
            _craftingLoopVolume = profile.craftingLoopVolume;
            _craftingDoneVolume = profile.craftingDoneVolume;
            _uiVolume = profile.uiVolume;
            _hoverGain = profile.hoverGain;
            _pressGain = profile.pressGain;
            _clickGain = profile.clickGain;
            _openGain = profile.openGain;
            _closeGain = profile.closeGain;
            _tabGain = profile.tabGain;
            _sliderGain = profile.sliderGain;
            _toggleGain = profile.toggleGain;
            _errorGain = profile.errorGain;
        }

        private void StoreToProfile(AudioMixProfile profile)
        {
            if (profile == null) return;
            profile.masterListenerVolume = _masterListener;
            profile.mixMaster = _mixMaster;
            profile.windBase = _windBase;
            profile.windGust = _windGust;
            profile.cityBed = _cityBed;
            profile.portBed = _portBed;
            profile.cityZoneLoop = _cityZoneLoop;
            profile.cityZoneOneShot = _cityZoneOneShot;
            profile.portZoneLoop = _portZoneLoop;
            profile.crowdVolume = _crowdVolume;
            profile.chimeVolume = _chimeVolume;
            profile.dispatcherVolume = _dispatcherVolume;
            profile.clankGain = _clankGain;
            profile.screechGain = _screechGain;
            profile.engineGain = _engineGain;
            profile.humGain = _humGain;
            profile.thrusterGain = _thrusterGain;
            profile.shipAltitudeVoiceVolume = _shipAltitudeVoiceVolume;
            profile.shipAltitudeSfxVolume = _shipAltitudeSfxVolume;
            profile.shipAltitudeGrindVolume = _shipAltitudeGrindVolume;
            profile.menuMusicVolume = _menuMusicVolume;
            profile.worldMusicVolume = _worldMusicVolume;
            profile.cityLifeVolume = _cityLifeVolume;
            profile.farmVolume = _farmVolume;
            profile.metalCityVolume = _metalCityVolume;
            profile.metalShipVolume = _metalShipVolume;
            profile.stationWindVolume = _stationWindVolume;
            profile.stationVeilVolume = _stationVeilVolume;
            profile.stationAirVolume = _stationAirVolume;
            profile.stationWaterPurifierVolume = _stationWaterPurifierVolume;
            profile.stationWaterStorageVolume = _stationWaterStorageVolume;
            profile.stationSatelliteVolume = _stationSatelliteVolume;
            profile.stationCommTowerVolume = _stationCommTowerVolume;
            profile.stationDockCraneVolume = _stationDockCraneVolume;
            profile.stationLifeSupportVolume = _stationLifeSupportVolume;
            profile.voxelMineVolume = _voxelMineVolume;
            profile.stepsVolume = _stepsVolume;
            profile.playerEffortVolume = _playerEffortVolume;
            profile.playerDamageVolume = _playerDamageVolume;
            profile.playerSfxVolume = _playerSfxVolume;
            profile.playerBreathVolume = _playerBreathVolume;
            profile.craftingOpenVolume = _craftingOpenVolume;
            profile.craftingLoopVolume = _craftingLoopVolume;
            profile.craftingDoneVolume = _craftingDoneVolume;
            profile.uiVolume = _uiVolume;
            profile.hoverGain = _hoverGain;
            profile.pressGain = _pressGain;
            profile.clickGain = _clickGain;
            profile.openGain = _openGain;
            profile.closeGain = _closeGain;
            profile.tabGain = _tabGain;
            profile.sliderGain = _sliderGain;
            profile.toggleGain = _toggleGain;
            profile.errorGain = _errorGain;
        }

        /// <summary>T-SOUND06: «Сохранить пресет» пишет и в билд-профиль проекта (только в редакторе).</summary>
        private bool BakeBuildProfile()
        {
#if UNITY_EDITOR
            AudioMixProfile profile = AudioMixProfile.LoadOrCreateAsset();
            if (profile == null) return false;
            StoreToProfile(profile);
            UnityEditor.EditorUtility.SetDirty(profile);
            UnityEditor.AssetDatabase.SaveAssets();
            _profile = profile;
            RefreshProfileReadout();
            return true;
#else
            return false;
#endif
        }

        private void RefreshProfileReadout()
        {
            _profileReadout = _profile != null
                ? "Билд-профиль: " + AudioMixProfile.AssetPath
                : "Билд-профиль: <нет, сохранение попадёт только в пресет игрока>";
        }

        private void Toast(string message)
        {
            _toast = message;
            _toastUntil = Time.unscaledTime + 2f;
        }

        private static void Set(string key, float value) => PlayerPrefs.SetFloat(Prefix + key, value);
        private static float Get(string key, float fallback) => PlayerPrefs.GetFloat(Prefix + key, fallback);
    }
}
