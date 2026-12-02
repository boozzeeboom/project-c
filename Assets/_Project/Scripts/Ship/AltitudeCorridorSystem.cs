using System;
using System.Collections.Generic;
using ProjectC.Player;
using ProjectC.World.FloatingOrigin;
using UnityEngine;

namespace ProjectC.Ship
{
    public class AltitudeCorridorSystem : MonoBehaviour
    {
        [Header("Коридоры")]
        public List<AltitudeCorridorData> corridors = new List<AltitudeCorridorData>();

        [Min(0f)]
        [SerializeField] private float cityExitMargin = 100f;

        private AltitudeCorridorData _globalCorridor;
        private AltitudeCorridorData _fallbackCorridor;
        private static AltitudeCorridorSystem _instance;

        public static AltitudeCorridorSystem Instance => _instance;
        public AltitudeCorridorData GlobalCorridor => _globalCorridor;
        public Func<ShipController, AltitudeCorridorData, bool> RegistrationCheck { get; set; }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }

            _instance = this;
            FindGlobalCorridor();
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            if (_fallbackCorridor != null) Destroy(_fallbackCorridor);
        }

        private void FindGlobalCorridor()
        {
            _globalCorridor = null;
            foreach (var corridor in corridors)
            {
                if (corridor != null && corridor.isEnabled && corridor.isGlobal && corridor.HasValidBounds)
                {
                    _globalCorridor = corridor;
                    break;
                }
            }

            if (_globalCorridor != null) return;

            if (_fallbackCorridor == null)
            {
                _fallbackCorridor = ScriptableObject.CreateInstance<AltitudeCorridorData>();
                _fallbackCorridor.hideFlags = HideFlags.DontSave;
                _fallbackCorridor.corridorId = "global";
                _fallbackCorridor.displayName = "Global Corridor";
                _fallbackCorridor.isGlobal = true;
                _fallbackCorridor.minAltitude = 1200f;
                _fallbackCorridor.maxAltitude = 4450f;
                _fallbackCorridor.warningMargin = 100f;
                _fallbackCorridor.criticalUpperMargin = 200f;
            }
            _globalCorridor = _fallbackCorridor;
            Debug.LogWarning("[AltitudeCorridorSystem] Нет корректного глобального коридора; используются резервные границы.", this);
        }

        private bool CanEnter(AltitudeCorridorData corridor, ShipController ship)
        {
            return corridor != null && corridor.HasValidCityZone &&
                   (!corridor.requiresRegistration ||
                    (ship != null && RegistrationCheck != null && RegistrationCheck(ship, corridor)));
        }

        public AltitudeCorridorData GetActiveCorridor(Vector3 shipPosition,
            AltitudeCorridorData previous = null, ShipController ship = null)
        {
            if (CanEnter(previous, ship) && corridors.Contains(previous) &&
                previous.IsInCityZone(shipPosition, cityExitMargin))
                return previous;

            return FindCityCorridor(shipPosition, 0f, ship) ?? _globalCorridor;
        }

        public AltitudeCorridorData FindCityCorridor(Vector3 position, float extraRadius = 0f,
            ShipController ship = null)
        {
            AltitudeCorridorData closest = null;
            float closestDistance = float.MaxValue;
            foreach (var corridor in corridors)
            {
                if (!CanEnter(corridor, ship) || !corridor.IsInCityZone(position, extraRadius)) continue;
                Vector3 center = corridor.RuntimeCityCenter;
                float deltaX = position.x - center.x;
                float deltaZ = position.z - center.z;
                float distance = deltaX * deltaX + deltaZ * deltaZ;
                if (distance >= closestDistance) continue;
                closestDistance = distance;
                closest = corridor;
            }
            return closest;
        }

        public AltitudeStatus ValidateAltitude(Vector3 position, AltitudeCorridorData corridor = null)
        {
            corridor = corridor != null ? corridor : GetActiveCorridor(position);
            return corridor != null ? corridor.GetStatus(WorldAltitude.FromRuntimeY(position.y)) : AltitudeStatus.Safe;
        }

        public bool IsInCityZone(Vector3 position, string cityId)
        {
            foreach (var corridor in corridors)
            {
                if (corridor != null && corridor.corridorId == cityId && corridor.IsInCityZone(position))
                    return true;
            }
            return false;
        }

        public List<AltitudeCorridorData> GetCityCorridors()
        {
            var result = new List<AltitudeCorridorData>();
            foreach (var corridor in corridors)
                if (corridor != null && corridor.HasValidCityZone)
                    result.Add(corridor);
            return result;
        }

        public void SetCorridors(List<AltitudeCorridorData> newCorridors)
        {
            var copy = newCorridors != null ? new List<AltitudeCorridorData>(newCorridors) : new List<AltitudeCorridorData>();
            corridors.Clear();
            corridors.AddRange(copy);
            FindGlobalCorridor();
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("Tools/Project C/Validate Altitude Corridors")]
        public static void ValidateCorridors()
        {
            var system = FindAnyObjectByType<AltitudeCorridorSystem>();
            if (system == null)
            {
                Debug.LogWarning("[AltitudeCorridorSystem] Система не найдена в открытой сцене.");
                return;
            }

            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int globalCount = 0;
            foreach (var corridor in system.corridors)
            {
                if (corridor == null || !corridor.isEnabled) continue;
                if (corridor.isGlobal) globalCount++;
                if (string.IsNullOrWhiteSpace(corridor.corridorId) || !ids.Add(corridor.corridorId) ||
                    !corridor.HasValidBounds || (!corridor.isGlobal && !corridor.HasValidCityZone))
                    Debug.LogWarning($"[AltitudeCorridorSystem] Некорректный коридор: {corridor.name}", corridor);
                if (corridor.warningMargin * 2f > corridor.maxAltitude - corridor.minAltitude)
                    Debug.LogWarning($"[AltitudeCorridorSystem] Зоны предупреждений пересекаются: {corridor.name}", corridor);
            }
            if (globalCount != 1)
                Debug.LogWarning($"[AltitudeCorridorSystem] Ожидается один глобальный коридор, найдено: {globalCount}.", system);
            else
                Debug.Log("[AltitudeCorridorSystem] Проверка коридоров завершена; см. предупреждения выше.", system);
        }

        private void OnDrawGizmosSelected()
        {
            if (corridors == null) return;
            Gizmos.color = Color.cyan;
            foreach (var corridor in corridors)
            {
                if (corridor == null || !corridor.HasValidCityZone) continue;
                Vector3 center = Application.isPlaying ? corridor.RuntimeCityCenter : corridor.cityCenter;
                float lower = Application.isPlaying ? corridor.RuntimeMinY : corridor.minAltitude;
                float upper = Application.isPlaying ? corridor.RuntimeMaxY : corridor.maxAltitude;
                UnityEditor.Handles.color = Color.cyan;
                UnityEditor.Handles.DrawWireDisc(new Vector3(center.x, lower, center.z), Vector3.up, corridor.cityRadius);
                UnityEditor.Handles.DrawWireDisc(new Vector3(center.x, upper, center.z), Vector3.up, corridor.cityRadius);
            }
        }
#endif
    }
}
