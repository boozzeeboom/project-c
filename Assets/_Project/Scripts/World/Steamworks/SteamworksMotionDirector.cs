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
        [SerializeField] private float nearDistance = 120f;

        [Tooltip("Дальше этого расстояния часть замирает в базовой позе (гистерезис).")]
        [SerializeField] private float farDistance = 160f;

        [Tooltip("Сколько частей проверять на дистанцию за кадр. 2 000 = полный обход 7 234 за ~4 кадра.")]
        [SerializeField] private int checksPerFrame = 2000;

        private static readonly List<SteamworksMover> Live = new List<SteamworksMover>(8192);
        private static SteamworksMotionDirector _instance;

        private int _cursor;

        public static bool Active => _instance != null;

        public static void Register(SteamworksMover mover)
        {
            if (mover == null || Live.Contains(mover)) return;
            Live.Add(mover);
        }

        public static void Unregister(SteamworksMover mover)
        {
            if (mover == null) return;
            Live.Remove(mover);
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

            SteamworksListenerProbe.TryGetPosition(out var probe);
            float nearSqr = nearDistance * nearDistance;
            float farSqr = farDistance * farDistance;

            // 1. Дистанции — срезом, чтобы 7 234 sqrMagnitude не шли каждый кадр.
            int checks = Mathf.Clamp(checksPerFrame, 64, count);
            for (int i = 0; i < checks; i++)
            {
                int at = _cursor + i;
                if (at >= count) at -= count;
                var mover = Live[at];
                if (mover == null)
                {
                    Live.RemoveAt(at);
                    count--;
                    if (_cursor >= count) _cursor = 0;
                    i--;
                    checks--;
                    continue;
                }

                Vector3 position = mover.transform.position;
                float distance = (position - probe).sqrMagnitude;
                bool near = mover.IsNear ? distance <= farSqr : distance <= nearSqr;
                if (near != mover.IsNear) mover.SetNear(near);
            }
            _cursor = count > 0 ? (_cursor + Mathf.Max(1, checks)) % count : 0;

            // 2. Анимация — только близких. Дальние в списке, но их трансформ не трогаем.
            float time = Time.time;
            float unscaled = Time.unscaledTime;
            for (int i = 0; i < count; i++)
            {
                var mover = Live[i];
                if (mover != null && mover.IsNear)
                    mover.TickFromDirector(time, unscaled);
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
