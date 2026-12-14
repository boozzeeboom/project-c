using UnityEngine;

namespace ProjectC.World.VoxelMine
{
    // Точка входа портала на якоре (T-VOX10b): будит MinePortalService на этом peer
    // и регистрирует якорь. Сама клавиша F не поллится — вход идёт через F-цепочку
    // NetworkPlayer (TryInteractNearestMinePortal), чтобы не обходить её гарды.
    // Ставится на тот же GO, что и MinePortalAnchor (поверхность и шахта).
    public sealed class MinePortalInteractor : MonoBehaviour
    {
        [SerializeField] private PortalPairRegistry _registry;
        [SerializeField] private VoxelMineConfig _config;

        private MinePortalAnchor _anchor;

        private void Awake()
        {
            MinePortalService.Ensure(_registry, _config);
            _anchor = GetComponent<MinePortalAnchor>();
            Register();
        }

        private void OnEnable()
        {
            Register();
        }

        private void OnDisable()
        {
            if (_anchor != null && MinePortalService.Instance != null)
            {
                MinePortalService.Instance.UnregisterAnchor(_anchor);
            }
        }

        private void Register()
        {
            if (_anchor == null)
            {
                _anchor = GetComponent<MinePortalAnchor>();
            }

            MinePortalService svc = MinePortalService.Ensure(_registry, _config);
            if (svc != null)
            {
                svc.RegisterAnchor(_anchor);
            }
        }
    }
}
