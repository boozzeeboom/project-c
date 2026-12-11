// CraftingStationAudio.cs (T-CRAFT-AUDIO01) — звуковое сопровождение крафт-столов.
// Каждый тип станции имеет свой звук открытия и свой рабочий цикл; завершение и отказ общие.

using System.Collections.Generic;
using ProjectC.Audio;
using UnityEngine;

namespace ProjectC.Crafting
{
    [DisallowMultipleComponent]
    public sealed class CraftingStationAudio : MonoBehaviour
    {
        private const string ResourceFolder = "Audio/Crafting/";
        private static CraftingStationAudio _instance;

        public static CraftingStationAudio Instance
        {
            get
            {
                if (_instance != null) return _instance;
                var existing = FindAnyObjectByType<CraftingStationAudio>();
                if (existing != null)
                {
                    _instance = existing;
                    return _instance;
                }
                var go = new GameObject("[CraftingStationAudio]");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<CraftingStationAudio>();
                return _instance;
            }
        }

        [Header("Громкости (F11)")]
        [Range(0f, 1f)] [SerializeField] private float _openVolume = 0.65f;
        [Range(0f, 1f)] [SerializeField] private float _loopVolume = 0.45f;
        [Range(0f, 1f)] [SerializeField] private float _doneVolume = 0.7f;

        public float OpenVolume
        {
            get => _openVolume;
            set => _openVolume = Mathf.Clamp01(value);
        }

        public float LoopVolume
        {
            get => _loopVolume;
            set
            {
                _loopVolume = Mathf.Clamp01(value);
                if (_loop != null) _loop.volume = _loopVolume;
            }
        }

        public float DoneVolume
        {
            get => _doneVolume;
            set => _doneVolume = Mathf.Clamp01(value);
        }

        private AudioSource _loop;
        private AudioSource _oneShot;
        private AudioSource _preview;

        private readonly Dictionary<StationType, AudioClip> _openClips = new Dictionary<StationType, AudioClip>();
        private readonly Dictionary<StationType, AudioClip> _workClips = new Dictionary<StationType, AudioClip>();
        private AudioClip _completeClip;
        private AudioClip _deniedClip;

