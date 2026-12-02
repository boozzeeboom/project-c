using UnityEngine;
using ProjectC.World.FloatingOrigin;
using ProjectC.World.FloatingOrigin.Network;

namespace ProjectC.Ship
{
    /// <summary>
    /// Данные коридора высот — ScriptableObject для настройки в Inspector.
    /// Глобальные и городские коридоры хранятся в отдельных ассетах.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectC/Ship/Altitude Corridor Data", fileName = "AltitudeCorridor")]
    public class AltitudeCorridorData : ScriptableObject
    {
        [Header("Идентификатор")]
        [Tooltip("Уникальный ID коридора (например: 'global', 'primus', 'tertius')")]
        public string corridorId;

        [Tooltip("Отображаемое имя в HUD")]
        public string displayName;

        [Header("Границы Высот (метры)")]
        [Tooltip("Минимальная безопасная высота в метрах от нуля исходной сцены")]
        public float minAltitude;

        [Tooltip("Максимальная безопасная высота в метрах от нуля исходной сцены")]
        public float maxAltitude;

        [Tooltip("Расстояние до warning (м) — предупреждение при приближении к границе")]
        public float warningMargin = 100f;

        [Tooltip("Запас для критической верхней границы (м)")]
        public float criticalUpperMargin = 200f;

        [Header("Тип Коридора")]
        [Tooltip("Включает коридор в выбор, навигацию и карту")]
        public bool isEnabled = true;

        [Tooltip("true = глобальный коридор, false = локальный городской")]
        public bool isGlobal;

        [Header("Городские Параметры (только для локальных коридоров)")]
        [Tooltip("Центр города в исходных мировых координатах, до ребейза")]
        public Vector3 cityCenter;

        [Tooltip("Радиус города (м)")]
        public float cityRadius = 500f;

        [Tooltip("Корабль должен быть зарегистрирован для доступа к коридору города")]
        public bool requiresRegistration;

        public Vector3 RuntimeCityCenter => cityCenter + GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset;
        public float RuntimeMinY => WorldAltitude.ToRuntimeY(minAltitude);
        public float RuntimeMaxY => WorldAltitude.ToRuntimeY(maxAltitude);

        /// <summary>
        /// Проверить находится ли позиция в радиусе города.
        /// </summary>
        public bool IsInCityZone(Vector3 position, float extraRadius = 0f)
        {
            if (!HasValidCityZone) return false;
            Vector3 center = RuntimeCityCenter;
            float radius = Mathf.Max(0f, cityRadius + extraRadius);
            float deltaX = position.x - center.x;
            float deltaZ = position.z - center.z;
            return deltaX * deltaX + deltaZ * deltaZ <= radius * radius;
        }

        public bool HasValidBounds =>
            !float.IsNaN(minAltitude) && !float.IsInfinity(minAltitude) &&
            !float.IsNaN(maxAltitude) && !float.IsInfinity(maxAltitude) &&
            !float.IsNaN(warningMargin) && !float.IsInfinity(warningMargin) &&
            !float.IsNaN(criticalUpperMargin) && !float.IsInfinity(criticalUpperMargin) &&
            minAltitude < maxAltitude && warningMargin >= 0f && criticalUpperMargin >= 0f;

        public bool HasValidCityZone => isEnabled && !isGlobal && HasValidBounds &&
            !float.IsNaN(cityRadius) && !float.IsInfinity(cityRadius) && cityRadius > 0f &&
            !float.IsNaN(cityCenter.x) && !float.IsInfinity(cityCenter.x) &&
            !float.IsNaN(cityCenter.y) && !float.IsInfinity(cityCenter.y) &&
            !float.IsNaN(cityCenter.z) && !float.IsInfinity(cityCenter.z);

        /// <summary>
        /// Получить статус для высоты в метрах от нуля исходной сцены.
        /// </summary>
        public AltitudeStatus GetStatus(float altitudeMeters)
        {
            if (altitudeMeters < minAltitude)
                return AltitudeStatus.DangerLower;

            if (altitudeMeters > maxAltitude + criticalUpperMargin)
                return AltitudeStatus.DangerUpper;

            if (altitudeMeters < minAltitude + warningMargin &&
                altitudeMeters - minAltitude <= maxAltitude - altitudeMeters)
                return AltitudeStatus.WarningLower;

            if (altitudeMeters > maxAltitude - warningMargin)
                return AltitudeStatus.WarningUpper;

            return AltitudeStatus.Safe;
        }
    }

    /// <summary>
    /// Статус высоты корабля относительно активного коридора.
    /// </summary>
    public enum AltitudeStatus
    {
        /// <summary>В безопасном диапазоне — всё OK</summary>
        Safe,

        /// <summary>Приближение к нижней границе (minAlt + warningMargin)</summary>
        WarningLower,

        /// <summary>Приближение к верхней границе (maxAlt - warningMargin)</summary>
        WarningUpper,

        /// <summary>Ниже минимума — турбулентность, Завеса!</summary>
        DangerLower,

        /// <summary>Выше критического порога — деградация систем</summary>
        DangerUpper
    }
}
