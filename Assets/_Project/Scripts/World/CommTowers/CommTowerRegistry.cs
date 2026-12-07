// CommTowerRegistry.cs (T-COMMT10)
// Клиентский реестр поставленных башен связи. Рация (T) и карта (M) не ищут
// объекты по сцене — они спрашивают реестр. Список живёт до выхода из Play Mode.

using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.CommTowers
{
    public static class CommTowerRegistry
    {
        private static readonly List<CommTowerInstance> TowersBuffer =
            new List<CommTowerInstance>(128);

        public static IReadOnlyList<CommTowerInstance> Towers => TowersBuffer;
        public static int Count => TowersBuffer.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            TowersBuffer.Clear();
            CommTowerComms.ResetState();
        }

        internal static void Register(CommTowerInstance tower)
        {
            if (tower == null || TowersBuffer.Contains(tower)) return;
            TowersBuffer.Add(tower);
        }

        internal static void Unregister(CommTowerInstance tower)
        {
            if (tower == null) return;
            TowersBuffer.Remove(tower);
        }

        /// <summary>Башни, в чьей зоне связи лежит точка; ближайшие первыми.</summary>
        public static int CollectInZone(Vector3 worldPoint, List<CommTowerInstance> buffer)
        {
            buffer.Clear();
            for (int i = 0; i < TowersBuffer.Count; i++)
            {
                CommTowerInstance tower = TowersBuffer[i];
                if (tower == null || !tower.IsOperational) continue;
                if (!tower.IsInZone(worldPoint)) continue;
                buffer.Add(tower);
            }
            buffer.Sort((a, b) => a.DistanceTo(worldPoint).CompareTo(b.DistanceTo(worldPoint)));
            return buffer.Count;
        }

        /// <summary>Ближайшая башня в мире (не только в зоне) — подсказка в рации.</summary>
        public static CommTowerInstance FindNearest(Vector3 worldPoint, out float distance)
        {
            CommTowerInstance best = null;
            distance = float.MaxValue;
            for (int i = 0; i < TowersBuffer.Count; i++)
            {
                CommTowerInstance tower = TowersBuffer[i];
                if (tower == null || !tower.IsOperational) continue;
                float d = tower.DistanceTo(worldPoint);
                if (d < distance)
                {
                    distance = d;
                    best = tower;
                }
            }
            return best;
        }
    }
}
