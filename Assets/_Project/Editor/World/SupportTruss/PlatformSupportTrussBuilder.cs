using System;
using System.Collections.Generic;
using System.Text;
using ProjectC.World.Generation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectC.EditorTools
{
    /// <summary>
    /// Сборка ферменных опор под площадкой.
    ///
    /// Конвейер повторяет проверенный на заборах безопасный порядок для GPU Resident Drawer:
    ///   1) снести старые объекты (пока рендереры живы, меш-ассеты не трогаем);
    ///   2) записать/обновить меши на месте, новые — синхронно импортировать;
    ///   3) поставить объекты в сцену следующим кадром (EditorApplication.delayCall).
    /// Иначе редактор падает в Burst CullingJob на свежих мешах.
    /// </summary>
    public static partial class PlatformSupportTrussBuilder
    {
        public const string GeneratedRoot = "Assets/_Project/Generated/Supports";
        public const string GeneratedChildName = "SUPPORTS_GENERATED";

        public sealed class SupportPlan
        {
            public Bounds platformBounds;
            public readonly List<TowerPlan> towers = new List<TowerPlan>();
            public readonly List<TiePlan> ties = new List<TiePlan>();
            public readonly List<ArchPlan> arches = new List<ArchPlan>();
            public readonly List<DiagonalPlan> diagonals = new List<DiagonalPlan>();
            public readonly List<string> warnings = new List<string>();
            public int deckColliders;
            public int gridNodes;
            public int coveredCells;
            public int edgeCandidates;
            public int skippedNoDeck;
            public int skippedShallow;
            public int skippedDeep;
            public int skippedNoTerrain;
            public int vertices;

            public int TowerCount => towers.Count;
            public int TieCount => ties.Count;
            public int ArchCount => arches.Count;
            public int DiagonalCount => diagonals.Count;
        }

        public sealed class TowerPlan
        {
            public Vector3 center;
            public float deckBottom;
            public float terrainMin;
            public float terrainMax;
            public float footingBottom;
            public float footingTop;
            public float shaftBottom;
            public float shaftTop;
            public float topHalf;
            public float baseHalf;
            public int levels;
            public int seed;

            public float ShaftHeight => shaftTop - shaftBottom;
            public float Height => deckBottom - footingBottom;
        }

        public sealed class TiePlan
        {
            public TowerPlan a;
            public TowerPlan b;
            public Vector3 aPoint;
            public Vector3 bPoint;
            public float y;
            public float span;
        }

        public sealed class ArchPlan
        {
            public TowerPlan a;
            public TowerPlan b;
            public Vector3 aPoint;
            public Vector3 bPoint;
            public float y;
            public float span;
            public float rise;
        }

        public sealed class DiagonalPlan
        {
            public TowerPlan a;
            public TowerPlan b;
            public Vector3 aLow;
            public Vector3 bHigh;
            public Vector3 bLow;
            public Vector3 aHigh;
        }

        private sealed class PendingPiece
        {
            public string name;
            public Mesh mesh;
            public string assetPath;
            public Vector3 localPosition;
            public Quaternion localRotation;
            public bool isTower;
            public Vector3 colliderCenter;
            public Vector3 colliderSize;
            public int seed;
        }

        private struct EdgeCandidate
        {
            public int ix;
            public int iz;
            public float score;
        }

        /// <summary>
        /// Временный MeshCollider по мешу настила: даёт точное пятно площадки
        /// (включая участки без коллайдеров) и низ настила в каждой точке.
        /// Живёт только на время планирования.
        /// </summary>
        private sealed class DeckProbe : IDisposable
        {
            private const int ProbeLayer = 30;
            private readonly GameObject _go;

            public DeckProbe(Transform source, Mesh mesh)
            {
                _go = new GameObject("__SUPPORT_DECK_PROBE__")
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    layer = ProbeLayer
                };
                _go.transform.position = source.position;
                _go.transform.rotation = source.rotation;
                _go.transform.localScale = source.lossyScale;

                _go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var collider = _go.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                collider.convex = false;
                Physics.SyncTransforms();
            }

            public bool HasDeck(float x, float z, Bounds bounds)
            {
                Vector3 origin = new Vector3(x, bounds.max.y + 50f, z);
                return Physics.Raycast(origin, Vector3.down, bounds.size.y + 100f,
                                       1 << ProbeLayer, QueryTriggerInteraction.Ignore);
            }

            public bool TryGetUnderside(float x, float z, Bounds bounds, out float y)
            {
                Vector3 origin = new Vector3(x, bounds.min.y - 5f, z);
                if (Physics.Raycast(origin, Vector3.up, out RaycastHit hit, bounds.size.y + 50f,
                                    1 << ProbeLayer, QueryTriggerInteraction.Ignore))
                {
                    y = hit.point.y;
                    return true;
                }

                y = 0f;
                return false;
            }

            public void Dispose()
            {
                if (_go != null) Object.DestroyImmediate(_go);
            }
        }

        // ============================================================
        // Публичный вход
        // ============================================================

        /// <summary>Пересобрать опоры. dryRun = true — только план и статистика, без объектов и ассетов.</summary>
        public static string Rebuild(PlatformSupportTruss target, bool dryRun = false)
        {
            return Rebuild(target, null, dryRun);
        }

        /// <summary>
        /// Пересобрать опоры по явно заданным мировым XZ (T-FARMGEN02, вариант A′):
        /// сетка-кандидаты городского пути пропускаются, каждая точка идёт в TryAddTower
        /// с minShaftHeight = 3 м. forcedXZWorld == null — обычный городской путь.
        /// </summary>
        public static string Rebuild(PlatformSupportTruss target, IReadOnlyList<Vector2> forcedXZWorld, bool dryRun = false)
        {
            if (target == null) return "[Supports] Нет PlatformSupportTruss.";

            PlatformSupportTrussTool.ApplyDefaultMaterials(target);

            SupportPlan plan = CreatePlan(target, forcedXZWorld);
            var sb = new StringBuilder();
            sb.AppendLine(DescribePlan(target, plan));

            if (plan.towers.Count == 0)
            {
                if (!dryRun && target.GeneratedRoot != null) RemoveGenerated(target);
                return sb.ToString();
            }

            if (dryRun) return sb.ToString();

            Transform platform = target.Platform;
            if (platform == null)
            {
                sb.AppendLine("[Supports] ⚠ Не задана площадка — пересборка невозможна.");
                return sb.ToString();
            }

            string id = ResolveId(target);
            string folder = $"{GeneratedRoot}/{id}";

            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName($"Пересборка опор «{target.name}»");

            // 1. Сначала сносим свои объекты: их меши ещё нужны живым рендерерам.
            RemoveGenerated(target);

            var pending = new List<PendingPiece>(plan.towers.Count + plan.ties.Count);
            var usedAssets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var createdAssets = new List<string>();
            int created = 0, updated = 0;
            int vertices = 0;

            EnsureFolder(folder);

            for (int i = 0; i < plan.towers.Count; i++)
            {
                TowerPlan tower = plan.towers[i];
                Mesh built = BuildTowerMesh(target, tower, out int towerVerts);
                vertices += towerVerts;

                string pieceName = $"Tower_{i + 1:00}_H{Mathf.RoundToInt(tower.Height)}";
                string assetPath = $"{folder}/{id}_{pieceName}.asset";
                Mesh asset = StoreMesh(assetPath, built, createdAssets, ref created, ref updated);
                usedAssets.Add(assetPath);

                pending.Add(new PendingPiece
                {
                    name = pieceName,
                    mesh = asset,
                    assetPath = assetPath,
                    localPosition = target.transform.InverseTransformPoint(
                        new Vector3(tower.center.x, tower.footingBottom, tower.center.z)),
                    localRotation = Quaternion.identity,
                    isTower = true,
                    colliderCenter = new Vector3(0f, (tower.deckBottom - tower.footingBottom) * 0.5f, 0f),
                    colliderSize = new Vector3(tower.baseHalf * 2.3f,
                                               tower.deckBottom - tower.footingBottom,
                                               tower.baseHalf * 2.3f),
                    seed = tower.seed
                });
            }

            AddCombinedMesh(target, id, folder, "Ties", plan.ties.Count,
                            BuildTiesMesh(target, plan.ties, out int tieVerts),
                            tieVerts, pending, usedAssets, createdAssets, ref created, ref updated, ref vertices);
            AddCombinedMesh(target, id, folder, "Arches", plan.arches.Count,
                            BuildArchesMesh(target, plan.arches, out int archVerts),
                            archVerts, pending, usedAssets, createdAssets, ref created, ref updated, ref vertices);
            AddCombinedMesh(target, id, folder, "Diagonals", plan.diagonals.Count,
                            BuildDiagonalsMesh(target, plan.diagonals, out int diagVerts),
                            diagVerts, pending, usedAssets, createdAssets, ref created, ref updated, ref vertices);

            plan.vertices = vertices;

            // 2. Новые меши импортируем синхронно; рендереры появятся следующим кадром.
            for (int i = 0; i < createdAssets.Count; i++)
                AssetDatabase.ImportAsset(createdAssets[i], ImportAssetOptions.ForceSynchronousImport);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(target.gameObject.scene);
            Undo.CollapseUndoOperations(undoGroup);

            string finalId = id;
            string finalSummary = DescribePlan(target, plan);
            Spawn(target, finalId, folder, pending, usedAssets, plan, finalSummary);

            sb.AppendLine($"[Supports] Меши: обновлено на месте {updated}, создано {created}; id «{id}»");
            sb.AppendLine("[Supports] Объекты созданы выключенными и включаются следующим кадром " +
                          "(защита GPU Resident Drawer); кнопка «Активировать» — в инспекторе.");
            return sb.ToString();
        }

        public static string Remove(PlatformSupportTruss target)
        {
            if (target == null) return "[Supports] Нет PlatformSupportTruss.";

            RemoveGenerated(target);
            DeleteGeneratedFolder($"{GeneratedRoot}/{target.EffectiveId}");
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(target.gameObject.scene);
            return $"[Supports] «{target.name}»: сгенерированное снесено.";
        }

        // ============================================================
        // Планирование
        // ============================================================

        public static SupportPlan CreatePlan(PlatformSupportTruss target)
        {
            return CreatePlan(target, null);
        }

        /// <summary>
        /// План опор. forcedXZWorld != null — башни ставятся только в заданных точках
        /// (мировые XZ штатных Support_*/PadSupport_* фермы, T-FARMGEN02 A′);
        /// null — городской путь по сетке у кромки настила.
        /// </summary>
        public static SupportPlan CreatePlan(PlatformSupportTruss target, IReadOnlyList<Vector2> forcedXZWorld)
        {
            var plan = new SupportPlan();
            Transform platform = target.Platform;
            if (platform == null)
            {
                plan.warnings.Add("Не задана площадка (platform).");
                return plan;
            }

            Vector3 scale = target.transform.lossyScale;
            if (Mathf.Abs(scale.x - 1f) > 1e-3f || Mathf.Abs(scale.y - 1f) > 1e-3f ||
                Mathf.Abs(scale.z - 1f) > 1e-3f)
            {
                plan.warnings.Add("Масштаб корня опор ≠ 1 — сечения балок будут неравномерны.");
            }

            if (Quaternion.Angle(target.transform.rotation, Quaternion.identity) > 0.1f)
            {
                plan.warnings.Add("Корень опор повёрнут — коллайдеры опор будут повёрнуты вместе с ним.");
            }

            if (!TryGetPlatformBounds(target, out Bounds platformBounds, plan.warnings))
            {
                plan.warnings.Add("У площадки не найдено ни одного рендерера под фильтром.");
                return plan;
            }

            plan.platformBounds = platformBounds;
            List<Bounds> deck = CollectDeckColliders(target, platformBounds);
            plan.deckColliders = deck.Count;

            Terrain[] terrains = CollectTerrains();

            if (forcedXZWorld != null)
            {
                // A′: точки заданы явно — высоту низа настила берём как в сеточном пути
                // (коллайдеры настила → проба-меш → минимум границ), сетка/полоса не нужны.
                plan.edgeCandidates = forcedXZWorld.Count;
                plan.coveredCells = forcedXZWorld.Count;
                DeckProbe forcedProbe = TryCreateDeckProbe(target);
                try
                {
                    for (int i = 0; i < forcedXZWorld.Count; i++)
                    {
                        float x = forcedXZWorld[i].x;
                        float z = forcedXZWorld[i].y;
                        float deckBottom;
                        if (TryGetDeckBottom(deck, platformBounds, target.RectangleFallback, x, z, out float colliderDeck))
                            deckBottom = colliderDeck;
                        else if (forcedProbe != null &&
                                 forcedProbe.TryGetUnderside(x, z, platformBounds, out float underside))
                            deckBottom = underside;
                        else
                            deckBottom = platformBounds.min.y;

                        TryAddTower(target, plan, terrains, x, z, deckBottom,
                                    Mathf.RoundToInt(x), Mathf.RoundToInt(z), 3f);
                    }
                }
                finally
                {
                    forcedProbe?.Dispose();
                }

                if ((target.LateralTies && target.TieLevels > 0) || target.Arches || target.MegaDiagonals)
                    BuildConnections(target, plan, terrains);

                return plan;
            }

            float spacing = Mathf.Max(20f, target.Spacing);
            float cell = Mathf.Clamp(spacing / 10f, 5f, 18f);
            int nx = Mathf.Max(1, Mathf.CeilToInt(platformBounds.size.x / cell));
            int nz = Mathf.Max(1, Mathf.CeilToInt(platformBounds.size.z / cell));

            var covered = new bool[nx, nz];
            var deckBottomGrid = new float[nx, nz];
            var distance = new float[nx, nz];
            const float Inf = 1e9f;
            int coveredCount = 0;

            DeckProbe probe = TryCreateDeckProbe(target);
            try
            {
                for (int ix = 0; ix < nx; ix++)
                {
                    for (int iz = 0; iz < nz; iz++)
                    {
                        float x = platformBounds.min.x + (ix + 0.5f) * cell;
                        float z = platformBounds.min.z + (iz + 0.5f) * cell;
                        if (x > platformBounds.max.x || z > platformBounds.max.z)
                        {
                            distance[ix, iz] = 0f;
                            continue;
                        }

                        bool colliderCovered = TryGetDeckBottom(deck, platformBounds,
                                                                target.RectangleFallback, x, z,
                                                                out float colliderDeck);
                        bool hasDeck = probe != null ? probe.HasDeck(x, z, platformBounds) : colliderCovered;
                        if (hasDeck)
                        {
                            float deckBottom = colliderCovered ? colliderDeck : platformBounds.min.y;
                            if (!colliderCovered && probe != null &&
                                probe.TryGetUnderside(x, z, platformBounds, out float underside))
                                deckBottom = underside;

                            covered[ix, iz] = true;
                            deckBottomGrid[ix, iz] = deckBottom;
                            distance[ix, iz] = Inf;
                            coveredCount++;
                        }
                        else
                        {
                            distance[ix, iz] = 0f;
                        }
                    }
                }
            }
            finally
            {
                probe?.Dispose();
            }

            // Отделяем внешний край от внутренних дыр: заливка от рамки.
            // Опоры ищем только у внешней кромки, а не у случайных прорех в покрытии.
            var outside = new bool[nx, nz];
            var flood = new Queue<int>();
            void SeedOutside(int ix, int iz)
            {
                if (covered[ix, iz] || outside[ix, iz]) return;
                outside[ix, iz] = true;
                flood.Enqueue(ix * nz + iz);
            }

            for (int ix = 0; ix < nx; ix++) { SeedOutside(ix, 0); SeedOutside(ix, nz - 1); }
            for (int iz = 0; iz < nz; iz++) { SeedOutside(0, iz); SeedOutside(nx - 1, iz); }

            bool hasOutside = flood.Count > 0;
            while (flood.Count > 0)
            {
                int index = flood.Dequeue();
                int ix = index / nz;
                int iz = index % nz;
                if (ix > 0) SeedOutside(ix - 1, iz);
                if (ix < nx - 1) SeedOutside(ix + 1, iz);
                if (iz > 0) SeedOutside(ix, iz - 1);
                if (iz < nz - 1) SeedOutside(ix, iz + 1);
            }

            if (hasOutside)
            {
                for (int ix = 0; ix < nx; ix++)
                    for (int iz = 0; iz < nz; iz++)
                        distance[ix, iz] = outside[ix, iz] ? 0f : Inf;
            }

            // Distance transform: расстояние до ближайшей клетки вне настила.
            float diag = cell * 1.41421356f;
            for (int ix = 0; ix < nx; ix++)
            {
                for (int iz = 0; iz < nz; iz++)
                {
                    float d = distance[ix, iz];
                    if (ix > 0) d = Mathf.Min(d, distance[ix - 1, iz] + cell);
                    if (iz > 0) d = Mathf.Min(d, distance[ix, iz - 1] + cell);
                    if (ix > 0 && iz > 0) d = Mathf.Min(d, distance[ix - 1, iz - 1] + diag);
                    if (ix < nx - 1 && iz > 0) d = Mathf.Min(d, distance[ix + 1, iz - 1] + diag);
                    distance[ix, iz] = d;
                }
            }
            for (int ix = nx - 1; ix >= 0; ix--)
            {
                for (int iz = nz - 1; iz >= 0; iz--)
                {
                    float d = distance[ix, iz];
                    if (ix < nx - 1) d = Mathf.Min(d, distance[ix + 1, iz] + cell);
                    if (iz < nz - 1) d = Mathf.Min(d, distance[ix, iz + 1] + cell);
                    if (ix < nx - 1 && iz < nz - 1) d = Mathf.Min(d, distance[ix + 1, iz + 1] + diag);
                    if (ix > 0 && iz < nz - 1) d = Mathf.Min(d, distance[ix - 1, iz + 1] + diag);
                    distance[ix, iz] = d;
                }
            }

            plan.coveredCells = coveredCount;
            plan.skippedNoDeck = nx * nz - coveredCount;

            // Ищем кромку: центр опоры ставим на inset от края, а не в центр площадки.
            float inset = target.EdgeInset > 0.01f
                ? target.EdgeInset
                : target.TopWidth * 0.55f + target.CapitalSpread + 3f;
            // Distance-поле меряет от центра клетки: полклетки — до настоящей кромки.
            // Так капитель гарантированно остаётся под настилом, а не висит в воздухе.
            float bandLow = Mathf.Max(cell, inset + cell * 0.5f);
            float bandHigh = bandLow + cell * 3.5f;

            var candidates = new List<EdgeCandidate>();
            for (int ix = 0; ix < nx; ix++)
            {
                for (int iz = 0; iz < nz; iz++)
                {
                    if (!covered[ix, iz]) continue;
                    float d = distance[ix, iz];
                    if (d < bandLow || d > bandHigh) continue;
                    candidates.Add(new EdgeCandidate
                    {
                        ix = ix,
                        iz = iz,
                        score = Hash01(ix, iz, target.Seed, 21)
                    });
                }
            }

            if (candidates.Count == 0)
            {
                for (int ix = 0; ix < nx; ix++)
                {
                    for (int iz = 0; iz < nz; iz++)
                    {
                        if (!covered[ix, iz]) continue;
                        if (distance[ix, iz] > cell * 3f) continue;
                        candidates.Add(new EdgeCandidate { ix = ix, iz = iz, score = Hash01(ix, iz, target.Seed, 22) });
                    }
                }
            }

            if (candidates.Count == 0)
            {
                for (int ix = 0; ix < nx; ix++)
                    for (int iz = 0; iz < nz; iz++)
                        if (covered[ix, iz])
                            candidates.Add(new EdgeCandidate { ix = ix, iz = iz, score = Hash01(ix, iz, target.Seed, 23) });
            }

            candidates.Sort((a, b) => a.score.CompareTo(b.score));
            plan.edgeCandidates = candidates.Count;

            float minSpacing = Mathf.Max(30f, spacing * 0.75f);
            var picked = new List<Vector2>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++)
            {
                EdgeCandidate candidate = candidates[i];
                float x = platformBounds.min.x + (candidate.ix + 0.5f) * cell;
                float z = platformBounds.min.z + (candidate.iz + 0.5f) * cell;
                float deckBottom = deckBottomGrid[candidate.ix, candidate.iz];

                // Небольшой сдвиг внутрь, чтобы кромка не была идеально линейной.
                Vector3 toCenter = platformBounds.center - new Vector3(x, 0f, z);
                toCenter.y = 0f;
                if (toCenter.sqrMagnitude > 1e-4f)
                {
                    toCenter.Normalize();
                    float shift = Hash01(candidate.ix, candidate.iz, target.Seed, 24) *
                                  spacing * target.Jitter * 0.35f;
                    float sx = x + toCenter.x * shift;
                    float sz = z + toCenter.z * shift;
                    if (TryGetDeckBottom(deck, platformBounds, target.RectangleFallback, sx, sz,
                                         out float shiftedDeck))
                    {
                        x = sx;
                        z = sz;
                        deckBottom = shiftedDeck;
                    }
                }

                bool tooClose = false;
                for (int p = 0; p < picked.Count; p++)
                {
                    float dx = picked[p].x - x;
                    float dz = picked[p].y - z;
                    if (dx * dx + dz * dz < minSpacing * minSpacing)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose) continue;

                if (!TryAddTower(target, plan, terrains, x, z, deckBottom, candidate.ix, candidate.iz))
                    continue;

                picked.Add(new Vector2(x, z));
            }

            if ((target.LateralTies && target.TieLevels > 0) || target.Arches || target.MegaDiagonals)
                BuildConnections(target, plan, terrains);

            return plan;
        }

        private static bool TryAddTower(PlatformSupportTruss target, SupportPlan plan, Terrain[] terrains,
                                        float x, float z, float deckBottom, int ix, int iz,
                                        float minShaftHeight = 12f)
        {
            float terrainY = SampleTerrain(terrains, deckBottom, x, z);
            if (float.IsNaN(terrainY))
            {
                plan.skippedNoTerrain++;
                return false;
            }

            float drop = deckBottom - terrainY;
            if (drop < target.MinDrop)
            {
                plan.skippedShallow++;
                return false;
            }

            if (drop > target.MaxDrop)
            {
                plan.skippedDeep++;
                return false;
            }

            float variation = 0.9f + Hash01(ix, iz, target.Seed, 3) * 0.22f;
            float topHalf = target.TopWidth * 0.5f * variation;
            float baseHalf = Mathf.Min(topHalf + drop * target.Batter, target.MaxBaseWidth * 0.5f);
            baseHalf = Mathf.Max(baseHalf, topHalf);

            float cornerReach = baseHalf * target.FootingOversize * 1.05f;
            float terrainMin = terrainY;
            float terrainMax = terrainY;
            for (int k = 0; k < 4; k++)
            {
                float cx = x + ((k == 0 || k == 3) ? cornerReach : -cornerReach);
                float cz = z + ((k <= 1) ? cornerReach : -cornerReach);
                float cy = SampleTerrain(terrains, deckBottom, cx, cz);
                if (float.IsNaN(cy)) continue;
                if (cy < terrainMin) terrainMin = cy;
                if (cy > terrainMax) terrainMax = cy;
            }

            // Фундамент режем в скалу: верх считается от НИЖНЕЙ точки пятна,
            // иначе на крутом склоне получается стальная плита высотой в сотни метров.
            float footingBottom = terrainMin - target.FootingEmbed;
            float footingTop = terrainMin + target.FootingHeight;
            float capitalHeight = Mathf.Clamp((deckBottom - footingTop) * 0.25f, 5f, 10f);
            float shaftTop = deckBottom - capitalHeight;
            float shaftBottom = footingTop - 2f;
            float shaftHeight = shaftTop - shaftBottom;
            if (shaftHeight < minShaftHeight)
            {
                plan.skippedShallow++;
                return false;
            }

            int levels = Mathf.Clamp(Mathf.CeilToInt(shaftHeight / Mathf.Max(6f, target.TierHeight)), 3, 90);

            plan.towers.Add(new TowerPlan
            {
                center = new Vector3(x, 0f, z),
                deckBottom = deckBottom,
                terrainMin = terrainMin,
                terrainMax = terrainMax,
                footingBottom = footingBottom,
                footingTop = footingTop,
                shaftBottom = shaftBottom,
                shaftTop = shaftTop,
                topHalf = topHalf,
                baseHalf = baseHalf,
                levels = levels,
                seed = unchecked(target.Seed * 397 ^ ix * 7919 ^ iz * 104729)
            });

            return true;
        }

        private static void BuildConnections(PlatformSupportTruss target, SupportPlan plan, Terrain[] terrains)
        {
            float maxSpan = Mathf.Max(20f, target.Spacing) * Mathf.Max(1f, target.TieMaxSpan);

            for (int i = 0; i < plan.towers.Count; i++)
            {
                TowerPlan a = plan.towers[i];

                for (int j = i + 1; j < plan.towers.Count; j++)
                {
                    TowerPlan b = plan.towers[j];

                    float dx = b.center.x - a.center.x;
                    float dz = b.center.z - a.center.z;
                    float distance = Mathf.Sqrt(dx * dx + dz * dz);
                    if (distance > maxSpan) continue;

                    float overlapLow = Mathf.Max(a.footingTop + 8f, b.footingTop + 8f);
                    float overlapHigh = Mathf.Min(a.shaftTop, b.shaftTop);
                    float overlap = overlapHigh - overlapLow;
                    if (overlap < 90f) continue;

                    Vector3 direction = new Vector3(dx, 0f, dz);
                    if (direction.sqrMagnitude < 1e-4f) continue;
                    direction.Normalize();

                    // Горизонтальные фермы — несколько уровней.
                    if (target.LateralTies && target.TieLevels > 0 &&
                        a.Height >= target.TieMinHeight && b.Height >= target.TieMinHeight)
                    {
                        for (int level = 0; level < target.TieLevels; level++)
                        {
                            float f = target.TieLevels == 1
                                ? 0.35f
                                : Mathf.Lerp(0.18f, 0.78f, level / (float)(target.TieLevels - 1));
                            float y = overlapHigh - overlap * f;

                            Vector3 pa = TowerFacePoint(a, direction, y, true);
                            Vector3 pb = TowerFacePoint(b, direction, y, false);
                            float span = Vector3.Distance(pa, pb);
                            if (span < 6f) continue;
                            if (!TieClearsTerrain(terrains, y, pa, pb)) continue;

                            plan.ties.Add(new TiePlan
                            {
                                a = a,
                                b = b,
                                aPoint = pa,
                                bPoint = pb,
                                y = y,
                                span = span
                            });
                        }
                    }

                    // Арочная ферма: нижняя арка, верхний пояс, подвески.
                    if (target.Arches && overlap >= target.ArchMinOverlap)
                    {
                        float y = overlapHigh - overlap * 0.35f;
                        Vector3 pa = TowerFacePoint(a, direction, y, true);
                        Vector3 pb = TowerFacePoint(b, direction, y, false);
                        float span = Vector3.Distance(pa, pb);
                        if (span >= 10f && TieClearsTerrain(terrains, y, pa, pb))
                        {
                            float rise = Mathf.Clamp(span * 0.17f, 7f, 30f);
                            for (int attempt = 0; attempt < 3 && rise >= 5f; attempt++)
                            {
                                if (ArchClearsTerrain(terrains, y, rise, pa, pb)) break;
                                rise *= 0.6f;
                            }

                            if (rise >= 5f)
                            {
                                plan.arches.Add(new ArchPlan
                                {
                                    a = a,
                                    b = b,
                                    aPoint = pa,
                                    bPoint = pb,
                                    y = y,
                                    span = span,
                                    rise = rise
                                });
                            }
                        }
                    }

                    // Мега-раскосы X между столбами.
                    if (target.MegaDiagonals && overlap >= target.DiagonalMinOverlap)
                    {
                        float y0 = overlapLow + overlap * 0.18f;
                        float y1 = overlapLow + overlap * 0.56f;
                        Vector3 aLow = TowerFacePoint(a, direction, y0, true);
                        Vector3 bLow = TowerFacePoint(b, direction, y0, false);
                        Vector3 aHigh = TowerFacePoint(a, direction, y1, true);
                        Vector3 bHigh = TowerFacePoint(b, direction, y1, false);

                        if (DiagonalClearsTerrain(terrains, aLow, bHigh) &&
                            DiagonalClearsTerrain(terrains, bLow, aHigh))
                        {
                            plan.diagonals.Add(new DiagonalPlan
                            {
                                a = a,
                                b = b,
                                aLow = aLow,
                                bHigh = bHigh,
                                bLow = bLow,
                                aHigh = aHigh
                            });
                        }
                    }
                }
            }
        }

        private static Vector3 TowerFacePoint(TowerPlan tower, Vector3 direction, float y, bool positive)
        {
            float u = Mathf.Clamp01((y - tower.shaftBottom) / Mathf.Max(1f, tower.ShaftHeight));
            float half = Mathf.Lerp(tower.baseHalf, tower.topHalf, u);
            float sign = positive ? 1f : -1f;
            return new Vector3(tower.center.x + direction.x * half * sign, y,
                               tower.center.z + direction.z * half * sign);
        }

        private static bool TieClearsTerrain(Terrain[] terrains, float y, Vector3 a, Vector3 b)
        {
            for (int i = 1; i <= 3; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i * 0.25f);
                float terrain = SampleTerrain(terrains, y, p.x, p.z);
                if (float.IsNaN(terrain)) continue;
                if (y - terrain < 12f) return false;
            }

            return true;
        }

        private static bool ArchClearsTerrain(Terrain[] terrains, float y, float rise, Vector3 a, Vector3 b)
        {
            for (int i = 1; i <= 7; i++)
            {
                float t = i / 8f;
                float curveY = y - 4f * rise * t * (1f - t);
                Vector3 p = Vector3.Lerp(a, b, t);
                float terrain = SampleTerrain(terrains, curveY, p.x, p.z);
                if (float.IsNaN(terrain)) continue;
                if (curveY - terrain < 12f) return false;
            }

            return true;
        }

        private static bool DiagonalClearsTerrain(Terrain[] terrains, Vector3 a, Vector3 b)
        {
            for (int i = 1; i <= 3; i++)
            {
                float t = i * 0.25f;
                Vector3 p = Vector3.Lerp(a, b, t);
                float terrain = SampleTerrain(terrains, p.y, p.x, p.z);
                if (float.IsNaN(terrain)) continue;
                if (p.y - terrain < 10f) return false;
            }

            return true;
        }

        // ============================================================
        // Постановка в сцену (следующим кадром)
        // ============================================================

        private static void AddCombinedMesh(PlatformSupportTruss target, string id, string folder,
                                            string pieceName, int itemCount, Mesh built, int verts,
                                            List<PendingPiece> pending, HashSet<string> usedAssets,
                                            List<string> createdAssets, ref int created, ref int updated,
                                            ref int totalVertices)
        {
            if (itemCount <= 0 || built == null)
            {
                if (built != null) Object.DestroyImmediate(built);
                return;
            }

            totalVertices += verts;
            string assetPath = $"{folder}/{id}_{pieceName}.asset";
            Mesh asset = StoreMesh(assetPath, built, createdAssets, ref created, ref updated);
            usedAssets.Add(assetPath);

            pending.Add(new PendingPiece
            {
                name = pieceName,
                mesh = asset,
                assetPath = assetPath,
                localPosition = Vector3.zero,
                localRotation = Quaternion.identity,
                isTower = false,
                seed = unchecked(target.Seed * 397 ^ pieceName.Length * 7919)
            });
        }

        private static void Spawn(PlatformSupportTruss target, string id, string folder,
                                  List<PendingPiece> pieces, HashSet<string> usedAssets,
                                  SupportPlan plan, string summary)
        {
            if (target == null) return;

            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName($"Опоры «{target.name}»: объекты");

            int layer = target.Platform != null ? target.Platform.gameObject.layer : target.gameObject.layer;

            var rootGo = new GameObject(GeneratedChildName);
            Undo.RegisterCreatedObjectUndo(rootGo, "Support truss generated");
            rootGo.transform.SetParent(target.transform, false);
            rootGo.transform.localPosition = Vector3.zero;
            rootGo.transform.localRotation = Quaternion.identity;
            rootGo.transform.localScale = Vector3.one;
            rootGo.layer = layer;
            rootGo.SetActive(false);
            target.gameObject.layer = layer;

            Material structural = target.StructuralMaterial;
            Material brace = target.BraceMaterial;
            Material footing = target.FootingMaterial;
            if (structural == null || brace == null || footing == null)
            {
                PlatformSupportTrussTool.SupportMaterials defaults =
                    PlatformSupportTrussTool.EnsureDefaultMaterials();
                if (structural == null) structural = defaults.structural;
                if (brace == null) brace = defaults.brace;
                if (footing == null) footing = defaults.footing;
                target.StructuralMaterial = structural;
                target.BraceMaterial = brace;
                target.FootingMaterial = footing;
            }
            var materials = new[] { structural, brace, footing };

            // Опоры едут под WorldRoot_0_0, а Floating Origin ребейзит корень сцены.
            // BatchingStatic запёк бы объединённый меш в мировых координатах на старте
            // Play, и после сдвига геометрия осталась бы на старом месте — в игре опоры
            // пропадали. Как и остальные генераторы PRIMUM, ставим без Static-флагов.
            const StaticEditorFlags staticFlags = (StaticEditorFlags)0;

            for (int i = 0; i < pieces.Count; i++)
            {
                PendingPiece piece = pieces[i];
                var go = new GameObject(piece.name);
                go.transform.SetParent(rootGo.transform, false);
                go.transform.localPosition = piece.localPosition;
                go.transform.localRotation = piece.localRotation;
                go.transform.localScale = Vector3.one;
                go.layer = layer;

                go.AddComponent<MeshFilter>().sharedMesh = piece.mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                renderer.enabled = false;

                var mpb = new MaterialPropertyBlock();
                mpb.SetFloat("_Rust_Amount", 1.05f + Hash01(piece.seed, 0, 0, 7) * 0.6f);
                mpb.SetFloat("_Noise_Seed", Hash01(piece.seed, 1, 0, 8) * 120f);
                mpb.SetFloat("_Rust_Threshold", 0.46f + Hash01(piece.seed, 2, 0, 9) * 0.18f);
                renderer.SetPropertyBlock(mpb);

                if (piece.isTower)
                {
                    var collider = go.AddComponent<BoxCollider>();
                    collider.center = piece.colliderCenter;
                    collider.size = piece.colliderSize;
                }

                GameObjectUtility.SetStaticEditorFlags(go, staticFlags);
            }

            target.GeneratedRoot = rootGo;
            target.GeneratedId = id;
            target.GeneratedTowers = plan.towers.Count;
            target.GeneratedVertices = plan.vertices;
            EditorUtility.SetDirty(target);

            DeleteOrphanAssets(folder, usedAssets);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(target.gameObject.scene);
            Undo.CollapseUndoOperations(undoGroup);

            Debug.Log(summary + $"[Supports] «{target.name}»: в сцену добавлено опор {plan.towers.Count}, " +
                      $"ферм {plan.ties.Count}, арок {plan.arches.Count}, " +
                      $"раскосов {plan.diagonals.Count * 2}, вершин {plan.vertices:N0}.");

            EditorApplication.delayCall += () => ActivateGenerated(target);
        }

        /// <summary>
        /// Включает сгенерированные объекты. Вызывается следующим кадром после импорта мешей
        /// (или вручную, если доменная перезагрузка съела delayCall).
        /// </summary>
        public static string ActivateGenerated(PlatformSupportTruss target)
        {
            if (target == null) return "[Supports] Нет PlatformSupportTruss.";

            GameObject root = target.GeneratedRoot;
            if (root == null)
            {
                Transform child = target.transform.Find(GeneratedChildName);
                if (child != null) root = child.gameObject;
            }

            if (root == null) return "[Supports] Сгенерированных объектов нет — сначала пересоберите.";

            root.SetActive(true);
            MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = true;
            int cleared = ClearStaticFlags(root);

            EditorUtility.SetDirty(target);
            EditorSceneManager.MarkSceneDirty(target.gameObject.scene);
            return $"[Supports] «{target.name}»: включено объектов {root.transform.childCount}" +
                   (cleared > 0 ? $", снято Static-флагов {cleared}" : "") + ".";
        }

        /// <summary>
        /// Снимает Static-флаги с уже собранных опор. Сборки до T-SUPPORT-TRUSS01
        /// помечали башни BatchingStatic: в Play Mode такой меш батчится в мировых
        /// координатах и после ребейза Floating Origin остаётся на старом месте.
        /// </summary>
        public static int ClearStaticFlags(GameObject root)
        {
            if (root == null) return 0;

            int cleared = 0;
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                GameObject go = all[i].gameObject;
                if (GameObjectUtility.GetStaticEditorFlags(go) == 0) continue;
                GameObjectUtility.SetStaticEditorFlags(go, (StaticEditorFlags)0);
                cleared++;
            }
            return cleared;
        }

        // ============================================================
        // Вспомогательное
        // ============================================================

        private static string DescribePlan(PlatformSupportTruss target, SupportPlan plan)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"[Supports] {target.name}: площадка {plan.platformBounds.size.x:F0}×" +
                          $"{plan.platformBounds.size.z:F0} м, коллайдеров настила {plan.deckColliders}, " +
                          $"клеток настила {plan.coveredCells}, кандидатов у кромки {plan.edgeCandidates}.");
            sb.AppendLine($"[Supports] Опор {plan.towers.Count}, горизонтальных ферм {plan.ties.Count}, " +
                          $"арок {plan.arches.Count}, мега-раскосов {plan.diagonals.Count * 2}.");
            sb.AppendLine($"[Supports] Пропущено: вне настила {plan.skippedNoDeck}, малый просвет {plan.skippedShallow}, " +
                          $"слишком глубоко {plan.skippedDeep}, нет террейна {plan.skippedNoTerrain}.");

            float maxH = 0f;
            float minH = float.MaxValue;
            for (int i = 0; i < plan.towers.Count; i++)
            {
                maxH = Mathf.Max(maxH, plan.towers[i].Height);
                minH = Mathf.Min(minH, plan.towers[i].Height);
            }
            if (plan.towers.Count > 0)
                sb.AppendLine($"[Supports] Высота опор {minH:F0}…{maxH:F0} м.");

            for (int i = 0; i < plan.warnings.Count; i++) sb.AppendLine($"[Supports] ⚠ {plan.warnings[i]}");
            return sb.ToString();
        }

        private static bool TryGetPlatformBounds(PlatformSupportTruss target, out Bounds bounds,
                                                 List<string> warnings)
        {
            bounds = default;
            Transform platform = target.Platform;
            if (platform == null) return false;

            bool has = false;
            string filter = target.FootprintFilter;
            Renderer[] renderers = platform.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || r is ParticleSystemRenderer || r is TrailRenderer ||
                    r is LineRenderer || r is SkinnedMeshRenderer) continue;
                if (!string.IsNullOrEmpty(filter) &&
                    r.gameObject.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;

                if (!has) { bounds = r.bounds; has = true; }
                else bounds.Encapsulate(r.bounds);
            }

            if (!has && !string.IsNullOrEmpty(filter))
            {
                warnings.Add($"По фильтру «{filter}» рендереров нет — беру все рендереры площадки.");
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer r = renderers[i];
                    if (r == null || r is ParticleSystemRenderer || r is TrailRenderer ||
                        r is LineRenderer || r is SkinnedMeshRenderer) continue;
                    if (!has) { bounds = r.bounds; has = true; }
                    else bounds.Encapsulate(r.bounds);
                }
            }

            return has;
        }

        private static List<Bounds> CollectDeckColliders(PlatformSupportTruss target, Bounds platformBounds)
        {
            var result = new List<Bounds>();
            Transform platform = target.Platform;
            if (platform == null) return result;

            string filter = target.FootprintFilter;
            Collider[] colliders = platform.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider c = colliders[i];
                if (c == null || !c.enabled) continue;
                if (!(c is BoxCollider) && !(c is MeshCollider)) continue;
                if (!string.IsNullOrEmpty(filter) &&
                    c.gameObject.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;

                Bounds b = c.bounds;
                if (b.size.x < 0.5f || b.size.z < 0.5f) continue;
                if (b.size.y > platformBounds.size.y + 15f) continue;
                if (b.size.x > platformBounds.size.x + 20f || b.size.z > platformBounds.size.z + 20f) continue;
                if (b.center.x < platformBounds.min.x - 5f || b.center.x > platformBounds.max.x + 5f ||
                    b.center.z < platformBounds.min.z - 5f || b.center.z > platformBounds.max.z + 5f) continue;
                if (b.max.y > platformBounds.max.y + 2f) continue;

                result.Add(b);
            }

            return result;
        }

        private static DeckProbe TryCreateDeckProbe(PlatformSupportTruss target)
        {
            Transform platform = target.Platform;
            if (platform == null) return null;

            string filter = target.FootprintFilter;
            MeshFilter[] filters = platform.GetComponentsInChildren<MeshFilter>(true);
            Mesh best = null;
            Transform bestTransform = null;
            float bestArea = 0f;

            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter filterComponent = filters[i];
                if (filterComponent == null || filterComponent.sharedMesh == null) continue;
                if (filterComponent.sharedMesh.vertexCount < 8) continue;
                if (!string.IsNullOrEmpty(filter) &&
                    filterComponent.gameObject.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                Renderer renderer = filterComponent.GetComponent<Renderer>();
                if (renderer == null) continue;

                Bounds b = renderer.bounds;
                float area = b.size.x * b.size.z;
                if (area <= bestArea) continue;

                bestArea = area;
                best = filterComponent.sharedMesh;
                bestTransform = filterComponent.transform;
            }

            if (best == null) return null;

            try
            {
                return new DeckProbe(bestTransform, best);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Supports] MeshCollider-проба настила не создалась: " + exception.Message);
                return null;
            }
        }

        private static bool TryGetDeckBottom(List<Bounds> deck, Bounds platformBounds, bool rectangleFallback,
                                             float x, float z, out float deckBottom)
        {
            deckBottom = float.MaxValue;
            bool covered = false;
            const float tolerance = 1.0f;
            for (int i = 0; i < deck.Count; i++)
            {
                Bounds b = deck[i];
                if (x < b.min.x - tolerance || x > b.max.x + tolerance ||
                    z < b.min.z - tolerance || z > b.max.z + tolerance) continue;
                covered = true;
                if (b.min.y < deckBottom) deckBottom = b.min.y;
            }

            if (covered) return true;

            // Прямоугольник — только когда у площадки вообще нет коллайдеров.
            // Гэпы между коллайдерами реального настила не заливаем: иначе опоры вырастают под пустотой.
            if (rectangleFallback && deck.Count == 0 &&
                x >= platformBounds.min.x && x <= platformBounds.max.x &&
                z >= platformBounds.min.z && z <= platformBounds.max.z)
            {
                deckBottom = platformBounds.min.y;
                return true;
            }

            return false;
        }

        private static Terrain[] CollectTerrains()
        {
            Terrain[] all = Resources.FindObjectsOfTypeAll<Terrain>();
            var result = new List<Terrain>(all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                Terrain t = all[i];
                if (t == null || t.terrainData == null) continue;
                if (!t.gameObject.scene.IsValid() || !t.gameObject.scene.isLoaded) continue;
                if (!t.isActiveAndEnabled) continue;
                result.Add(t);
            }

            return result.ToArray();
        }

        private static float SampleTerrain(Terrain[] terrains, float deckBottom, float x, float z)
        {
            for (int i = 0; i < terrains.Length; i++)
            {
                Terrain t = terrains[i];
                Vector3 p = t.transform.position;
                Vector3 size = t.terrainData.size;
                if (x < p.x || x > p.x + size.x || z < p.z || z > p.z + size.z) continue;
                return p.y + t.SampleHeight(new Vector3(x, 0f, z));
            }

            Vector3 origin = new Vector3(x, deckBottom - 2f, z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 6000f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point.y;

            return float.NaN;
        }

        private static Mesh StoreMesh(string assetPath, Mesh built, List<string> createdAssets,
                                      ref int created, ref int updated)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                CopyMeshData(existing, built);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(built);
                updated++;
                return existing;
            }

            built.name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            AssetDatabase.CreateAsset(built, assetPath);
            createdAssets.Add(assetPath);
            created++;
            return built;
        }

        private static void CopyMeshData(Mesh target, Mesh source)
        {
            target.Clear();
            target.indexFormat = source.indexFormat;
            target.SetVertices(source.vertices);
            target.SetNormals(source.normals);
            target.SetUVs(0, source.uv);
            target.subMeshCount = source.subMeshCount;
            for (int s = 0; s < source.subMeshCount; s++)
                target.SetTriangles(source.GetTriangles(s), s, false);
            target.RecalculateBounds();
        }

        private static void RemoveGenerated(PlatformSupportTruss target)
        {
            GameObject root = target.GeneratedRoot;
            if (root == null)
            {
                Transform child = target.transform.Find(GeneratedChildName);
                if (child != null) root = child.gameObject;
            }

            if (root != null) Undo.DestroyObjectImmediate(root);

            target.GeneratedRoot = null;
            target.GeneratedTowers = 0;
            target.GeneratedVertices = 0;
            EditorUtility.SetDirty(target);
        }

        private static void DeleteOrphanAssets(string folder, HashSet<string> used)
        {
            if (!AssetDatabase.IsValidFolder(folder)) return;

            string[] guids = AssetDatabase.FindAssets("t:Mesh", new[] { folder });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (used != null && used.Contains(path)) continue;
                AssetDatabase.DeleteAsset(path);
            }
        }

        private static void DeleteGeneratedFolder(string folder)
        {
            if (!AssetDatabase.IsValidFolder(folder)) return;
            AssetDatabase.DeleteAsset(folder);
        }

        public static string ResolveId(PlatformSupportTruss target)
        {
            string id = target.GeneratedId;
            if (string.IsNullOrWhiteSpace(id))
            {
                string scene = target.gameObject.scene.IsValid() ? target.gameObject.scene.name : "Scene";
                id = scene + "_" + target.name;
            }

            id = SanitizeName(id);
            if (string.IsNullOrEmpty(id)) id = "Supports";
            if (target.GeneratedId != id) target.GeneratedId = id;
            return id;
        }

        private static string SanitizeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            var sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-') sb.Append(c);
                else if (c == ' ' || c == '.' || c == '/') sb.Append('_');
            }

            return sb.ToString().Trim('_');
        }

        public static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;

            string[] parts = folder.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        private static float Hash01(int a, int b, int seed, int salt)
        {
            unchecked
            {
                uint h = (uint)(a * 73856093);
                h ^= (uint)(b * 19349663);
                h ^= (uint)(seed * 83492791);
                h ^= (uint)(salt * 2654435761u);
                h ^= h >> 13;
                h *= 0x7feb352d;
                h ^= h >> 15;
                h *= 0x846ca68b;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }
    }
}
