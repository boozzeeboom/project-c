using ProjectC.Player;
using ProjectC.Ship;
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// Двигатели пролетающих бортов. Пул из четырёх 3D-источников переезжает к ближайшим
    /// кораблям из <see cref="SplineWindZone.AllShips"/>; дистанцию и доплер считает Unity,
    /// громкость и питч — скорость борта.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShipFlyoverAudio : MonoBehaviour
    {
        private const int MaxSources = 4;
        private const float MaxDistance = 900f;

        private AudioSource[] _sources;
        private ShipController[] _ships;
        private ShipController[] _boundShips;
        private float[] _currentVolumes;
        private float _master = 1f;
        private float _gain = 0.77f;
        private float _nextScan;

        public bool Muted { get; set; }

        public float Gain
        {
            get => _gain;
            set => _gain = Mathf.Max(0f, value);
        }

        public float Master
        {
            get => _master;
            set => _master = Mathf.Max(0f, value);
        }

        public void Initialize(AudioClip clip, float master)
        {
            _master = Mathf.Max(0f, master);
            _sources = new AudioSource[MaxSources];
            _ships = new ShipController[MaxSources];
            _boundShips = new ShipController[MaxSources];
            _currentVolumes = new float[MaxSources];

            for (int i = 0; i < MaxSources; i++)
            {
                var sourceObject = new GameObject("Flyover_" + i);
                sourceObject.transform.SetParent(transform, false);

                var source = sourceObject.AddComponent<AudioSource>();
                AudioMixRouting.Apply(source, AudioChannel.Sfx);
                source.clip = clip;
                source.loop = true;
                source.playOnAwake = false;
                source.spatialBlend = 1f;
                // Питч уже задаётся вручную по скорости. Доплер на источнике, который
                // переезжает между бортами и сдвигается ребейзом, даёт скачок скорости
                // на тысячи м/с и резкий «скрежет».
                source.dopplerLevel = 0f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 30f;
                source.maxDistance = MaxDistance;
                source.volume = 0f;
                if (clip != null)
                {
                    source.time = Random.value * clip.length;
                    source.Play();
                }

                _sources[i] = source;
            }
        }

        public void Tick(Vector3 listenerPosition, float deltaTime)
        {
            if (_sources == null) return;

            if (Time.time >= _nextScan)
            {
                _nextScan = Time.time + 0.5f;
                Rescan(listenerPosition);
            }

            float smoothing = 1f - Mathf.Exp(-3f * deltaTime);
            for (int i = 0; i < MaxSources; i++)
            {
                AudioSource source = _sources[i];
                if (source == null) continue;

                ShipController ship = _ships[i];
                float target = 0f;

                if (!ReferenceEquals(ship, _boundShips[i]))
                {
                    // Слот переехал на другой борт: не тащим громкость и фазу со старого
                    // места, иначе слышен резкий скачок у слушателя.
                    if (ship != null)
                    {
                        _boundShips[i] = ship;
                        _currentVolumes[i] = 0f;
                        source.transform.position = ship.transform.position + Vector3.up * 2f;
                        source.volume = 0f;
                        source.Stop();
                        source.Play();
                    }
                    else
                    {
                        // Борт ушёл из радиуса: даём слою плавно уйти в ноль.
                        _boundShips[i] = null;
                    }
                }

                if (ship != null)
                {
                    source.transform.position = ship.transform.position + Vector3.up * 2f;
                    float speed = ship.CurrentSpeed;
                    if (float.IsNaN(speed) || float.IsInfinity(speed)) speed = 0f;
                    speed = Mathf.Max(0f, speed);
                    if (!Muted) target = Mathf.Clamp01(Mathf.Clamp01(0.45f + speed / 30f) * _master * _gain);
                    source.pitch = Mathf.Lerp(0.66f, 0.86f, Mathf.Clamp01(speed / 35f));
                }

                _currentVolumes[i] = Mathf.Lerp(_currentVolumes[i], target, smoothing);
                source.volume = _currentVolumes[i];
            }
        }

        private void Rescan(Vector3 listenerPosition)
        {
            for (int i = 0; i < MaxSources; i++)
            {
                ShipController ship = _ships[i];
                if (ship == null ||
                    Vector3.SqrMagnitude(ship.transform.position - listenerPosition) > MaxDistance * MaxDistance)
                {
                    _ships[i] = null;
                }
            }

            for (int slot = 0; slot < MaxSources; slot++)
            {
                if (_ships[slot] != null) continue;

                ShipController best = null;
                float bestSqrDistance = MaxDistance * MaxDistance;
                foreach (ShipController candidate in SplineWindZone.AllShips)
                {
                    if (candidate == null || IsAssigned(candidate)) continue;

                    float sqrDistance = Vector3.SqrMagnitude(candidate.transform.position - listenerPosition);
                    if (sqrDistance >= bestSqrDistance) continue;

                    best = candidate;
                    bestSqrDistance = sqrDistance;
                }

                _ships[slot] = best;
                if (best == null) break;
            }
        }

        private bool IsAssigned(ShipController ship)
        {
            for (int i = 0; i < MaxSources; i++)
            {
                if (_ships[i] == ship) return true;
            }
            return false;
        }
    }
}
