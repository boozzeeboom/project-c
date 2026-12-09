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
        private static readonly List<Vector3> LivePositions = new List<Vector3>(2304);
        private static readonly List<SteamworksAmbientAudio> Audible = new List<SteamworksAmbientAudio>(128);
        private static SteamworksAudioDirector _instance;
        private static Vector3 _anchorReferencePos;
        private static bool _anchorValid;

        private int _cursor;

        public static bool Active => _instance != null;

        /// <summary>Возвращает false, если директора нет — тогда дом играет сам, как раньше.</summary>
        public static bool Register(SteamworksAmbientAudio audio)
        {
            if ((object)audio == null) return _instance != null;
            if (audio.DirectorLiveIndex < 0)
            {
                int idx = Live.Count;
                audio.DirectorLiveIndex = idx;
                Live.Add(audio);
                Vector3 pos = audio.CachedTransform.position;
                LivePositions.Add(pos);
                if (idx == 0)
                {
                    _anchorReferencePos = pos;
                    _anchorValid = true;
                }
            }
            return _instance != null;
        }

        public static void Unregister(SteamworksAmbientAudio audio)
        {
            if ((object)audio == null) return;
            RemoveFromAudible(audio);
            int idx = audio.DirectorLiveIndex;
            if (idx < 0 || idx >= Live.Count || !ReferenceEquals(Live[idx], audio)) return;
            int last = Live.Count - 1;
            if (idx != last)
            {
                var tail = Live[last];
                Live[idx] = tail;
                LivePositions[idx] = LivePositions[last];
                if ((object)tail != null) tail.DirectorLiveIndex = idx;
            }
            Live.RemoveAt(last);
            LivePositions.RemoveAt(last);
            audio.DirectorLiveIndex = -1;
            if (idx == 0) _anchorValid = false;
        }

        private static void AddToAudible(SteamworksAmbientAudio audio)
        {
            if (audio.DirectorAudibleIndex >= 0) return;
            audio.DirectorAudibleIndex = Audible.Count;
            Audible.Add(audio);
        }

        private static void RemoveFromAudible(SteamworksAmbientAudio audio)
        {
            int idx = audio.DirectorAudibleIndex;
            if (idx < 0 || idx >= Audible.Count || !ReferenceEquals(Audible[idx], audio)) return;
            int last = Audible.Count - 1;
            if (idx != last)
            {
                var tail = Audible[last];
                Audible[idx] = tail;
                if ((object)tail != null) tail.DirectorAudibleIndex = idx;
            }
            Audible.RemoveAt(last);
            audio.DirectorAudibleIndex = -1;
        }

        private static void SyncWorldRebaseIfNeeded()
        {
            int count = Live.Count;
            if (count == 0) return;
            var anchor = Live[0];
            if (anchor == null) return;
            Vector3 currentAnchor = anchor.CachedTransform.position;
            if (!_anchorValid)
            {
                _anchorReferencePos = currentAnchor;
                _anchorValid = true;
                return;
            }
            Vector3 delta = currentAnchor - _anchorReferencePos;
            if (delta.sqrMagnitude > 0.01f)
            {
                for (int i = 0; i < count; i++)
                    LivePositions[i] += delta;
                _anchorReferencePos = currentAnchor;
            }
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

            if (!SteamworksListenerProbe.TryGetPosition(out var probe)) return;
            SyncWorldRebaseIfNeeded();

            int checks = Mathf.Clamp(checksPerFrame, 32, count);
            for (int i = 0; i < checks; i++)
            {
                int at = _cursor + i;
                if (at >= count) at -= count;
                var audio = Live[at];
                if ((object)audio == null)
                    continue;

                Vector3 pos = LivePositions[at];
                float dx = pos.x - probe.x;
                float dy = pos.y - probe.y;
                float dz = pos.z - probe.z;
                float distanceSqr = dx * dx + dy * dy + dz * dz;
                bool wasAudible = audio.IsAudible;
                bool nowAudible = audio.UpdateAudibilitySqr(distanceSqr);
                if (nowAudible != wasAudible)
                {
                    if (nowAudible) AddToAudible(audio);
                    else RemoveFromAudible(audio);
                }
            }
            _cursor = count > 0 ? (_cursor + Mathf.Max(1, checks)) % count : 0;

            float time = Time.time;
            int audibleCount = Audible.Count;
            for (int i = audibleCount - 1; i >= 0; i--)
            {
                var audio = Audible[i];
                if (audio != null && audio.IsAudible)
                    audio.TickAccents(time);
                else if (audio == null)
                    Audible.RemoveAt(i);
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
