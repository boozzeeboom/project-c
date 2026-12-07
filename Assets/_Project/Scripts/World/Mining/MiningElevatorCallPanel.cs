using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.Mining
{
    /// <summary>
    /// T-MINE-GEN01: панель вызова лифта на площадке этажа.
    /// Если car/floorIndex не назначены вручную, находит шахту в родителях
    /// и вычисляет этаж по высоте площадки.
    /// </summary>
    [DisallowMultipleComponent]
    public class MiningElevatorCallPanel : MonoBehaviour
    {
        public static readonly List<MiningElevatorCallPanel> All = new List<MiningElevatorCallPanel>(8);

        [SerializeField] private MiningElevatorCar car;
        [SerializeField, Min(0)] private int floorIndex;
        [SerializeField, Min(0.5f)] private float interactionRadius = 2.6f;
        [SerializeField] private string displayName = "Вызов лифта";

        public string DisplayName => displayName;
        public float InteractionRadius => interactionRadius;
        public Vector3 Position => transform.position;
        public int FloorIndex => floorIndex;
        public MiningElevatorCar Car => car;

        private void Awake()
        {
            MiningElevatorShaft shaft = GetComponentInParent<MiningElevatorShaft>();
            if (shaft != null)
            {
                if (car == null)
                    car = shaft.Car;
                floorIndex = shaft.GetNearestFloor(transform.position.y);
            }
        }

        private void OnEnable()
        {
            if (!All.Contains(this))
                All.Add(this);
        }

        private void OnDisable()
        {
            All.Remove(this);
        }

        public void RequestCall()
        {
            if (car != null)
                car.CallToFloor(floorIndex);
        }

        public static MiningElevatorCallPanel FindNearest(Vector3 position, float range)
        {
            MiningElevatorCallPanel best = null;
            float bestSq = range * range;
            for (int i = All.Count - 1; i >= 0; i--)
            {
                MiningElevatorCallPanel panel = All[i];
                if (panel == null)
                {
                    All.RemoveAt(i);
                    continue;
                }

                if (!panel.isActiveAndEnabled)
                    continue;

                float sq = (panel.Position - position).sqrMagnitude;
                if (sq <= bestSq)
                {
                    bestSq = sq;
                    best = panel;
                }
            }

            return best;
        }
    }
}
