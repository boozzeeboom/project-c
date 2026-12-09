using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using ProjectC.Player;

namespace ProjectC.World
{
    [Serializable]
    public struct HouseDiscoveryEntry
    {
        public string houseId;
        public int number;
        public string chunkId;
        public string city;
        public Vector3 worldPos;
        public double utcSeconds;
    }

    /// <summary>
    /// Discovery домов: открывает дома при подходе (15 м) и запоминает per-player.
    /// </summary>
    [DisallowMultipleComponent]
    public class HouseDiscovery : MonoBehaviour
    {
        public static HouseDiscovery Instance { get; private set; }

        public static void EnsureExists()
        {
            if (Instance != null || !Application.isPlaying) return;
            var go = new GameObject("HouseDiscovery");
            DontDestroyOnLoad(go);
            go.AddComponent<HouseDiscovery>();
        }

        [Header("Discovery")]
        [SerializeField] private float _discoveryRadius = 15f;

        [Header("Сейв")]
        [SerializeField] private float _saveIntervalSeconds = 30f;

        private readonly List<HouseDiscoveryEntry> _discovered = new List<HouseDiscoveryEntry>();

        // T-PERF06/7 (замер J): CheckDiscovery идёт каждые 0.5 с и каждый раз звал
        // FindObjectsByType<HouseMarker> (362 маркера = 2.9 КБ массива) плюс O(n)-поиск
        // по уже открытым. Кэш маркеров живёт 5 с, состав открытых — в HashSet.
        private readonly HashSet<string> _discoveredIds = new HashSet<string>();
        private HouseMarker[] _markerCache;
        private Vector3[] _markerPositions;
        private int _markerSceneCount = -1;
        private int _markerCacheFrame = -1;
        private const int MarkerCacheTtlFrames = 600;
        private bool _loaded;
        private ulong _clientId;
        private bool _dirty;
        private float _lastSaveTime;
        private float _lastCheckTime;
        private NetworkPlayer _cachedLocalPlayer;
        private const float CheckInterval = 0.5f;

        public IReadOnlyList<HouseDiscoveryEntry> Discovered => _discovered;
        public int Count => _discovered.Count;

        /// <summary>
        /// Маркеры домов с кэшем: полный поиск на каждый CheckDiscovery — 2.9 КБ/вызов.
        /// T-PERF40: без сортировки (FindObjectsSortMode.None); дубли houseId сохраняются,
        /// иначе подход к дому с повторяющимся id перестал бы открывать его.
        /// T-PERF41: кэшируем мировые позиции в плоский массив Vector3[] (со сдвигом в ApplyRebaseTranslation)
        /// и пересобираем только при смене набора сцен, без чтения m.MapPosition у 2 431 домов каждые 0.5 с.
        /// </summary>
        private HouseMarker[] GetMarkers()
        {
            int sceneCount = UnityEngine.SceneManagement.SceneManager.sceneCount;
            if (_markerCache != null && _markerPositions != null &&
                _markerSceneCount == sceneCount &&
                (_markerCache.Length == 0 || _markerCache[0] != null))
            {
                return _markerCache;
            }

            _markerCache = FindObjectsByType<HouseMarker>(FindObjectsSortMode.None);
            _markerPositions = new Vector3[_markerCache.Length];
            for (int i = 0; i < _markerCache.Length; i++)
            {
                var m = _markerCache[i];
                _markerPositions[i] = m != null ? m.MapPosition : new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            }
            _markerSceneCount = sceneCount;
            _markerCacheFrame = Time.frameCount;
            return _markerCache;
        }

        public static event Action<HouseDiscoveryEntry> OnHouseDiscovered;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            if (transform.parent == null && Application.isPlaying)
                DontDestroyOnLoad(gameObject);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            EnsureLoaded();

            float now = Time.unscaledTime;
            if (now - _lastCheckTime >= CheckInterval)
            {
                _lastCheckTime = now;
                CheckDiscovery();
            }

            if (_dirty && now - _lastSaveTime >= _saveIntervalSeconds)
                Save();
        }

        private void OnApplicationQuit()
        {
            if (_dirty) Save();
        }

        private void EnsureLoaded()
        {
            if (_loaded) return;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) return;
            _clientId = nm.LocalClientId;
            _loaded = true;
            _lastSaveTime = Time.unscaledTime;

