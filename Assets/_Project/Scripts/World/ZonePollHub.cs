using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World
{
    /// <summary>T-PERF70: общий тикер зон рынка/связи (вместо 141 MonoBehaviour.Update в кадре).</summary>
    public interface IZonePollable
    {
        void TickZonePoll(float deltaTime);
    }

    /// <summary>
    /// T-PERF70: MarketZone (72) и OuterCommZone (69) тикали собственным Update каждый кадр
    /// (~0.24 мс/кадр только на вызовы в редакторе). Зоны регистрируются здесь, а один
    /// скрытый DontDestroyOnLoad-хаб обходит список — снимает нативную диспетчеризацию
    /// 141 MonoBehaviour.Update и сохраняет прежние таймеры/интервалы зон без изменений.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ZonePollHub : MonoBehaviour
    {
        private static readonly List<IZonePollable> Zones = new List<IZonePollable>(160);
        private static ZonePollHub _host;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Zones.Clear();
            _host = null;
        }

        public static void Register(IZonePollable zone)
        {
            if (!Application.isPlaying || zone == null) return;
            if (!Zones.Contains(zone)) Zones.Add(zone);
            if (_host == null) EnsureHost();
        }

        public static void Unregister(IZonePollable zone)
        {
            if (zone != null) Zones.Remove(zone);
        }

        private static void EnsureHost()
        {
            if (_host != null) return;
            var go = new GameObject("[ZonePollHub]");
            DontDestroyOnLoad(go);
            _host = go.AddComponent<ZonePollHub>();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            for (int i = Zones.Count - 1; i >= 0; i--)
            {
                if (i >= Zones.Count) continue;
                var zone = Zones[i];
                if (zone is UnityEngine.Object unityObject && unityObject == null)
                {
                    Zones.RemoveAt(i);
                    continue;
                }
                if (zone != null) zone.TickZonePoll(dt);
            }
        }

        private void OnDestroy()
        {
            if (_host == this) _host = null;
            Zones.Clear();
        }
    }
}
