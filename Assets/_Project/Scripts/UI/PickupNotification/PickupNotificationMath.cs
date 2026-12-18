using UnityEngine;

namespace ProjectC.UI.PickupNotification
{
    /// <summary>
    /// T-UI23: математика адаптивного круга уведомления о получении/списании предмета.
    /// Кольцо показывает долю от ближайшего «круглого» порога:
    /// 1, 10, 100, 1000, 2000, 3000, 4000, 5000, 10000, 20000..50000, 100000...
    /// Доля = total / порог (например 6 из 10 = 0.6, 11 из 100 = 0.11).
    /// </summary>
    public static class PickupNotificationMath
    {
        public static long GetThreshold(long total)
        {
            if (total <= 1) return 1;
            if (total <= 10) return 10;
            if (total <= 100) return 100;

            // Ряд тысяч: 1..5 × 10^k (1000..5000, затем 10000..50000, 100000...).
            long unit = 1000;
            while (true)
            {
                for (int step = 1; step <= 5; step++)
                {
                    long threshold = unit * step;
                    if (total <= threshold) return threshold;
                }
                if (unit > long.MaxValue / 10) return long.MaxValue;
                unit *= 10;
            }
        }

        public static float GetFill01(long total)
        {
            if (total <= 0) return 0f;
            long threshold = GetThreshold(total);
            if (threshold <= 0) return 0f;
            return Mathf.Clamp01((float)((double)total / threshold));
        }
    }
}
