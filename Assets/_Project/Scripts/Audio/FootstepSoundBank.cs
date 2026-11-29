using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ProjectC.Audio
{
    /// <summary>
    /// Банк звуков шагов по поверхностям. Один ассет на игру:
    /// металл, дерево, камень и т.д. подключаются данными, без правок кода.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectC/Audio/Footstep Sound Bank", fileName = "FootstepSoundBank")]
    public class FootstepSoundBank : ScriptableObject
    {
        [Serializable]
        public class SurfaceEntry
        {
            public FootstepSurfaceType Surface = FootstepSurfaceType.Metal;

            [Tooltip("Множитель громкости для этой поверхности")]
            [Range(0f, 2f)] public float Volume = 1f;

            [Tooltip("Базовый питч для этой поверхности (1 = как записано)")]
            [Range(0.5f, 1.5f)] public float Pitch = 1f;

            [Tooltip("Вариации шага; выбираются случайно")]
            public AudioClip[] Clips = Array.Empty<AudioClip>();
        }

        [SerializeField] private SurfaceEntry[] _entries = Array.Empty<SurfaceEntry>();

        private Dictionary<FootstepSurfaceType, SurfaceEntry> _lookup;

        public SurfaceEntry GetEntry(FootstepSurfaceType surface)
        {
            EnsureLookup();
            return _lookup.TryGetValue(surface, out var entry) ? entry : null;
        }

        /// <summary>Случайный непустой клип поверхности или null.</summary>
        public AudioClip PickClip(FootstepSurfaceType surface)
        {
            var entry = GetEntry(surface);
            if (entry == null || entry.Clips == null) return null;

            int validCount = 0;
            for (int i = 0; i < entry.Clips.Length; i++)
            {
                if (entry.Clips[i] != null) validCount++;
            }
            if (validCount == 0) return null;

            int pick = Random.Range(0, validCount);
            for (int i = 0; i < entry.Clips.Length; i++)
            {
                if (entry.Clips[i] == null) continue;
                if (pick-- == 0) return entry.Clips[i];
            }
            return null;
        }

        private void EnsureLookup()
        {
            if (_lookup != null) return;
            _lookup = new Dictionary<FootstepSurfaceType, SurfaceEntry>();
            if (_entries == null) return;
            foreach (var entry in _entries)
            {
                if (entry != null) _lookup[entry.Surface] = entry;
            }
        }

        private void OnValidate()
        {
            _lookup = null;
        }
    }
}
