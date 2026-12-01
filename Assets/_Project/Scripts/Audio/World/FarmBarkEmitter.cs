using System.Collections.Generic;
using ProjectC.World.NpcPrimum;
using Unity.Profiling;
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// T-SOUND10: разговоры в фермерских поселениях. Каждая ферма — свой набор банков
    /// (тематические реплики + общий «жизнь над облаками»), свой язык и своя громкость.
    ///
    /// T-SOUND11: если у фермы нет живых NPC (толпа пока только в городе), голос не звучит
    /// «в воздухе» рядом с игроком. Он ставится у ближайшего здания фермы и проходит через
    /// low-pass — как разговор за стеной/из дома. Напрямую, без приглушения, голос звучит
    /// только у реального NPC.
    /// </summary>
    public sealed class FarmBarkSite
    {
        public string Name;
        public Transform Anchor;
        public Transform[] Homes = System.Array.Empty<Transform>();
        public BarkBank[] Day;
        public BarkBank[] Night;
        public float Radius = 70f;
        public float IntervalMin = 4f;
        public float IntervalMax = 11f;
        public float Volume = 1f;

        internal float Next;
        internal AudioClip Last;

        public bool HasClips => HasAny(Day) || HasAny(Night);

        internal static bool HasAny(BarkBank[] banks)
        {
            if (banks == null) return false;
            for (int i = 0; i < banks.Length; i++)
            {
                if (banks[i].HasClips) return true;
            }
            return false;
        }
    }

    [DisallowMultipleComponent]
    public sealed class FarmBarkEmitter : MonoBehaviour
    {
        private const float HearDistance = 165f;
        private const int NpcScanLimit = 4000;
        private const int PoolSize = 10;
        private static readonly ProfilerMarker _playMarker = new("Audio.World.Play.FarmBark");

        private FarmBarkSite[] _sites = System.Array.Empty<FarmBarkSite>();
        private AudioSource[] _sources = System.Array.Empty<AudioSource>();
        private AudioLowPassFilter[] _filters = System.Array.Empty<AudioLowPassFilter>();
        private int _cursor;
        private float _master = 1f;
        private float _volume = 1f;
        private float _night;
        private float _nightTarget;
        private int _active;

        public int FarmCount => _sites.Length;
        public int ActiveCount => _active;

        public float NightFactor
        {
            get => _night;
            set => _nightTarget = Mathf.Clamp01(value);
        }

        public float Volume
        {
            get => _volume;
            set => _volume = Mathf.Max(0f, value);
        }

        public float Master
        {
            get => _master;
            set => _master = Mathf.Max(0f, value);
        }

        public void Initialize(List<FarmBarkSite> sites, float master)
        {
            _master = Mathf.Max(0f, master);
            _sites = sites != null ? sites.ToArray() : System.Array.Empty<FarmBarkSite>();
            for (int i = 0; i < _sites.Length; i++)
            {
                _sites[i].Next = Time.time + Random.Range(2f, 9f);
            }
            CreatePool();
        }

        private void CreatePool()
        {
            _sources = new AudioSource[PoolSize];
            _filters = new AudioLowPassFilter[PoolSize];

            for (int i = 0; i < PoolSize; i++)
            {
                var go = new GameObject("FarmVoice_" + i.ToString("00"));
                go.transform.SetParent(transform, false);

                var source = go.AddComponent<AudioSource>();
                AudioMixRouting.Apply(source, AudioChannel.Voice);
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 1f;
                source.dopplerLevel = 0f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 5f;
                source.maxDistance = 150f;
                source.volume = 1f;
                source.priority = 96;
                _sources[i] = source;

                var filter = go.AddComponent<AudioLowPassFilter>();
                filter.cutoffFrequency = 22000f;
                filter.lowpassResonanceQ = 0.8f;
                _filters[i] = filter;
            }
        }

        public void Tick(Vector3 listenerPosition, float deltaTime)
        {
            _night = Mathf.MoveTowards(_night, _nightTarget, deltaTime * 0.3f);
            _active = 0;
            if (_sites.Length == 0 || _sources.Length == 0 || _volume <= 0.001f || _master <= 0.001f) return;

            float hearSqr = HearDistance * HearDistance;
            for (int i = 0; i < _sites.Length; i++)
            {
                FarmBarkSite site = _sites[i];
                if (site == null || site.Anchor == null || !site.HasClips) continue;

                Vector3 anchor = site.Anchor.position;
                float sqr = (anchor - listenerPosition).sqrMagnitude;
                if (sqr > hearSqr) continue;
                _active++;

                site.Next -= deltaTime;
                if (site.Next > 0f) continue;
                site.Next = Random.Range(site.IntervalMin, site.IntervalMax) * Mathf.Lerp(1f, 2.2f, _night);

                AudioClip clip = PickClip(site, _night);
                if (clip == null) continue;

                bool direct = TryPickNpc(site, out Vector3 position);
                if (!direct)
                {
                    if (!TryPickHome(site, listenerPosition, out position))
                    {
                        // Нет ни NPC, ни зданий рядом: не подсовываем голос «в воздухе» у игрока.
                        if (Vector3.Distance(listenerPosition, anchor) < 22f)
                        {
                            site.Next = 5f;
                            continue;
                        }
                        position = anchor + RandomOffset(18f, 42f);
                    }
                }

                float distance = Mathf.Sqrt(sqr);
                float falloff = 1f - Mathf.Clamp01((distance - site.Radius) /
                                                    Mathf.Max(1f, HearDistance - site.Radius));
                float nightScale = Mathf.Lerp(1f, 0.5f, _night);
                float baseVolume = direct ? Random.Range(0.5f, 0.72f) : Random.Range(0.3f, 0.45f);

                float volume = Mathf.Clamp01(baseVolume * site.Volume * _volume * _master * falloff * nightScale);
                float pitch = direct
                    ? (_night >= 0.5f ? Random.Range(0.86f, 0.97f) : Random.Range(0.92f, 1.08f))
                    : (_night >= 0.5f ? Random.Range(0.84f, 0.94f) : Random.Range(0.9f, 1.0f));

                Play(position + Vector3.up * (direct ? 1.6f : Random.Range(1.8f, 3.2f)),
                    clip, volume, pitch, muffled: !direct);
            }
        }

        private void Play(Vector3 position, AudioClip clip, float volume, float pitch, bool muffled)
        {
            if (_sources.Length == 0 || volume <= 0f || !WorldOneShotBudget.TryReserve(clip)) return;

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
            source.maxDistance = muffled ? 135f : 165f;

            AudioLowPassFilter filter = _filters[index];
            if (filter != null)
            {
                filter.cutoffFrequency = muffled ? Random.Range(700f, 1100f) : 22000f;
            }

            using (_playMarker.Auto()) source.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        /// <summary>Живой NPC у фермы: голос звучит напрямую, без «домашнего» фильтра.</summary>
        private bool TryPickNpc(FarmBarkSite site, out Vector3 position)
        {
            position = Vector3.zero;
            Vector3 anchor = site.Anchor.position;
            float sqrRadius = site.Radius * site.Radius;

            // T-FARM-NPC01: NPC ферм живут в своих директорах (PrimumNpcCrowdDirector.Instances).
            // Раньше брался один FindAnyObjectByType — после появления ферм он мог вернуть
            // городского директора, и фермерские голоса всегда падали на «из здания».
            var directors = PrimumNpcCrowdDirector.Instances;
            for (int d = 0; d < directors.Count; d++)
            {
                var crowd = directors[d];
                if (crowd == null) continue;

                var npcs = crowd.Npcs;
                int count = npcs != null ? Mathf.Min(npcs.Count, NpcScanLimit) : 0;
                if (count == 0) continue;

                int start = Random.Range(0, count);
                for (int i = 0; i < count; i++)
                {
                    PrimumCrowdNpc npc = npcs[(start + i) % count];
                    if (npc == null || !npc.isActiveAndEnabled) continue;
                    Vector3 npcPosition = npc.transform.position;
                    if ((npcPosition - anchor).sqrMagnitude > sqrRadius) continue;
                    position = npcPosition;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Здание фермы: голос «за стеной», приглушённый.</summary>
        private static bool TryPickHome(FarmBarkSite site, Vector3 listener, out Vector3 position)
        {
            position = Vector3.zero;
            Transform[] homes = site.Homes;
            if (homes == null || homes.Length == 0) return false;

            // Не выбираем здание, у которого игрок стоит вплотную: голос должен быть
            // отдалённым, «из дома», а не прямо в ухо.
            float minSqr = 12f * 12f;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                Transform home = homes[Random.Range(0, homes.Length)];
                if (home == null) continue;
                if ((home.position - listener).sqrMagnitude < minSqr) continue;
                position = home.position;
                return true;
            }
            return false;
        }

        private static Vector3 RandomOffset(float min, float max)
        {
            float angle = Random.value * Mathf.PI * 2f;
            float radius = Random.Range(min, Mathf.Max(min + 1f, max));
            return new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
        }

        private static AudioClip PickClip(FarmBarkSite site, float night)
        {
            bool useNight = night >= 0.5f && FarmBarkSite.HasAny(site.Night);
            BarkBank[] banks = useNight ? site.Night : site.Day;
            AudioClip clip = PickFrom(banks, site);
            if (clip != null && useNight && Random.value < 0.35f)
                clip = PickFrom(site.Day, site) ?? clip;
            return clip;
        }

        private static AudioClip PickFrom(BarkBank[] banks, FarmBarkSite site)
        {
            if (banks == null || banks.Length == 0) return null;

            float total = 0f;
            for (int i = 0; i < banks.Length; i++)
            {
                if (banks[i].HasClips) total += banks[i].Weight;
            }
            if (total <= 0f) return null;

            float roll = Random.value * total;
            AudioClip[] source = null;
            for (int i = 0; i < banks.Length; i++)
            {
                if (!banks[i].HasClips) continue;
                source = banks[i].Clips;
                roll -= banks[i].Weight;
                if (roll <= 0f) break;
            }
            if (source == null || source.Length == 0) return null;
            if (source.Length == 1) return source[0];

            AudioClip picked = null;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                picked = source[Random.Range(0, source.Length)];
                if (picked != site.Last) break;
            }
            site.Last = picked;
            return picked;
        }
    }
}
