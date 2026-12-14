using System.Collections;
using Unity.Netcode;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ProjectC.World.FloatingOrigin.Network;

namespace ProjectC.World.FloatingOrigin.Pilot
{
    /// <summary>
    /// Test-only host launcher for the first global pilot. It starts the existing main player through the global
    /// bootstrap and leaves legacy NetworkManager startup untouched when this component is removed.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GlobalMotionPilotRuntime : MonoBehaviour
    {
        private static readonly ProfilerMarker _showLoadingMarker = new("ProjectC.Startup.Loading.ShowOverlay");
        private static readonly ProfilerMarker _loadWorldMarker = new("ProjectC.Startup.World.RequestLoad");
        private static readonly ProfilerMarker _allowActivationMarker = new("ProjectC.Startup.World.AllowActivation");
        private static readonly ProfilerMarker _prepareContentMarker = new("ProjectC.Startup.World.PrepareContent");
        private static readonly ProfilerMarker _prepareHostMarker = new("ProjectC.Startup.Network.PrepareHost");
        private static readonly ProfilerMarker _startHostMarker = new("ProjectC.Startup.Network.StartHost");
        private static readonly ProfilerMarker _hideLoadingMarker = new("ProjectC.Startup.Loading.HideOverlay");

        [SerializeField] private GlobalMotionNetworkProfile _profile;
        [SerializeField] private GlobalMotionPlayerBootstrap _bootstrap;
        [SerializeField] private bool _autoStartHost = true;

        private const string WorldScenePath = "Assets/_Project/Scenes/World/WorldScene_0_0.unity";
        // T-VOX10e: сцена шахты зарегистрирована в каталоге пилота — грузится здесь же,
        // до TryPrepare, иначе Advance() фолтит сессию (initial_scene_set_changed).
        private const string MineScenePath = "Assets/_Project/Scenes/World/MineScene_0_0.unity";

        private GlobalMotionNetworkStartup _startup;
        private NetworkManager _manager;
        private Coroutine _startRoutine;
        private bool _startedByPilot;
        private bool _startRequested;
        private static GlobalMotionPilotRuntime _activeRequestOwner;

        // Экран загрузки мира (создаётся программно, поверх меню).
        private Canvas _loadingCanvas;
        private RectTransform _loadingFill;

        private void Start()
        {
            if (!Application.isPlaying) return;

            if (_autoStartHost)
            {
                StartPilotHost();
                return;
            }

            // Меню грузит только себя (как раньше): фоновая предзагрузка мира отключена,
            // чтобы не нагружать главное меню. Загрузка мира идёт по нажатию «Старт»
            // и показывается на экране загрузки с прогрессом (см. ShowLoadingScreen).
        }

        public void StartPilotHost()
        {
            if (_startedByPilot || _startRequested) return;
            if (_activeRequestOwner != null && _activeRequestOwner != this)
            {
                Debug.LogError("[T-FO06L] Duplicate pilot host request refused; another pilot runtime owns preparation.", this);
                return;
            }
            _activeRequestOwner = this;
            _startRequested = true;
            ShowLoadingScreen();
            _startRoutine = StartCoroutine(PrepareAndStartHost());
        }

        private IEnumerator PrepareAndStartHost()
        {
            ShowLoadingScreen();
            try
            {
            _manager = GetComponent<NetworkManager>();
            if (_manager == null || _profile == null || _bootstrap == null)
            {
                _startRequested = false;
                Debug.LogError("[T-FO06L] Pilot host missing NetworkManager, profile or bootstrap.", this);
                yield break;
            }

            // Retire callbacks/coroutines before our first additive load, not just before NGO starts.
            if (!RetireLegacySceneLoadersForPilot())
            {
                _startRequested = false;
                yield break;
            }

            // Экран загрузки создан в StartPilotHost(); даём панели отрисоваться,
            // прежде чем LoadSceneAsync заблокирует главный поток на десериализации сцены.
            yield return null;
            yield return null;

            const string worldScenePath = WorldScenePath;
            if (!TryFindLoadedSceneHandle(worldScenePath, out var worldScene))
            {
                // Загрузка мира по нажатию «Старт» (без фонового preload).
                AsyncOperation load;
                using (_loadWorldMarker.Auto())
                    load = SceneManager.LoadSceneAsync(worldScenePath, LoadSceneMode.Additive);
                if (load == null)
                {
                    _startRequested = false;
                    Debug.LogError("[T-FO06L] Pilot world scene load was not created: " + worldScenePath, this);
                    yield break;
                }

                // Активация держится выключенной до 0.9: только так AsyncOperation.progress
                // показывает реальный ход загрузки, а не прыжок 0 -> 1 после активации.
                load.allowSceneActivation = false;
                // 0.8999, а не 0.9f: progress — float, и точное равенство 0.9f
                // не гарантировано; иначе цикл мог бы зависнуть навсегда.
                while (load.progress < 0.8999f)
                {
                    UpdateLoadingProgress(load.progress);
                    yield return null;
                }

                UpdateLoadingProgress(0.9f);
                using (_allowActivationMarker.Auto())
                    load.allowSceneActivation = true;
                while (!load.isDone) yield return null;
                UpdateLoadingProgress(0.94f);
                // Allow SceneManager to publish the final loaded-scene handle before binding content.
                yield return null;
                if (!TryFindLoadedSceneHandle(worldScenePath, out worldScene))
                {
                    _startRequested = false;
                    Debug.LogError("[T-FO06L] Pilot world scene is not loaded: " + worldScenePath + ";scenes=" + DescribeLoadedScenes(), this);
                    yield break;
                }
            }

            // T-VOX10e: предзагрузка сцены шахты тем же handle, что попадёт в _prepared.Scenes.
            // Прогресс маппится в [0.94, 0.955]; мировая фаза уже выставила 0.94.
            if (!TryFindLoadedSceneHandle(MineScenePath, out var mineScene))
            {
                AsyncOperation mineLoad = SceneManager.LoadSceneAsync(MineScenePath, LoadSceneMode.Additive);
                if (mineLoad == null)
                {
                    _startRequested = false;
                    Debug.LogError("[T-VOX10e] Pilot mine scene load was not created: " + MineScenePath, this);
                    yield break;
                }

                mineLoad.allowSceneActivation = false;
                while (mineLoad.progress < 0.8999f)
                {
                    UpdateLoadingProgress(0.94f + mineLoad.progress * 0.015f);
                    yield return null;
                }

                UpdateLoadingProgress(0.955f);
                mineLoad.allowSceneActivation = true;
                while (!mineLoad.isDone) yield return null;
                yield return null;
                if (!TryFindLoadedSceneHandle(MineScenePath, out mineScene))
                {
                    _startRequested = false;
                    Debug.LogError("[T-VOX10e] Pilot mine scene is not loaded: " + MineScenePath + ";scenes=" + DescribeLoadedScenes(), this);
                    yield break;
                }
            }

            // Preserve and revalidate the exact loaded Scene handle; a path-only lookup can hide an unload/reload race.
            if (!IsExactLoadedScene(worldScene))
            {
                _startRequested = false;
                Debug.LogError("[T-FO06L] Pilot world scene handle was lost before preparation: " + DescribeScene(worldScene) + ";scenes=" + DescribeLoadedScenes(), this);
                yield break;
            }

            if (!ValidateCatalogedDdolRoots(out var restoreError))
            {
                _startRequested = false;
                Debug.LogError("[T-FO06L] Pilot rejected cataloged DontDestroyOnLoad roots: " + restoreError, this);
                yield break;
            }

            // T-PERF55: тяжёлые шаги подготовки режутся yield-ами — без них Validate+Retire+
            // RefreshPreparedContent шли одним квантом MoveNext (30–60 мс лаг уже после клика).
            yield return null;

            if (!RetireLegacySceneLoadersForPilot())
            {
                _startRequested = false;
                Debug.LogError("[T-FO06L] Pilot could not retire the legacy scene loader through the content bridge.", this);
                yield break;
            }

            yield return null; // T-PERF55: см. выше — квант на шаг подготовки

            var source = GetComponent<GlobalMotionPilotSpawnSource>();
            bool contentReady;
            using (_prepareContentMarker.Auto())
                contentReady = source != null && source.RefreshPreparedContent(worldScene);
            if (!contentReady)
            {
                _startRequested = false;
                Debug.LogError("[T-FO06L] Pilot spawn source could not prepare the loaded world scene.", this);
                yield break;
            }

            yield return null; // T-PERF55: квант на шаг подготовки

            // Content preparation may execute legacy Awake/OnEnable paths that re-parent authored roots.
            // Repeat the cataloged DDOL restoration immediately before the native preflight boundary.
            if (!ValidateCatalogedDdolRoots(out restoreError))
            {
                _startRequested = false;
                Debug.LogError("[T-FO06L] Pilot rejected cataloged DontDestroyOnLoad roots after content preparation: " + restoreError, this);
                yield break;
            }

            // SceneManager can briefly expose an unloading Scene handle after a legacy unload/reload race.
            // Do not pass that transient state to native preparation: wait for the exact pilot scene set to settle.
            const string bootstrapScenePath = "Assets/_Project/Scenes/BootstrapScene.unity";
            bool sceneSetStable = false;
            string unstableScene = null;
            for (int frame = 0; frame < 120; frame++)
            {
                if (!IsExactLoadedScene(worldScene))
                {
                    _startRequested = false;
                    Debug.LogError("[T-FO06L] Pilot world scene handle was lost during scene-set stabilization: " +
                        DescribeScene(worldScene) + ";scenes=" + DescribeLoadedScenes(), this);
                    yield break;
                }

                unstableScene = null;
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    var scene = SceneManager.GetSceneAt(i);
                    if (IsDontDestroyOnLoadScene(scene)) continue;
                    if (!scene.IsValid() || scene.isLoaded) continue;
                    if (string.Equals(scene.path, worldScenePath, System.StringComparison.Ordinal) ||
                        string.Equals(scene.path, bootstrapScenePath, System.StringComparison.Ordinal) ||
                        string.Equals(scene.path, MineScenePath, System.StringComparison.Ordinal))
                    {
                        unstableScene = DescribeScene(scene);
                        break;
                    }
                }

                if (unstableScene == null)
                {
                    sceneSetStable = true;
                    break;
                }

                if (frame == 0)
                    Debug.LogWarning("[T-FO06L] Waiting for cataloged scene unload race to settle: " + unstableScene, this);
                yield return null;
            }

            if (!sceneSetStable)
            {
                _startRequested = false;
                Debug.LogError("[T-FO06L] Pilot scene set did not stabilize before native preparation: " +
                    unstableScene + ";scenes=" + DescribeLoadedScenes(), this);
                yield break;
            }

            UpdateLoadingProgress(0.96f);
            yield return null; // дать экрану показать фазу до тяжёлого native preparation
            bool hostPrepared;
            string error;
            using (_prepareHostMarker.Auto())
                hostPrepared = GlobalMotionNetworkStartup.TryPrepare(_manager, _profile, _bootstrap, GlobalMotionStartRole.Host, out _startup, out error);
            if (!hostPrepared)
            {
                _startRequested = false;
                Debug.LogError("[T-FO06L] Pilot global startup refused: " + error, this);
                yield break;
            }

            bool hostStarted;
            using (_startHostMarker.Auto())
                hostStarted = _manager.StartHost();
            if (!hostStarted)
            {
                _startup.CancelBeforeStart();
                _startup = null;
                _startRequested = false;
                Debug.LogError("[T-FO06L] Pilot host failed to start.", this);
                yield break;
            }

            _startedByPilot = true;
            _startRequested = false;
            UpdateLoadingProgress(0.98f);
            yield return CloseStartupMenusWhenLocalPlayerReady();
            UpdateLoadingProgress(1f);
            _startRoutine = null;
            }
            finally
            {
                _startRoutine = null;
                HideLoadingScreen();
            }
        }

