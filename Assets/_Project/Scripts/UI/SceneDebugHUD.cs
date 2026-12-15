using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using ProjectC.World.Scene;

namespace ProjectC.UI
{
    public class SceneDebugHUD : MonoBehaviour
    {
        [Header("UI References (auto-create if not assigned)")]
        [SerializeField] private TextMeshProUGUI gridText;
        [SerializeField] private TextMeshProUGUI playerInfoText;
        [SerializeField] private TextMeshProUGUI statsText;

        [Header("Settings")]
        [SerializeField] private bool showGridOnUpdate = true;
        [SerializeField] private int updateIntervalMs = 200;

        private float _lastUpdateTime;
        private Canvas _canvas;
        private RectTransform _panel;
        private ClientSceneLoader _clientLoader;
        private SceneRegistry _sceneRegistry;
        private GameObject _player;

        // T-PERF64: рефлексия по полям один раз, а не GetField на каждый тик (200 мс).
        private static readonly System.Reflection.FieldInfo LoadedScenesField =
            typeof(ClientSceneLoader).GetField("_loadedScenes",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        private static readonly System.Reflection.FieldInfo LoadingScenesField =
            typeof(ClientSceneLoader).GetField("_loadingScenes",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        private void Start()
        {
            // T-PERF64: в Bootstrap флаг выключен — панель не создаём и не обновляем тексты.
            if (!showGridOnUpdate)
            {
                enabled = false;
                if (gridText != null)
                {
                    if (gridText.transform.parent != null)
                    {
                        var img = gridText.transform.parent.GetComponent<Image>();
                        if (img != null) img.enabled = false;
                    }
                    gridText.enabled = false;
                    if (playerInfoText != null) playerInfoText.enabled = false;
                    if (statsText != null) statsText.enabled = false;
                }
                return;
            }

            if (gridText == null)
            {
                CreateUI();
            }

            _clientLoader = FindAnyObjectByType<ClientSceneLoader>();

            _sceneRegistry = Resources.Load<SceneRegistry>("Scene/SceneRegistry");
            if (_sceneRegistry == null)
                _sceneRegistry = Resources.Load<SceneRegistry>("SceneRegistry");

            DontDestroyOnLoad(gameObject);
        }

        /// <summary>
        /// Создать UI элементы.
        /// REFACTORED (5_3): Использует HUDManager вместо создания своего Canvas.
        /// </summary>
        private void CreateUI()
        {
            // Используем HUDManager для получения Canvas
            var hudManager = HUDManager.EnsureExists();
            _canvas = hudManager.GetOrCreateHUDCanvas();

            // Создаём панель
            var (panelObj, panelRect, panelImage) = hudManager.CreateHUDPanel(
                "SceneDebug_Panel",
                null,
                anchorMin: new Vector2(0, 1f),
                anchorMax: new Vector2(0, 1f),
                anchoredPosition: new Vector2(10, -10),
                sizeDelta: new Vector2(350, 400),
                backgroundColor: new Color(0, 0, 0, 0.7f)
            );

            _panel = panelRect;

            // Grid Text
            var gridObj = new GameObject("GridText");
            gridObj.transform.SetParent(_panel);
            var gridRt = gridObj.AddComponent<RectTransform>();
            gridRt.anchorMin = Vector2.zero;
            gridRt.anchorMax = Vector2.one;
            gridRt.sizeDelta = Vector2.zero;
            gridRt.offsetMin = new Vector2(10, -10);
            gridRt.offsetMax = new Vector2(-10, -150);

            gridText = gridObj.AddComponent<TextMeshProUGUI>();
            gridText.fontSize = 14;
            gridText.color = Color.white;
            gridText.text = "Scene Grid:\nInitializing...";

            // Player Info Text
            var playerObj = new GameObject("PlayerInfoText");
            playerObj.transform.SetParent(_panel);
            var playerRt = playerObj.AddComponent<RectTransform>();
            playerRt.anchorMin = new Vector2(0, 0);
            playerRt.anchorMax = new Vector2(1, 0);
            playerRt.sizeDelta = new Vector2(0, 60);
            playerRt.anchoredPosition = new Vector2(0, 30);

            playerInfoText = playerObj.AddComponent<TextMeshProUGUI>();
            playerInfoText.fontSize = 14;
            playerInfoText.color = Color.cyan;
            playerInfoText.text = "Player: --";

            // Stats Text
            var statsObj = new GameObject("StatsText");
            statsObj.transform.SetParent(_panel);
            var statsRt = statsObj.AddComponent<RectTransform>();
            statsRt.anchorMin = new Vector2(0, 0);
            statsRt.anchorMax = new Vector2(1, 0);
            statsRt.sizeDelta = new Vector2(0, 60);
            statsRt.anchoredPosition = new Vector2(0, 0);

            statsText = statsObj.AddComponent<TextMeshProUGUI>();
            statsText.fontSize = 12;
            statsText.color = Color.yellow;
            statsText.text = "Loaded: 0\nLoading: 0";

            // Parent к HUD Manager
            _panel.SetParent(hudManager.transform, false);
        }

        private void Update()
        {
            if (!showGridOnUpdate) return;
            if (Time.time * 1000 - _lastUpdateTime < updateIntervalMs) return;
            _lastUpdateTime = Time.time * 1000;

            UpdateGridDisplay();
            UpdatePlayerInfo();
            UpdateStats();
        }

        // T-PERF64: игрок ищется по тегу один раз и кэшируется (раньше — каждый тик ×2 места).
        private GameObject GetPlayer()
        {
            if (_player == null) _player = GameObject.FindGameObjectWithTag("Player");
            return _player;
        }

        private void UpdatePlayerInfo()
        {
            if (playerInfoText == null) return;

            var player = GetPlayer();
            string newText;
            if (player == null)
            {
                newText = "Player: NOT FOUND";
            }
            else
            {
                Vector3 pos = player.transform.position;
                var sceneId = SceneID.FromWorldPosition(pos);
                newText = $"Player: {pos.x:F0}, {pos.z:F0}\nScene: {sceneId.GridX},{sceneId.GridZ}";
            }
            if (playerInfoText.text != newText) playerInfoText.text = newText; // T-PERF64: не грязнить канвас впустую
        }

        private void UpdateGridDisplay()
        {
            if (gridText == null || _sceneRegistry == null) return;

            int cols = _sceneRegistry.GridColumns;
            int rows = _sceneRegistry.GridRows;
            var loadedSet = GetLoadedScenes();

            string grid = "=== SCENE GRID ===\n";
            grid += $"+{new string('-', cols * 4)}+\n";

            for (int z = rows - 1; z >= 0; z--)
            {
                grid += "|";
                for (int x = 0; x < cols; x++)
                {
                    var id = new SceneID(x, z);
                    bool isLoaded = loadedSet != null && loadedSet.Contains(id);
                    string cell = isLoaded ? "[X]" : "[ ]";
                    grid += cell;
                }
                grid += "|\n";
            }

            grid += $"+{new string('-', cols * 4)}+\n";
            if (gridText.text != grid) gridText.text = grid; // T-PERF64
        }

        private void UpdateStats()
        {
            if (statsText == null) return;

            var loadedSet = GetLoadedScenes();
            var loadingSet = GetLoadingScenes();

            int loaded = loadedSet?.Count ?? 0;
            int loading = loadingSet?.Count ?? 0;

            string playerScene = "unknown";
            var player = GetPlayer();
            if (player != null)
            {
                var sid = SceneID.FromWorldPosition(player.transform.position);
                playerScene = $"{sid.GridX},{sid.GridZ}";
            }

            string newStats = $"Player Scene: {playerScene}\nLoaded: {loaded}  Loading: {loading}";
            if (statsText.text != newStats) statsText.text = newStats; // T-PERF64
        }

        private HashSet<SceneID> GetLoadedScenes()
        {
            if (_clientLoader == null) return null;
            return LoadedScenesField?.GetValue(_clientLoader) as HashSet<SceneID>;
        }

        private HashSet<SceneID> GetLoadingScenes()
        {
            if (_clientLoader == null) return null;
            return LoadingScenesField?.GetValue(_clientLoader) as HashSet<SceneID>;
        }
    }
}