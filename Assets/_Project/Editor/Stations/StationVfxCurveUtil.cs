// StationVfxCurveUtil.cs (T-VEIL01 / T-AIRP01)
// Shuriken требует, чтобы все кривые модуля Velocity over Lifetime были в одном
// режиме. Иначе Unity каждый кадр пишет в консоль
// "Particle Velocity curves must all be in the same mode".

#if UNITY_EDITOR
using UnityEngine;

namespace ProjectC.EditorTools.Stations
{
    internal static class StationVfxCurveUtil
    {
        /// <summary>Приводит все кривые модуля к Two Constants, сохраняя их значения.</summary>
        public static void UnifyVelocityCurveModes(ParticleSystem system)
        {
            if (system == null)
            {
                return;
            }

            var velocity = system.velocityOverLifetime;
            if (!velocity.enabled)
            {
                return;
            }

            velocity.x = ToTwoConstants(velocity.x);
            velocity.y = ToTwoConstants(velocity.y);
            velocity.z = ToTwoConstants(velocity.z);
            velocity.speedModifier = ToTwoConstants(velocity.speedModifier);
            velocity.radial = ToTwoConstants(velocity.radial);
            velocity.orbitalX = ToTwoConstants(velocity.orbitalX);
            velocity.orbitalY = ToTwoConstants(velocity.orbitalY);
            velocity.orbitalZ = ToTwoConstants(velocity.orbitalZ);
            velocity.orbitalOffsetX = ToTwoConstants(velocity.orbitalOffsetX);
            velocity.orbitalOffsetY = ToTwoConstants(velocity.orbitalOffsetY);
            velocity.orbitalOffsetZ = ToTwoConstants(velocity.orbitalOffsetZ);
        }

        private static ParticleSystem.MinMaxCurve ToTwoConstants(ParticleSystem.MinMaxCurve curve)
        {
            switch (curve.mode)
            {
                case ParticleSystemCurveMode.TwoConstants:
                    return curve;

                case ParticleSystemCurveMode.Constant:
                    return new ParticleSystem.MinMaxCurve(curve.constant, curve.constant);

                case ParticleSystemCurveMode.Curve:
                    var constant = curve.curve.Evaluate(0.5f) * curve.curveMultiplier;
                    return new ParticleSystem.MinMaxCurve(constant, constant);

                default:
                    var min = curve.curveMin.Evaluate(0.5f) * curve.curveMultiplier;
                    var max = curve.curveMax.Evaluate(0.5f) * curve.curveMultiplier;
                    return new ParticleSystem.MinMaxCurve(min, max);
            }
        }
    }
}
#endif
