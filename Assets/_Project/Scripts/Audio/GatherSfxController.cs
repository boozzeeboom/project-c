// =====================================================================================
// GatherSfxController.cs — 3D one-shot звуки добычи (T-MINE-REV01, аудио)
// =====================================================================================
// Клиентский singleton (создаётся NetworkManagerController рядом с GatheringClientState).
// Принимает широковещательные события от GatheringServer и проигрывает короткие
// 3D-клипы у узла: удар по материалу, завершение, истощение, отказ (нет инструмента).
//
// Пул из 12 AudioSource: без аллокаций в рантайме, не плодит источники на каждый удар.
// =====================================================================================

using UnityEngine;

namespace ProjectC.Audio
{
    [DisallowMultipleComponent]
    public sealed class GatherSfxController : MonoBehaviour
    {
        public static GatherSfxController Instance { get; private set; }

        private const int PoolSize = 12;
        // Коды событий, общие с GatheringServer.
        public const byte EventHit = 0;
        public const byte EventComplete = 1;
        public const byte EventDenied = 2;
        public const byte EventDepleted = 3;

        private AudioSource[] _sources;
        private GatherSfxBank _bank;
        private int _cursor;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            BuildPool();
            _bank = GatherSfxBank.LoadFromResources();
            if (_bank.IsEmpty)
            {
                Debug.LogWarning("[GatherSfx] Клипы не найдены: Resources/" + GatherSfxBank.ResourceFolder +
                                 " (запустите ProjectC/Audio/Gather/Build Procedural Hit SFX)");
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void BuildPool()
        {
            _sources = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var go = new GameObject("GatherSfx_" + i);
                go.transform.SetParent(transform, false);

                var source = go.AddComponent<AudioSource>();
                AudioMixRouting.Apply(source, AudioChannel.Sfx);
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 1f;
                source.dopplerLevel = 0f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 4f;
                source.maxDistance = 60f;
                source.spread = 18f;
                source.priority = 96;
                _sources[i] = source;
            }
        }

        /// <summary>Точка входа для широковещательного RPC GatheringServer.</summary>
        public void PlayNetworked(Vector3 position, GatherSfxKind kind, byte eventType)
        {
            switch (eventType)
            {
                case EventComplete:
                    PlayComplete(position, depleted: false);
                    break;
                case EventDepleted:
                    PlayComplete(position, depleted: true);
                    break;
                case EventDenied:
                    PlayDenied(position);
                    break;
                default:
                    PlayHit(position, kind);
                    break;
            }
        }

        public void PlayHit(Vector3 position, GatherSfxKind kind, float volumeScale = 1f)
        {
            if (_bank == null || _bank.IsEmpty) return;
            float volume = kind switch
            {
                GatherSfxKind.Crystal => 0.46f,
                GatherSfxKind.OreBright => 0.42f,
                GatherSfxKind.Wood => 0.42f,
                GatherSfxKind.Antigrav => 0.40f,
                _ => 0.42f,
            };
            PlayRandom(_bank.GetHits(kind), position, volume * Mathf.Max(0f, volumeScale), 0.94f, 1.07f);
        }

        public void PlayComplete(Vector3 position, bool depleted)
        {
            if (_bank == null || _bank.IsEmpty) return;
            PlayRandom(_bank.completeClips, position, 0.36f, 0.98f, 1.02f);

            if (depleted && _bank.depletedClips != null && _bank.depletedClips.Length > 0)
            {
                var clip = _bank.depletedClips[Random.Range(0, _bank.depletedClips.Length)];
                PlayClip(position, clip, 0.40f, 1f, 0.12f);
            }
        }

        public void PlayDenied(Vector3 position, float volumeScale = 1f)
        {
            if (_bank == null || _bank.IsEmpty) return;
            PlayRandom(_bank.deniedClips, position, 0.30f * Mathf.Max(0f, volumeScale), 0.95f, 1.0f);
        }

        /// <summary>T-VOX32d: финальный звук разрушения блока — отдельные короткие клипы осыпи, негромко.
        /// Для старого банка без клипов разрушения — прежний пониженный удар (T-VOX32c).</summary>
        public void PlayBreak(Vector3 position, GatherSfxKind kind, float volumeScale = 1f)
        {
            if (_bank == null || _bank.IsEmpty) return;
            float scale = Mathf.Max(0f, volumeScale);
            AudioClip[] breaks = _bank.GetBreaks(kind);
            if (breaks != null && breaks.Length > 0)
            {
                PlayRandom(breaks, position, 0.36f * scale, 0.95f, 1.05f);
                return;
            }

            PlayRandom(_bank.GetHits(kind), position, 0.46f * scale, 0.96f, 1.06f);
        }

        /// <summary>T-VOX32: осыпание/обвал (без аккорда завершения сбора).</summary>
        public void PlayDepleted(Vector3 position, float volumeScale = 1f)
        {
            if (_bank == null || _bank.IsEmpty) return;
            PlayRandom(_bank.depletedClips, position, 0.40f * Mathf.Max(0f, volumeScale), 0.95f, 1.03f);
        }

        private void PlayRandom(AudioClip[] clips, Vector3 position, float volume, float pitchMin, float pitchMax)
        {
            if (clips == null || clips.Length == 0) return;
            var clip = clips[Random.Range(0, clips.Length)];
            PlayClip(position, clip, volume, Random.Range(pitchMin, pitchMax), 0f);
        }

        private void PlayClip(Vector3 position, AudioClip clip, float volume, float pitch, float delay)
        {
            if (clip == null || _sources == null || _sources.Length == 0) return;

            AudioSource source = null;
            for (int i = 0; i < _sources.Length; i++)
            {
                if (_sources[i] == null || _sources[i].isPlaying) continue;
                source = _sources[i];
                break;
            }

            if (source == null)
            {
                source = _sources[_cursor % _sources.Length];
                _cursor++;
                if (source == null) return;
                source.Stop();
            }

            source.transform.position = position;
            source.pitch = Mathf.Clamp(pitch, 0.5f, 1.5f);
            if (delay > 0f)
            {
                source.clip = clip;
                source.volume = Mathf.Clamp01(volume);
                source.PlayDelayed(delay);
            }
            else
            {
                source.volume = 1f;
                source.PlayOneShot(clip, Mathf.Clamp01(volume));
            }
        }
    }
}