        private IEnumerator CloseStartupMenusWhenLocalPlayerReady()
        {
            // This launcher bypasses the menu button handlers that normally call Hide().
            // Connection callbacks are too early: the global bootstrap spawns the player later.
            // Wait a frame as well so MainMenuWindow.Start/Show has already run.
            yield return null;
            double deadline = Time.realtimeSinceStartupAsDouble + 60d;
            while (_manager != null && _manager == NetworkManager.Singleton && _manager.IsHost &&
                !_manager.ShutdownInProgress && _startup != null && !_startup.IsDisposed &&
                GlobalMotionNetworkStartup.IsInstalled(_manager))
            {
                if (_bootstrap != null && _bootstrap.CanAcceptScenePeer &&
                    _manager.ConnectedClients.TryGetValue(_manager.LocalClientId, out var client))
                {
                    var playerObject = client.PlayerObject;
                    if (playerObject != null && playerObject.IsSpawned && playerObject.IsPlayerObject &&
                        playerObject.IsOwner && playerObject.NetworkManager == _manager)
                    {
                        var player = playerObject.GetComponent<ProjectC.Player.NetworkPlayer>();
                        var adapter = playerObject.GetComponent<GlobalMotionPoseAdapter>();
                        if (player != null && player.UsesGlobalCoordinates && player.CanSimulateInCurrentCoordinates &&
                            adapter != null && adapter.IsBaselineReady)
                        {
                            int hiddenMenus = CloseStartupMenus();
                            var origin = adapter.Frame.Coordinates.Origin;
                            // T-CONSOLE01: ProjectCMainMenu мог скрыть себя сам раньше
                            // этой проверки (лог "Local player ready, menu hidden") —
                            // меню на месте, но неактивно. Это подтверждённый handoff,
                            // а не неподтверждённый: проверяем наличие, не только активность.
                            if (hiddenMenus == 0 && !AnyStartupMenuPresent())
                                Debug.LogWarning("[T-FO06L] Local player ready, but no Bootstrap startup menus present; UI handoff was not confirmed.", this);
                            else
                                Debug.Log("[T-FO06L] Local pilot player ready; startup menus hidden=" + hiddenMenus
                                    + (hiddenMenus == 0 ? ";alreadyHidden=1" : "") + ";origin=(" +
                                    origin.X + "," + origin.Y + "," + origin.Z + ");local=" + playerObject.transform.position, this);
                            yield break;
                        }
                    }
                }
                if (Time.realtimeSinceStartupAsDouble >= deadline)
                {
                    Debug.LogWarning("[T-FO06L] Startup menus left visible: local pilot player did not become ready within 60s.", this);
                    yield break;
                }
                yield return null;
            }
            // Failed/disposed startup must not hide the only way back to the menu.
        }

