using System.Collections.Generic;
using ProjectC.World;
using UnityEngine;

namespace ProjectC.World.Steamworks
{
    /// <summary>
    /// T-PERF40: один Update на 2 069 домов вместо 2 069 SteamworksAmbientAudio.Update.
    /// Захват 2026-12-09 12:27: 4 138 AudioSource играли петлю одновременно —
    /// Audibility computation 2.3 мс, AudioSource.Update 1.2 мс, Flush DSP 0.9 мс кадра.
    /// Теперь петля и акценты живут только у домов рядом с игроком (радиус дома + запас,
    /// гистерезис), остальные источники выключены и в FMOD не попадают.
    /// Floating Origin безопасен: позиция дома и зонд читаются живьём.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SteamworksAudioDirector : MonoBehaviour
    {
        [Tooltip("Сколько домов проверять на дистанцию за кадр. 512 = полный обход 2 069 за ~4 кадра.")]
        [SerializeField] private int checksPerFrame = 512;

        private static readonly List<SteamworksAmbientAudio> Live = new List<SteamworksAmbientAudio>(2304);
        private static SteamworksAudioDirector _instance;

        private int _cursor;

        public static bool Active => _instance != null;

        /// <summary>Возвращает false, если директора нет — тогда дом играет сам, как раньше.</summary>
        public static bool Register(SteamworksAmbientAudio audio)
        {
            if (audio == null) return _instance != null;
            if (!Live.Contains(audio)) Live.Add(audio);
            return _instance != null;
        }

        public static void Unregister(SteamworksAmbientAudio audio)
        {
            if (audio == null) return;
            Live.Remove(audio);
        }

        public static void EnsureExists()
        {
            if (_instance != null || !Application.isPlaying) return;

            var host = GameObject.Find(DoorVisibilityBudget.HostName);
            if (host == null)
            {
                host = new GameObject(DoorVisibilityBudget.HostName);
                DontDestroyOnLoad(host);
            }
            if (host.GetComponent<SteamworksAudioDirector>() == null)
                host.AddComponent<SteamworksAudioDirector>();
        }

        private void OnEnable()
        {
            _instance = this;
            SteamworksListenerProbe.Invalidate();
        }

        private void OnDisable()
        {
            if (_instance == this) _instance = null;
        }

        private void Update()
        {
            int count = Live.Count;
            if (count == 0) return;

            SteamworksListenerProbe.TryGetPosition(out var probe);

            int checks = Mathf.Clamp(checksPerFrame, 32, count);
            for (int i = 0; i < checks; i++)
            {
                int at = _cursor + i;
                if (at >= count) at -= count;
                var audio = Live[at];
                if (audio == null)
                {
                    Live.RemoveAt(at);
                    count--;
                    if (_cursor >= count) _cursor = 0;
                    i--;
                    checks--;
                    continue;
                }

                float distance = (audio.transform.position - probe).magnitude;
                audio.UpdateAudibility(distance);
            }
            _cursor = count > 0 ? (_cursor + Mathf.Max(1, checks)) % count : 0;

            float time = Time.time;
            for (int i = 0; i < count; i++)
            {
                var audio = Live[i];
                if (audio != null && audio.IsAudible)
                    audio.TickAccents(time);
            }
        }

        private void OnValidate()
        {
            if (checksPerFrame < 32) checksPerFrame = 32;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            EnsureExists();
        }
    }
}
