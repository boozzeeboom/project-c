using System.Collections.Generic;
using ProjectC.World;
using UnityEngine;

namespace ProjectC.World.Steamworks
{
    /// <summary>
    /// T-PERF40: один Update на весь район вместо 7 234 вызовов SteamworksMover.Update.
    /// Захват 2026-12-09 12:27: SteamworksMover.Update — 6.2 мс кадра, плюс 5+ мс
    /// в UpdateAllRenderers/GRD на перепросчёт габаритов 7 234 сдвинутых рендереров.
    /// Теперь каждая часть знает только «близко/далеко» (гистерезис 120/160 м):
    /// близкие крутятся с той же абсолютной фазой (кадры можно пропускать — поза не копится),
    /// далёкие стоят в базовой позе и не трогают трансформ вообще. Дистанции
    /// перемеряются не все сразу, а срезами по <see cref="checksPerFrame"/>.
    /// Floating Origin безопасен: позиция части и зонд читаются живьём каждый тик.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SteamworksMotionDirector : MonoBehaviour
    {
        [Header("Дистанция анимации (м)")]
        [Tooltip("Ближе этого расстояния движимая часть анимируется (LOD0 у домов ~100 м).")]
        [SerializeField] private float nearDistance = 95f;

        [Tooltip("Дальше этого расстояния часть замирает в базовой позе (гистерезис).")]
        [SerializeField] private float farDistance = 115f;

        [Tooltip("Ближе этого расстояния часть обновляется каждый кадр; дальше (до farDistance) — через кадр.")]
        [SerializeField] private float fullRateDistance = 45f;

        [Tooltip("Сколько частей проверять на дистанцию за кадр. 1 024 = полный обход 7 234 за ~7 кадров.")]
        [SerializeField] private int checksPerFrame = 1024;

        private static readonly List<SteamworksMover> Live = new List<SteamworksMover>(8192);
        private static readonly List<Vector3> LivePositions = new List<Vector3>(8192);
        private static readonly List<SteamworksMover> Near = new List<SteamworksMover>(1024);
        private static SteamworksMotionDirector _instance;
        private static Vector3 _anchorReferencePos;
        private static bool _anchorValid;

        private int _cursor;

        public static bool Active => _instance != null;

        public static void Register(SteamworksMover mover)
        {
            if ((object)mover == null || mover.LiveIndex >= 0) return;
            int idx = Live.Count;
            mover.LiveIndex = idx;
            Live.Add(mover);
            Vector3 pos = mover.CachedTransform.position;
            LivePositions.Add(pos);
            if (idx == 0)
            {
                _anchorReferencePos = pos;
                _anchorValid = true;
            }
        }

        public static void Unregister(SteamworksMover mover)
        {
            if ((object)mover == null) return;
            RemoveFromNear(mover);
            int idx = mover.LiveIndex;
            if (idx < 0 || idx >= Live.Count || !ReferenceEquals(Live[idx], mover)) return;
            int last = Live.Count - 1;
            if (idx != last)
            {
                var tail = Live[last];
                Live[idx] = tail;
                LivePositions[idx] = LivePositions[last];
                if ((object)tail != null) tail.LiveIndex = idx;
            }
            Live.RemoveAt(last);
            LivePositions.RemoveAt(last);
            mover.LiveIndex = -1;
            if (idx == 0) _anchorValid = false;
        }

        private static void AddToNear(SteamworksMover mover)
        {
            if (mover.NearIndex >= 0) return;
            mover.NearIndex = Near.Count;
            Near.Add(mover);
        }

        private static void RemoveFromNear(SteamworksMover mover)
        {
            int idx = mover.NearIndex;
            if (idx < 0 || idx >= Near.Count || !ReferenceEquals(Near[idx], mover)) return;
            int last = Near.Count - 1;
            if (idx != last)
            {
                var tail = Near[last];
                Near[idx] = tail;
                if ((object)tail != null) tail.NearIndex = idx;
            }
            Near.RemoveAt(last);
            mover.NearIndex = -1;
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
            if (host.GetComponent<SteamworksMotionDirector>() == null)
                host.AddComponent<SteamworksMotionDirector>();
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

            float nearSqr = nearDistance * nearDistance;
            float farSqr = farDistance * farDistance;
            float fullRateSqr = fullRateDistance * fullRateDistance;

            // 1. Дистанции — срезом, чтобы 7 234 sqrMagnitude не шли каждый кадр.
            int checks = Mathf.Clamp(checksPerFrame, 64, count);
            for (int i = 0; i < checks; i++)
            {
                int at = _cursor + i;
                if (at >= count) at -= count;
                var mover = Live[at];
                if ((object)mover == null)
                    continue;

                Vector3 position = LivePositions[at];
                float dx = position.x - probe.x;
                float dy = position.y - probe.y;
                float dz = position.z - probe.z;
                float distance = dx * dx + dy * dy + dz * dz;
                bool near = mover.IsNear ? distance <= farSqr : distance <= nearSqr;
                mover.IsVeryNear = distance <= fullRateSqr;
                if (near != mover.IsNear)
                {
                    if (mover != null)
                    {
                        mover.SetNear(near);
                        if (near) AddToNear(mover);
                        else RemoveFromNear(mover);
                    }
                }
            }
            _cursor = count > 0 ? (_cursor + Mathf.Max(1, checks)) % count : 0;

            // 2. Анимация — только по компактному списку Near (без 7 234 проверок Live).
            // Вплотную (<= fullRateDistance) — каждый кадр, дальше до границы LOD0 — через кадр.
            float time = Time.time;
            float unscaled = Time.unscaledTime;
            int parity = Time.frameCount & 1;
            int nearCount = Near.Count;
            for (int i = nearCount - 1; i >= 0; i--)
            {
                var mover = Near[i];
                if (!mover.IsVeryNear && ((i & 1) != parity)) continue;
                if (mover != null)
                    mover.TickFromDirector(time, unscaled);
                else
                    Near.RemoveAt(i);
            }
        }

        private void OnValidate()
        {
            if (farDistance < nearDistance) farDistance = nearDistance;
            if (checksPerFrame < 64) checksPerFrame = 64;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            EnsureExists();
        }
    }
}
