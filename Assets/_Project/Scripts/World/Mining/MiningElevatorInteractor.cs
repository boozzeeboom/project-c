using UnityEngine;

namespace ProjectC.World.Mining
{
    /// <summary>
    /// T-MINE-GEN01/T-MINE-GEN02: единая точка входа F-взаимодействия с шахтным
    /// лифтом (кабина + панели вызова + площадка остановки). Вызывается из NetworkPlayer.
    /// </summary>
    public static class MiningElevatorInteractor
    {
        public static bool HasNearby(Vector3 position, float range)
        {
            if (MiningElevatorCar.FindNearest(position, range) != null)
                return true;
            if (MiningElevatorCallPanel.FindNearest(position, range) != null)
                return true;
            return MiningElevatorShaft.FindNearestForActor(position, range, out _, out _) != null;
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

            MiningElevatorShaft shaft = MiningElevatorShaft.FindNearestForActor(position, range,
                out int floor, out _);
            if (shaft != null && shaft.Car != null)
                return shaft.Car.RequestFromOutsideAt(floor);

            if (car != null)
                return car.TryInteractPlayer(position);

            return false;
        }
    }
}