        // T-CONSOLE01: присутствие startup-меню в Bootstrap-сцене независимо от активности.
        private bool AnyStartupMenuPresent()
        {
            var bootstrapScene = SceneManager.GetSceneByPath("Assets/_Project/Scenes/BootstrapScene.unity");
            foreach (var menu in UnityEngine.Object.FindObjectsByType<ProjectC.UI.MainMenu.MainMenuWindow>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (menu.gameObject.scene == bootstrapScene) return true;
            foreach (var menu in UnityEngine.Object.FindObjectsByType<ProjectC.UI.NetworkTestMenu>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (menu.gameObject.scene == bootstrapScene) return true;
            return false;
        }

        private int CloseStartupMenus()
        {
            int hiddenMenus = 0;
            var bootstrapScene = SceneManager.GetSceneByPath("Assets/_Project/Scenes/BootstrapScene.unity");
            foreach (var menu in UnityEngine.Object.FindObjectsByType<ProjectC.UI.MainMenu.MainMenuWindow>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!menu.isActiveAndEnabled || menu.gameObject.scene != bootstrapScene) continue;
                menu.EnsureBuilt();
                menu.Hide();
                hiddenMenus++;
            }
            foreach (var menu in UnityEngine.Object.FindObjectsByType<ProjectC.UI.NetworkTestMenu>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!menu.isActiveAndEnabled || menu.gameObject.scene != bootstrapScene) continue;
                menu.Hide();
                hiddenMenus++;
            }
            // One-shot startup handoff only. Do not close gameplay/Esc/settings panels or take over cursor policy.
            return hiddenMenus;
        }

