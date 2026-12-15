// Project C: T-PERF64 — дистанционный гейт станционных аудио (обобщение паттерна SteamworksAudioDirector).
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World
{
    /// <summary>
    /// Станционные классы аудио (LifeSupport/DockCrane/Water*/WindTurbine/AirPurifier/VeilFactory/
    /// SatelliteDish) раньше запускали все петли безусловно в OnEnable: ~175 голосов играли всегда,
    /// дистанция резала только громкость в DSP, но не голос. Директор держит источники выключенными
    /// у дальних сооружений (enabled=false + Stop, как SteamworksAmbientAudio.SetAudible) и включает
    /// при приближении с гистерезисом. Радиусы выводятся из maxDistance источников (+8 / +40 м).
    /// Классы регистрируются сами (Register в OnEnable/Start, Unregister в OnDisable).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StationAudioDirector : MonoBehaviour
    {
        private sealed class Entry
        {
            public MonoBehaviour owner;
            public Transform root;
            public AudioSource[] sources;
            public float nearSqr;
            public float farSqr;
            public bool audible = true;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly Dictionary<MonoBehaviour, Entry> _byOwner = new Dictionary<MonoBehaviour, Entry>();
        private int _cursor;
        private float _timer;

        public static StationAudioDirector Instance { get; private set; }

        public static void EnsureExists()
        {
            if (Instance != null) return;
            var go = new GameObject("StationAudioDirector");
            go.hideFlags = HideFlags.HideAndDontSave;
            Object.DontDestroyOnLoad(go);
            go.AddComponent<StationAudioDirector>();
        }

        /// <summary>Регистрация станционного аудио; повторный вызов для того же владельца игнорируется.</summary>
        public static void Register(MonoBehaviour owner, Transform root, AudioSource[] sources)
        {
            if (owner == null || root == null || sources == null || sources.Length == 0) return;
            EnsureExists();
            Instance.RegisterInternal(owner, root, sources);
        }

        public static void Unregister(MonoBehaviour owner)
        {
            if (Instance == null || owner == null) return;
            Instance.UnregisterInternal(owner);
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void RegisterInternal(MonoBehaviour owner, Transform root, AudioSource[] sources)
        {
            if (_byOwner.ContainsKey(owner)) return;

            float maxDistance = 0f;
            for (int i = 0; i < sources.Length; i++)
                if (sources[i] != null) maxDistance = Mathf.Max(maxDistance, sources[i].maxDistance);
            if (maxDistance < 10f) maxDistance = 40f;

            float near = maxDistance + 8f;
            float far = near + 40f;
            var entry = new Entry
            {
                owner = owner,
                root = root,
                sources = sources,
                nearSqr = near * near,
                farSqr = far * far,
                audible = true,
            };
            _byOwner.Add(owner, entry);
            _entries.Add(entry);
        }

        private void UnregisterInternal(MonoBehaviour owner)
        {
            if (!_byOwner.TryGetValue(owner, out var entry)) return;
            // T-PERF65/68: владелец выключился — только поднимаем enabled БЕЗ Play():
            // на teardown иерархия умирает, Play() давал 151 LogError "disabled audio source".
            // Петли возобновят сами классы по своим гардам при повторном enable.
            var sources = entry.sources;
            for (int i = 0; i < sources.Length; i++)
                if (sources[i] != null) sources[i].enabled = true;
            _byOwner.Remove(owner);
            _entries.Remove(entry);
        }

        private void Update()
        {
            // Срез по курсору: каждый источник переоценивается ~раз в 0.6 с, без сканов в кадре.
            _timer -= Time.unscaledDeltaTime;
            if (_timer > 0f || _entries.Count == 0) return;
            _timer = 0.1f;

            var cams = GameplayCameraProvider.GameCameras;
            if (cams.Count == 0) return; // меню/нет камер — fail-open, ничего не трогаем

            int n = System.Math.Min(24, _entries.Count);
            for (int k = 0; k < n; k++)
            {
                if (_cursor >= _entries.Count) _cursor = 0;
                var entry = _entries[_cursor++];
                if (entry.root == null)
                {
                    _byOwner.Remove(entry.owner);
                    _entries.Remove(entry);
                    _cursor--;
                    continue;
                }

                Vector3 p = entry.root.position;
                float best = float.MaxValue;
                for (int c = 0; c < cams.Count; c++)
                {
                    if (cams[c] == null) continue;
                    float d = (cams[c].transform.position - p).sqrMagnitude;
                    if (d < best) best = d;
                }
                if (best == float.MaxValue) continue;

                bool want = entry.audible ? best <= entry.farSqr : best <= entry.nearSqr;
                if (want != entry.audible) SetAudible(entry, want);
            }
        }

        private static void SetAudible(Entry entry, bool audible)
        {
            entry.audible = audible;
            var sources = entry.sources;
            for (int i = 0; i < sources.Length; i++)
            {
                var source = sources[i];
                if (source == null) continue;
                if (audible)
                {
                    source.enabled = true;
                    if (source.loop && source.clip != null && !source.isPlaying) source.Play();
                }
                else
                {
                    source.enabled = false;
                    source.Stop();
                }
            }
        }
    }
}
