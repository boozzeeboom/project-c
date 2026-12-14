using UnityEngine;

namespace ProjectC.World.VoxelMine
{
    public enum PortalSide
    {
        Surface = 0,
        Mine = 1,
    }

    // Якорь портала на пустом GO (T-VOX02, план v2 §1.1).
    // Сознательно БЕЗ NetworkObject и без коллайдера в dormant-фазе:
    // сиблинг под корнем сцены едет при F8 бесплатно, гейт B каталога
    // пилота якоря не видит (09S §3.1). Интеракт добавляется в T-VOX10.
    // Трансформ якоря обязан быть с scale=1 (маппинг считает матрицы как есть).
    public sealed class MinePortalAnchor : MonoBehaviour
    {
        [Header("Пара")]
        [SerializeField] private string _pairId = "";
        [SerializeField] private string _anchorId = "";
        [SerializeField] private PortalSide _side = PortalSide.Surface;

        public string PairId
        {
            get { return _pairId; }
        }

        public string AnchorId
        {
            get { return _anchorId; }
        }

        public PortalSide Side
        {
            get { return _side; }
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = _side == PortalSide.Mine ? new Color(1f, 0.55f, 0.15f) : new Color(0.25f, 0.7f, 1f);
            Gizmos.DrawWireSphere(transform.position, 1.2f);
            Gizmos.DrawLine(transform.position, transform.position + transform.forward * 2f);
        }
    }
}
