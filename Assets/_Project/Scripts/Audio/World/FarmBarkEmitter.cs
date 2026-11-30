using System.Collections.Generic;
using ProjectC.World.NpcPrimum;
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// T-SOUND10: разговоры в фермерских поселениях. Каждая ферма — свой набор банков
    /// (тематические реплики + общий «жизнь над облаками»), свой язык и своя громкость.
    /// Реплика ставится в точку случайного NPC у фермы; если людей нет — у самого поселения.
    /// </summary>
    public sealed class FarmBarkSite
    {
        public string Name;
        public Transform Anchor;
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
        private const float HearDistance = 190f;
        private const int NpcScanLimit = 4000;

        private WorldSfxPool _pool;
        private FarmBarkSite[] _sites = System.Array.Empty<FarmBarkSite>();
        private PrimumNpcCrowdDirector _crowd;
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

        public void Initialize(WorldSfxPool pool, List<FarmBarkSite> sites, float master)
        {
            _pool = pool;
            _master = Mathf.Max(0f, master);
            _sites = sites != null ? sites.ToArray() : System.Array.Empty<FarmBarkSite>();
            for (int i = 0; i < _sites.Length; i++)
            {
                _sites[i].Next = Time.time + Random.Range(2f, 9f);
            }
        }

        public void Tick(Vector3 listenerPosition, float deltaTime)
        {
            _night = Mathf.MoveTowards(_night, _nightTarget, deltaTime * 0.3f);
            _active = 0;
            if (_pool == null || _sites.Length == 0 || _volume <= 0.001f || _master <= 0.001f) return;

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

                float distance = Mathf.Sqrt(sqr);
                float falloff = 1f - Mathf.Clamp01((distance - site.Radius) / Mathf.Max(1f, HearDistance - site.Radius));
                float nightScale = Mathf.Lerp(1f, 0.5f, _night);

                AudioClip clip = PickClip(site, _night);
                if (clip == null) continue;

                Vector3 position = PickPosition(site);
                _pool.PlayAt(position + Vector3.up * 1.6f, clip,
                    Mathf.Clamp01(Random.Range(0.5f, 0.8f) * site.Volume * _volume * _master * falloff * nightScale),
                    Mathf.Max(40f, site.Radius * 2f),
                    _night >= 0.5f ? Random.Range(0.86f, 0.97f) : Random.Range(0.92f, 1.08f));
            }
        }

        /// <summary>Ночью — ночной банк, иногда с общей дневной репликой.</summary>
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

        /// <summary>Точка NPC у фермы, иначе — у самого поселения со случайным смещением.</summary>
        private Vector3 PickPosition(FarmBarkSite site)
        {
            if (_crowd == null) _crowd = FindAnyObjectByType<PrimumNpcCrowdDirector>();

            Vector3 anchor = site.Anchor.position;
            if (_crowd != null)
            {
                var npcs = _crowd.Npcs;
                int count = npcs != null ? Mathf.Min(npcs.Count, NpcScanLimit) : 0;
                if (count > 0)
                {
                    float sqrRadius = site.Radius * site.Radius;
                    int start = Random.Range(0, count);
                    for (int i = 0; i < count; i++)
                    {
                        PrimumCrowdNpc npc = npcs[(start + i) % count];
                        if (npc == null || !npc.isActiveAndEnabled) continue;
                        Vector3 npcPosition = npc.transform.position;
                        if ((npcPosition - anchor).sqrMagnitude <= sqrRadius) return npcPosition;
                    }
                }
            }

            float angle = Random.value * Mathf.PI * 2f;
            float radius = Random.Range(3f, Mathf.Max(4f, site.Radius * 0.45f));
            return anchor + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
        }
    }
}
