using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.Mining
{
    /// <summary>
    /// T-MINE-GEN01/T-MINE-GEN02: панель вызова лифта на площадке остановки.
    /// Сама находит шахту в родителях и вычисляет остановку по высоте панели,
    /// поэтому работает и на верхней площадке (поверхность), и в гроте.
    /// </summary>
    [DisallowMultipleComponent]
    public class MiningElevatorCallPanel : MonoBehaviour
    {
        public static readonly List<MiningElevatorCallPanel> All = new List<MiningElevatorCallPanel>(8);

        [SerializeField] private MiningElevatorCar car;
        [SerializeField, Min(0)] private int floorIndex;
        [SerializeField, Min(0.5f)] private float interactionRadius = 2.78f;
        [SerializeField] private string displayName = "Вызов лифта";

        private MiningElevatorShaft _shaft;

        public string DisplayName => displayName;
        public float InteractionRadius => interactionRadius;
        public Vector3 Position => transform.position;
        public int FloorIndex => floorIndex;
        public MiningElevatorCar Car => car;
        public MiningElevatorShaft Shaft => _shaft;

        private void Awake()
        {
            Resolve();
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

        private void Resolve()
        {
            if (_shaft == null)
                _shaft = GetComponentInParent<MiningElevatorShaft>();

            if (_shaft != null)
            {
                if (car == null)
                    car = _shaft.Car;
                floorIndex = _shaft.GetNearestFloor(transform.position.y);
            }
        }

        public void RequestCall()
        {
            if (car == null)
                Resolve();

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

                float radius = Mathf.Min(range, panel.InteractionRadius);
                float sq = (panel.Position - position).sqrMagnitude;
                if (sq <= radius * radius && sq <= bestSq)
                {
                    bestSq = sq;
                    best = panel;
                }
            }

            return best;
        }
    }
}
