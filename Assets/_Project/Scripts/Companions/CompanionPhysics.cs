using ProjectC.Player;
using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP01: общие raycast-хелперы для компаньонов. Компаньоны не имеют
    /// физических коллайдеров — они двигаются transform'ом, поэтому лучи должны
    /// игнорировать самих компаньонов и игроков (иначе земля "пропадает" под ними).
    /// </summary>
    public static class CompanionPhysics
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[12];

        public static bool ProbeGround(Vector3 point, float up, float down, LayerMask mask,
            Transform ignoreRoot, out RaycastHit best)
        {
            best = default;
            float bestDistance = float.MaxValue;
            Vector3 origin = point + Vector3.up * up;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, Hits, up + down, mask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = Hits[i];
                if (hit.collider == null) continue;
                if (IsActorCollider(hit.collider, ignoreRoot)) continue;
                if (hit.normal.y < 0.2f) continue;
                if (hit.distance >= bestDistance) continue;
                bestDistance = hit.distance;
                best = hit;
            }
            return bestDistance < float.MaxValue;
        }

        public static bool SphereCast(Vector3 origin, float radius, Vector3 direction, float distance,
            LayerMask mask, Transform ignoreRoot, out RaycastHit best)
        {
            best = default;
            float bestDistance = float.MaxValue;
            int count = Physics.SphereCastNonAlloc(origin, radius, direction, Hits, distance, mask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = Hits[i];
                if (hit.collider == null) continue;
                if (IsActorCollider(hit.collider, ignoreRoot)) continue;
                // Горизонтальный spherecast не должен считать пол/потолок стеной:
                // у гусеничного центр корпуса низко и сфера касается земли, а у
                // летающего луч может зацепить крышу/палубу снизу.
                if (Mathf.Abs(hit.normal.y) > 0.7f) continue;
                if (hit.distance >= bestDistance) continue;
                bestDistance = hit.distance;
                best = hit;
            }
            return bestDistance < float.MaxValue;
        }

        private static bool IsActorCollider(Collider collider, Transform ignoreRoot)
        {
            if (collider.isTrigger) return true;
            if (collider is CharacterController) return true;
            Transform t = collider.transform;
            if (ignoreRoot != null && (t == ignoreRoot || t.IsChildOf(ignoreRoot))) return true;
            if (collider.GetComponentInParent<CompanionAgent>() != null) return true;
            if (collider.GetComponentInParent<NetworkPlayer>() != null) return true;
            return false;
        }
    }
}
