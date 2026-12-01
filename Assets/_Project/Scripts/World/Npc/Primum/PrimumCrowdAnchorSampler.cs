using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectC.World.NpcPrimum
{
    /// <summary>
    /// T-FARM-NPC01: детерминированные якоря фермерской толпы.
    /// Точки снимаются с уже запечённого навмеша фермы внутри её render bounds.
    /// Ограничения подобраны под агента толпы (radius 0.5): отступ от края полигона и
    /// минимальный разнос, иначе NPC стоят наполовину вне меша или стопкой.
    /// </summary>
    public static class PrimumCrowdAnchorSampler
    {
        /// <summary>Минимальное расстояние между якорями одной фермы, м.</summary>
        public const float MinSpacing = 5f;

        /// <summary>Отступ якоря от края навмеша, м (агент 0.5 м + запас).</summary>
        public const float EdgeMargin = 1f;

        private const int MaxAttemptsPerAnchor = 400;

        /// <summary>
        /// Заполняет <paramref name="results"/> мировыми точками навмеша фермы.
        /// Возвращает число найденных якорей (может быть меньше targetCount на тесной палубе).
        /// </summary>
        public static int SampleFarmAnchors(Transform farmRoot, int targetCount, int seed, List<Vector3> results)
        {
            results.Clear();
            if (farmRoot == null || targetCount <= 0) return 0;

            var renderers = farmRoot.GetComponentsInChildren<Renderer>(false);
            if (renderers.Length == 0) return 0;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                if (renderers[i] != null) bounds.Encapsulate(renderers[i].bounds);

            var random = new System.Random(seed);
            float maxSampleDistance = bounds.size.y + 40f;
            float minY = bounds.min.y - 2f;
            float maxY = bounds.max.y + 3f;
            float spacingSqr = MinSpacing * MinSpacing;
            int maxAttempts = Mathf.Max(2000, targetCount * MaxAttemptsPerAnchor);
            int attempts = 0;

            while (results.Count < targetCount && attempts < maxAttempts)
            {
                attempts++;
                float x = Mathf.Lerp(bounds.min.x, bounds.max.x, (float)random.NextDouble());
                float z = Mathf.Lerp(bounds.min.z, bounds.max.z, (float)random.NextDouble());
                var candidate = new Vector3(x, bounds.max.y + 3f, z);

                if (!NavMesh.SamplePosition(candidate, out var hit, maxSampleDistance, NavMesh.AllAreas)) continue;
                if (hit.position.y < minY || hit.position.y > maxY) continue;

                // Точка на краю полигона формально «на навмеше», но агент с радиусом 0.5 м
                // с него сваливается — держим запас от границы.
                if (NavMesh.FindClosestEdge(hit.position, out var edge, NavMesh.AllAreas) && edge.distance < EdgeMargin)
                    continue;

                bool tooClose = false;
                for (int i = 0; i < results.Count; i++)
                {
                    if ((results[i] - hit.position).sqrMagnitude < spacingSqr) { tooClose = true; break; }
                }
                if (tooClose) continue;

                results.Add(hit.position);
            }

            return results.Count;
        }
    }
}
