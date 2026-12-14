using UnityEngine;

namespace ProjectC.World.VoxelMine
{
    // Координатная связка пары порталов (T-VOX02, план v2 §1.1 — вариант B+C).
    // Телепорт считается от ТЕКУЩИХ трансформов якорей в момент перехода,
    // поэтому FO-иммунна по построению: после любого числа F8 оба якоря
    // уехали на суммарный сдвиг, относительный результат не меняется.
    // Предусловие: якоря с scale=1, без не-равномерного скейла предков.
    public static class PortalCoordinateMapping
    {
        // dest = destAnchor * (mirror(sourceAnchor^-1 * player) + landingOffsetLocal)
        // Игрок ровно на якоре источника -> ровно на якоре назначения (+landing).
        public static Vector3 ComputeDestination(
            Vector3 playerWorldPosition,
            Transform sourceAnchor,
            Transform destAnchor,
            PortalMirrorMode mirrorMode,
            Vector3 landingOffsetLocal)
        {
            Vector3 rel = sourceAnchor.worldToLocalMatrix.MultiplyPoint(playerWorldPosition);
            rel = ApplyMirror(rel, mirrorMode);
            rel += landingOffsetLocal;
            return destAnchor.localToWorldMatrix.MultiplyPoint(rel);
        }

        // Поворот прибытия: только yaw (персонаж вертикален), pitch/roll сбрасываются.
        // Относительный yaw игрока к источнику сохраняется (и зеркалится при Flip*).
        public static Quaternion ComputeDestinationRotation(
            Quaternion playerRotation,
            Transform sourceAnchor,
            Transform destAnchor,
            PortalMirrorMode mirrorMode)
        {
            float relYaw = playerRotation.eulerAngles.y - sourceAnchor.eulerAngles.y;
            float mirrored = MirrorYaw(relYaw, mirrorMode);
            float destYaw = destAnchor.eulerAngles.y + mirrored;
            return Quaternion.Euler(0f, destYaw, 0f);
        }

        public static Vector3 ApplyMirror(Vector3 localOffset, PortalMirrorMode mirrorMode)
        {
            switch (mirrorMode)
            {
                case PortalMirrorMode.FlipX:
                    localOffset.x = -localOffset.x;
                    break;
                case PortalMirrorMode.FlipZ:
                    localOffset.z = -localOffset.z;
                    break;
                case PortalMirrorMode.FlipXZ:
                    localOffset.x = -localOffset.x;
                    localOffset.z = -localOffset.z;
                    break;
                default:
                    break;
            }

            return localOffset;
        }

        // Yaw в Unity: направление (sin, 0, cos). Mirroring по осям:
        // FlipX: -yaw; FlipZ: 180-yaw; FlipXZ: 180+yaw. Нормализация в [0,360).
        public static float MirrorYaw(float relYawDegrees, PortalMirrorMode mirrorMode)
        {
            float result;
            switch (mirrorMode)
            {
                case PortalMirrorMode.FlipX:
                    result = -relYawDegrees;
                    break;
                case PortalMirrorMode.FlipZ:
                    result = 180f - relYawDegrees;
                    break;
                case PortalMirrorMode.FlipXZ:
                    result = 180f + relYawDegrees;
                    break;
                default:
                    result = relYawDegrees;
                    break;
            }

            result %= 360f;
            return result < 0f ? result + 360f : result;
        }
    }
}
