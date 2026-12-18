using System.Collections.Generic;
using ProjectC.World.NpcPrimum;
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// Голоса реальной толпы PRIMUM (T-SOUND03, переработано в T-SOUND10).
    /// Берёт NPC рядом со слушателем и проигрывает короткую реплику в его точке.
    /// Реплики разложены по банкам (RU/EN/ZH + общий «жизнь над облаками»), выбор банка
    /// взвешенный; один и тот же клип не повторяется подряд, поэтому «один и тот же смех»
    /// больше не звучит по кругу.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrowdBarkEmitter : MonoBehaviour
    {
        private const float BarkRadius = 38f;

        private WorldSfxPool _pool;
        private BarkBank[] _dayBanks = System.Array.Empty<BarkBank>();
        private BarkBank[] _nightBanks = System.Array.Empty<BarkBank>();
        private PrimumNpcCrowdDirector _crowd;
        private float _master = 1f;
        private float _volume = 1f;
        private float _night;
        private float _nightTarget;
        private float _nextBark;
        private float _nextCrowdScan;
        private AudioClip _lastClip;
        private readonly Dictionary<AudioClip, float> _playedAt = new Dictionary<AudioClip, float>();

        // Одна и та же фраза не возвращается ~30 секунд, даже если банк небольшой.
        private const float ClipCooldown = 30f;

        public int ClipCount => CountClips(_dayBanks);
        public int NightClipCount => CountClips(_nightBanks);
        public int BankCount => CountBanks(_dayBanks);
        public int NightBankCount => CountBanks(_nightBanks);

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

        public void Initialize(WorldSfxPool pool, BarkBank[] dayBanks, BarkBank[] nightBanks, float master)
        {
            _pool = pool;
            SetBanks(dayBanks, nightBanks);
            _master = Mathf.Max(0f, master);
            _nextBark = Time.time + Random.Range(1f, 3f);
        }

        public void SetBanks(BarkBank[] dayBanks, BarkBank[] nightBanks)
        {
            _dayBanks = dayBanks ?? System.Array.Empty<BarkBank>();
            _nightBanks = nightBanks ?? System.Array.Empty<BarkBank>();
            _lastClip = null;
        }

        public void Tick(Vector3 listenerPosition, float cityWeight)
        {
            _night = Mathf.MoveTowards(_night, _nightTarget, Time.deltaTime * 0.3f);
            if (_pool == null || ClipCount == 0) return;

            if (cityWeight <= 0.05f)
            {
                _nextBark = Time.time + 2f;
                return;
            }
            if (Time.time < _nextBark) return;

            if (_crowd == null && Time.time >= _nextCrowdScan)
            {
                _nextCrowdScan = Time.time + 5f;
                // T-FARM-NPC01: после появления фермерских директоров FindAnyObjectByType может
                // вернуть любой из шести — городская walla обязана идти только от города.
                _crowd = PrimumNpcCrowdDirector.CityCrowd;
            }
            if (_crowd == null) return;

            var npcs = _crowd.Npcs;
            if (npcs == null || npcs.Count == 0) return;

            // T-PERF69: в стриминге AliveCount — только ближнее кольцо вокруг камеры,
            // громкость города считаем от полной запечённой численности толпы.
            float density = Mathf.Clamp01(_crowd.PopulationCount / 300f);
            float night = _night;
            _nextBark = Time.time + Random.Range(1.4f, 2.8f) / (0.6f + density * (1f - 0.5f * night));

            float radius = BarkRadius * Mathf.Lerp(1f, 0.62f, night);
            float sqrRadius = radius * radius;
            float volumeScale = Mathf.Lerp(1f, 0.45f, night);
            int played = 0;
            int maxVoices = Random.value < 0.7f ? 1 : 2;
            int count = npcs.Count;
            int start = Random.Range(0, count);

            for (int i = 0; i < count && played < maxVoices; i++)
            {
                PrimumCrowdNpc npc = npcs[(start + i) % count];
                if (npc == null || !npc.isActiveAndEnabled) continue;

                Vector3 position = npc.transform.position;
                if (Vector3.SqrMagnitude(position - listenerPosition) > sqrRadius) continue;

                AudioClip clip = PickClip(night);
                if (clip == null) continue;

                _pool.PlayAt(position + Vector3.up * 1.6f, clip,
                    Mathf.Clamp01(Random.Range(0.55f, 0.85f) * _volume * _master * volumeScale),
                    radius,
                    night >= 0.5f ? Random.Range(0.85f, 0.98f) : Random.Range(0.9f, 1.12f));
                played++;
            }
        }

        /// <summary>
        /// Ночь: ночной банк 60 % + общий/дневной 40 % — ночью город не замолкает совсем,
        /// но говорит другими репликами. Днём — взвешенный выбор между языками.
        /// </summary>
        private AudioClip PickClip(float night)
        {
            BarkBank[] banks = night >= 0.5f && NightClipCount > 0 ? _nightBanks : _dayBanks;
            AudioClip clip = PickFrom(banks);
            if (clip != null && night >= 0.5f && NightClipCount > 0 && Random.value < 0.4f)
                clip = PickFrom(_dayBanks) ?? clip;
            return clip;
        }

        private AudioClip PickFrom(BarkBank[] banks)
        {
            if (banks == null || banks.Length == 0) return null;

            float total = 0f;
            for (int i = 0; i < banks.Length; i++)
            {
                if (banks[i].HasClips) total += banks[i].Weight;
            }
            if (total <= 0f)
            {
                for (int i = 0; i < banks.Length; i++)
                {
                    if (!banks[i].HasClips) continue;
                    return Take(banks[i].Clips);
                }
                return null;
            }

            float roll = Random.value * total;
            int lastNonEmpty = -1;
            for (int i = 0; i < banks.Length; i++)
            {
                if (!banks[i].HasClips) continue;
                lastNonEmpty = i;
                roll -= banks[i].Weight;
                if (roll <= 0f) return Take(banks[i].Clips);
            }
            return lastNonEmpty >= 0 ? Take(banks[lastNonEmpty].Clips) : null;
        }

        /// <summary>
        /// Берёт клип с «остыванием»: не только не тот же подряд, но и вообще не игранный
        /// последние 30 секунд. Если весь банк на кулдауне — берём самый давний.
        /// </summary>
        private AudioClip Take(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0) return null;
            if (clips.Length == 1) return clips[0];

            AudioClip picked = null;
            float now = Time.time;
            for (int attempt = 0; attempt < 16; attempt++)
            {
                AudioClip candidate = clips[Random.Range(0, clips.Length)];
                if (candidate == null || candidate == _lastClip) continue;
                if (_playedAt.TryGetValue(candidate, out float played) && now - played < ClipCooldown)
                    continue;
                picked = candidate;
                break;
            }

            if (picked == null)
            {
                float oldest = float.MaxValue;
                for (int i = 0; i < clips.Length; i++)
                {
                    AudioClip candidate = clips[i];
                    if (candidate == null) continue;
                    float played = _playedAt.TryGetValue(candidate, out float time) ? time : -1000f;
                    if (played >= oldest) continue;
                    oldest = played;
                    picked = candidate;
                }
            }

            if (picked == null) return null;
            _lastClip = picked;
            _playedAt[picked] = now;
            return picked;
        }

        private static int CountClips(BarkBank[] banks)
        {
            int total = 0;
            for (int i = 0; i < banks.Length; i++)
            {
                if (banks[i].HasClips) total += banks[i].Clips.Length;
            }
            return total;
        }

        private static int CountBanks(BarkBank[] banks)
        {
            int total = 0;
            for (int i = 0; i < banks.Length; i++)
            {
                if (banks[i].HasClips) total++;
            }
            return total;
        }
    }
}
