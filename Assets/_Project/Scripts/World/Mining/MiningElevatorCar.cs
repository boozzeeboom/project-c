using System.Collections.Generic;
using ProjectC.Ship;
using UnityEngine;

namespace ProjectC.World.Mining
{
    /// <summary>
    /// T-MINE-GEN01/T-MINE-GEN02: кабина шахтного лифта.
    /// Ездит по локальной оси Y внутри MiningElevatorShaft, закрывает все ворота
    /// перед отправлением, ждёт их закрытия и открывает ворота остановки прибытия.
    /// Игрок заходит внутрь и переносится вместе с кабиной (кинематический
    /// Rigidbody + moving-platform carry). Стартовая остановка берётся из
    /// MiningElevatorShaft.StartFloor — для шахты «поверхность → грот» это верх.
    /// </summary>
    [DisallowMultipleComponent]
    public class MiningElevatorCar : MonoBehaviour
    {
        public static readonly List<MiningElevatorCar> All = new List<MiningElevatorCar>(4);

        [Header("Шахта")]
        [SerializeField] private MiningElevatorShaft shaft;

        [Header("Движение")]
        [SerializeField, Min(0.2f)] private float moveSpeed = 8f;
        [Tooltip("Скорость с пассажиром вверх: NetworkPlayer переносит вверх не более 0.08 м/кадр " +
                 "(~4.8 м/с при 60 fps), иначе остаток переноса копится и подбрасывает игрока.")]
        [SerializeField, Min(0.2f)] private float riderUpSpeed = 4.4f;
        [Tooltip("Скорость с пассажиром вниз (лимит переноса вниз 0.25 м/кадр).")]
        [SerializeField, Min(0.2f)] private float riderDownSpeed = 7f;
        [SerializeField, Min(0.05f)] private float smoothTime = 0.55f;
        [SerializeField, Min(0f)] private float arriveTolerance = 0.01f;
        [SerializeField, Min(0f)] private float doorCloseDelay = 0.9f;
        [SerializeField] private bool openStartFloorDoors = true;

        [Header("Взаимодействие")]
        [SerializeField, Min(0.5f)] private float interactionRadius = 3.85f;
        [SerializeField] private string displayName = "Шахтный лифт";

        private int _currentFloor;
        private int _targetFloor;
        private int _pendingFloor;
        private float _velocity;
        private float _departTimer;
        private bool _moving;
        private bool _waitingToDepart;
        private Rigidbody _rb;
        private static readonly Collider[] RiderHits = new Collider[16];

        public string DisplayName => displayName;
        public float InteractionRadius => interactionRadius;
        public Vector3 Position => transform.position;
        public bool IsMoving => _moving;
        public bool IsBusy => _moving || _waitingToDepart;
        public int CurrentFloor => _currentFloor;
        public int TargetFloor => _waitingToDepart ? _pendingFloor : _targetFloor;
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
            _pendingFloor = _currentFloor;
            SnapToFloor(_currentFloor);
            if (openStartFloorDoors)
                OpenFloorDoors(_currentFloor);
        }

        private void Update()
        {
            if (shaft == null)
                return;

            if (_waitingToDepart)
            {
                _departTimer -= Time.deltaTime;
                if (_departTimer > 0f)
                    return;

                _waitingToDepart = false;
                if (_pendingFloor == _currentFloor)
                {
                    OpenFloorDoors(_currentFloor);
                    return;
                }

                _targetFloor = _pendingFloor;
                _moving = true;
                _velocity = 0f;
                return;
            }

            if (!_moving)
                return;

            float targetY = shaft.GetFloorLocalY(_targetFloor);
            Vector3 local = transform.localPosition;
            bool ascending = targetY > local.y;
            float maxSpeed = HasRider()
                ? (ascending ? riderUpSpeed : riderDownSpeed)
                : moveSpeed;
            local.y = Mathf.SmoothDamp(local.y, targetY, ref _velocity, smoothTime, maxSpeed);
            transform.localPosition = local;

            if (_rb != null)
                _rb.position = transform.position;

            if (Mathf.Abs(local.y - targetY) <= Mathf.Max(arriveTolerance, 0.015f) &&
                Mathf.Abs(_velocity) < 0.05f)
            {
                SnapToFloor(_targetFloor);
                _currentFloor = _targetFloor;
                _moving = false;
                _velocity = 0f;
                OpenFloorDoors(_currentFloor);
            }
        }

