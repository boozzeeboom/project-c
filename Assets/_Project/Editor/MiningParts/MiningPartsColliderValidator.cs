#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectC.Ship;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.MiningParts
{
    /// <summary>
    /// Проверка коллайдеров Mining_parts: слои, покрытие геометрии, меши в
    /// пространстве пивотов, триггеры зон, kinematic Rigidbody и отсутствие
    /// коллайдеров у декоративных колёс/шкива.
    /// </summary>
    public static class MiningPartsColliderValidator
    {
        private const int StructureLayer = 8;
        private const int DoorLayer = 10;

        public static void ValidateColliderSetup(GameObject root, string label, List<string> problems,
            bool requireStaticCollider = true)
        {
            if (root == null)
            {
                problems.Add(label + ": пустой объект для проверки коллайдеров");
                return;
            }

            var pivots = new List<Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != root.transform && t.name.StartsWith("Pivot_", System.StringComparison.Ordinal))
                    pivots.Add(t);
            }

            int colliderCount = 0;
            foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
            {
                colliderCount++;
                if (collider == null)
                    continue;

                if (collider.gameObject.layer != StructureLayer && collider.gameObject.layer != DoorLayer)
                {
                    problems.Add(label + "/" + collider.name + ": слой " + collider.gameObject.layer +
                                 " (ожидался 8 или 10)");
                }

                if (collider.isTrigger)
                {
                    if (collider.gameObject.layer != DoorLayer)
                        problems.Add(label + "/" + collider.name + ": trigger-зона не на слое 10");
                    if (!(collider is BoxCollider))
                        problems.Add(label + "/" + collider.name + ": trigger должен быть BoxCollider");
                    continue;
                }

                if (collider is MeshCollider mc)
                {
                    if (mc.sharedMesh == null)
                    {
                        problems.Add(label + "/" + mc.name + ": пустой MeshCollider");
                        continue;
                    }

                    int triangles = mc.sharedMesh.triangles.Length / 3;
                    if (triangles == 0)
                        problems.Add(label + "/" + mc.name + ": MeshCollider без треугольников");
                    if (!TryGetColliderBounds(mc, out Bounds bounds) ||
                        bounds.size.x + bounds.size.y + bounds.size.z < 0.05f)
                        problems.Add(label + "/" + mc.name + ": нулевой габарит MeshCollider");
                    if (mc.convex && mc.sharedMesh.vertexCount > 255)
                        problems.Add(label + "/" + mc.name + ": convex MeshCollider с >255 вершинами");
                }
            }

            if (colliderCount == 0)
                problems.Add(label + ": нет ни одного коллайдера");

            Transform staticTransform = root.transform.Find("StaticCollider");
            var staticCollider = staticTransform != null
                ? staticTransform.GetComponent<MeshCollider>()
                : null;
            if (requireStaticCollider)
            {
                if (staticCollider == null)
                {
                    problems.Add(label + ": нет StaticCollider с MeshCollider");
                }
                else
                {
                    if (staticCollider.isTrigger)
                        problems.Add(label + "/StaticCollider: не должен быть trigger");
                    if (staticCollider.gameObject.layer != StructureLayer)
                        problems.Add(label + "/StaticCollider: слой не 8");
                    if (staticCollider.convex)
                        problems.Add(label + "/StaticCollider: должен быть non-convex");
                }
            }

            // Подвижные и декоративные пивоты.
            foreach (Transform pivot in pivots)
            {
                var renderers = pivot.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0)
                    continue;

                bool decorative = IsDecorativePivot(pivot.name);
                MeshCollider collider = pivot.GetComponent<MeshCollider>();
                if (decorative)
                {
                    if (collider != null)
                        problems.Add(label + "/" + pivot.name + ": декор не должен иметь коллайдер");
                    continue;
                }

                if (collider == null)
                {
                    problems.Add(label + "/" + pivot.name + ": у подвижного пивота нет MeshCollider");
                    continue;
                }

                if (collider.isTrigger || collider.gameObject.layer != DoorLayer)
                    problems.Add(label + "/" + pivot.name + ": коллайдер створки должен быть не-trigger на слое 10");
                if (!TryGetColliderBounds(collider, out Bounds cb))
                    continue;

                Bounds rb = BoundsOf(renderers);
                if (BoundsMismatch(cb, rb, 0.25f))
                {
                    problems.Add(label + "/" + pivot.name + ": MeshCollider не совпадает с геометрией створки — " +
                                 "центр " + Fmt(cb.center) + " vs " + Fmt(rb.center) +
                                 ", размер " + Fmt(cb.size) + " vs " + Fmt(rb.size));
                }
            }

            // Статика: StaticCollider должен покрывать всю неподвижную геометрию.
            var staticRenderers = new List<Renderer>();
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (IsUnderAnyPivot(r.transform, pivots))
                    continue;
                if (IsUnderNestedPrefabInstance(r.transform, root.transform))
                    continue;
                staticRenderers.Add(r);
            }

            if (staticCollider != null && staticRenderers.Count > 0 &&
                TryGetColliderBounds(staticCollider, out Bounds sb))
            {
                Bounds rb = BoundsOf(staticRenderers);
                if (BoundsMismatch(sb, rb, 0.30f))
                {
                    problems.Add(label + "/StaticCollider: не совпадает со статической геометрией — " +
                                 "центр " + Fmt(sb.center) + " vs " + Fmt(rb.center) +
                                 ", размер " + Fmt(sb.size) + " vs " + Fmt(rb.size));
                }
            }

            // Зоны взаимодействия дверей/ворот/сундука.
            foreach (DoorController door in root.GetComponentsInChildren<DoorController>(true))
            {
                Collider zone = door.GetComponent<Collider>();
                if (zone == null)
                    problems.Add(label + "/" + door.name + ": у DoorController нет зоны-коллайдера");
                else if (!zone.isTrigger)
                    problems.Add(label + "/" + door.name + ": коллайдер зоны двери должен быть trigger");
                if (door.gameObject.layer != DoorLayer)
                    problems.Add(label + "/" + door.name + ": DoorController не на слое 10");
            }

            // Кинематические платформы.
            foreach (Rigidbody rb in root.GetComponentsInChildren<Rigidbody>(true))
            {
                if (!rb.isKinematic || rb.useGravity)
                    problems.Add(label + "/" + rb.name + ": платформа должна быть kinematic без гравитации");
            }
        }

        public static bool IsDecorativePivot(string pivotName)
        {
            return pivotName.StartsWith("Pivot_HeadSheave", System.StringComparison.Ordinal) ||
                   pivotName.StartsWith("Pivot_Wheel_", System.StringComparison.Ordinal);
        }

        public static Bounds BoundsOf(IList<Renderer> renderers)
        {
            if (renderers == null || renderers.Count == 0)
                return new Bounds(Vector3.zero, Vector3.zero);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Count; i++)
                b.Encapsulate(renderers[i].bounds);
            return b;
        }

        public static bool TryGetColliderBounds(Collider collider, out Bounds bounds)
        {
            bounds = default;
            if (collider == null) return false;

            if (collider is MeshCollider mc)
            {
                if (mc.sharedMesh == null) return false;
                bounds = TransformBounds(mc.transform, mc.sharedMesh.bounds);
                return true;
            }
            if (collider is BoxCollider bc)
            {
                bounds = TransformBounds(bc.transform, new Bounds(bc.center, bc.size));
                return true;
            }

            bounds = collider.bounds;
            return bounds.size.sqrMagnitude > 0f;
        }

        public static bool BoundsMismatch(Bounds a, Bounds b, float tolerance)
        {
            return (a.center - b.center).sqrMagnitude > tolerance * tolerance ||
                   Mathf.Abs(a.size.x - b.size.x) > tolerance ||
                   Mathf.Abs(a.size.y - b.size.y) > tolerance ||
                   Mathf.Abs(a.size.z - b.size.z) > tolerance;
        }

        private static Bounds TransformBounds(Transform t, Bounds local)
        {
            Vector3 center = t.TransformPoint(local.center);
            Vector3 scale = t.lossyScale;
            Vector3 size = new Vector3(
                local.size.x * Mathf.Abs(scale.x),
                local.size.y * Mathf.Abs(scale.y),
                local.size.z * Mathf.Abs(scale.z));
            return new Bounds(center, size);
        }

        private static bool IsUnderAnyPivot(Transform t, List<Transform> pivots)
        {
            for (Transform cur = t; cur != null; cur = cur.parent)
                if (pivots.Contains(cur)) return true;
            return false;
        }

        private static bool IsUnderNestedPrefabInstance(Transform t, Transform root)
        {
            for (Transform cur = t; cur != null && cur != root; cur = cur.parent)
                if (PrefabUtility.IsAnyPrefabInstanceRoot(cur.gameObject)) return true;
            return false;
        }

        private static string Fmt(Vector3 v)
        {
            return "(" + v.x.ToString("F2") + "," + v.y.ToString("F2") + "," + v.z.ToString("F2") + ")";
        }
    }
}
#endif
