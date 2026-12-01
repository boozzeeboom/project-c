using Unity.Profiling;
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// Позиционная звуковая зона: 3D-петли в точке якоря и редкие one-shot акценты
    /// (разговоры, выкрики, металл). Расстояние гасит сам AudioSource, поэтому зона
    /// не хранит мировых координат слушателя.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AmbientZone : MonoBehaviour
    {
        private static readonly ProfilerMarker _playMarker = new("Audio.World.Play.Zone");
        private AudioSource[] _loopSources;
        private float[] _loopVolumes;
        private float[] _loopCurrent;

        private AudioSource _oneShotSource;
        private AudioClip[] _oneShots;
        private Vector2 _oneShotInterval = new Vector2(10f, 25f);
        private float _oneShotVolume;
        private float _oneShotRadius;
        private float _nextOneShot;
        private AudioClip _lastOneShot;
        private float _master = 1f;
        private float _loopGain = 1f;
        private float _oneShotGain = 1f;
        private float _densityGain = 1f;
        private float _radius = 1f;

        public float Radius => _radius;

        /// <summary>T-SOUND06: 0..1 от реальной плотности NPC у зоны; 0 — пустая улица молчит.</summary>
        public float DensityGain
        {
            get => _densityGain;
            set => _densityGain = Mathf.Clamp01(value);
        }

        public float Master
        {
            get => _master;
            set => _master = Mathf.Max(0f, value);
        }

        /// <summary>Множитель петель зоны для runtime-тюнера (1 = как при создании).</summary>
        public float LoopGain
        {
            get => _loopGain;
            set => _loopGain = Mathf.Max(0f, value);
        }

        /// <summary>Множитель one-shot акцентов зоны (разговоры, металл).</summary>
        public float OneShotGain
        {
            get => _oneShotGain;
            set => _oneShotGain = Mathf.Max(0f, value);
        }

        public void Initialize(
            string zoneId,
            float radius,
            AudioClip[] loops,
            float loopVolume,
            AudioClip[] oneShots,
            float oneShotVolume,
            Vector2 oneShotInterval,
            float oneShotRadius,
            float master)
        {
            name = "Zone_" + zoneId;
            _master = Mathf.Max(0f, master);
            _radius = Mathf.Max(1f, radius);
            _oneShots = oneShots ?? System.Array.Empty<AudioClip>();
            _oneShotVolume = oneShotVolume;
            _oneShotRadius = Mathf.Max(1f, oneShotRadius);
            _oneShotInterval = new Vector2(
                Mathf.Max(0.5f, oneShotInterval.x),
                Mathf.Max(oneShotInterval.x + 0.1f, oneShotInterval.y));

            int loopCount = loops != null ? loops.Length : 0;
            _loopSources = new AudioSource[loopCount];
            _loopVolumes = new float[loopCount];
            _loopCurrent = new float[loopCount];

            for (int i = 0; i < loopCount; i++)
            {
                AudioClip clip = loops[i];
                if (clip == null) continue;

                var loopObject = new GameObject("Loop_" + i);
                loopObject.transform.SetParent(transform, false);
                float angle = i * 2.1f;
                loopObject.transform.localPosition = new Vector3(Mathf.Cos(angle) * 6f, 0f, Mathf.Sin(angle) * 6f);

                var source = loopObject.AddComponent<AudioSource>();
                AudioMixRouting.Apply(source, AudioChannel.Sfx);
                source.clip = clip;
                source.loop = true;
                source.playOnAwake = false;
                source.spatialBlend = 1f;
                source.dopplerLevel = 0f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 8f;
                source.maxDistance = Mathf.Max(20f, radius);
                source.volume = 0f;
                source.time = Random.value * clip.length;
                source.Play();

                _loopSources[i] = source;
                _loopVolumes[i] = Mathf.Max(0f, loopVolume);
            }

            if (_oneShots.Length > 0)
            {
                var oneShotObject = new GameObject("OneShots");
                oneShotObject.transform.SetParent(transform, false);
                _oneShotSource = oneShotObject.AddComponent<AudioSource>();
                AudioMixRouting.Apply(_oneShotSource, AudioChannel.Sfx);
                _oneShotSource.playOnAwake = false;
                _oneShotSource.loop = false;
                _oneShotSource.spatialBlend = 1f;
                _oneShotSource.dopplerLevel = 0f;
                _oneShotSource.rolloffMode = AudioRolloffMode.Linear;
                _oneShotSource.minDistance = 5f;
                _oneShotSource.maxDistance = _oneShotRadius;
            }

            _nextOneShot = Time.time + Random.Range(_oneShotInterval.x, _oneShotInterval.y);
        }

        public void Tick(Vector3 listenerPosition, float deltaTime)
        {
            for (int i = 0; i < _loopSources.Length; i++)
            {
                AudioSource source = _loopSources[i];
                if (source == null) continue;

                float target = _loopVolumes[i] * _master * _loopGain * _densityGain;
                float smoothing = 1f - Mathf.Exp(-2f * deltaTime);
                _loopCurrent[i] = Mathf.Lerp(_loopCurrent[i], target, smoothing);
                source.volume = _loopCurrent[i];
            }

            if (_oneShotSource == null || Time.time < _nextOneShot) return;

            float distance = Vector3.Distance(listenerPosition, transform.position);
            if (distance > _oneShotRadius)
            {
                _nextOneShot = Time.time + Random.Range(_oneShotInterval.x, _oneShotInterval.y);
                return;
            }

            _nextOneShot = Time.time + Random.Range(_oneShotInterval.x, _oneShotInterval.y);
            float volume = Mathf.Clamp01(_oneShotVolume * _master * _oneShotGain * _densityGain);
            if (volume <= 0f) return;
            AudioClip clip = PickOneShot();
            if (!WorldOneShotBudget.TryReserve(clip)) return;
            _lastOneShot = clip;

            _oneShotSource.pitch = Random.Range(0.96f, 1.04f);
            using (_playMarker.Auto()) _oneShotSource.PlayOneShot(clip, volume);
        }

        /// <summary>T-SOUND11: не играем один и тот же one-shot два раза подряд.</summary>
        private AudioClip PickOneShot()
        {
            if (_oneShots == null || _oneShots.Length == 0) return null;
            if (_oneShots.Length == 1) return _oneShots[0];

            AudioClip picked = null;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                picked = _oneShots[Random.Range(0, _oneShots.Length)];
                if (picked != null && picked != _lastOneShot) break;
            }
            return picked;
        }
    }
}