            if (HouseDiscoveryStore.TryLoad(_clientId, out var data))
            {
                var markerMap = new Dictionary<string, HouseMarker>();
                foreach (var mm in GetMarkers())
                    if (mm != null && !string.IsNullOrEmpty(mm.houseId) && !markerMap.ContainsKey(mm.houseId))
                        markerMap[mm.houseId] = mm;

                _discovered.Clear();
                _discoveredIds.Clear();
                int skipped = 0;
                foreach (var d in data.houses)
                {
                    if (string.IsNullOrEmpty(d.houseId)) { skipped++; continue; }
                    if (!markerMap.TryGetValue(d.houseId, out var mk)) { skipped++; continue; }
                    _discovered.Add(new HouseDiscoveryEntry
                    {
                        houseId = d.houseId,
                        number = d.number,
                        chunkId = d.chunkId,
                        city = d.city,
                        worldPos = mk.MapPosition,
                        utcSeconds = d.utc,
                    });
                    _discoveredIds.Add(d.houseId);
                }
                
            }
        }

        private void CheckDiscovery()
        {
            if (!_loaded) return;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) return;

            NetworkPlayer localPlayer = _cachedLocalPlayer;
            if (localPlayer == null || !localPlayer.IsSpawned || !localPlayer.IsOwner)
            {
                localPlayer = null;
                var players = nm.SpawnManager?.PlayerObjects;
                if (players != null)
                {
                    for (int i = 0; i < players.Count; i++)
                    {
                        var no = players[i];
                        if (no == null) continue;
                        if (no.TryGetComponent(out NetworkPlayer np) && np.IsOwner) { localPlayer = np; break; }
                    }
                }
                _cachedLocalPlayer = localPlayer;
            }
            if (localPlayer == null) return;

            Vector3 pos = localPlayer.transform.position;

            var markers = GetMarkers();
            
            
            

            float radiusSqr = _discoveryRadius * _discoveryRadius;
            var positions = _markerPositions;
            if (positions == null) return;
            int count = markers.Length;
            for (int i = 0; i < count; i++)
            {
                Vector3 mp = positions[i];
                float dx = pos.x - mp.x;
                float dy = pos.y - mp.y;
                float dz = pos.z - mp.z;
                if (dx * dx + dy * dy + dz * dz <= radiusSqr)
                {
                    var m = markers[i];
                    if (m == null) continue;
                    if (_discoveredIds.Contains(m.houseId)) continue;

                    var entry = new HouseDiscoveryEntry
                    {
                        houseId = m.houseId,
                        number = m.number,
                        chunkId = m.chunkId,
                        city = m.city,
                        worldPos = mp,
                        utcSeconds = ChartTrackRecorder.NowUtcSeconds(),
                    };
                    _discovered.Add(entry);
                    _discoveredIds.Add(entry.houseId);
                    _dirty = true;
                    OnHouseDiscovered?.Invoke(entry);
                    
                }
            }
        }

        public void Save()
        {
            if (!_loaded) return;
            var data = new HouseDiscoveryData();
            foreach (var e in _discovered)
            {
                data.houses.Add(new HouseDiscoveryDto
                {
                    houseId = e.houseId,
                    number = e.number,
                    chunkId = e.chunkId,
                    city = e.city,
                    x = e.worldPos.x,
                    y = e.worldPos.y,
                    z = e.worldPos.z,
                    utc = e.utcSeconds,
                });
            }
            HouseDiscoveryStore.Save(_clientId, data);
            _dirty = false;
            _lastSaveTime = Time.unscaledTime;
        }

        public int ApplyRebaseTranslation(Vector3 translation)
        {
            if (_markerPositions != null)
            {
                for (int i = 0; i < _markerPositions.Length; i++)
                    _markerPositions[i] += translation;
            }
            for (int i = 0; i < _discovered.Count; i++)
            {
                var e = _discovered[i];
                e.worldPos += translation;
                _discovered[i] = e;
            }
            return _discovered.Count;
        }

        public bool IsDiscovered(string houseId)
        {
            return !string.IsNullOrEmpty(houseId) && _discoveredIds.Contains(houseId);
        }
    }
}
