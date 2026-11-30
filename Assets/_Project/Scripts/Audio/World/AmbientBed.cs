using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// 2D-постель эмбиента (ветер, гул города). Петля играет постоянно, громкость
    /// плавно ведёт <see cref="WorldAmbienceDirector"/> по расстоянию до якоря и погоде.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AmbientBed : MonoBehaviour
    {
        private AudioSource _source;
        private float _baseVolume;
        private float _current;
        private float _master = 1f;

        public float BaseVolume
        {
            get => _baseVolume;
            set => _baseVolume = Mathf.Max(0f, value);
        }

        public float Master
        {
            get => _master;
            set => _master = Mathf.Max(0f, value);
        }

        public void Initialize(AudioClip clip, float baseVolume, float startOffset)
        {
            _baseVolume = Mathf.Max(0f, baseVolume);

            if (clip == null)
            {
                enabled = false;
                return;
            }

            _source = gameObject.AddComponent<AudioSource>();
            AudioMixRouting.Apply(_source, AudioChannel.Sfx);
            _source.clip = clip;
            _source.loop = true;
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.dopplerLevel = 0f;
            _source.volume = 0f;
            _source.time = Mathf.Repeat(startOffset, Mathf.Max(0.01f, clip.length));
            _source.Play();
        }

        /// <summary>weight 0..1 — насколько слой уместен в текущей точке мира.</summary>
        public void SetWeight(float weight, float deltaTime)
        {
            if (_source == null) return;

            float target = Mathf.Clamp01(weight) * _baseVolume * _master;
            float smoothing = 1f - Mathf.Exp(-2.5f * deltaTime);
            _current = Mathf.Lerp(_current, target, smoothing);
            _source.volume = _current;
        }
    }
}
