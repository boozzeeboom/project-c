using UnityEngine;

namespace ProjectC.World.Mining
{
    /// <summary>
    /// T-MINE-GEN01: единая точка входа F-взаимодействия с шахтным лифтом
    /// (кабина + панели вызова). Вызывается из NetworkPlayer.
    /// </summary>
    public static class MiningElevatorInteractor
    {
        public static bool HasNearby(Vector3 position, float range)
        {
            return MiningElevatorCar.FindNearest(position, range) != null
                || MiningElevatorCallPanel.FindNearest(position, range) != null;
        }

        public static bool TryInteract(Vector3 position, float range)
        {
            MiningElevatorCar car = MiningElevatorCar.FindNearest(position, range);
            if (car != null && car.IsPlayerInside(position))
                return car.TryInteractPlayer(position);

            MiningElevatorCallPanel panel = MiningElevatorCallPanel.FindNearest(position, range);
            if (panel != null)
            {
                panel.RequestCall();
                return true;
            }

            if (car != null)
                return car.TryInteractPlayer(position);

            return false;
        }
    }
}
