using System.Collections;
using System.Collections.Generic;
using ProjectC.Player;
using ProjectC.Ship;
using Unity.Profiling;
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// T-SOUND13: очень дальний металл. Два независимых банка:
    ///  • город/фермы — скрипы конструкций, стоны крыш, натяжение тросов;
    ///  • корабли — гул корпуса, стыковочные скрипы, лязг обшивки.
    ///
    /// Источники ставятся у реальных якорей (город/фермы) или у ближайших кораблей
    /// из <see cref="SplineWindZone.AllShips"/>. Всё проходит через low-pass и звучит
    /// тихо: это фон «где-то там», а не событие рядом с игроком.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DistantMetalAudio : MonoBehaviour
    {
        private const string CityFolder = "Audio/Ambience/Metal/City";
        private const string ShipFolder = "Audio/Ambience/Metal/Ships";
        private const int PoolSize = 8;
        private const int HistorySize = 8;
        private static readonly ProfilerMarker _cityBankMarker = new("Audio.Metal.LoadCityBank");
        private static readonly ProfilerMarker _shipBankMarker = new("Audio.Metal.LoadShipBank");
        private static readonly ProfilerMarker _poolMarker = new("Audio.Metal.BuildPoolBatch");
        private static readonly ProfilerMarker _cityPlayMarker = new("Audio.World.Play.MetalCity");
        private static readonly ProfilerMarker _shipPlayMarker = new("Audio.World.Play.MetalShip");

        [SerializeField] private float _cityIntervalMin = 5f;
        [SerializeField] private float _cityIntervalMax = 14f;
        [SerializeField] private float _shipIntervalMin = 6f;
        [SerializeField] private float _shipIntervalMax = 16f;
        [SerializeField] private float _cityHearDistance = 700f;
        [SerializeField] private float _shipHearDistance = 900f;
        [SerializeField] private float _cityBaseVolume = 0.28f;
        [SerializeField] private float _shipBaseVolume = 0.32f;
        [SerializeField] private float _minShipDistance = 45f;

        private AudioClip[] _cityClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _shipClips = System.Array.Empty<AudioClip>();
        private Transform[] _cityAnchors = System.Array.Empty<Transform>();
        private readonly List<AudioClip> _cityHistory = new List<AudioClip>(HistorySize);
        private readonly List<AudioClip> _shipHistory = new List<AudioClip>(HistorySize);

        private AudioSource[] _sources = System.Array.Empty<AudioSource>();
        private AudioLowPassFilter[] _filters = System.Array.Empty<AudioLowPassFilter>();
        private int _cursor;
        private float _master = 1f;
        private float _cityVolume = 1f;
        private float _shipVolume = 1f;
        private float _night;
        private float _nightTarget;
        private float _nextCity;
        private float _nextShip;
        private int _activeShips;
        private bool _built;

        public int CityClipCount => _cityClips.Length;
        public int ShipClipCount => _shipClips.Length;
        public int AnchorCount => _cityAnchors.Length;
        public int ActiveShipCount => _activeShips;

        /// <summary>0 — день, 1 — ночь: металл реже и тише, но не исчезает.</summary>
        public float NightFactor
        {
            get => _night;
            set => _nightTarget = Mathf.Clamp01(value);
        }

        /// <summary>Множитель громкости городского/фермерского металла (F11).</summary>
        public float CityVolume
        {
            get => _cityVolume;
            set => _cityVolume = Mathf.Max(0f, value);
        }

        /// <summary>Множитель громкости корабельного металла (F11).</summary>
        public float ShipVolume
        {
            get => _shipVolume;
            set => _shipVolume = Mathf.Max(0f, value);
        }

        public float Master
        {
            get => _master;
            set => _master = Mathf.Max(0f, value);
        }

        public void Initialize(Transform[] cityAnchors, float master)
        {
            _master = Mathf.Max(0f, master);
            _cityAnchors = cityAnchors ?? System.Array.Empty<Transform>();
        }

        internal IEnumerator BuildBanksAndSources()
        {
            yield return null;
            if (this == null) yield break;
            // T-PERF70: Resources.LoadAll грузил 24 клипа разом и давал спайки ~259 мс
            // (f498/499). Грузим парами через Resources.LoadAsync (имя файлов строго
            // Amb_Metal_*_NN без пропусков) и сразу запускаем LoadAudioData() для каждого
            // клипа, чтобы первый PlayOneShot не читал сжатые данные синхронно.
            var city = new List<AudioClip>(24);
            yield return LoadBankRoutine(CityFolder, "Amb_Metal_City", 32, city, _cityBankMarker);
            if (this == null) yield break;
            _cityClips = city.ToArray();

            yield return null;
            if (this == null) yield break;
            var ships = new List<AudioClip>(24);
            yield return LoadBankRoutine(ShipFolder, "Amb_Metal_Ship", 32, ships, _shipBankMarker);
            if (this == null) yield break;
            _shipClips = ships.ToArray();

            _sources = new AudioSource[PoolSize];
            _filters = new AudioLowPassFilter[PoolSize];
            const int sourcesPerFrame = 2;
            for (int start = 0; start < PoolSize; start += sourcesPerFrame)
            {
                yield return null;
                if (this == null) yield break;
                using (_poolMarker.Auto())
                {
                    int end = Mathf.Min(start + sourcesPerFrame, PoolSize);
                    for (int index = start; index < end; index++) CreateSource(index);
                }
            }

            _nextCity = Time.time + Random.Range(2f, 7f);
            _nextShip = Time.time + Random.Range(3f, 9f);
            _built = true;
        }

        public void Tick(Vector3 listenerPosition, float deltaTime)
        {
            _night = Mathf.MoveTowards(_night, _nightTarget, deltaTime * 0.3f);
            if (!_built || _master <= 0.001f) return;

            if (_cityVolume > 0.001f && Time.time >= _nextCity)
            {
                float interval = Random.Range(_cityIntervalMin, _cityIntervalMax) * Mathf.Lerp(1f, 1.8f, _night);
                _nextCity = Time.time + interval;
                PlayCity(listenerPosition);
            }

            if (_shipVolume > 0.001f && Time.time >= _nextShip)
            {
                float interval = Random.Range(_shipIntervalMin, _shipIntervalMax) * Mathf.Lerp(1f, 1.7f, _night);
                _nextShip = Time.time + interval;
                PlayShip(listenerPosition);
            }
        }

        private void PlayCity(Vector3 listenerPosition)
        {
            if (_cityClips.Length == 0 || _cityAnchors.Length == 0) return;

            Transform anchor = PickNearestAnchor(listenerPosition);
            if (anchor == null) return;

            float distance = Vector3.Distance(anchor.position, listenerPosition);
            if (distance > _cityHearDistance) return;

            AudioClip clip = Pick(_cityClips, _cityHistory);
            if (clip == null) return;

            // «Где-то там»: источник в стороне от игрока, а не у него под ногами.
            Vector3 position = anchor.position + RandomOffset(18f, 55f);
            position.y += Random.Range(2f, 9f);
            float falloff = 1f - 0.55f * Mathf.Clamp01(distance / Mathf.Max(1f, _cityHearDistance));
            float volume = _cityBaseVolume * _cityVolume * _master * falloff * Mathf.Lerp(1f, 0.75f, _night);

            using (_cityPlayMarker.Auto())
                Play(position, clip, Mathf.Clamp01(volume), Random.Range(0.88f, 1.04f), Random.Range(900f, 1500f));
        }

        private void PlayShip(Vector3 listenerPosition)
        {
            if (_shipClips.Length == 0) return;

            ShipController ship = PickShip(listenerPosition);
            _activeShips = ship != null ? 1 : 0;
            if (ship == null) return;

            AudioClip clip = Pick(_shipClips, _shipHistory);
            if (clip == null) return;

            Vector3 position = ship.transform.position + Vector3.up * 1.8f;
            float distance = Vector3.Distance(position, listenerPosition);
            float falloff = 1f - 0.6f * Mathf.Clamp01(distance / Mathf.Max(1f, _shipHearDistance));
            float volume = _shipBaseVolume * _shipVolume * _master * falloff * Mathf.Lerp(1f, 0.7f, _night);

            using (_shipPlayMarker.Auto())
                Play(position, clip, Mathf.Clamp01(volume), Random.Range(0.82f, 0.98f), Random.Range(700f, 1300f));
        }

        private Transform PickNearestAnchor(Vector3 listenerPosition)
        {
            Transform best = null;
            float bestSqr = _cityHearDistance * _cityHearDistance;
            for (int i = 0; i < _cityAnchors.Length; i++)
            {
                Transform anchor = _cityAnchors[i];
                if (anchor == null) continue;
                float sqr = (anchor.position - listenerPosition).sqrMagnitude;
                if (sqr >= bestSqr) continue;
                best = anchor;
                bestSqr = sqr;
            }
            return best;
        }

        private ShipController PickShip(Vector3 listenerPosition)
        {
            ShipController best = null;
            float bestSqr = _shipHearDistance * _shipHearDistance;
            float minSqr = _minShipDistance * _minShipDistance;

            foreach (ShipController ship in SplineWindZone.AllShips)
            {
                if (ship == null) continue;
                float sqr = Vector3.SqrMagnitude(ship.transform.position - listenerPosition);
                if (sqr < minSqr || sqr >= bestSqr) continue;
                best = ship;
                bestSqr = sqr;
            }
            return best;
        }

        private void Play(Vector3 position, AudioClip clip, float volume, float pitch, float cutoff)
        {
            if (volume <= 0f || !WorldOneShotBudget.TryReserve(clip)) return;

            int index = -1;
            for (int i = 0; i < _sources.Length; i++)
            {
                if (_sources[i] != null && !_sources[i].isPlaying)
                {
                    index = i;
                    break;
                }
            }
            if (index < 0)
            {
                index = _cursor++ % _sources.Length;
                if (_sources[index] == null) return;
                _sources[index].Stop();
            }

            AudioSource source = _sources[index];
            source.transform.position = position;
            source.pitch = pitch;
            AudioLowPassFilter filter = _filters[index];
            if (filter != null) filter.cutoffFrequency = cutoff;
            source.PlayOneShot(clip, volume);
        }

        private void CreateSource(int index)
        {
            var go = new GameObject("MetalFar_" + index.ToString("00"));
            go.transform.SetParent(transform, false);

            var source = go.AddComponent<AudioSource>();
            AudioMixRouting.Apply(source, AudioChannel.Sfx);
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 35f;
            source.maxDistance = 900f;
            source.volume = 1f;
            source.priority = 120;
            _sources[index] = source;

            var filter = go.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = 1200f;
            filter.lowpassResonanceQ = 0.7f;
            _filters[index] = filter;
        }

        private static AudioClip Pick(AudioClip[] bank, List<AudioClip> history)
        {
            if (bank == null || bank.Length == 0) return null;
            if (bank.Length == 1) return bank[0];

            AudioClip picked = null;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                AudioClip candidate = bank[Random.Range(0, bank.Length)];
                if (candidate == null || history.Contains(candidate)) continue;
                picked = candidate;
                break;
            }

            if (picked == null)
            {
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    picked = bank[Random.Range(0, bank.Length)];
                    if (picked != null) break;
                }
            }
            if (picked == null) return null;

            history.Add(picked);
            if (history.Count > HistorySize) history.RemoveAt(0);
            return picked;
        }

        /// <summary>
        /// T-PERF70: по 2 клипа за кадр (Resources.LoadAsync параллельно) вместо LoadAll.
        /// T-PERF42: клипы металла импортированы как Compressed In Memory с
        /// preloadAudioData = 0, поэтому сразу зовём LoadAudioData() — сжатые данные
        /// догружаются в фоне и первый PlayOneShot не делает SyncRequest.
        /// </summary>
        private IEnumerator LoadBankRoutine(string folder, string filePrefix, int maxCount,
            List<AudioClip> result, ProfilerMarker marker)
        {
            const int batchSize = 2;
            result.Clear();
            for (int number = 1; number <= maxCount; number += batchSize)
            {
                ResourceRequest r0, r1;
                using (marker.Auto())
                {
                    string path0 = $"{folder}/{filePrefix}_{number:D2}";
                    r0 = Resources.LoadAsync<AudioClip>(path0);
                    r1 = number + 1 <= maxCount
                        ? Resources.LoadAsync<AudioClip>($"{folder}/{filePrefix}_{(number + 1):D2}")
                        : null;
                }
                bool done = false;
                while (!done)
                {
                    if (this == null) yield break;
                    done = r0.isDone && (r1 == null || r1.isDone);
                    if (!done) yield return null;
                }
                if (this == null) yield break;
                if (!(r0.asset is AudioClip clip0)) break; // имена непрерывны 01..N
                if (!clip0.preloadAudioData) clip0.LoadAudioData();
                result.Add(clip0);
                if (r1 == null) break;
                if (!(r1.asset is AudioClip clip1)) break;
                if (!clip1.preloadAudioData) clip1.LoadAudioData();
                result.Add(clip1);
            }
        }

        private static Vector3 RandomOffset(float min, float max)
        {
            float angle = Random.value * Mathf.PI * 2f;
            float radius = Random.Range(min, Mathf.Max(min + 1f, max));
            return new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
        }
    }
}