        /// <summary>F внутри кабины: следующая остановка (для двух остановок — противоположная).</summary>
        public void Toggle()
        {
            if (IsBusy)
                return;

            DepartTo(NextFloor(_currentFloor));
        }

        public void MoveNext()
        {
            if (!IsBusy)
                DepartTo(NextFloor(_currentFloor));
        }

        /// <summary>Вызов кабины на остановку (панель на площадке).</summary>
        public void CallToFloor(int floor)
        {
            if (shaft == null || IsBusy)
                return;

            floor = Mathf.Clamp(floor, 0, shaft.FloorCount - 1);
            if (floor == _currentFloor)
            {
                OpenFloorDoors(floor);
                return;
            }

            DepartTo(floor);
        }

        /// <summary>F снаружи: открыть ворота этажа, если кабина здесь, иначе вызвать её.</summary>
        public bool RequestFromOutsideAt(int floor)
        {
            if (shaft == null)
                return false;

            if (IsBusy)
                return true;

            floor = Mathf.Clamp(floor, 0, shaft.FloorCount - 1);
            if (floor == _currentFloor)
            {
                OpenFloorDoors(floor);
                return true;
            }

            DepartTo(floor);
            return true;
        }

        /// <summary>Совместимость: открыть ворота текущей остановки снаружи.</summary>
        public void RequestFromOutside()
        {
            if (!IsBusy)
                OpenFloorDoors(_currentFloor);
        }

        public bool IsPlayerInside(Vector3 worldPosition)
        {
            Vector3 local = transform.InverseTransformPoint(worldPosition);
            // Внутренность кабины: стены на x≈±1.05, задняя стенка z≈-1.25,
            // передний край пола z≈+1.70. Порог площадки начинается с z≈1.65,
            // поэтому ограничиваем z < 1.5 — игрок перед воротами ещё снаружи
            // и F не должен увозить кабину без него.
            return local.x > -1.05f && local.x < 1.05f
                && local.z > -1.2f && local.z < 1.5f
                && local.y > -0.35f && local.y < 2.6f;
        }

        public bool TryInteractPlayer(Vector3 worldPosition)
        {
            if (shaft == null)
                return false;

            if (IsPlayerInside(worldPosition))
            {
                if (IsBusy)
                    return true;

                if (DoorsOpenAt(_currentFloor))
                    DepartTo(NextFloor(_currentFloor));
                else
                    OpenFloorDoors(_currentFloor);
                return true;
            }

            if (IsBusy)
                return false;

            int floor = shaft.GetNearestFloor(worldPosition.y + shaft.FloorHeight * 0.25f);
            return RequestFromOutsideAt(floor);
        }

        private void DepartTo(int floor)
        {
            if (shaft == null || IsBusy)
                return;

            floor = Mathf.Clamp(floor, 0, shaft.FloorCount - 1);
            if (floor == _currentFloor)
            {
                OpenFloorDoors(_currentFloor);
                return;
            }

            CloseAllDoors();
            _pendingFloor = floor;
            _targetFloor = floor;
            _departTimer = Mathf.Max(0.05f, doorCloseDelay);
            _velocity = 0f;
            _waitingToDepart = true;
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

        /// <summary>В кабине есть персонаж (CharacterController) — для выбора безопасной скорости.</summary>
        private bool HasRider()
        {
            Vector3 center = transform.TransformPoint(new Vector3(0f, 1.05f, 0.1f));
            Vector3 halfExtents = new Vector3(1.0f, 1.05f, 1.25f);
            int count = Physics.OverlapBoxNonAlloc(center, halfExtents, RiderHits, transform.rotation,
                ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider hit = RiderHits[i];
                if (hit != null && hit.GetComponentInParent<CharacterController>() != null)
                    return true;
            }
            return false;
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
