using System.Collections;
using System.Collections.Generic;
using ProjectC.Core;
using ProjectC.Player;
using ProjectC.Ship;
using ProjectC.World.NpcPrimum;
using ProjectC.World.Steamworks;
using Unity.Netcode;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace ProjectC.Audio
{
    /// <summary>
    /// Эмбиент мира PRIMUM (T-SOUND02): ветер, гул города, зоны рынков и порта,
    /// объявления диспетчера, металл падов и двигатели пролетающих кораблей.
    ///
    /// Живёт на объекте WorldAmbience в BootstrapScene. После загрузки WorldScene_0_0
    /// строит контейнер [WorldAmbience] под WorldRoot_0_0, поэтому позиционные источники
    /// едут вместе с Floating Origin. Постели (ветер, город, порт) — 2D и координат не хранят.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WorldAmbienceDirector : MonoBehaviour
    {
        private const string WorldSceneName = "WorldScene_0_0";
        private const string WorldRootName = "WorldRoot_0_0";

        private static readonly Vector3 CityCenterLocal = new Vector3(40000f, 2500f, 40000f);
        private static readonly Vector3 DockStationLocal = new Vector3(40222f, 2477f, 39859f);
        private static readonly Vector3 FerryStationLocal = new Vector3(40246f, 2479f, 40007f);

        private static readonly ProfilerMarker _buildAnchorsMarker = new("ProjectC.Startup.Audio.AnchorsAndPool");
        private static readonly ProfilerMarker _buildBedsMarker = new("ProjectC.Startup.Audio.Beds");
        private static readonly ProfilerMarker _buildCityZonesMarker = new("ProjectC.Startup.Audio.CityZones");
        private static readonly ProfilerMarker _buildCityLifeMarker = new("ProjectC.Startup.Audio.CityLife");
        private static readonly ProfilerMarker _buildPortMarker = new("ProjectC.Startup.Audio.PortZones");
        private static readonly ProfilerMarker _buildAnnouncementsMarker = new("ProjectC.Startup.Audio.Announcements");
        private static readonly ProfilerMarker _requestAnnouncementMarker = new("Audio.Announcements.RequestClip");
        private static readonly ProfilerMarker _buildShipMarker = new("ProjectC.Startup.Audio.ShipLoops");
        private static readonly ProfilerMarker _buildCrowdDayMarker = new("ProjectC.Startup.Audio.CrowdDay");
        private static readonly ProfilerMarker _scanFarmBuildingsMarker = new("ProjectC.Startup.Audio.FarmScan");
        private static readonly ProfilerMarker _buildFarmMarker = new("ProjectC.Startup.Audio.FarmSite");
        private static readonly ProfilerMarker _buildMetalMarker = new("ProjectC.Startup.Audio.DistantMetal");
        private static readonly ProfilerMarker _requestWorldClipMarker = new("Audio.World.RequestClip");

        private const int FarmScanOperationsPerFrame = 1536;
        private static readonly long _farmScanBudgetTicks = Stopwatch.Frequency * 3 / 2000;
        private static readonly string[] _farmBuildingNames =
        {
            "warehouse", "container", "cabinet", "primumfarm", "barn", "shed", "storage", "house",
        };
        private static readonly (string ZoneName, string BankPrefix, float Radius, (string Bank, float Weight)[] Banks)[] _farmSites =
        {
            ("Market_zone_farm_0_0", "Farm00", 95f, new[]
            {
                ("Farm00_Ru", 0.28f), ("Farm00_En", 0.20f), ("Farm00_Zh", 0.16f),
                ("Common_Ru", 0.14f), ("Common_En", 0.12f), ("Common_Zh", 0.10f),
            }),
            ("Market_zone_Primium_farm_0_1", "Farm01", 85f, new[]
            {
                ("Farm01_Ru", 0.38f), ("Farm01_En", 0.27f),
                ("Common_Ru", 0.20f), ("Common_En", 0.15f),
            }),
            ("Market_zone_Primium_farm_0_2", "Farm02", 85f, new[]
            {
                ("Farm02_Ko", 0.70f), ("Common_Ko", 0.30f),
            }),
            ("Market_zone_Primium_farm_0_3", "Farm03", 85f, new[]
            {
                ("Farm03_Zh", 0.72f), ("Common_Zh", 0.28f),
            }),
            ("Market_zone_Primium_farm_0_4", "Farm04", 85f, new[]
            {
                ("Farm04_Zh", 0.30f), ("Farm04_Ko", 0.24f), ("Farm04_En", 0.16f),
                ("Common_Zh", 0.12f), ("Common_Ko", 0.10f), ("Common_En", 0.08f),
            }),
        };

        public static WorldAmbienceDirector Instance { get; private set; }

        [Header("Включение слоёв")]
        [SerializeField] private bool _enableCity = true;
        [SerializeField] private bool _enablePort = true;
        [SerializeField] private bool _enableShips = true;
        [SerializeField] private bool _enableWind = true;

        [Header("Музыка (меню + дальний мир)")]
        [SerializeField] private bool _enableMusic = true;
        [SerializeField, Range(0f, 1f)] private float _menuMusicVolume = 0.30f;
        [SerializeField, Range(0f, 1f)] private float _worldMusicVolume = 0.35f;

        [Header("Быт города")]
        [SerializeField, Range(0f, 2f)] private float _cityLifeVolume = 1f;
        [SerializeField, Range(0f, 2f)] private float _farmVolume = 1f;

        [Header("Дальний металл")]
        [SerializeField, Range(0f, 2f)] private float _metalCityVolume = 1f;
        [SerializeField, Range(0f, 2f)] private float _metalShipVolume = 1f;

        [Header("Громкость")]
        [Tooltip("Локальный мастер эмбиента. Общая громкость игры идёт отдельно через AudioListener.volume.")]
        [SerializeField, Range(0f, 1.5f)] private float _masterVolume = 0.8f;

        [Header("Дистанции слышимости")]
        [SerializeField] private float _cityInnerRadius = 250f;
        [SerializeField] private float _cityOuterRadius = 650f;
        [SerializeField] private float _portInnerRadius = 170f;
        [SerializeField] private float _portOuterRadius = 320f;

        [Header("Отладка")]
        [SerializeField] private bool _logInitialization = true;

        private Transform _worldRoot;
        private Transform _container;
        private Transform _cityCenter;
        private Transform _dockStation;
        private Transform _ferryStation;
        private Transform _dockStationSource;

        private AmbientBed _windBed;
        private AmbientBed _windGustBed;
        private AmbientBed _cityBed;
        private AmbientBed _portBed;
        private AmbientZone[] _zones = System.Array.Empty<AmbientZone>();
        private ShipFlyoverAudio _flyover;
        private WorldSfxPool _sfxPool;
        private CrowdBarkEmitter _crowdBarks;
        private FarmBarkEmitter _farmBarks;
        private CityLifeAudio _cityLife;
        private ShipAntiGravityAudio _antiGravity;
        private ShipController _antiGravityShip;
        private AudioClip _antiGravityHumClip;
        private AudioClip _antiGravityThrusterClip;

        private DistantMusicDirector _music;
        private DistantMetalAudio _metal;

        private AudioListener _listener;
        private PortDispatcher _dispatcher;
        private AudioClip[] _clankClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _screechClips = System.Array.Empty<AudioClip>();
        private float _clankGain = 1f;
        private float _screechGain = 1f;
        private Transform[] _pads = System.Array.Empty<Transform>();

        private float _nextClank;
        private float _nextScreech;
        private float _gustRemaining;
        private float _gustDuration;
        private float _gustStrength;
        private float _gustCooldown;
        private float _nextPlayerScan;
        private float _nextListenerFix;
        private float _nextDensityScan;
        private float _nextNightScan;
        private float _nightFactor;
        private float _localCrowdBed = 0.1f;
        private NetworkPlayer _localPlayer;
        private PrimumNpcCrowdDirector _crowdDirector;
        private bool _ready;
        private Coroutine _buildRoutine;
        private float _nextBuildAttempt;
        private float _nextZoneTick;
        private AudioListener _lastCleanedTargetListener;
        private int _lastCleanedSceneCount = -1;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            CreateMusic();
        }

        private void OnDisable()
        {
            if (_buildRoutine == null) return;
            Coroutine pending = _buildRoutine;
            _buildRoutine = null;
            StopCoroutine(pending);
            HandleWorldLost();
        }

        /// <summary>
        /// T-SOUND07: музыка меню стартует сразу, ещё до загрузки мира; дальняя музыка
        /// мира включается сама, когда появляется локальный игрок.
        /// </summary>
        private void CreateMusic()
        {
            if (!_enableMusic || _music != null) return;

            var musicObject = new GameObject("DistantMusic");
            musicObject.transform.SetParent(transform, false);
            _music = musicObject.AddComponent<DistantMusicDirector>();
            _music.MenuVolume = _menuMusicVolume;
            _music.WorldVolume = _worldMusicVolume;
            _music.Initialize();
        }

        private void TryStartBuild()
        {
            _nextBuildAttempt = Time.time + 0.5f;
            Scene scene = SceneManager.GetSceneByName(WorldSceneName);
            if (!scene.IsValid() || !scene.isLoaded) return;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name != WorldRootName) continue;
                _worldRoot = root.transform;
                _buildRoutine = StartCoroutine(BuildRoutine(scene, _localPlayer));
                return;
            }
        }

        private IEnumerator BuildRoutine(Scene scene, NetworkPlayer player)
        {
            try
            {
                foreach (var stage in BuildStages())
                {
                    yield return null;
                    if (!scene.isLoaded || _worldRoot == null || player == null || !player.IsSpawned || !player.IsOwner)
                        yield break;

                    using (stage.Marker.Auto())
                        stage.Run();
                }

                _listener = FindAnyObjectByType<AudioListener>();
                _nextClank = Time.time + Random.Range(6f, 12f);
                _nextScreech = Time.time + Random.Range(9f, 18f);
                _ready = true;

                var cityChatter = new List<AudioClip>(2);
                if (_enableCity)
                {
                    var walla = new List<AudioClip>(2);
                    yield return LoadWorldClips(scene, ClipPaths("City/Amb_City_Walla_Loop_", 2), walla);
                    yield return LoadWorldClips(scene, ClipPaths("City/Amb_City_Chatter_", 2), cityChatter);
                    if (!CanLoadWorldClips(scene)) yield break;
                    using (_buildCityZonesMarker.Auto()) CreateCityZones(walla.ToArray());
                }

                if (_enablePort)
                {
                    var portLoops = new List<AudioClip>(2);
                    var clanks = new List<AudioClip>(2);
                    var screeches = new List<AudioClip>(1);
                    yield return LoadWorldClips(scene, new[] {
                        "Audio/Ambience/Port/Amb_Port_Walla_Loop_01", "Audio/Ambience/Port/Amb_Port_StationHum_Loop_01"
                    }, portLoops);
                    yield return LoadWorldClips(scene, ClipPaths("Port/Amb_Port_Clank_", 2), clanks);
                    yield return LoadWorldClips(scene, ClipPaths("Port/Amb_Port_Platform_Screech_", 1), screeches);
                    if (!CanLoadWorldClips(scene)) yield break;
                    using (_buildPortMarker.Auto())
                    {
                        _clankClips = clanks.ToArray();
                        _screechClips = screeches.ToArray();
                        CreatePortZones(portLoops.ToArray());
                    }
                }

                if (_enableCity)
                {
                    var houseClips = new List<AudioClip>(12);
                    yield return LoadWorldClips(scene, CityLifeAudio.ClipPaths(), houseClips);
                    if (!CanLoadWorldClips(scene)) yield break;
                    using (_buildCityLifeMarker.Auto()) CreateCityLife(houseClips.ToArray());
                    if (_cityLife != null)
                    {
                        bool built;
                        do
                        {
                            yield return null;
                            if (!CanLoadWorldClips(scene) || _cityLife == null) yield break;
                            using (_buildCityLifeMarker.Auto()) built = _cityLife.BuildEmitterBatch(2);
                        } while (!built);
                    }
                }

                if (_enablePort)
                {
                    var chimes = new List<AudioClip>(1);
                    var lines = new List<AudioClip>(32);
                    foreach (var clipPath in DispatchClipPaths())
                    {
                        yield return null;
                        if (!CanLoadWorldClips(scene)) yield break;

                        ResourceRequest request;
                        using (_requestAnnouncementMarker.Auto())
                            request = Resources.LoadAsync<AudioClip>(clipPath.Path);
                        yield return request;
                        if (!CanLoadWorldClips(scene)) yield break;
                        if (request.asset is AudioClip clip)
                        {
                            if (!clip.preloadAudioData) clip.LoadAudioData();
                            (clipPath.IsChime ? chimes : lines).Add(clip);
                        }
                    }

                    using (_buildAnnouncementsMarker.Auto())
                        CreateAnnouncements(chimes.ToArray(), lines.ToArray());
                }

                if (_enableCity && _sfxPool != null)
                {
                    // T-SOUND10: реплики — по банкам языков (RU/EN/ZH) и темам, а не 120
                    // питч-копий десяти клипов: именно копии и давали повторяющийся смех.
                    var voices = new Dictionary<string, AudioClip[]>(20);
                    yield return LoadVoiceFolders(scene, voices);
                    if (!CanLoadWorldClips(scene)) yield break;

                    var cityDay = new List<BarkBank>(8);
                    AddBank(cityDay, voices, "Common_Ru", 0.18f);
                    AddBank(cityDay, voices, "City_Ru", 0.27f);
                    AddBank(cityDay, voices, "Common_En", 0.14f);
                    AddBank(cityDay, voices, "City_En", 0.21f);
                    AddBank(cityDay, voices, "Common_Zh", 0.09f);
                    AddBank(cityDay, voices, "City_Zh", 0.11f);
                    if (cityChatter.Count > 0) cityDay.Add(new BarkBank(cityChatter.ToArray(), 0.08f));

                    var cityNight = new List<BarkBank>(4);
                    AddBank(cityNight, voices, "Night_Ru", 0.27f);
                    AddBank(cityNight, voices, "Night_En", 0.21f);
                    AddBank(cityNight, voices, "Night_Zh", 0.12f);

                    using (_buildCrowdDayMarker.Auto()) CreateCrowdBarks(cityDay.ToArray(), cityNight.ToArray());
                    yield return BuildFarmBarks(scene, voices);
                }
            }
            finally
            {
                if (_buildRoutine != null)
                {
                    _buildRoutine = null;
                    if (!_ready) HandleWorldLost();
                }
            }

            if (_logInitialization)
            {
                Debug.Log("[WorldAmbience] готов: зон " + _zones.Length + ", падов " + _pads.Length +
                          ", реплик толпы " + (_crowdBarks != null ? _crowdBarks.ClipCount : 0) +
                          " (банков " + CrowdBankCount + "/" + CrowdNightBankCount + ")" +
                          ", ферм " + FarmCount +
                          ", металл " + MetalCityClipCount + "/" + MetalShipClipCount +
                          ", линий диспетчера " + (_dispatcher != null ? _dispatcher.LineCount : 0) +
                          ", кораблей до 4, ветер " + (_enableWind ? "вкл" : "выкл") +
                          ", музыка " + MenuTrackCount + "меню/" + WorldTrackCount + "мир");
                if (ProjectC.Core.ProjectLog.Verbose) StartCoroutine(LogDiagnostics());
            }
        }

        private IEnumerable<(ProfilerMarker Marker, System.Action Run)> BuildStages()
        {
            yield return (_buildAnchorsMarker, () =>
            {
                CreateContainerAndAnchors();
                CreateSfxPool();
            });
            yield return (_buildBedsMarker, CreateBeds);

            if (_enableShips)
            {
                yield return (_buildShipMarker, () =>
                {
                    CreateShipAudio();
                    CreateFlyover();
                });
            }
        }

        private IEnumerator LogDiagnostics()
        {
            yield return new WaitForSeconds(10f);
            if (!_ready || !ProjectC.Core.ProjectLog.Verbose) yield break;

            string listenerInfo = _listener != null
                ? _listener.gameObject.name + " @ " + _listener.transform.position.ToString("F0")
                : "<none>";
            int crowdAlive = 0;
            // T-FARM-NPC01: только город — иначе диагностика и walla считают фермеров.
            PrimumNpcCrowdDirector crowd = PrimumNpcCrowdDirector.CityCrowd;
            if (crowd != null) crowdAlive = crowd.AliveCount;

            Debug.Log("[WorldAmbience] diag: listener=" + listenerInfo +
                      ", localPlayer=" + (_localPlayer != null ? _localPlayer.name : "<none>") +
                      ", ships=" + SplineWindZone.AllShips.Count +
                      ", crowd=" + crowdAlive +
                      ", zones=" + _zones.Length +
                      ", barks=" + (_crowdBarks != null ? _crowdBarks.ClipCount : 0) +
                      ", pa=" + (_dispatcher != null ? _dispatcher.LineCount : 0) +
                      ", wind=" + (_windBed != null ? _windBed.name : "<none>") +
                      ", music=" + (MusicInWorld ? "мир" : "меню") +
                      " menu=" + MenuMusicVolume.ToString("0.00") + " world=" + WorldMusicVolume.ToString("0.00") +
                      ", homes=" + CityHouseCount + "/" + CityLifeAssigned +
                      ", farms=" + FarmCount + "/" + FarmActiveCount +
                      ", banks=" + CrowdBankCount + "/" + CrowdNightBankCount +
                      ", metal=" + MetalCityClipCount + "/" + MetalShipClipCount +
                      ", night=" + NightFactor.ToString("0.00"));
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            float gust = UpdateGust(deltaTime);

            if (Time.time >= _nextListenerFix)
            {
                _nextListenerFix = Time.time + 1f;
                MaintainAudioListener();
            }

            // T-SOUND06: в главном меню игрока нет — ветер и эмбиент молчат.
            bool gameplayActive = _localPlayer != null;
            if (_windBed != null)
                _windBed.SetWeight(_enableWind && gameplayActive ? BaseWindWeight() : 0f, deltaTime);
            if (_windGustBed != null)
                _windGustBed.SetWeight(_enableWind && gameplayActive ? gust : 0f, deltaTime);

            if (!_ready)
            {
                if (_cityBed != null) _cityBed.SetWeight(0f, deltaTime);
                if (_portBed != null) _portBed.SetWeight(0f, deltaTime);
                if (gameplayActive && _buildRoutine == null && Time.time >= _nextBuildAttempt) TryStartBuild();
                return;
            }

            if (_worldRoot == null)
            {
                HandleWorldLost();
                return;
            }

            if (_listener == null || !_listener.isActiveAndEnabled)
                _listener = FindAnyObjectByType<AudioListener>();
            if (_listener == null) return;

            Vector3 listenerPosition = _listener.transform.position;

            float cityDistance = Vector3.Distance(listenerPosition, _cityCenter.position);
            float portDistance = Vector3.Distance(listenerPosition, _dockStation.position);
            float cityWeight = gameplayActive && _enableCity
                ? DistanceWeight(cityDistance, _cityInnerRadius, _cityOuterRadius) : 0f;
            float portWeight = gameplayActive && _enablePort
                ? DistanceWeight(portDistance, _portInnerRadius, _portOuterRadius) : 0f;

            if (_cityBed != null)
                _cityBed.SetWeight(cityWeight * (1f - 0.35f * portWeight) * _localCrowdBed, deltaTime);
            if (_portBed != null) _portBed.SetWeight(portWeight, deltaTime);

            if (Time.time >= _nextZoneTick)
            {
                _nextZoneTick = Time.time + 0.2f;
                for (int i = 0; i < _zones.Length; i++) _zones[i].Tick(listenerPosition, 0.2f);
            }

            if (_flyover != null && _enableShips)
            {
                _flyover.Muted = !gameplayActive;
                _flyover.Tick(listenerPosition, deltaTime);
            }

            if (_dispatcher != null) _dispatcher.Tick(listenerPosition, portWeight);
            if (gameplayActive)
            {
                TickPortClanks(listenerPosition, portDistance);
                TickPortScreech(listenerPosition, portDistance);
            }
            if (_crowdBarks != null) _crowdBarks.Tick(listenerPosition, cityWeight);

            if (Time.time >= _nextNightScan)
            {
                _nextNightScan = Time.time + 1.5f;
                DayNightController dayNight = DayNightController.Instance;
                _nightFactor = dayNight != null ? Mathf.Clamp01(1f - dayNight.DayFactor) : 0f;
                if (_crowdBarks != null) _crowdBarks.NightFactor = _nightFactor;
                if (_cityLife != null) _cityLife.NightFactor = _nightFactor;
                if (_farmBarks != null) _farmBarks.NightFactor = _nightFactor;
                if (_metal != null) _metal.NightFactor = _nightFactor;
            }
            if (_cityLife != null) _cityLife.Tick(listenerPosition, cityWeight, deltaTime);
            if (_farmBarks != null && gameplayActive) _farmBarks.Tick(listenerPosition, deltaTime);
            if (_metal != null && gameplayActive) _metal.Tick(listenerPosition, deltaTime);

            if (gameplayActive && Time.time >= _nextDensityScan)
            {
                _nextDensityScan = Time.time + 1.5f;
                UpdateCityCrowdDensity(listenerPosition);
            }
            TickAntiGravity();
        }

        /// <summary>
        /// T-SOUND06: городская walla звучит только там, где реально есть NPC.
        /// Пустая улица больше не «разговаривает» — плотность считается по каждой зоне.
        /// </summary>
        private void UpdateCityCrowdDensity(Vector3 listenerPosition)
        {
            if (_crowdDirector == null)
            {
                // T-FARM-NPC01: городская walla — только городская толпа (см. CrowdBarkEmitter).
                _crowdDirector = PrimumNpcCrowdDirector.CityCrowd;
                if (_crowdDirector == null) return;
            }

            var npcs = _crowdDirector.Npcs;
            if (npcs == null) return;

            // 2D-постель города: громкость зависит от того, есть ли люди рядом со слушателем.
            int nearby = 0;
            float localSqr = 40f * 40f;
            for (int i = 0; i < npcs.Count; i++)
            {
                PrimumCrowdNpc npc = npcs[i];
                if (npc == null || !npc.isActiveAndEnabled) continue;
                if (Vector3.SqrMagnitude(npc.transform.position - listenerPosition) <= localSqr) nearby++;
            }
            // T-SOUND08: ночью городская walla стихает, не выключаясь совсем.
            float nightQuiet = Mathf.Lerp(1f, 0.55f, _nightFactor);
            _localCrowdBed = (0.1f + 0.9f * Mathf.Clamp01(nearby / 12f)) * nightQuiet;

            for (int z = 0; z < _zones.Length; z++)
            {
                AmbientZone zone = _zones[z];
                if (zone == null || !zone.name.StartsWith("Zone_City_")) continue;

                float sqrRadius = Mathf.Pow(Mathf.Min(Mathf.Max(20f, zone.Radius), 55f), 2f);
                Vector3 center = zone.transform.position;
                int count = 0;
                for (int i = 0; i < npcs.Count; i++)
                {
                    PrimumCrowdNpc npc = npcs[i];
                    if (npc == null || !npc.isActiveAndEnabled) continue;
                    if (Vector3.SqrMagnitude(npc.transform.position - center) <= sqrRadius) count++;
                }
                zone.DensityGain = (0.12f + 0.88f * Mathf.Clamp01(count / 10f)) * nightQuiet;
            }
        }

        /// <summary>WorldScene_0_0 выгрузили (дальний перелёт) — гасим город/порт и ждём перезагрузку.</summary>
        private void HandleWorldLost()
        {
            _ready = false;
            _nextBuildAttempt = Time.time + 1f;
            _worldRoot = null;
            _cityCenter = null;
            _dockStation = null;
            _ferryStation = null;
            _dockStationSource = null;
            _dispatcher = null;
            _clankClips = System.Array.Empty<AudioClip>();
            _screechClips = System.Array.Empty<AudioClip>();
            _pads = System.Array.Empty<Transform>();
            _zones = System.Array.Empty<AmbientZone>();
            _crowdBarks = null;
            _farmBarks = null;
            _metal = null;
            _cityLife = null;
            _antiGravity = null;
            _antiGravityShip = null;

            if (_flyover != null)
            {
                Destroy(_flyover.gameObject);
                _flyover = null;
            }
            if (_container != null)
            {
                Destroy(_container.gameObject);
                _container = null;
            }
        }

        /// <summary>Событийное объявление для T-SOUND03 (посадка, отстыковка, назначение пада).</summary>
        public void AnnounceNow()
        {
            if (_ready && _dispatcher != null) _dispatcher.AnnounceNow();
        }

        // ==================== RUNTIME TUNING (T-SOUND05) ====================

        public float MixMaster
        {
            get => _masterVolume;
            set { _masterVolume = Mathf.Max(0f, value); ApplyMixMaster(); }
        }

        public float WindBaseVolume
        {
            get => _windBed != null ? _windBed.BaseVolume : 0f;
            set { if (_windBed != null) _windBed.BaseVolume = value; }
        }

        public float WindGustVolume
        {
            get => _windGustBed != null ? _windGustBed.BaseVolume : 0f;
            set { if (_windGustBed != null) _windGustBed.BaseVolume = value; }
        }

        public float CityBedVolume
        {
            get => _cityBed != null ? _cityBed.BaseVolume : 0f;
            set { if (_cityBed != null) _cityBed.BaseVolume = value; }
        }

        public float PortBedVolume
        {
            get => _portBed != null ? _portBed.BaseVolume : 0f;
            set { if (_portBed != null) _portBed.BaseVolume = value; }
        }

        public float CityZoneLoopGain
        {
            get => ReadZoneGain("Zone_City_", true);
            set => WriteZoneGain("Zone_City_", true, value);
        }

        public float CityZoneOneShotGain
        {
            get => ReadZoneGain("Zone_City_", false);
            set => WriteZoneGain("Zone_City_", false, value);
        }

        public float PortZoneLoopGain
        {
            get => ReadZoneGain("Zone_Port_", true);
            set => WriteZoneGain("Zone_Port_", true, value);
        }

        public float CrowdVolume
        {
            get => _crowdBarks != null ? _crowdBarks.Volume : 0f;
            set { if (_crowdBarks != null) _crowdBarks.Volume = value; }
        }

        public float ChimeVolume
        {
            get => _dispatcher != null ? _dispatcher.ChimeVolume : 0f;
            set { if (_dispatcher != null) _dispatcher.ChimeVolume = value; }
        }

        public float DispatcherVolume
        {
            get => _dispatcher != null ? _dispatcher.VoiceVolume : 0f;
            set { if (_dispatcher != null) _dispatcher.VoiceVolume = value; }
        }

        /// <summary>Металл падов и парома (одна ручка для всех clank).</summary>
        public float ClankGain
        {
            get => _clankGain;
            set
            {
                _clankGain = Mathf.Max(0f, value);
                WriteZoneGain("Zone_Ferry_", false, _clankGain);
            }
        }

        public float ScreechGain
        {
            get => _screechGain;
            set => _screechGain = Mathf.Max(0f, value);
        }

        public float EngineGain
        {
            get => _flyover != null ? _flyover.Gain : 0f;
            set { if (_flyover != null) _flyover.Gain = value; }
        }

        public float AntiGravHumGain
        {
            get => _antiGravity != null ? _antiGravity.HumGain : 0f;
            set { if (_antiGravity != null) _antiGravity.HumGain = value; }
        }

        public float AntiGravThrusterGain
        {
            get => _antiGravity != null ? _antiGravity.ThrusterGain : 0f;
            set { if (_antiGravity != null) _antiGravity.ThrusterGain = value; }
        }

        /// <summary>T-SOUND07: музыка меню и дальнего мира — отдельные ручки.</summary>
        public float MenuMusicVolume
        {
            get => _menuMusicVolume;
            set
            {
                _menuMusicVolume = Mathf.Clamp01(value);
                if (_music != null) _music.MenuVolume = _menuMusicVolume;
            }
        }

        public float WorldMusicVolume
        {
            get => _worldMusicVolume;
            set
            {
                _worldMusicVolume = Mathf.Clamp01(value);
                if (_music != null) _music.WorldVolume = _worldMusicVolume;
            }
        }

        public int MenuTrackCount => _music != null ? _music.MenuClipCount : 0;
        public int WorldTrackCount => _music != null ? _music.WorldClipCount : 0;
        public bool MusicInWorld => _music != null && _music.InWorld;

        /// <summary>T-SOUND08: громкость быта домов (посуда, кофе, стекло, админздание).</summary>
        public float CityLifeVolume
        {
            get => _cityLifeVolume;
            set
            {
                _cityLifeVolume = Mathf.Max(0f, value);
                if (_cityLife != null) _cityLife.Volume = _cityLifeVolume;
                ApplySteamworksGain();
            }
        }

        public float NightFactor => _nightFactor;
        public int CityHouseCount => _cityLife != null ? _cityLife.SiteCount : 0;
        public int CityLifeAssigned => _cityLife != null ? _cityLife.AssignedCount : 0;

        /// <summary>T-STEAM52: живые звуки домов Steamworks (та же шина «Быт домов»).</summary>
        public int SteamworksAudioCount => SteamworksAmbientAudio.LiveCount;

        /// <summary>T-SOUND10: громкость реплик фермерских поселений.</summary>
        public float FarmVolume
        {
            get => _farmVolume;
            set
            {
                _farmVolume = Mathf.Max(0f, value);
                if (_farmBarks != null) _farmBarks.Volume = _farmVolume;
            }
        }

        public int FarmCount => _farmBarks != null ? _farmBarks.FarmCount : 0;
        public int FarmActiveCount => _farmBarks != null ? _farmBarks.ActiveCount : 0;
        public int CrowdBankCount => _crowdBarks != null ? _crowdBarks.BankCount : 0;
        public int CrowdNightBankCount => _crowdBarks != null ? _crowdBarks.NightBankCount : 0;

        /// <summary>T-SOUND13: громкость городского/фермерского дальнего металла (F11).</summary>
        public float MetalCityVolume
        {
            get => _metalCityVolume;
            set
            {
                _metalCityVolume = Mathf.Max(0f, value);
                if (_metal != null) _metal.CityVolume = _metalCityVolume;
            }
        }

        /// <summary>T-SOUND13: громкость корабельного дальнего металла (F11).</summary>
        public float MetalShipVolume
        {
            get => _metalShipVolume;
            set
            {
                _metalShipVolume = Mathf.Max(0f, value);
                if (_metal != null) _metal.ShipVolume = _metalShipVolume;
            }
        }

        public int MetalCityClipCount => _metal != null ? _metal.CityClipCount : 0;
        public int MetalShipClipCount => _metal != null ? _metal.ShipClipCount : 0;
        public int MetalAnchorCount => _metal != null ? _metal.AnchorCount : 0;
        public int MetalActiveShips => _metal != null ? _metal.ActiveShipCount : 0;

        public int ZoneCount => _zones.Length;
        public int CrowdBarkCount => _crowdBarks != null ? _crowdBarks.ClipCount : 0;
        public int DispatcherLineCount => _dispatcher != null ? _dispatcher.LineCount : 0;
        public bool Ready => _ready;

        private void ApplyMixMaster()
        {
            if (_windBed != null) _windBed.Master = _masterVolume;
            if (_windGustBed != null) _windGustBed.Master = _masterVolume;
            if (_cityBed != null) _cityBed.Master = _masterVolume;
            if (_portBed != null) _portBed.Master = _masterVolume;
            for (int i = 0; i < _zones.Length; i++)
            {
                if (_zones[i] != null) _zones[i].Master = _masterVolume;
            }
            if (_sfxPool != null) _sfxPool.Master = _masterVolume;
            if (_crowdBarks != null) _crowdBarks.Master = _masterVolume;
            if (_dispatcher != null) _dispatcher.Master = _masterVolume;
            if (_flyover != null) _flyover.Master = _masterVolume;
            if (_antiGravity != null) _antiGravity.Master = _masterVolume;
            if (_cityLife != null) _cityLife.Master = _masterVolume;
            if (_farmBarks != null) _farmBarks.Master = _masterVolume;
            if (_metal != null) _metal.Master = _masterVolume;
            ApplySteamworksGain();
        }

        private void ApplySteamworksGain()
        {
            // Дома Steamworks живут на своей петле, но подчиняются тем же двум ручкам:
            // «Быт домов ×» и общий мастер.
            SteamworksAmbientAudio.GlobalVolume = _cityLifeVolume * _masterVolume;
        }

        private float ReadZoneGain(string prefix, bool loop)
        {
            for (int i = 0; i < _zones.Length; i++)
            {
                AmbientZone zone = _zones[i];
                if (zone == null || !zone.name.StartsWith(prefix)) continue;
                return loop ? zone.LoopGain : zone.OneShotGain;
            }
            return 1f;
        }

        private void WriteZoneGain(string prefix, bool loop, float value)
        {
            float safe = Mathf.Max(0f, value);
            for (int i = 0; i < _zones.Length; i++)
            {
                AmbientZone zone = _zones[i];
                if (zone == null || !zone.name.StartsWith(prefix)) continue;
                if (loop) zone.LoopGain = safe;
                else zone.OneShotGain = safe;
            }
        }

        private void CreateContainerAndAnchors()
        {
            var containerObject = new GameObject("[WorldAmbience]");
            _container = containerObject.transform;
            _container.SetParent(_worldRoot, false);
            _container.localPosition = Vector3.zero;
            _container.localRotation = Quaternion.identity;
            _container.localScale = Vector3.one;

            _cityCenter = CreateAnchor("CityCenter", CityCenterLocal);

            _dockStationSource = _worldRoot.Find("DockStation_Primium");
            _dockStation = CreateAnchor("DockStation",
                _dockStationSource != null ? _container.InverseTransformPoint(_dockStationSource.position) : DockStationLocal);
            _ferryStation = ResolveAnchor("ParomRoute_01/Parom_A_Start", FerryStationLocal);

            _pads = CollectPads(_dockStationSource);
        }

        private void CreateBeds()
        {
            AudioClip wind = Load("Audio/Ambience/Wind/Amb_Wind_Loop_01");
            if (_windBed == null) _windBed = CreateBed("Bed_Wind", wind, 0.33f);
            if (_windGustBed == null) _windGustBed = CreateBed("Bed_WindGust", wind, 0.43f);
            if (_cityBed == null) _cityBed = CreateBed("Bed_City", Load("Audio/Ambience/City/Amb_City_Walla_Loop_01"), 0.07f);
            if (_portBed == null) _portBed = CreateBed("Bed_Port", Load("Audio/Ambience/Port/Amb_Port_Walla_Loop_01"), 0.18f);
        }

        private AmbientBed CreateBed(string bedName, AudioClip clip, float volume)
        {
            var bedObject = new GameObject(bedName);
            bedObject.transform.SetParent(transform, false);
            var bed = bedObject.AddComponent<AmbientBed>();
            bed.Initialize(clip, volume, Random.value * 30f);
            return bed;
        }

        private void CreateSfxPool()
        {
            if (_sfxPool != null) return;

            var poolObject = new GameObject("SfxPool");
            poolObject.transform.SetParent(transform, false);
            _sfxPool = poolObject.AddComponent<WorldSfxPool>();
            _sfxPool.Initialize(12, _masterVolume);
        }

        private void CreateCrowdBarks(BarkBank[] dayBanks, BarkBank[] nightBanks)
        {
            if (!_enableCity || _sfxPool == null || dayBanks == null || dayBanks.Length == 0) return;
            if (_crowdBarks != null)
            {
                _crowdBarks.SetBanks(dayBanks, nightBanks);
                return;
            }

            var barkObject = new GameObject("CrowdBarks");
            barkObject.transform.SetParent(_container, false);
            _crowdBarks = barkObject.AddComponent<CrowdBarkEmitter>();
            _crowdBarks.Initialize(_sfxPool, dayBanks, nightBanks, _masterVolume);
        }

        /// <summary>
        /// T-SOUND10: пять фермерских поселений. Тематика банка задана названием зоны
        /// в WorldScene_0_0, общий банк «жизнь над облаками» подмешивается всем.
        /// </summary>
        private IEnumerator BuildFarmBarks(Scene scene, Dictionary<string, AudioClip[]> voices)
        {
            var root = _worldRoot;
            if (root == null || _sfxPool == null) yield break;

            var anchors = new Transform[_farmSites.Length];
            var buildings = new List<Transform>(256);
            var pending = new Stack<(Transform Node, int NextChild)>(32);
            pending.Push((root, -1));
            while (pending.Count > 0)
            {
                yield return null;
                if (!CanLoadWorldClips(scene) || _worldRoot != root || root == null) yield break;
                using (_scanFarmBuildingsMarker.Auto())
                {
                    long deadline = Stopwatch.GetTimestamp() + _farmScanBudgetTicks;
                    for (int operation = 0; pending.Count > 0 && operation < FarmScanOperationsPerFrame; operation++)
                    {
                        if (operation > 0 && (operation & 31) == 0 && Stopwatch.GetTimestamp() >= deadline) break;
                        var (node, nextChild) = pending.Pop();
                        if (node == null) continue;
                        if (nextChild < 0)
                        {
                            string objectName = node.name;
                            // T-PERF41: не спускаться в генеративный жилой район STW (105k узлов),
                            // пул городских ламп и контейнеры коллайдеров COL — там нет ферм,
                            // а чтение node.name на 128k узлах давало 7.27 МБ GC и 193 кадра скана.
                            if (objectName == "COL" ||
                                objectName == "PRIMUM_LIGHTS" ||
                                objectName.StartsWith("Primum_тороговая", System.StringComparison.Ordinal))
                            {
                                continue;
                            }
                            for (int index = 0; index < _farmSites.Length; index++)
                                if (anchors[index] == null && objectName == _farmSites[index].ZoneName)
                                    anchors[index] = node;

                            if (IsFarmBuildingName(objectName)) buildings.Add(node);
                            nextChild = 0;
                        }

                        if (nextChild >= node.childCount) continue;
                        pending.Push((node, nextChild + 1));
                        pending.Push((node.GetChild(nextChild), -1));
                    }
                }
            }

            var sites = new List<FarmBarkSite>(_farmSites.Length);
            for (int index = 0; index < _farmSites.Length; index++)
            {
                yield return null;
                if (!CanLoadWorldClips(scene) || _worldRoot != root || root == null) yield break;
                var site = _farmSites[index];
                using (_buildFarmMarker.Auto())
                    AddFarm(sites, voices, buildings, anchors[index], site.BankPrefix, site.Radius, site.Banks);
            }

            // T-SOUND13: город/корабли не должны зависеть от того, нашлись ли фермы.
            using (_buildMetalMarker.Auto()) CreateMetalAudio(anchors);

            if (sites.Count > 0)
            {
                using (_buildFarmMarker.Auto())
                {
                    var emitterObject = new GameObject("FarmBarks");
                    emitterObject.transform.SetParent(_container, false);
                    _farmBarks = emitterObject.AddComponent<FarmBarkEmitter>();
                    _farmBarks.Initialize(sites, _masterVolume);
                    _farmBarks.Volume = _farmVolume;
                }
            }
            if (_metal != null) yield return _metal.BuildBanksAndSources();
        }

        /// <summary>
        /// T-SOUND13: очень дальний металл. Город/фермы — отдельный банк у якорей,
        /// корабли — отдельный банк у ближайших бортов. Один слой, две ручки в F11.
        /// </summary>
        private void CreateMetalAudio(Transform[] farmAnchors)
        {
            if (!_enableCity || _metal != null) return;

            var anchors = new List<Transform>(8);
            if (_cityCenter != null) anchors.Add(_cityCenter);
            if (farmAnchors != null)
            {
                for (int i = 0; i < farmAnchors.Length; i++)
                {
                    if (farmAnchors[i] != null) anchors.Add(farmAnchors[i]);
                }
            }
            if (anchors.Count == 0) return;

            var go = new GameObject("DistantMetal");
            go.transform.SetParent(_container, false);
            _metal = go.AddComponent<DistantMetalAudio>();
            _metal.Initialize(anchors.ToArray(), _masterVolume);
            _metal.CityVolume = _metalCityVolume;
            _metal.ShipVolume = _metalShipVolume;
        }

        private void AddFarm(List<FarmBarkSite> sites, Dictionary<string, AudioClip[]> voices,
            List<Transform> buildings, Transform anchor, string bankPrefix, float radius,
            (string Bank, float Weight)[] banks)
        {
            if (anchor == null) return;

            var day = new List<BarkBank>(banks.Length);
            for (int i = 0; i < banks.Length; i++) AddBank(day, voices, banks[i].Bank, banks[i].Weight);
            if (day.Count == 0) return;

            var siteBanks = day.ToArray();
            // Средняя 0_0 — живое торговое поселение: говорит чаще и плотнее остальных ферм.
            bool busy = bankPrefix == "Farm00";
            sites.Add(new FarmBarkSite
            {
                Name = bankPrefix,
                Anchor = anchor,
                Homes = CollectFarmBuildings(buildings, anchor.position, radius * 1.6f, 8),
                Day = siteBanks,
                // Ночью ферма остаётся на своём языке: меняются только громкость, темп и питч.
                Night = siteBanks,
                Radius = radius,
                IntervalMin = busy ? 3f : 5f,
                IntervalMax = busy ? 8f : 13f,
                Volume = busy ? 1.1f : 1f,
            });
        }

        /// <summary>
        /// T-SOUND11: здания фермы для «голосов из дома». У ферм нет HouseMarker (они только
        /// в городе), поэтому ищем ближайшие постройки по именам: склады, контейнеры,
        /// сараи, мастерские. Позиции берём Transform-ами — Floating Origin их двигает.
        /// </summary>
        private static Transform[] CollectFarmBuildings(List<Transform> buildings, Vector3 anchor, float radius, int max)
        {
            if (buildings.Count == 0) return System.Array.Empty<Transform>();

            float radiusSquared = radius * radius;
            var found = new List<(Transform Building, Vector3 Position, float DistanceSquared)>(24);

            for (int i = 0; i < buildings.Count; i++)
            {
                Transform building = buildings[i];
                if (building == null) continue;
                Vector3 position = building.position;
                float distanceSquared = (position - anchor).sqrMagnitude;
                if (distanceSquared > radiusSquared) continue;

                bool duplicate = false;
                for (int j = 0; j < found.Count; j++)
                {
                    if ((found[j].Position - position).sqrMagnitude < 64f) { duplicate = true; break; }
                }
                if (duplicate) continue;
                found.Add((building, position, distanceSquared));
            }

            found.Sort((left, right) => left.DistanceSquared.CompareTo(right.DistanceSquared));
            var nearest = new Transform[Mathf.Min(max, found.Count)];
            for (int index = 0; index < nearest.Length; index++) nearest[index] = found[index].Building;
            return nearest;
        }

        private static bool IsFarmBuildingName(string objectName)
        {
            for (int index = 0; index < _farmBuildingNames.Length; index++)
                if (objectName.IndexOf(_farmBuildingNames[index], System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }

        private static void AddBank(List<BarkBank> list, Dictionary<string, AudioClip[]> voices,
            string key, float weight)
        {
            if (list == null || !voices.TryGetValue(key, out AudioClip[] clips)) return;
            if (clips == null || clips.Length == 0) return;
            list.Add(new BarkBank(clips, weight));
        }

        /// <summary>T-SOUND08: быт домов и админздания — посуда, кофе, редкое стекло.</summary>
        private void CreateCityLife(AudioClip[] clips)
        {
            if (!_enableCity || _cityLife != null) return;

            var go = new GameObject("CityLife");
            go.transform.SetParent(_container, false);
            _cityLife = go.AddComponent<CityLifeAudio>();
            _cityLife.Prepare(_worldRoot, _container, _masterVolume, clips);
            _cityLife.Volume = _cityLifeVolume;
        }

        private void CreateShipAudio()
        {
            if (!_enableShips) return;
            _antiGravityHumClip = Load("Audio/Ambience/Ships/Amb_Ship_AntiGrav_Loop_01");
            _antiGravityThrusterClip = Load("Audio/Ambience/Ships/Amb_Ship_Thruster_Loop_01");
        }

        private void CreateCityZones(AudioClip[] walla)
        {
            if (!_enableCity) return;

            if (walla.Length == 0) return;

            var zones = new List<AmbientZone>(5);
            zones.Add(CreateZone("City_MainMarket",
                ResolveAnchor("Primum/MarketZone_Primium", new Vector3(40096.5f, 2510f, 40140.6f)),
                140f, PickLoop(walla, 0), 0.34f, null, 0f, Vector2.zero, 1f));
            zones.Add(CreateZone("City_TradeAlley",
                ResolveAnchor("Primum_roads/Торговая аллея-3", new Vector3(40130.7f, 2481f, 40021.3f)),
                120f, PickLoop(walla, 1), 0.32f, null, 0f, Vector2.zero, 1f));
            zones.Add(CreateZone("City_FerryAlley",
                ResolveAnchor("Primum_roads/Аллея_паром", new Vector3(40248f, 2475.2f, 40010.8f)),
                110f, PickLoop(walla, 0), 0.30f, null, 0f, Vector2.zero, 1f));
            zones.Add(CreateZone("City_FarmMarket",
                ResolveAnchor("Primum_farms/00_Средняя 0_0", new Vector3(39876.5f, 2494f, 40053.7f)),
                130f, PickLoop(walla, 1), 0.33f, null, 0f, Vector2.zero, 1f));

            _zones = zones.ToArray();
        }

        private void CreatePortZones(AudioClip[] portLoops)
        {
            if (!_enablePort) return;

            var portZone = CreateZone("Port_Concourse", _dockStation, 260f,
                portLoops, 0.34f, null, 0f, Vector2.zero, 1f);
            AmbientZone ferry = CreateZone("Ferry_Station", _ferryStation, 90f,
                null, 0f, _clankClips, 0.55f, new Vector2(12f, 30f), 70f);
            var list = new List<AmbientZone>(_zones) { portZone, ferry };
            _zones = list.ToArray();
        }

        private bool CanLoadWorldClips(Scene scene)
        {
            return _ready && scene.isLoaded && _container != null;
        }

        private IEnumerator LoadWorldClips(Scene scene, IEnumerable<string> paths, List<AudioClip> clips)
        {
            foreach (string path in paths)
            {
                yield return null;
                if (!CanLoadWorldClips(scene)) yield break;
                ResourceRequest request;
                using (_requestWorldClipMarker.Auto()) request = Resources.LoadAsync<AudioClip>(path);
                yield return request;
                if (!CanLoadWorldClips(scene)) yield break;
                if (request.asset is AudioClip clip)
                {
                    // T-PERF70: заранее запускаем фоновую загрузку сжатых данных, чтобы первый
                    // PlayOneShot не читал их синхронно (~5 мс на клип в захвате).
                    if (!clip.preloadAudioData) clip.LoadAudioData();
                    clips.Add(clip);
                }
            }
        }

        private static IEnumerable<string> ClipPaths(string prefix, int count)
        {
            for (int number = 1; number <= count; number++) yield return $"Audio/Ambience/{prefix}{number:D2}";
        }

        private static IEnumerable<(string Path, bool IsChime)> DispatchClipPaths()
        {
            const string port = "Audio/Ambience/Port/";
            const string dispatch = port + "Dispatch/Amb_Port_Dispatch_";
            yield return (port + "Amb_Port_Announce_Chime_01", true);
            for (int number = 1; number <= 10; number++)
                yield return ($"{dispatch}{number:D2}", false);
            for (int number = 1; number <= 6; number++)
                yield return ($"{dispatch}Ctx{number:D2}", false);
            for (int number = 1; number <= 10; number++)
                yield return ($"{dispatch}Pad{number:D2}_01", false);
            for (int number = 1; number <= 3; number++)
                yield return ($"{port}Amb_Port_Announce_Voice_{number:D2}", false);
        }

        private void CreateAnnouncements(AudioClip[] chimes, AudioClip[] lines)
        {
            if (chimes.Length == 0 && lines.Length == 0) return;

            var anchors = new List<Transform>(12);
            var padNumbers = new List<int>(12);
            if (_dockStation != null)
            {
                anchors.Add(_dockStation);
                padNumbers.Add(0);
            }
            for (int i = 0; i < _pads.Length; i++)
            {
                anchors.Add(_pads[i]);
                padNumbers.Add(PadNumber(_pads[i].name));
            }

            var dispatcherObject = new GameObject("PortDispatcher");
            dispatcherObject.transform.SetParent(_container, false);
            _dispatcher = dispatcherObject.AddComponent<PortDispatcher>();
            _dispatcher.Initialize(anchors.ToArray(), padNumbers.ToArray(), chimes, lines, _masterVolume);
        }

        private void CreateFlyover()
        {
            if (!_enableShips || _flyover != null) return;

            AudioClip engine = Load("Audio/Ambience/Ships/Amb_Ship_Engine_Loop_01");
            if (engine == null) return;

            var flyoverObject = new GameObject("ShipFlyovers");
            flyoverObject.transform.SetParent(transform, false);
            _flyover = flyoverObject.AddComponent<ShipFlyoverAudio>();
            _flyover.Initialize(engine, _masterVolume);
        }

        private void TickPortClanks(Vector3 listenerPosition, float portDistance)
        {
            if (_sfxPool == null || _clankClips.Length == 0 || Time.time < _nextClank) return;

            if (portDistance > 300f)
            {
                _nextClank = Time.time + 10f;
                return;
            }

            _nextClank = Time.time + Random.Range(6f, 14f);
            if (_pads.Length == 0) return;

            Transform pad = _pads[Random.Range(0, _pads.Length)];
            if (pad == null || Vector3.Distance(listenerPosition, pad.position) > 150f) return;

            AudioClip clip = _clankClips[Random.Range(0, _clankClips.Length)];
            if (clip == null) return;

            _sfxPool.PlayAt(pad.position + Vector3.up * 1.5f, clip,
                Mathf.Clamp01(0.33f * _masterVolume * _clankGain), 180f, Random.Range(0.94f, 1.05f));
        }

        /// <summary>Дальний скрежет платформ: редко, тихо, с большой дистанцией — деталь порта.</summary>
        private void TickPortScreech(Vector3 listenerPosition, float portDistance)
        {
            if (_sfxPool == null || _screechClips.Length == 0 || Time.time < _nextScreech) return;

            if (portDistance > 420f)
            {
                _nextScreech = Time.time + 12f;
                return;
            }

            _nextScreech = Time.time + Random.Range(10f, 24f);
            Vector3 position = _dockStation.position;

            if (_pads.Length > 0)
            {
                Transform pad = _pads[Random.Range(0, _pads.Length)];
                if (pad != null) position = pad.position;
            }
            if (Vector3.Distance(listenerPosition, position) > 400f) return;

            _sfxPool.PlayAt(position + Vector3.up * 2f,
                _screechClips[Random.Range(0, _screechClips.Length)],
                Mathf.Clamp01(0.54f * _masterVolume * _screechGain),
                420f,
                Random.Range(0.88f, 1f));
        }

        private AmbientZone CreateZone(
            string zoneId,
            Transform anchor,
            float radius,
            AudioClip[] loops,
            float loopVolume,
            AudioClip[] oneShots,
            float oneShotVolume,
            Vector2 oneShotInterval,
            float oneShotRadius)
        {
            var zoneObject = new GameObject("Zone_" + zoneId);
            zoneObject.transform.SetParent(_container, false);
            zoneObject.transform.position = anchor.position + Vector3.up * 2f;

            var zone = zoneObject.AddComponent<AmbientZone>();
            zone.Initialize(zoneId, radius, loops, loopVolume, oneShots, oneShotVolume,
                oneShotInterval, oneShotRadius, _masterVolume);
            return zone;
        }

        private Transform CreateAnchor(string anchorName, Vector3 localPosition)
        {
            var anchorObject = new GameObject("Anchor_" + anchorName);
            Transform anchor = anchorObject.transform;
            anchor.SetParent(_container, false);
            anchor.localPosition = localPosition;
            return anchor;
        }

        private Transform ResolveAnchor(string path, Vector3 fallbackLocal)
        {
            Transform found = _worldRoot.Find(path);
            return CreateAnchor(path.Replace('/', '_'),
                found != null ? _container.InverseTransformPoint(found.position) : fallbackLocal);
        }

        /// <summary>
        /// T-SOUND10: ищем объект сцены по имени на любой глубине (фермы лежат под Primum_farms).
        /// Возвращает реальный Transform — эмиттеры ферм едут вместе с Floating Origin.
        /// </summary>
        /// <summary>Папки с репликами: город и общий фон (RU/EN/ZH), ночь, пять ферм.</summary>
        private static readonly string[] VoiceFolders =
        {
            "City_Ru", "City_En", "City_Zh",
            "Common_Ru", "Common_En", "Common_Zh",
            "Common_Ko",
            "Night_Ru", "Night_En", "Night_Zh",
            "Farm00_Ru", "Farm00_En", "Farm00_Zh",
            "Farm01_Ru", "Farm01_En",
            "Farm02_Ko",
            "Farm03_Zh",
            "Farm04_Zh", "Farm04_Ko", "Farm04_En",
        };

        /// <summary>
        /// T-PERF70: банки голосов грузятся по одному клипу через Resources.LoadAsync вместо
        /// Resources.LoadAll на папку (раньше 20 папок давали 20 кадров по ~37–52 мс, f263).
        /// Имена файлов — <c>Amb_Voice_&lt;Folder&gt;_NN</c> без пропусков; LoadAudioData() прогревает
        /// сжатые данные в фоне, чтобы первый PlayOneShot не читал их синхронно.
        /// </summary>
        private IEnumerator LoadVoiceFolders(Scene scene, Dictionary<string, AudioClip[]> voices)
        {
            const string root = "Audio/Ambience/Voices/";
            const int maxClipsPerFolder = 32;
            const int batchSize = 2;
            for (int i = 0; i < VoiceFolders.Length; i++)
            {
                if (!CanLoadWorldClips(scene)) yield break;
                string folder = VoiceFolders[i];
                string prefix = root + folder + "/Amb_Voice_" + folder + "_";
                var list = new List<AudioClip>(16);
                for (int number = 1; number <= maxClipsPerFolder; number += batchSize)
                {
                    // Два параллельных асинхронных запроса на пачку: интеграция клипов
                    // распределена по кадрам, а не 2-12 клипов разом как в LoadAll.
                    ResourceRequest r0 = Resources.LoadAsync<AudioClip>(prefix + number.ToString("D2"));
                    ResourceRequest r1 = number + 1 <= maxClipsPerFolder
                        ? Resources.LoadAsync<AudioClip>(prefix + (number + 1).ToString("D2"))
                        : null;
                    bool done = false;
                    while (!done)
                    {
                        if (!CanLoadWorldClips(scene)) yield break;
                        done = r0.isDone && (r1 == null || r1.isDone);
                        if (!done) yield return null;
                    }
                    if (!CanLoadWorldClips(scene)) yield break;
                    if (!(r0.asset is AudioClip clip0)) break; // нумерация непрерывна 01..N
                    if (!clip0.preloadAudioData) clip0.LoadAudioData();
                    list.Add(clip0);
                    if (r1 == null) break;
                    if (!(r1.asset is AudioClip clip1)) break;
                    if (!clip1.preloadAudioData) clip1.LoadAudioData();
                    list.Add(clip1);
                }
                if (list.Count > 0) voices[folder] = list.ToArray();
            }
        }

        private static Transform[] CollectPads(Transform dockStation)
        {
            if (dockStation == null) return System.Array.Empty<Transform>();

            // T-SOUND06: только реальные Pad_01…Pad_10, без PAD-XXX_label / Pad_008-npc / Pad_013.
            var pads = new List<Transform>(10);
            var seen = new HashSet<int>();
            foreach (Transform child in dockStation)
            {
                int number = PadNumber(child.name);
                if (number < 1 || number > 10) continue;
                string lower = child.name.ToLowerInvariant();
                if (lower.Contains("npc") || lower.Contains("label") || lower.Contains("collider")) continue;
                if (child.name.Length > 4 + number.ToString().Length &&
                    child.name.Contains("-")) continue;
                if (!seen.Add(number)) continue;
                pads.Add(child);
            }
            pads.Sort((a, b) => PadNumber(a.name).CompareTo(PadNumber(b.name)));
            return pads.ToArray();
        }

        private static int PadNumber(string name)
        {
            if (string.IsNullOrEmpty(name) || !name.StartsWith("Pad_", System.StringComparison.Ordinal)) return 999;

            string digits = name.Substring(4);
            int end = 0;
            while (end < digits.Length && char.IsDigit(digits[end])) end++;
            if (end == 0) return 999;
            return int.TryParse(digits.Substring(0, end), out int number) ? number : 999;
        }

        private float BaseWindWeight()
        {
            float speed = WindManager.Instance != null ? WindManager.Instance.CurrentWindSpeed : 8f;
            return Mathf.Clamp01(0.22f + speed / 55f);
        }

        /// <summary>Порывы: редкие плавные всплески поверх ровной постели, а не постоянный напор.</summary>
        private float UpdateGust(float deltaTime)
        {
            if (_gustRemaining > 0f)
            {
                _gustRemaining -= deltaTime;
                float t = 1f - Mathf.Clamp01(_gustRemaining / Mathf.Max(0.01f, _gustDuration));
                return Mathf.Sin(t * Mathf.PI) * _gustStrength;
            }

            _gustCooldown -= deltaTime;
            if (_gustCooldown > 0f) return 0f;

            _gustDuration = Random.Range(1.6f, 4.2f);
            _gustRemaining = _gustDuration;
            _gustStrength = Random.Range(0.4f, 0.75f);
            _gustCooldown = Random.Range(3.5f, 9f);
            return 0f;
        }

        /// <summary>Гул антигравитационного контура на корабле локального игрока + слой Q/E.</summary>
        private void TickAntiGravity()
        {
            if (_antiGravityHumClip == null && _antiGravityThrusterClip == null) return;

            if (Time.time >= _nextPlayerScan)
            {
                _nextPlayerScan = Time.time + 2f;
                _localPlayer = FindLocalPlayer();
            }
            if (_localPlayer == null) return;

            ShipController ship = _localPlayer.CurrentShip;
            if (ship == _antiGravityShip) return;

            if (_antiGravity != null) Destroy(_antiGravity);
            _antiGravity = null;
            _antiGravityShip = ship;
            if (ship == null) return;

            _antiGravity = ship.GetComponent<ShipAntiGravityAudio>();
            if (_antiGravity == null) _antiGravity = ship.gameObject.AddComponent<ShipAntiGravityAudio>();
            _antiGravity.Initialize(_antiGravityHumClip, _antiGravityThrusterClip, _masterVolume);
        }

        private static NetworkPlayer FindLocalPlayer()
        {
            // T-PERF42: FindObjectsByType<NetworkPlayer> в наборе сцен Steamworks (150k
            // объектов) стоит ~10 мс и вызывался раз в 1–2 с (TickAntiGravity,
            // MaintainAudioListener) — пики BehaviourUpdate 13–17 мс (f568, f592).
            // Локальный игрок отдаётся NetworkManager за O(1).
            NetworkManager network = NetworkManager.Singleton;
            if (network == null || !network.IsListening) return null;

            NetworkObject playerObject = network.SpawnManager != null
                ? network.SpawnManager.GetLocalPlayerObject()
                : network.LocalClient != null ? network.LocalClient.PlayerObject : null;
            if (playerObject == null || !playerObject.TryGetComponent(out NetworkPlayer player)) return null;
            return player.IsSpawned && player.IsOwner ? player : null;
        }

        /// <summary>
        /// Самовосстанавливающийся слушатель (T-SOUND03): после респавна/пересоздания камеры
        /// AudioListener снова оказывается на камере игрока, а не на меню в 200 км.
        /// </summary>
        private void MaintainAudioListener()
        {
            NetworkPlayer player = _localPlayer;
            if (player == null || !player.isActiveAndEnabled) player = FindLocalPlayer();
            _localPlayer = player;

            SpringArmCamera playerCamera = player != null ? player.DiagnosticCamera : null;
            if (playerCamera == null)
            {
                EnableAnyListener();
                return;
            }

            if (!playerCamera.TryGetComponent(out AudioListener target))
                target = playerCamera.gameObject.AddComponent<AudioListener>();
            if (!target.enabled) target.enabled = true;

            // T-PERF41: FindObjectsByType(FindObjectsInactive.Include) по 150k объектам сцены
            // каждую секунду давал пики 10.8–13.6 мс (f58, f391). Выключать нужно только
            // АКТИВНЫЕ лишние слушатели (Exclude) и только при смене target или набора сцен.
            int sceneCount = SceneManager.sceneCount;
            if (_lastCleanedTargetListener != target || _lastCleanedSceneCount != sceneCount)
            {
                AudioListener[] listeners = FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < listeners.Length; i++)
                {
                    if (listeners[i] != null && listeners[i] != target && listeners[i].enabled)
                        listeners[i].enabled = false;
                }
                _lastCleanedTargetListener = target;
                _lastCleanedSceneCount = sceneCount;
            }

            _listener = target;
        }

        private static void EnableAnyListener()
        {
            AudioListener[] listeners = FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < listeners.Length; i++)
            {
                if (listeners[i] == null) continue;
                if (!listeners[i].enabled) listeners[i].enabled = true;
                return;
            }
        }

        private static float DistanceWeight(float distance, float inner, float outer)
        {
            if (distance <= inner) return 1f;
            if (distance >= outer) return 0f;
            return 1f - Mathf.SmoothStep(0f, 1f, (distance - inner) / (outer - inner));
        }

        private static AudioClip Load(string resourcePath)
        {
            return Resources.Load<AudioClip>(resourcePath);
        }

        private static AudioClip[] PickLoop(AudioClip[] clips, int index)
        {
            if (clips.Length == 0) return System.Array.Empty<AudioClip>();
            return new[] { clips[index % clips.Length] };
        }
    }
}
