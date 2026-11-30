using ProjectC.World.NpcPrimum;
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// Голоса реальной толпы PRIMUM (T-SOUND03): изредка берёт NPC рядом со слушателем
    /// и проигрывает короткую реплику в его точке. Частота растёт с AliveCount, поэтому
    /// густой рынок звучит чаще пустой улицы. Источники — общий <see cref="WorldSfxPool"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrowdBarkEmitter : MonoBehaviour
    {
        private const float BarkRadius = 38f;

        private WorldSfxPool _pool;
        private AudioClip[] _clips = System.Array.Empty<AudioClip>();
        private AudioClip[] _nightClips = System.Array.Empty<AudioClip>();
        private PrimumNpcCrowdDirector _crowd;
        private float _master = 1f;
        private float _volume = 1f;
        private float _night;
        private float _nightTarget;
        private float _nextBark;
        private float _nextCrowdScan;

        public int ClipCount => _clips.Length;
        public int NightClipCount => _nightClips.Length;

        /// <summary>0 — день, 1 — ночь: тише, реже, ниже и другой набор реплик.</summary>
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

        public void Initialize(WorldSfxPool pool, AudioClip[] clips, AudioClip[] nightClips, float master)
        {
            _pool = pool;
            SetClips(clips, nightClips);
            _master = Mathf.Max(0f, master);
            _nextBark = Time.time + Random.Range(1f, 3f);
        }

        internal void SetClips(AudioClip[] clips, AudioClip[] nightClips)
        {
            _clips = clips ?? System.Array.Empty<AudioClip>();
            _nightClips = nightClips ?? System.Array.Empty<AudioClip>();
        }

        public void Tick(Vector3 listenerPosition, float cityWeight)
        {
            _night = Mathf.MoveTowards(_night, _nightTarget, Time.deltaTime * 0.3f);
            if (_pool == null || _clips.Length == 0) return;

            if (cityWeight <= 0.05f)
            {
                _nextBark = Time.time + 2f;
                return;
            }
            if (Time.time < _nextBark) return;

            if (_crowd == null && Time.time >= _nextCrowdScan)
            {
                _nextCrowdScan = Time.time + 5f;
                _crowd = FindAnyObjectByType<PrimumNpcCrowdDirector>();
            }
            if (_crowd == null) return;

            var npcs = _crowd.Npcs;
            if (npcs == null || npcs.Count == 0) return;

            float density = Mathf.Clamp01(_crowd.AliveCount / 300f);
            float night = _night;
            _nextBark = Time.time + Random.Range(0.8f, 1.9f) / (0.6f + density * (1f - 0.5f * night));

            float radius = BarkRadius * Mathf.Lerp(1f, 0.62f, night);
            float sqrRadius = radius * radius;
            float volumeScale = Mathf.Lerp(1f, 0.45f, night);
            AudioClip[] bank = night >= 0.5f && _nightClips.Length > 0 ? _nightClips : _clips;
            int played = 0;
            int count = npcs.Count;
            int start = Random.Range(0, count);

            for (int i = 0; i < count && played < 2; i++)
            {
                PrimumCrowdNpc npc = npcs[(start + i) % count];
                if (npc == null || !npc.isActiveAndEnabled) continue;

                Vector3 position = npc.transform.position;
                if (Vector3.SqrMagnitude(position - listenerPosition) > sqrRadius) continue;

                _pool.PlayAt(position + Vector3.up * 1.6f,
                    bank[Random.Range(0, bank.Length)],
                    Mathf.Clamp01(Random.Range(0.55f, 0.85f) * _volume * _master * volumeScale),
                    radius,
                    night >= 0.5f ? Random.Range(0.85f, 0.98f) : Random.Range(0.9f, 1.12f));
                played++;
            }
        }
    }
}
