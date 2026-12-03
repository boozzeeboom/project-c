using ProjectC.Player;
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// Антигравитационный контур корабля (T-SOUND03): постоянный низкий гул поля плюс
    /// отдельный слой вертикальных двигателей Q/E. Громкость/питч ведёт реальный
    /// <see cref="ShipInputReader.CurrentVertical"/> и скорость борта.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShipAntiGravityAudio : MonoBehaviour
    {
        private AudioSource _hum;
        private AudioSource _thruster;
        private ShipController _ship;
        private ShipInputReader _input;
        private float _master = 1f;
        private float _humGain = 0.17f;
        private float _thrusterGain = 0.16f;
        private float _humValue;
        private float _thrusterValue;

        public float HumGain
        {
            get => _humGain;
            set => _humGain = Mathf.Max(0f, value);
        }

        public float ThrusterGain
        {
            get => _thrusterGain;
            set => _thrusterGain = Mathf.Max(0f, value);
        }

        public float Master
        {
            get => _master;
            set => _master = Mathf.Max(0f, value);
        }

        public void Initialize(AudioClip humClip, AudioClip thrusterClip, float master)
        {
            _master = Mathf.Max(0f, master);
            _ship = GetComponent<ShipController>();
            _input = GetComponent<ShipInputReader>();
            _hum = CreateLoop("AntiGrav_Hum", humClip, 140f);
            _thruster = CreateLoop("AntiGrav_Thruster", thrusterClip, 90f);
        }

        private AudioSource CreateLoop(string sourceName, AudioClip clip, float maxDistance)
        {
            if (clip == null) return null;

            var sourceObject = new GameObject(sourceName);
            sourceObject.transform.SetParent(transform, false);

            var source = sourceObject.AddComponent<AudioSource>();
            AudioMixRouting.Apply(source, AudioChannel.Sfx);
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 4f;
            source.maxDistance = maxDistance;
            source.volume = 0f;
            source.time = Random.value * clip.length;
            source.Play();
            return source;
        }

        private void Update()
        {
            if (_hum == null && _thruster == null) return;

            float vertical = 0f;
            float boost = 0f;
            if (_input != null && _input.isActiveAndEnabled)
            {
                vertical = Mathf.Abs(_input.CurrentVertical);
                boost = _input.IsBoostPressed ? 1f : 0f;
            }

            float speed = _ship != null ? _ship.CurrentSpeed : 0f;
            // После телепорта/ребейза linearVelocity может на кадр отдать мусор:
            // без ограничения питч уходит в десятки и гул превращается в «скрежет».
            if (float.IsNaN(speed) || float.IsInfinity(speed)) speed = 0f;
            speed = Mathf.Max(0f, speed);
            float humTarget = Mathf.Clamp01(0.45f + vertical * 0.25f + boost * 0.12f + speed / 80f * 0.18f) * _master * _humGain;
            float thrusterTarget = Mathf.Clamp01(vertical * 0.75f + boost * 0.3f) * _master * _thrusterGain;

            float smoothing = 1f - Mathf.Exp(-6f * Time.deltaTime);
            _humValue = Mathf.Lerp(_humValue, humTarget, smoothing);
            _thrusterValue = Mathf.Lerp(_thrusterValue, thrusterTarget, smoothing);

            if (_hum != null)
            {
                _hum.volume = _humValue;
                _hum.pitch = Mathf.Clamp(0.88f + vertical * 0.06f + speed / 100f * 0.06f, 0.5f, 1.2f);
            }
            if (_thruster != null)
            {
                _thruster.volume = _thrusterValue;
                _thruster.pitch = 0.92f + vertical * 0.12f;
            }
        }

        private void OnDestroy()
        {
            // При смене борта WorldAmbienceDirector уничтожает только компонент;
            // дочерние AudioSource остались бы на старом корабле и играли вечно.
            if (_hum != null)
            {
                _hum.Stop();
                Destroy(_hum.gameObject);
                _hum = null;
            }
            if (_thruster != null)
            {
                _thruster.Stop();
                Destroy(_thruster.gameObject);
                _thruster = null;
            }
        }
    }
}
