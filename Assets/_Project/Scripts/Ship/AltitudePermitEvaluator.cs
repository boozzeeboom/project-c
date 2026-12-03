using UnityEngine;

namespace ProjectC.Ship
{
    /// <summary>
    /// T-ALT02: результат применения AltitudePermit к коридору высот.
    /// effectiveMin/Max — границы, которые видит HUD и телеметрия.
    /// </summary>
    public struct AltitudeEvaluation
    {
        public AltitudeStatus status;
        public float effectiveMin;
        public float effectiveMax;
        public float severity01;
        public bool lowerUnlimited;
        public bool upperUnlimited;
        public bool upperLimitOverridden;
        public bool lowerLimitOverridden;
    }

    /// <summary>
    /// T-ALT02: чистая логика эффективных границ коридора с учётом permit.
    /// Формулы совпадают с AltitudeCorridorData.GetStatus, чтобы NPC и корабли
    /// без пилота-игрока вели себя ровно как раньше (permit = default).
    /// </summary>
    public static class AltitudePermitEvaluator
    {
        public static AltitudeEvaluation Evaluate(AltitudeCorridorData corridor,
            float altitudeMeters, AltitudePermit permit)
        {
            var result = new AltitudeEvaluation
            {
                status = AltitudeStatus.Safe,
                lowerUnlimited = permit.bypassLower,
                upperUnlimited = permit.bypassUpper,
                upperLimitOverridden = permit.overrideUpperLimit && !permit.bypassUpper,
                lowerLimitOverridden = permit.overrideLowerLimit && !permit.bypassLower,
            };

            if (corridor == null)
            {
                result.effectiveMin = 0f;
                result.effectiveMax = 0f;
                return result;
            }

            float min = corridor.minAltitude;
            if (permit.bypassLower)
                min = float.NegativeInfinity;
            else if (permit.overrideLowerLimit)
                min = Mathf.Min(corridor.minAltitude, permit.lowerLimitMeters);

            float max = corridor.maxAltitude;
            if (permit.bypassUpper)
                max = float.PositiveInfinity;
            else if (permit.overrideUpperLimit)
                max = Mathf.Max(corridor.maxAltitude, permit.upperLimitMeters);

            result.effectiveMin = min;
            result.effectiveMax = max;

            if (!permit.bypassLower && altitudeMeters < min)
                result.status = AltitudeStatus.DangerLower;
            else if (!permit.bypassUpper && altitudeMeters > max + corridor.criticalUpperMargin)
                result.status = AltitudeStatus.DangerUpper;
            else if (!permit.bypassLower && altitudeMeters < min + corridor.warningMargin &&
                     altitudeMeters - min <= max - altitudeMeters)
                result.status = AltitudeStatus.WarningLower;
            else if (!permit.bypassUpper && altitudeMeters > max - corridor.warningMargin)
                result.status = AltitudeStatus.WarningUpper;

            if (result.status == AltitudeStatus.DangerLower)
            {
                result.severity01 = TurbulenceEffect.CalculateSeverity(altitudeMeters, min, 200f);
            }
            else if (result.status == AltitudeStatus.DangerUpper)
            {
                float criticalAlt = max + corridor.criticalUpperMargin;
                result.severity01 = SystemDegradationEffect.CalculateSeverity(altitudeMeters, criticalAlt, 500f);
            }

            return result;
        }
    }
}
