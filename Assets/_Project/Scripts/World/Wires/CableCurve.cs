using UnityEngine;

namespace ProjectC.World.Wires
{
    /// <summary>
    /// Кривая провиса троса (квадратичная): контрольная точка опускается на 2·sag,
    /// поэтому середина кривой проседает ровно на sag метров.
    /// Всё считается в локальном пространстве сети (T-WIRE01).
    /// </summary>
    public static class CableCurve
    {
        public static Vector3 Control(in Vector3 p0, in Vector3 p1, in Vector3 downLocal, float sag)
        {
            return (p0 + p1) * 0.5f + downLocal * (2f * Mathf.Max(0f, sag));
        }

        public static Vector3 Evaluate(in Vector3 p0, in Vector3 ctrl, in Vector3 p1, float t)
        {
            float it = 1f - t;
            return it * it * p0 + 2f * it * t * ctrl + t * t * p1;
        }

        public static Vector3 Tangent(in Vector3 p0, in Vector3 ctrl, in Vector3 p1, float t)
        {
            Vector3 d = 2f * (1f - t) * (ctrl - p0) + 2f * t * (p1 - ctrl);
            if (d.sqrMagnitude > 1e-10f)
                return d.normalized;

            Vector3 chord = p1 - p0;
            return chord.sqrMagnitude > 1e-10f ? chord.normalized : Vector3.forward;
        }
    }
}
