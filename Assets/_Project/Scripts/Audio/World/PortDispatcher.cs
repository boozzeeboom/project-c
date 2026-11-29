using System.Collections;
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// Дальний диспетчер порта (T-SOUND04). Несколько PA-громкоговорителей вокруг
    /// станции: гонг, фильтрованный голос диспетчера с реверберацией ангара и
    /// эхо-повтор на соседнем терминале. Полоса 300–3200 Гц и тихий уровень дают
    /// ощущение объявления «откуда-то со станции», как в Elite Dangerous.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PortDispatcher : MonoBehaviour
    {
        private AudioSource[] _speakers = System.Array.Empty<AudioSource>();
        private AudioClip[] _chimes = System.Array.Empty<AudioClip>();
        private AudioClip[] _lines = System.Array.Empty<AudioClip>();
        private float _master = 1f;
        private float _voiceVolume = 0.42f;
        private float _chimeVolume = 0.4f;
        private bool _announcing;
        private float _next;

        public int LineCount => _lines.Length;
        public int SpeakerCount => _speakers.Length;

        public float VoiceVolume
        {
            get => _voiceVolume;
            set => _voiceVolume = Mathf.Max(0f, value);
        }

        public float ChimeVolume
        {
            get => _chimeVolume;
            set => _chimeVolume = Mathf.Max(0f, value);
        }

        public float Master
        {
            get => _master;
            set => _master = Mathf.Max(0f, value);
        }

        public void Initialize(Transform[] speakerAnchors, AudioClip[] chimes, AudioClip[] lines, float master)
        {
            _master = Mathf.Max(0f, master);
            _chimes = chimes ?? System.Array.Empty<AudioClip>();
            _lines = lines ?? System.Array.Empty<AudioClip>();

            int count = speakerAnchors != null ? speakerAnchors.Length : 0;
            _speakers = new AudioSource[count];

            for (int i = 0; i < count; i++)
            {
                Transform anchor = speakerAnchors[i];
                if (anchor == null) continue;

                var speakerObject = new GameObject("PA_" + i);
                speakerObject.transform.SetParent(anchor, false);
                speakerObject.transform.localPosition = Vector3.up * 8f;

                var source = speakerObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 1f;
                source.dopplerLevel = 0f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 24f;
                source.maxDistance = 720f;
                source.volume = 1f;
                source.priority = 96;

                var lowPass = speakerObject.AddComponent<AudioLowPassFilter>();
                lowPass.cutoffFrequency = 3200f;
                lowPass.lowpassResonanceQ = 0.6f;

                var reverb = speakerObject.AddComponent<AudioReverbFilter>();
                reverb.reverbPreset = AudioReverbPreset.Hangar;
                reverb.dryLevel = -600f;
                reverb.room = -400f;
                reverb.roomHF = -1800f;
                reverb.decayTime = 4.2f;
                reverb.decayHFRatio = 0.6f;
                reverb.reflectionsLevel = -1400f;
                reverb.reflectionsDelay = 0.05f;
                reverb.reverbLevel = -500f;
                reverb.reverbDelay = 0.06f;
                reverb.diffusion = 92f;
                reverb.density = 88f;

                _speakers[i] = source;
            }

            _next = Time.time + Random.Range(6f, 12f);
        }

        /// <summary>portWeight 0..1 — близость к порту; внутри станции объявления чаще.</summary>
        public void Tick(Vector3 listenerPosition, float portWeight)
        {
            if (_speakers.Length == 0 || _announcing) return;

            if (portWeight <= 0.05f)
            {
                _next = Mathf.Max(_next, Time.time + 12f);
                return;
            }
            if (Time.time < _next) return;

            _next = Time.time + Mathf.Lerp(38f, 15f, Mathf.Clamp01(portWeight)) + Random.Range(0f, 8f);
            StartCoroutine(AnnounceRoutine());
        }

        public void AnnounceNow()
        {
            if (!_announcing) StartCoroutine(AnnounceRoutine());
        }

        private IEnumerator AnnounceRoutine()
        {
            _announcing = true;

            int first = Random.Range(0, _speakers.Length);
            AudioSource speaker = _speakers[first];
            if (speaker == null)
            {
                _announcing = false;
                yield break;
            }

            if (_chimes.Length > 0 && Random.value < 0.75f)
            {
                AudioClip chime = _chimes[Random.Range(0, _chimes.Length)];
                if (chime != null)
                {
                    speaker.PlayOneShot(chime, _chimeVolume * _master);
                    yield return new WaitForSeconds(Mathf.Max(0.9f, chime.length * 0.85f));
                }
            }

            if (_lines.Length > 0)
            {
                AudioClip line = _lines[Random.Range(0, _lines.Length)];
                if (line != null)
                {
                    speaker.PlayOneShot(line, _voiceVolume * _master);

                    // Эхо-повтор на соседнем терминале — объявление «разносится» по станции.
                    if (_speakers.Length > 1 && Random.value < 0.45f)
                    {
                        yield return new WaitForSeconds(Random.Range(0.35f, 0.9f));
                        int second = (first + Random.Range(1, _speakers.Length)) % _speakers.Length;
                        AudioSource echo = _speakers[second];
                        if (echo != null)
                        {
                            echo.pitch = Random.Range(0.985f, 1.015f);
                            echo.PlayOneShot(line, _voiceVolume * 0.55f * _master);
                        }
                    }
                }
            }

            _announcing = false;
        }
    }
}
