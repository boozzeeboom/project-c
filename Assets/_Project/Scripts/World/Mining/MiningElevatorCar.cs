using System.Collections.Generic;
using ProjectC.Ship;
using UnityEngine;

namespace ProjectC.World.Mining
{
    /// <summary>
    /// T-MINE-GEN01: кабина шахтного лифта.
    /// Ездит по локальной оси Y внутри MiningElevatorShaft, открывает ворота этажа
    /// при прибытии и закрывает все ворота перед отправлением. Игрок заходит внутрь
    /// и переносится вместе с кабиной (кинематический Rigidbody + moving-platform carry).
    /// </summary>
    [DisallowMultipleComponent]
    public class MiningElevatorCar : MonoBehaviour
    {
        public static readonly List<MiningElevatorCar> All = new List<MiningElevatorCar>(4);

        [Header("Шахта")]
        [SerializeField] private MiningElevatorShaft shaft;

        [Header("Движение")]
        [SerializeField, Min(0.2f)] private float moveSpeed = 2.6f;
        [SerializeField, Min(0.05f)] private float smoothTime = 0.45f;
        [SerializeField, Min(0f)] private float arriveTolerance = 0.01f;

        [Header("Взаимодействие")]
        [SerializeField, Min(0.5f)] private float interactionRadius = 3.6f;
        [SerializeField] private string displayName = "Шахтный лифт";

        private int _currentFloor;
        private int _targetFloor;
        private float _velocity;
        private bool _moving;
        private Rigidbody _rb;

        public string DisplayName => displayName;
        public float InteractionRadius => interactionRadius;
        public Vector3 Position => transform.position;
        public bool IsMoving => _moving;
        public int CurrentFloor => _currentFloor;
        public MiningElevatorShaft Shaft => shaft;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            if (shaft == null)
                shaft = GetComponentInParent<MiningElevatorShaft>();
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

        private void Start()
        {
            if (shaft == null)
            {
                Debug.LogWarning("[MiningElevatorCar] Не найдена MiningElevatorShaft в родителях. Лифт выключен.", this);
                enabled = false;
                return;
            }

            _currentFloor = shaft.StartFloor;
            _targetFloor = _currentFloor;
            SnapToFloor(_currentFloor);
            OpenFloorDoors(_currentFloor);
        }

        private void Update()
        {
            if (!_moving || shaft == null)
                return;

            float targetY = shaft.GetFloorLocalY(_targetFloor);
            Vector3 local = transform.localPosition;
            local.y = Mathf.SmoothDamp(local.y, targetY, ref _velocity, smoothTime, moveSpeed);
            transform.localPosition = local;

            if (_rb != null)
                _rb.position = transform.position;

            if (Mathf.Abs(local.y - targetY) <= arriveTolerance && Mathf.Abs(_velocity) < 0.02f)
            {
                SnapToFloor(_targetFloor);
                _currentFloor = _targetFloor;
                _moving = false;
                _velocity = 0f;
                OpenFloorDoors(_currentFloor);
            }
        }

        /// <summary>F внутри кабины: следующая остановка (по кругу).</summary>
        public void Toggle()
        {
            if (_moving)
                return;

            DepartTo(NextFloor(_currentFloor));
        }

        public void MoveNext()
        {
            if (!_moving)
                DepartTo(NextFloor(_currentFloor));
        }

        /// <summary>Вызов кабины на этаж (панель на площадке).</summary>
        public void CallToFloor(int floor)
        {
            if (shaft == null || _moving)
                return;

            floor = Mathf.Clamp(floor, 0, shaft.FloorCount - 1);
            if (floor == _currentFloor && !_moving)
            {
                OpenFloorDoors(floor);
                return;
            }

            DepartTo(floor);
        }

        /// <summary>Игрок снаружи рядом с кабиной: открыть ворота текущего этажа.</summary>
        public void RequestFromOutside()
        {
            if (!_moving)
                OpenFloorDoors(_currentFloor);
        }

        public bool IsPlayerInside(Vector3 worldPosition)
        {
            Vector3 local = transform.InverseTransformPoint(worldPosition);
            return local.x > -1.3f && local.x < 1.3f
                && local.z > -1.2f && local.z < 1.8f
                && local.y > -0.6f && local.y < 2.7f;
        }

        public bool TryInteractPlayer(Vector3 worldPosition)
        {
            if (_moving)
                return true;

            if (IsPlayerInside(worldPosition))
            {
                if (DoorsOpenAt(_currentFloor))
                    DepartTo(NextFloor(_currentFloor));
                else
                    OpenFloorDoors(_currentFloor);
                return true;
            }

            RequestFromOutside();
            return true;
        }

        private void DepartTo(int floor)
        {
            if (shaft == null)
                return;

            floor = Mathf.Clamp(floor, 0, shaft.FloorCount - 1);
            CloseAllDoors();

            if (floor == _currentFloor)
            {
                OpenFloorDoors(_currentFloor);
                return;
            }

            _targetFloor = floor;
            _moving = true;
            _velocity = 0f;
        }

        private void SnapToFloor(int floor)
        {
            Vector3 local = transform.localPosition;
            local.y = shaft.GetFloorLocalY(floor);
            transform.localPosition = local;
            if (_rb != null)
                _rb.position = transform.position;
        }

        private int NextFloor(int from)
        {
            if (shaft == null)
                return from;
            return (from + 1) % Mathf.Max(1, shaft.FloorCount);
        }

        private bool DoorsOpenAt(int floor)
        {
            DoorController door = shaft != null ? shaft.GetLandingDoor(floor) : null;
            return door != null && door.IsOpen;
        }

        private void OpenFloorDoors(int floor)
        {
            DoorController door = shaft != null ? shaft.GetLandingDoor(floor) : null;
            if (door != null)
                door.Open();
        }

        private void CloseAllDoors()
        {
            if (shaft == null)
                return;

            for (int i = 0; i < shaft.FloorCount; i++)
            {
                DoorController door = shaft.GetLandingDoor(i);
                if (door != null)
                    door.Close();
            }
        }

        public static MiningElevatorCar FindNearest(Vector3 position, float range)
        {
            MiningElevatorCar best = null;
            float bestSq = range * range;
            for (int i = All.Count - 1; i >= 0; i--)
            {
                MiningElevatorCar car = All[i];
                if (car == null)
                {
                    All.RemoveAt(i);
                    continue;
                }

                if (!car.isActiveAndEnabled || !car.enabled)
                    continue;

                float sq = (car.Position - position).sqrMagnitude;
                if (sq <= bestSq)
                {
                    bestSq = sq;
                    best = car;
                }
            }

            return best;
        }
    }
}