        private bool RetireLegacySceneLoadersForPilot()
        {
            int retired = 0;
            var worldManagers = UnityEngine.Object.FindObjectsByType<ProjectC.World.WorldSceneManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var worldManager in worldManagers)
            {
                if (worldManager == null) continue;
                bool alreadyRetired = worldManager.IsRetiredForGlobalPilot;
                if (!worldManager.TryRetireForGlobalPilot(out var error))
                {
                    Debug.LogError("[T-FO06L] Legacy world scene manager handoff refused: " + worldManager.name + ";" + error, this);
                    return false;
                }
                if (!alreadyRetired) retired++;
            }
            var loaders = UnityEngine.Object.FindObjectsByType<ProjectC.World.Scene.ClientSceneLoader>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var loader in loaders)
            {
                if (loader == null) continue;
                bool alreadyRetired = loader.IsRetiredForGlobalPilot;
                if (!loader.TryRetireForGlobalPilot(out var error))
                {
                    Debug.LogError("[T-FO06L] Legacy loader handoff refused: " + loader.name + ";" + error, this);
                    return false;
                }
                if (!alreadyRetired) retired++;
            }

            if (retired > 0)
                Debug.Log("[T-FO06L] Retired " + retired + " legacy scene owner(s): callbacks detached, coroutines stopped, load requests blocked for the pilot lifetime.", this);
            return true;
        }

        private static bool TryFindLoadedSceneHandle(string scenePath, out UnityEngine.SceneManagement.Scene result)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.IsValid() && scene.isLoaded && string.Equals(scene.path, scenePath, System.StringComparison.Ordinal))
                {
                    result = scene;
                    return true;
                }
            }
            result = default;
            return false;
        }

        private static bool IsExactLoadedScene(UnityEngine.SceneManagement.Scene target)
        {
            if (!target.IsValid() || !target.isLoaded) return false;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.handle == target.handle) return scene.isLoaded;
            }
            return false;
        }

        private static string DescribeScene(UnityEngine.SceneManagement.Scene scene)
        {
            if (!scene.IsValid()) return "invalid";
            return "name=" + scene.name + ",path=" + scene.path + ",handle=" + scene.handle + ",loaded=" + scene.isLoaded;
        }

        private static string DescribeLoadedScenes()
        {
            var descriptions = new System.Collections.Generic.List<string>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
                descriptions.Add(DescribeScene(SceneManager.GetSceneAt(i)));
            return string.Join("|", descriptions);
        }

        private static bool IsDontDestroyOnLoadScene(UnityEngine.SceneManagement.Scene scene)
        {
            // Unity exposes the DDOL pseudo-scene without an asset path; its name is empty in some editor/runtime versions.
            return scene.IsValid() &&
                (string.IsNullOrEmpty(scene.path) || string.Equals(scene.path, "DontDestroyOnLoad", System.StringComparison.Ordinal)) &&
                (string.IsNullOrEmpty(scene.name) || string.Equals(scene.name, "DontDestroyOnLoad", System.StringComparison.Ordinal));
        }

        private bool ValidateCatalogedDdolRoots(out string error)
        {
            error = null;
            if (_profile == null || _profile.SceneCatalog == null)
            {
                error = "profile_or_scene_catalog_missing";
                return false;
            }

            const string bootstrapPath = "Assets/_Project/Scenes/BootstrapScene.unity";
            var bootstrapScene = SceneManager.GetSceneByPath(bootstrapPath);
            if (!bootstrapScene.IsValid() || !bootstrapScene.isLoaded)
            {
                var activeScene = SceneManager.GetActiveScene();
                var managerScene = gameObject.scene;
                error = "cataloged_bootstrap_scene_not_loaded;expectedPath=" + bootstrapPath +
                    ";activePath=" + (activeScene.IsValid() ? activeScene.path : "<invalid>") +
                    ";managerScene=" + (managerScene.IsValid() ? managerScene.path : "<invalid>");
                return false;
            }

            var loadedScenesByGuid = new System.Collections.Generic.Dictionary<string, UnityEngine.SceneManagement.Scene>(System.StringComparer.Ordinal);
            var sourceSceneById = new System.Collections.Generic.Dictionary<string, string>(System.StringComparer.Ordinal);
            var entryBySourceId = new System.Collections.Generic.Dictionary<string, GlobalSceneEntry>(System.StringComparer.Ordinal);
            foreach (var scene in _profile.SceneCatalog.Data.scenes)
            {
                if (scene == null || string.IsNullOrEmpty(scene.sceneGuid) || string.IsNullOrEmpty(scene.assetPath)) continue;
                var loaded = SceneManager.GetSceneByPath(scene.assetPath);
                if (loaded.IsValid() && loaded.isLoaded) loadedScenesByGuid[scene.sceneGuid] = loaded;
            }
            foreach (var entry in _profile.SceneCatalog.Data.entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.sourceId) || string.IsNullOrEmpty(entry.sceneGuid)) continue;
                if (sourceSceneById.TryGetValue(entry.sourceId, out var previousGuid) && previousGuid != entry.sceneGuid)
                {
                    error = "catalog_source_spans_scene_guids:" + entry.sourceId;
                    return false;
                }
                sourceSceneById[entry.sourceId] = entry.sceneGuid;
                entryBySourceId[entry.sourceId] = entry;
            }

            var roots = new System.Collections.Generic.Dictionary<GameObject, UnityEngine.SceneManagement.Scene>();
            int ddolMarkerCount = 0;
            int catalogedDdolMarkerCount = 0;
            var markers = UnityEngine.Resources.FindObjectsOfTypeAll<GlobalSceneSourceMarker>();
            foreach (var marker in markers)
            {
                if (marker == null || !IsDontDestroyOnLoadScene(marker.gameObject.scene)) continue;
                ddolMarkerCount++;
                if (!sourceSceneById.TryGetValue(marker.SourceId, out var sceneGuid)) continue;
                catalogedDdolMarkerCount++;
                if (!entryBySourceId.TryGetValue(marker.SourceId, out var entry) || entry.ownership != GlobalSceneOwnership.PersistentBootstrapService)
                {
                    error = "cataloged_source_in_ddol;restoration_forbidden;sourceId=" + marker.SourceId + ";ownership=" +
                        (entry == null ? GlobalSceneOwnership.Unspecified.ToString() : entry.ownership.ToString());
                    return false;
                }
                if (!loadedScenesByGuid.TryGetValue(sceneGuid, out var targetScene))
                {
                    error = "cataloged_ddol_source_scene_not_loaded;sourceId=" + marker.SourceId + ";sceneGuid=" + sceneGuid;
                    return false;
                }

                var root = marker.transform.root.gameObject;
                if (!IsDontDestroyOnLoadScene(root.scene)) continue;
                if (roots.TryGetValue(root, out var previousScene) && previousScene != targetScene)
                {
                    error = "ddol_root_contains_multiple_cataloged_scene_guids;root=" + root.name +
                        ";firstScene=" + previousScene.path + ";secondScene=" + targetScene.path;
                    return false;
                }
                roots[root] = targetScene;
            }

            Debug.Log("[T-FO06L] Cataloged DDOL audit: markers=" + ddolMarkerCount +
                ";catalogedMarkers=" + catalogedDdolMarkerCount + ";persistentBootstrapRoots=" + roots.Count + ";restored=0", this);
            return true;
        }

        private void ShowLoadingScreen()
        {
            if (_loadingCanvas != null) return;

            using var sample = _showLoadingMarker.Auto();
            var canvasGo = new GameObject("WorldLoadingScreen");
            DontDestroyOnLoad(canvasGo);
            _loadingCanvas = canvasGo.AddComponent<Canvas>();
            _loadingCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _loadingCanvas.sortingOrder = 10000;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            // Фон
            var bgGo = new GameObject("Background");
            bgGo.transform.SetParent(canvasGo.transform, false);
            var bgImg = bgGo.AddComponent<Image>();
            bgImg.color = new Color(0f, 0f, 0f, 0.9f);
            var bgRect = bgGo.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;

            // Полоса прогресса (фон)
            var barBgGo = new GameObject("BarBackground");
            barBgGo.transform.SetParent(canvasGo.transform, false);
            var barBgImg = barBgGo.AddComponent<Image>();
            barBgImg.color = new Color(0.15f, 0.15f, 0.15f, 1f);
            var barBgRect = barBgGo.GetComponent<RectTransform>();
            barBgRect.anchorMin = new Vector2(0.5f, 0.5f);
            barBgRect.anchorMax = new Vector2(0.5f, 0.5f);
            barBgRect.anchoredPosition = new Vector2(0f, 0f);
            barBgRect.sizeDelta = new Vector2(500f, 24f);

            // Заполнение
            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(barBgGo.transform, false);
            var fillImage = fillGo.AddComponent<Image>();
            fillImage.color = new Color(0.25f, 0.55f, 0.95f, 1f);
            fillImage.raycastTarget = false;
            _loadingFill = fillImage.rectTransform;
            _loadingFill.anchorMin = Vector2.zero;
            _loadingFill.anchorMax = Vector2.up;
            _loadingFill.offsetMin = Vector2.zero;
            _loadingFill.offsetMax = Vector2.zero;
        }

        private void UpdateLoadingProgress(float progress)
        {
            if (_loadingFill == null) return;
            progress = Mathf.Clamp01(progress);
            if (_loadingFill.anchorMax.x != progress)
                _loadingFill.anchorMax = new Vector2(progress, 1f);
        }

        private void HideLoadingScreen()
        {
            if (_loadingCanvas != null)
            {
                using var sample = _hideLoadingMarker.Auto();
                Destroy(_loadingCanvas.gameObject);
                _loadingCanvas = null;
                _loadingFill = null;
            }
        }

        private void OnDestroy()
        {
            HideLoadingScreen();
            if (_activeRequestOwner == this) _activeRequestOwner = null;
            if (_startup != null && _manager != null && !_manager.IsListening)
                _startup.CancelBeforeStart();
        }
    }
}
