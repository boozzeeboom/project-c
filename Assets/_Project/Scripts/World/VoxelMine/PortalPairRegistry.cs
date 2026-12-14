using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.VoxelMine
{
    // Режим отражения относительного смещения между якорями пары (план v2 §1.1).
    public enum PortalMirrorMode
    {
        Identity = 0, // тот же XZ со сдвигом по Y (наш случай)
        FlipX = 1,
        FlipZ = 2,
        FlipXZ = 3,
    }

    // Одна пара порталов поверхность <-> шахта (уточнение 1 владельца, T-VOX02).
    // Связка — только ID; мировые позиции не хранятся (после F8 они мертвы):
    // телепорт считается по текущим трансфорпам якорей (PortalCoordinateMapping).
    [Serializable]
    public sealed class PortalPair
    {
        [Tooltip("Стабильный ID пары, напр. mine_0_0__portal_a. Менять нельзя после авторства.")]
        public string PairId = "";

        [Header("Поверхность")]
        public string SurfaceScenePath = "Assets/_Project/Scenes/World/WorldScene_0_0.unity";
        public string SurfaceAnchorId = "";

        [Header("Шахта (тот же XZ, ниже Y)")]
        public string MineScenePath = "Assets/_Project/Scenes/World/MineScene_0_0.unity";
        public string MineAnchorId = "";

        [Header("Маппинг")]
        public PortalMirrorMode MirrorMode = PortalMirrorMode.Identity;
        [Tooltip("Дополнительный локальный сдвиг точки прибытия от якоря назначения.")]
        public Vector3 LandingOffsetLocal = Vector3.zero;
    }

    // Реестр пар порталов (SO). В проде пуст до спайка T-VOX10 (dormant).
    [CreateAssetMenu(menuName = "ProjectC/World/Portal Pair Registry", fileName = "PortalPairRegistry")]
    public sealed class PortalPairRegistry : ScriptableObject
    {
        [SerializeField] private List<PortalPair> _pairs = new List<PortalPair>();

        public IReadOnlyList<PortalPair> Pairs
        {
            get { return _pairs; }
        }

        public bool IsEmpty
        {
            get { return _pairs == null || _pairs.Count == 0; }
        }

        public PortalPair FindById(string pairId)
        {
            if (_pairs == null || string.IsNullOrEmpty(pairId))
            {
                return null;
            }

            for (int i = 0; i < _pairs.Count; i++)
            {
                if (_pairs[i].PairId == pairId)
                {
                    return _pairs[i];
                }
            }

            return null;
        }
    }
}
