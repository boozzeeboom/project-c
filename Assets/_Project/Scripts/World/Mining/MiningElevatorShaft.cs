using System.Collections.Generic;
using ProjectC.Ship;
using UnityEngine;

namespace ProjectC.World.Mining
{
    /// <summary>
    /// T-MINE-GEN01/T-MINE-GEN02: вертикальная шахта процедурного лифта.
    /// Остановки задаются либо шагом floorHeight/floorCount (старые этажные
    /// варианты), либо массивом stopHeights — например [дно, поверхность] для
    /// глубокой шахты «поверхность → грот». Индекс 0 — нижняя остановка.
    /// Если stopHeights пуст, высота берётся из реальных площадок landings,
    /// поэтому пересобранные префабы не зависят от устаревшего override floorHeight.
    /// </summary>
    [DisallowMultipleComponent]
    public class MiningElevatorShaft : MonoBehaviour
    {
        public static readonly List<MiningElevatorShaft> All = new List<MiningElevatorShaft>(4);

        [Header("Этажи")]
        [SerializeField, Min(1f)] private float floorHeight = 4.28f;
        [SerializeField, Min(1)] private int floorCount = 3;
        [Tooltip("Необязательные локальные Y остановок по возрастанию (например: дно, поверхность). " +
                 "Пусто — используются позиции площадок/шаг floorHeight.")]
        [SerializeField] private float[] stopHeights = new float[0];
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

        public float FloorHeight => Mathf.Max(1f, floorHeight);
        public int FloorCount => Mathf.Max(1, (stopHeights != null && stopHeights.Length > 0)
            ? stopHeights.Length
            : floorCount);
        public int StartFloor => Mathf.Clamp(startFloor, 0, FloorCount - 1);
        public MiningElevatorCar Car => car;
        public float Depth => FloorCount > 1
            ? Mathf.Abs(GetFloorLocalY(TopFloor) - GetFloorLocalY(BottomFloor))
            : 0f;

        /// <summary>Верхняя остановка (наибольший локальный Y).</summary>
        public int TopFloor => FindExtremeFloor(true);

        /// <summary>Нижняя остановка (наименьший локальный Y).</summary>
        public int BottomFloor => FindExtremeFloor(false);

        private void Awake()
        {
            ResolveReferences();
            EnsureFloors();
            ResolveReferences();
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

        private void OnValidate()
        {
            floorHeight = Mathf.Max(1f, floorHeight);
            floorCount = Mathf.Max(1, floorCount);
            if (stopHeights != null && stopHeights.Length > 1)
            {
                for (int i = 1; i < stopHeights.Length; i++)
                {
                    float key = stopHeights[i];
                    int j = i - 1;
                    while (j >= 0 && stopHeights[j] > key)
                    {
                        stopHeights[j + 1] = stopHeights[j];
                        j--;
                    }
                    stopHeights[j + 1] = key;
                }
            }
            startFloor = Mathf.Clamp(startFloor, 0, FloorCount - 1);
        }

        public float GetFloorLocalY(int floor)
        {
            int index = Mathf.Clamp(floor, 0, FloorCount - 1);
            if (stopHeights != null && stopHeights.Length > 0)
                return stopHeights[Mathf.Min(index, stopHeights.Length - 1)];

            if (landings != null && index < landings.Length && landings[index] != null)
                return landings[index].localPosition.y;

            return index * FloorHeight;
        }

        public Vector3 GetFloorPosition(int floor)
        {
            return transform.position + Vector3.up * GetFloorLocalY(floor);
        }

        public int GetNearestFloor(float worldY)
        {
            float local = worldY - transform.position.y;
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < FloorCount; i++)
            {
                float distance = Mathf.Abs(GetFloorLocalY(i) - local);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }
            return best;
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

        /// <summary>Достроить недостающие остановки из префабов (рантайм/генератор).</summary>
        public void EnsureFloors()
        {
            ResolveReferences();
            if (landings == null) landings = new Transform[0];

            int built = landings.Length;
            if (built >= FloorCount)
                return;

            if (segmentPrefab == null || landingPrefab == null)
            {
                Debug.LogWarning("[MiningElevatorShaft] floorCount больше собранных остановок, " +
                                 "но segmentPrefab/landingPrefab не назначены — шахта не достроена.", this);
                return;
            }

            Transform parent = floorRoot != null ? floorRoot : transform;
            var list = new List<Transform>(landings);
            for (int i = built; i < FloorCount; i++)
            {
                float y = GetFloorLocalY(i);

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
                headAnchor.localPosition = new Vector3(0f, GetFloorLocalY(TopFloor) + FloorHeight, 0f);
        }

        /// <summary>
        /// Найти остановку, на которой стоит актёр (по вертикали и горизонтали до площадки).
        /// Нужно F-взаимодействию, чтобы не открывать ворота чужого этажа и не
        /// «проглатывать» вызов, когда кабина далеко.
        /// </summary>
        public bool TryResolveFloorForActor(Vector3 worldPosition, out int floor, out float distance)
        {
            floor = -1;
            distance = float.MaxValue;
            float actorLocalY = worldPosition.y - transform.position.y;
            float tolerance = Mathf.Max(1.2f, FloorHeight * 0.45f);

            for (int i = 0; i < FloorCount; i++)
            {
                float floorY = GetFloorLocalY(i);
                if (Mathf.Abs(actorLocalY - floorY) > tolerance)
                    continue;

                Transform landing = GetLanding(i);
                Vector3 anchor = landing != null
                    ? landing.position
                    : transform.position + Vector3.up * floorY;
                Vector3 delta = new Vector3(worldPosition.x - anchor.x, 0f, worldPosition.z - anchor.z);
                float d = delta.magnitude;
                if (d < distance)
                {
                    distance = d;
                    floor = i;
                }
            }

            return floor >= 0;
        }

        public static MiningElevatorShaft FindNearestForActor(Vector3 position, float range,
            out int floor, out float distance)
        {
            MiningElevatorShaft best = null;
            floor = -1;
            distance = float.MaxValue;
            float bestSq = range * range;

            for (int i = All.Count - 1; i >= 0; i--)
            {
                MiningElevatorShaft shaft = All[i];
                if (shaft == null)
                {
                    All.RemoveAt(i);
                    continue;
                }

                if (!shaft.isActiveAndEnabled)
                    continue;

                if (!shaft.TryResolveFloorForActor(position, out int shaftFloor, out float shaftDistance))
                    continue;

                if (shaftDistance * shaftDistance > bestSq)
                    continue;

                if (shaftDistance < distance)
                {
                    distance = shaftDistance;
                    floor = shaftFloor;
                    best = shaft;
                }
            }

            return best;
        }

        private int FindExtremeFloor(bool highest)
        {
            int best = 0;
            float bestY = GetFloorLocalY(0);
            for (int i = 1; i < FloorCount; i++)
            {
                float y = GetFloorLocalY(i);
                if ((highest && y > bestY) || (!highest && y < bestY))
                {
                    bestY = y;
                    best = i;
                }
            }
            return best;
        }

        private void ResolveReferences()
        {
            if (car == null)
                car = GetComponentInChildren<MiningElevatorCar>(true);

            if (landings == null || landings.Length == 0)
            {
                var list = new List<Transform>(FloorCount);
                foreach (Transform t in GetComponentsInChildren<Transform>(true))
                {
                    if (t == transform) continue;
                    if (t.name.StartsWith("Landing", System.StringComparison.Ordinal))
                        list.Add(t);
                }

                list.Sort((a, b) => a.position.y.CompareTo(b.position.y));
                landings = list.ToArray();
            }
        }
    }
}
