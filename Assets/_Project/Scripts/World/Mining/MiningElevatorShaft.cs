using System.Collections.Generic;
using ProjectC.Ship;
using UnityEngine;

namespace ProjectC.World.Mining
{
    /// <summary>
    /// T-MINE-GEN01: вертикальная шахта процедурного лифта.
    /// Этажи идут снизу вверх шагом floorHeight; на каждом этаже — площадка
    /// PM_MINE_ELEVATOR_LANDING с воротами. Кабина — MiningElevatorCar.
    /// Если floorCount больше числа собранных этажей, недостающие достраиваются
    /// в Awake из префабов segmentPrefab/landingPrefab (для будущих генераторов).
    /// </summary>
    [DisallowMultipleComponent]
    public class MiningElevatorShaft : MonoBehaviour
    {
        [Header("Этажи")]
        [SerializeField, Min(1f)] private float floorHeight = 4f;
        [SerializeField, Min(1)] private int floorCount = 3;
        [SerializeField, Min(0)] private int startFloor;

        [Header("Ссылки")]
        [SerializeField] private MiningElevatorCar car;
        [SerializeField] private Transform[] landings = new Transform[0];
        [SerializeField] private Transform floorRoot;
        [SerializeField] private Transform headAnchor;

        [Header("Префабы достройки")]
        [SerializeField] private GameObject segmentPrefab;
        [SerializeField] private GameObject landingPrefab;

        private readonly Dictionary<int, DoorController> _landingDoors = new Dictionary<int, DoorController>(8);

        public float FloorHeight => floorHeight;
        public int FloorCount => Mathf.Max(1, floorCount);
        public int StartFloor => Mathf.Clamp(startFloor, 0, FloorCount - 1);
        public MiningElevatorCar Car => car;

        private void Awake()
        {
            ResolveReferences();
            EnsureFloors();
            ResolveReferences();
        }

        private void OnValidate()
        {
            floorHeight = Mathf.Max(1f, floorHeight);
            floorCount = Mathf.Max(1, floorCount);
            startFloor = Mathf.Clamp(startFloor, 0, floorCount - 1);
        }

        public float GetFloorLocalY(int floor)
        {
            return Mathf.Clamp(floor, 0, FloorCount - 1) * floorHeight;
        }

        public Vector3 GetFloorPosition(int floor)
        {
            return transform.position + Vector3.up * GetFloorLocalY(floor);
        }

        public int GetNearestFloor(float worldY)
        {
            float local = worldY - transform.position.y;
            return Mathf.Clamp(Mathf.RoundToInt(local / Mathf.Max(0.01f, floorHeight)), 0, FloorCount - 1);
        }

        public Transform GetLanding(int floor)
        {
            ResolveReferences();
            int index = Mathf.Clamp(floor, 0, FloorCount - 1);
            return landings != null && index < landings.Length ? landings[index] : null;
        }

        public DoorController GetLandingDoor(int floor)
        {
            int index = Mathf.Clamp(floor, 0, FloorCount - 1);
            if (_landingDoors.TryGetValue(index, out DoorController door) && door != null)
                return door;

            Transform landing = GetLanding(index);
            door = landing != null ? landing.GetComponentInChildren<DoorController>(true) : null;
            _landingDoors[index] = door;
            return door;
        }

        /// <summary>Достроить недостающие этажи из префабов (рантайм/генератор).</summary>
        public void EnsureFloors()
        {
            ResolveReferences();
            if (landings == null) landings = new Transform[0];

            int built = landings.Length;
            if (built >= FloorCount)
                return;

            if (segmentPrefab == null || landingPrefab == null)
            {
                Debug.LogWarning("[MiningElevatorShaft] floorCount больше собранных этажей, " +
                                 "но segmentPrefab/landingPrefab не назначены — шахта не достроена.", this);
                return;
            }

            Transform parent = floorRoot != null ? floorRoot : transform;
            var list = new List<Transform>(landings);
            for (int i = built; i < FloorCount; i++)
            {
                float y = i * floorHeight;

                GameObject segment = Instantiate(segmentPrefab, parent);
                segment.name = "Segment_" + i;
                segment.transform.localPosition = new Vector3(0f, y, 0f);
                segment.transform.localRotation = Quaternion.identity;

                GameObject landing = Instantiate(landingPrefab, parent);
                landing.name = "Landing_" + i;
                landing.transform.localPosition = new Vector3(0f, y, 0f);
                landing.transform.localRotation = Quaternion.identity;
                list.Add(landing.transform);
            }

            landings = list.ToArray();
            _landingDoors.Clear();

            if (headAnchor != null)
                headAnchor.localPosition = new Vector3(0f, FloorCount * floorHeight, 0f);
        }

        private void ResolveReferences()
        {
            if (car == null)
                car = GetComponentInChildren<MiningElevatorCar>(true);

            if (landings == null || landings.Length == 0)
            {
                var list = new List<Transform>(FloorCount);
                for (int i = 0; i < transform.childCount; i++)
                {
                    Transform child = transform.GetChild(i);
                    if (child.name.StartsWith("Landing"))
                        list.Add(child);
                }

                list.Sort((a, b) => a.localPosition.y.CompareTo(b.localPosition.y));
                landings = list.ToArray();
            }
        }
    }
}
