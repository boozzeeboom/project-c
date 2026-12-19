using System;
using UnityEngine;

namespace ProjectC.World.Mining
{
    /// <summary>
    /// T-MINE-GEN01: паспорт сгенерированной шахты.
    /// Сид, этажность, тоннели, якоря для будущих систем (каталог FO, навигация,
    /// спавн NPC/лута, освещение по бюджету). Создаётся editor-генератором
    /// MiningSiteGenerator и живёт на корне префаба MINE_SITE_&lt;seed&gt;.
    /// </summary>
    [DisallowMultipleComponent]
    public class MiningSiteInfo : MonoBehaviour
    {
        [Serializable]
        public struct TunnelInfo
        {
            [Tooltip("Имя тоннеля (Tunnel_E / Tunnel_N / …).")]
            public string Id;
            [Tooltip("Число сегментов по 4 м.")]
            public int Segments;
            [Tooltip("Длина тоннеля в метрах (от входа до тупика).")]
            public float Length;
            [Tooltip("Позиция корня тоннеля в локальных координатах сайта.")]
            public Vector3 RootLocalPosition;
            [Tooltip("Поворот тоннеля вокруг Y (корень смотрит +X вдоль рельсов).")]
            public float Yaw;
        }

        [Header("Генерация")]
        [SerializeField] private int seed;
        [SerializeField] private string generatedAt;
        [SerializeField] private TunnelInfo[] tunnels = new TunnelInfo[0];

        [Header("Состав")]
        [SerializeField] private int floorCount;
        [Tooltip("Глубина шахты от поверхности до грота, м (0 у старых этажных сайтов).")]
        [SerializeField] private float shaftDepth;
        [SerializeField] private int propCount;
        [SerializeField] private Bounds localBounds;

        [Header("Якоря")]
        [Tooltip("Центр двора — точка спавна/навигации/FO-проверок.")]
        [SerializeField] private Transform yardCenter;
        [Tooltip("Точки у входов в тоннели (середина портала).")]
        [SerializeField] private Transform[] tunnelMouths = new Transform[0];
        [SerializeField] private MiningElevatorShaft shaft;
        [Tooltip("Верхняя площадка шахты на поверхности (y = 0 сайта).")]
        [SerializeField] private Transform surfaceLanding;
        [Tooltip("Нижняя площадка шахты в гроте (y = -shaftDepth).")]
        [SerializeField] private Transform grottoLanding;
        [Tooltip("Корень закрытой комнаты-грота под шахтой.")]
        [SerializeField] private Transform grotto;
        [Tooltip("Пустой якорь под портал в воксельную шахту внутри грота.")]
        [SerializeField] private Transform grottoPortalAnchor;
        [SerializeField] private MiningRailPath[] rails = new MiningRailPath[0];

        public int Seed => seed;
        public string GeneratedAt => generatedAt;
        public int FloorCount => floorCount;
        public float ShaftDepth => shaftDepth;
        public int PropCount => propCount;
        public int TunnelCount => tunnels != null ? tunnels.Length : 0;
        public TunnelInfo[] Tunnels => tunnels;
        public Bounds LocalBounds => localBounds;
        public Transform YardCenter => yardCenter;
        public Transform[] TunnelMouths => tunnelMouths;
        public MiningElevatorShaft Shaft => shaft;
        public Transform SurfaceLanding => surfaceLanding;
        public Transform GrottoLanding => grottoLanding;
        public Transform Grotto => grotto;
        public Transform GrottoPortalAnchor => grottoPortalAnchor;
        public MiningRailPath[] Rails => rails;

        /// <summary>Суммарная длина рельсовых путей сайта, м.</summary>
        public float TotalRailLength
        {
            get
            {
                if (rails == null) return 0f;
                float sum = 0f;
                for (int i = 0; i < rails.Length; i++)
                    if (rails[i] != null) sum += rails[i].TotalLength;
                return sum;
            }
        }

        /// <summary>Ближайший вход в тоннель (для спавна NPC/лута у порталов).</summary>
        public Transform GetNearestTunnelMouth(Vector3 worldPosition)
        {
            if (tunnelMouths == null) return null;
            Transform best = null;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < tunnelMouths.Length; i++)
            {
                Transform t = tunnelMouths[i];
                if (t == null) continue;
                float sqr = (t.position - worldPosition).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = t;
                }
            }

            return best;
        }
    }
}