        private ulong _stationNetId;
        private CraftingStationConfig _config;
        private Vector3 _stationPosition;
        private bool _hasStation;
        private CraftingJobState _lastState = CraftingJobState.Empty;
        private bool _subscribed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindAnyObjectByType<CraftingStationAudio>() != null) return;
            var go = new GameObject("[CraftingStationAudio]");
            DontDestroyOnLoad(go);
            go.AddComponent<CraftingStationAudio>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            if (transform.parent == null) DontDestroyOnLoad(gameObject);
            CreateSources();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            if (_instance == this) _instance = null;
        }

        private void Update()
        {
            if (!_subscribed) TrySubscribe();
        }

        private void CreateSources()
        {
            _loop = CreateSource("Loop", loop: true, spatial: true, maxDistance: 35f);
            _oneShot = CreateSource("OneShot", loop: false, spatial: true, maxDistance: 45f);
            _preview = CreateSource("Preview", loop: false, spatial: false, maxDistance: 0f);
        }

        private AudioSource CreateSource(string sourceName, bool loop, bool spatial, float maxDistance)
        {
            var go = new GameObject(sourceName);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = spatial ? 1f : 0f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = spatial ? 3f : 0f;
            source.maxDistance = Mathf.Max(5f, maxDistance);
            AudioMixRouting.Apply(source, AudioChannel.Sfx);
            return source;
        }

        private void TrySubscribe()
        {
            var state = CraftingClientState.Instance;
            if (state == null) return;
            state.OnSnapshotUpdated += HandleSnapshot;
            state.OnCraftingDenied += HandleDenied;
            state.OnCraftingCancelled += HandleCancelled;
            state.OnCraftingInterrupted += HandleInterrupted;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;
            var state = CraftingClientState.Instance;
            if (state != null)
            {
                state.OnSnapshotUpdated -= HandleSnapshot;
                state.OnCraftingDenied -= HandleDenied;
                state.OnCraftingCancelled -= HandleCancelled;
                state.OnCraftingInterrupted -= HandleInterrupted;
            }
            _subscribed = false;
        }

        /// <summary>Игрок открыл станцию (F). Звук зависит от типа стола и его позиции.</summary>
        public void NotifyOpened(ulong stationNetId, CraftingStationConfig config, Vector3 position)
        {
            StopLoop();
            _stationNetId = stationNetId;
            _config = config;
            _stationPosition = position;
            _hasStation = true;
            _lastState = CraftingJobState.Empty;
            PlayOneShotAtStation(ResolveOpen(_config), OpenVolume, 1f);
        }

        /// <summary>Игрок закрыл окно станции (ESC / крестик). Рабочий цикл продолжается, если крафт идёт.</summary>
        public void NotifyClosed()
        {
            if (!_hasStation) return;
            PlayOneShotAtStation(ResolveOpen(_config), OpenVolume * 0.7f, 0.94f);
        }

        private void HandleSnapshot(CraftingSnapshotDto snap)
        {
            if (_stationNetId == 0 || snap.stationNetId != _stationNetId) return;

            var state = (CraftingJobState)snap.jobState;
            switch (state)
            {
                case CraftingJobState.Empty:
                case CraftingJobState.Buffered:
                    StopLoop();
                    break;
                case CraftingJobState.InProgress:
                    EnsureLoop();
                    break;
                case CraftingJobState.Completed:
                    StopLoop();
                    if (_lastState != CraftingJobState.Completed)
                        PlayOneShotAtStation(ResolveComplete(), DoneVolume, 1f);
                    break;
            }
            _lastState = state;
        }

        private void HandleDenied(ulong stationNetId, string reason)
        {
            if (_stationNetId != 0 && stationNetId != _stationNetId) return;
            PlayOneShotAtStation(ResolveDenied(), DoneVolume, 1f);
        }

        private void HandleCancelled(ulong stationNetId)
        {
            if (_stationNetId != 0 && stationNetId != _stationNetId) return;
            StopLoop();
        }

        private void HandleInterrupted(ulong stationNetId, string reason)
        {
            if (_stationNetId != 0 && stationNetId != _stationNetId) return;
            StopLoop();
        }

        private void EnsureLoop()
        {
            if (_loop == null) return;
            var clip = ResolveWork(_config);
            if (clip == null) return;

            if (_loop.clip != clip)
            {
                _loop.Stop();
                _loop.clip = clip;
            }
            _loop.transform.position = _stationPosition;
            _loop.volume = LoopVolume;
            if (!_loop.isPlaying) _loop.Play();
        }

        private void StopLoop()
        {
            if (_loop == null) return;
            if (_loop.isPlaying) _loop.Stop();
            _loop.clip = null;
        }

        private void PlayOneShotAtStation(AudioClip clip, float volume, float pitch)
        {
            if (clip == null || _oneShot == null || volume <= 0f) return;
            if (_hasStation) _oneShot.transform.position = _stationPosition;
            _oneShot.pitch = pitch;
            _oneShot.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        // === Прослушивание из F11 ===

        public void PreviewOpen(StationType type)
        {
            if (_preview != null) _preview.PlayOneShot(ResolveOpenForType(type), OpenVolume);
        }

        public void PreviewWork(StationType type)
        {
            if (_preview != null) _preview.PlayOneShot(ResolveWorkForType(type), LoopVolume);
        }

        public void PreviewComplete()
        {
            if (_preview != null) _preview.PlayOneShot(ResolveComplete(), DoneVolume);
        }

        public void PreviewDenied()
        {
            if (_preview != null) _preview.PlayOneShot(ResolveDenied(), DoneVolume);
        }

        // === Клипы ===

        private AudioClip ResolveOpen(CraftingStationConfig config)
        {
            if (config != null && config.OpenSound != null) return config.OpenSound;
            return ResolveOpenForType(config != null ? config.StationType : StationType.CraftingTable);
        }

        private AudioClip ResolveWork(CraftingStationConfig config)
        {
            if (config != null && config.WorkLoopSound != null) return config.WorkLoopSound;
            return ResolveWorkForType(config != null ? config.StationType : StationType.CraftingTable);
        }

        private AudioClip ResolveOpenForType(StationType type)
        {
            if (_openClips.TryGetValue(type, out var cached)) return cached;
            var clip = Resources.Load<AudioClip>(ResourceFolder + "Crafting_Open_" + TypeSuffix(type));
            _openClips[type] = clip;
            return clip;
        }

        private AudioClip ResolveWorkForType(StationType type)
        {
            if (_workClips.TryGetValue(type, out var cached)) return cached;
            var clip = Resources.Load<AudioClip>(ResourceFolder + "Crafting_Work_" + TypeSuffix(type));
            _workClips[type] = clip;
            return clip;
        }

        private AudioClip ResolveComplete()
        {
            if (_completeClip == null) _completeClip = Resources.Load<AudioClip>(ResourceFolder + "Crafting_Complete");
            return _completeClip;
        }

        private AudioClip ResolveDenied()
        {
            if (_deniedClip == null) _deniedClip = Resources.Load<AudioClip>(ResourceFolder + "Crafting_Denied");
            return _deniedClip;
        }

        private static string TypeSuffix(StationType type)
        {
            switch (type)
            {
                case StationType.Forge: return "Forge";
                case StationType.Loom: return "Loom";
                case StationType.Alchemy: return "TechLab";
                case StationType.Shipyard: return "Shipyard";
                case StationType.CompanionBench: return "TechLab";
                // T-GT01: GT-станции (клипы Crafting_Open/Wire_<Suffix> добавятся на этапе станций; null-клип путь уже обрабатывает)
                case StationType.Crusher: return "Crusher";
                case StationType.Smelter: return "Smelter";
                case StationType.FormingPress: return "FormingPress";
                case StationType.Lathe: return "Lathe";
                case StationType.Wiremill: return "Wiremill";
                case StationType.Assembler: return "Assembler";
                case StationType.ChemicalReactor: return "ChemicalReactor";
                default: return "Workbench";
            }
        }
    }
}
