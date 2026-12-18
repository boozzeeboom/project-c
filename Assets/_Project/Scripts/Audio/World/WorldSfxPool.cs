using Unity.Profiling;
using UnityEngine;

namespace ProjectC.Audio
{
    internal static class WorldOneShotBudget
    {
        // T-PERF70: раньше один «холодный» кадр пропускался в PlayOneShot, и первый запуск
        // тянул сжатые данные синхронно (~5 мс на клип). Теперь Loaded-клипы играем сразу,
        // Unloaded — лишь запускаем фоновую LoadAudioData() и пропускаем этот вызов;
        // на следующем кадре он уже Loaded (или Loading) без синхронного чтения.
        internal static bool TryReserve(AudioClip clip)
        {
            if (clip == null) return false;
            AudioDataLoadState state = clip.loadState;
            if (state == AudioDataLoadState.Loaded) return true;
            if (state == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            return false;
        }
    }

    /// <summary>
    /// Небольшой пул 3D one-shot источников (T-SOUND03): не даёт плодить AudioSource
    /// на каждый выкрик/скрежет, ограничивает число одновременных запусков в кадре
    /// и переиспользует свободные/самые старые источники.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WorldSfxPool : MonoBehaviour
    {
        private static readonly ProfilerMarker _playMarker = new("Audio.World.Play.CrowdOrPortSfx");
        private AudioSource[] _sources = System.Array.Empty<AudioSource>();
        private float _master = 1f;
        private int _cursor;
        private int _frame = -1;
        private int _playsThisFrame;

        public float Master
        {
            get => _master;
            set => _master = Mathf.Max(0f, value);
        }

        public void Initialize(int count, float master)
        {
            _master = Mathf.Max(0f, master);
            int size = Mathf.Max(1, count);
            _sources = new AudioSource[size];

            for (int i = 0; i < size; i++)
            {
                var sourceObject = new GameObject("Sfx_" + i);
                sourceObject.transform.SetParent(transform, false);

                var source = sourceObject.AddComponent<AudioSource>();
                AudioMixRouting.Apply(source, AudioChannel.Sfx);
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 1f;
                source.dopplerLevel = 0f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 6f;
                source.maxDistance = 120f;
                _sources[i] = source;
            }
        }

        public void PlayAt(Vector3 position, AudioClip clip, float volume, float maxDistance, float pitch = 1f)
        {
            if (clip == null || _sources.Length == 0 || volume <= 0f || _master <= 0f) return;

            if (Time.frameCount != _frame)
            {
                _frame = Time.frameCount;
                _playsThisFrame = 0;
            }
            if (_playsThisFrame >= 4 || !WorldOneShotBudget.TryReserve(clip)) return;
            _playsThisFrame++;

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
            source.maxDistance = Mathf.Max(10f, maxDistance);
            source.pitch = pitch;
            using (_playMarker.Auto()) source.PlayOneShot(clip, Mathf.Clamp01(volume * _master));
        }
    }
}
