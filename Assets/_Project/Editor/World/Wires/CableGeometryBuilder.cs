using System.Collections.Generic;
using System.Text;
using ProjectC.World.Wires;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectC.EditorTools.Wires
{
    /// <summary>
    /// Сборка визуала сети: пролёты → ленты с запечённым провисом → чанк-меши в ассеты.
    /// Рантайм ничего не генерирует: в сцене лежат обычные MeshRenderer'ы в локальных
    /// координатах сети, поэтому Floating Origin двигает корень вместе с тросами. T-WIRE01.
    ///
    /// Почему меш, а не GPU-instancing: 2 треугольника на сегмент и один материал на тип —
    /// это уже минимум draw call'ов; зато нет буферов инстансов, кастомных данных и хуков
    /// ребейза. Качание и минимальная ширина — в вершинном шейдере, атрибуты запечены.
    /// </summary>
    public static class CableGeometryBuilder
    {
        public const string GeneratedRoot = "Assets/_Project/Generated/Wires";

        public struct BuildStats
        {
            public int Runs;
            public int Cables;
            public int Vertices;
            public int Triangles;
            public int Chunks;
            public int Skipped;
        }

        private sealed class ChunkMesh
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector2> Uv0 = new List<Vector2>();
            public readonly List<Vector2> Uv1 = new List<Vector2>();
            public readonly List<Vector2> Uv2 = new List<Vector2>();
            public readonly List<Color32> Colors = new List<Color32>();
            public readonly Dictionary<CableKind, List<int>> Indices = new Dictionary<CableKind, List<int>>();

            public Bounds Bounds;
            public bool HasBounds;
            public int Triangles;

            public List<int> GetIndices(CableKind kind)
            {
                if (!Indices.TryGetValue(kind, out List<int> list))
                {
                    list = new List<int>();
                    Indices.Add(kind, list);
                }

                return list;
            }

            public void Encapsulate(Vector3 point)
            {
                if (!HasBounds)
                {
                    Bounds = new Bounds(point, Vector3.zero);
                    HasBounds = true;
                }
                else
                {
                    Bounds.Encapsulate(point);
                }
            }
        }

        private static readonly Dictionary<CableNetwork, BuildStats> StatsByInstance = new Dictionary<CableNetwork, BuildStats>();
        private static readonly List<CableNetwork> Dirty = new List<CableNetwork>();
        private static double _dueTime;

        [InitializeOnLoadMethod]
        private static void Init()
        {
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        public static BuildStats GetStats(CableNetwork network)
        {
            if (network == null) return default;
            return StatsByInstance.TryGetValue(network, out BuildStats stats) ? stats : default;
        }

        /// <summary>Отложенная пересборка: во время перетаскивания не спамим AssetDatabase.</summary>
        public static void MarkDirty(CableNetwork network, float delaySeconds = 0.35f)
        {
            if (network == null) return;
            if (!Dirty.Contains(network)) Dirty.Add(network);
            _dueTime = EditorApplication.timeSinceStartup + Mathf.Max(0.05f, delaySeconds);
        }

        public static void RebuildNow(CableNetwork network)
        {
            if (network == null) return;
            Dirty.Remove(network);
            Rebuild(network);
        }

        private static void Tick()
        {
            if (Dirty.Count == 0) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorApplication.timeSinceStartup < _dueTime) return;

            var batch = Dirty.ToArray();
            Dirty.Clear();
            for (int i = 0; i < batch.Length; i++)
            {
                if (batch[i] != null)
                    Rebuild(batch[i]);
            }
        }

        public static BuildStats Rebuild(CableNetwork network)
        {
            var stats = new BuildStats();
            if (network == null) return stats;

            if (Application.isPlaying)
            {
                Debug.LogWarning("[Wires] Пересборка недоступна в Play Mode.", network);
                return stats;
            }

            if (!IsEditableInPrefabContext(network))
            {
                Debug.LogWarning("[Wires] Сеть лежит в префаб-ассете. Откройте префаб в Prefab Mode и пересоберите там.", network);
                return stats;
            }

            Transform root = network.transform;
            if (!network.IsTransformValid(out string transformError))
                Debug.LogWarning($"[Wires] «{root.name}»: {transformError}", network);

            float cell = Mathf.Max(0f, network.CellSize);
            Vector3 downLocal = root.InverseTransformDirection(Vector3.down);
            if (downLocal.sqrMagnitude < 1e-6f) downLocal = Vector3.down;
            downLocal.Normalize();

            var chunks = new Dictionary<Vector2Int, ChunkMesh>();
            stats.Runs = network.RunCount;

            for (int runIndex = 0; runIndex < network.RunCount; runIndex++)
            {
                CableRun run = network.Runs[runIndex];
                if (run.From < 0 || run.To < 0 ||
                    run.From >= network.AnchorCount || run.To >= network.AnchorCount)
                {
                    stats.Skipped++;
                    continue;
                }

                CableProfile profile = network.GetProfile(run.Kind);
                if (profile == null || profile.BodyMaterial == null)
                {
                    stats.Skipped++;
                    continue;
                }

                CableAnchor anchorA = network.GetAnchor(run.From);
                CableAnchor anchorB = network.GetAnchor(run.To);

                Vector3 normalA = anchorA.Normal.sqrMagnitude > 1e-6f ? anchorA.Normal.normalized : Vector3.up;
                Vector3 normalB = anchorB.Normal.sqrMagnitude > 1e-6f ? anchorB.Normal.normalized : Vector3.up;

                Vector3 pointA = anchorA.Position + normalA * profile.AnchorOffset;
                Vector3 pointB = anchorB.Position + normalB * profile.AnchorOffset;

                float thickness = run.Thickness > 0f ? run.Thickness : profile.Thickness;
                float halfThickness = Mathf.Max(0.0005f, thickness * 0.5f);
                int bundle = run.Bundle > 0 ? run.Bundle : Mathf.Max(1, profile.BundleCount);
                float bundleSpread = ResolveBundleSpread(bundle, thickness, profile.BundleSpread);
                float twist = run.Twist > 0f ? run.Twist : profile.BundleTwist;
                if (twist < 0f) twist = 0f;
                bool twisted = bundle > 1 && twist > 0.0001f && bundleSpread > 0.0001f;
                uint seed = run.Seed != 0u ? run.Seed : unchecked((uint)(runIndex + 1) * 2654435761u);

                for (int bundleIndex = 0; bundleIndex < bundle; bundleIndex++)
                {
                    uint cableSeed = unchecked(seed + (uint)bundleIndex * 9781u);
                    var rng = new System.Random(unchecked((int)cableSeed));

                    float baseAngle = 0f;
                    float twistDirection = 1f;
                    float twistSpeed = 1f;
                    float wobblePhase = 0f;
                    float wobblePhase2 = 0f;
                    float radiusPhase = 0f;
                    float chaos = 0f;
                    if (twisted)
                    {
                        float step = Mathf.PI * 2f / bundle;
                        float jitter = ((float)rng.NextDouble() - 0.5f) * step * 0.2f;
                        baseAngle = bundleIndex * step + jitter;
                        twistDirection = rng.NextDouble() < 0.25 ? -1f : 1f;
                        twistSpeed = 0.7f + (float)rng.NextDouble() * 0.6f;
                        wobblePhase = (float)rng.NextDouble() * Mathf.PI * 2f;
                        wobblePhase2 = (float)rng.NextDouble() * Mathf.PI * 2f;
                        radiusPhase = (float)rng.NextDouble() * Mathf.PI * 2f;
                        chaos = Mathf.Clamp01(twist);
                    }

                    Vector3 a = pointA;
                    Vector3 b = pointB;
                    if (!twisted)
                        ApplyBundleOffset(ref a, ref b, bundle, bundleIndex, bundleSpread, rng);

                    float chord = Vector3.Distance(a, b);
                    if (chord < 0.05f) continue;

                    float sagJitter = 1f + ((float)rng.NextDouble() * 2f - 1f) * profile.SagJitter;
                    float sag = run.Sag > 0f ? run.Sag : chord * profile.SagRatio * sagJitter;
                    Vector3 ctrl = CableCurve.Control(a, b, downLocal, sag);

                    int desiredSegments = Mathf.RoundToInt(chord * profile.SegmentsPerMeter);
                    int minSegments = Mathf.Max(2, profile.MinSegments);
                    int maxSegments = Mathf.Max(2, profile.MaxSegments);
                    if (twisted)
                    {
                        int twistSegments = Mathf.CeilToInt(twist * chord * 1.3f * 8f);
                        desiredSegments = Mathf.Max(desiredSegments, twistSegments);
                        maxSegments = Mathf.Max(maxSegments, Mathf.Min(384, twistSegments));
                    }

                    int segments = Mathf.Clamp(desiredSegments, minSegments, maxSegments);

                    int stationCount = segments + 1;
                    var centers = new Vector3[stationCount];
                    var tangents = new Vector3[stationCount];
                    var arc = new float[stationCount];

                    if (!twisted)
                    {
                        centers[0] = a;
                        tangents[0] = CableCurve.Tangent(a, ctrl, b, 0f);
                        arc[0] = 0f;

                        for (int s = 1; s < stationCount; s++)
                        {
                            float t = s / (float)segments;
                            centers[s] = CableCurve.Evaluate(a, ctrl, b, t);
                            tangents[s] = CableCurve.Tangent(a, ctrl, b, t);
                            arc[s] = arc[s - 1] + Vector3.Distance(centers[s - 1], centers[s]);
                        }
                    }
                    else
                    {
                        BuildTwistedCenters(a, b, ctrl, downLocal, segments, stationCount,
                            twist, twistDirection, twistSpeed, baseAngle, wobblePhase, wobblePhase2,
                            radiusPhase, chaos, bundleSpread, centers, tangents, arc);
                    }

                    Color32 color = MakeVertexColor(profile, thickness, rng);
                    float phase = (float)rng.NextDouble();

                    int cursor = 0;
                    while (cursor < segments)
                    {
                        Vector3 mid = (centers[cursor] + centers[cursor + 1]) * 0.5f;
                        Vector2Int key = CellKey(mid, cell);
                        int end = cursor;
                        while (end + 1 < segments)
                        {
                            Vector3 nextMid = (centers[end + 1] + centers[end + 2]) * 0.5f;
                            if (CellKey(nextMid, cell) != key) break;
                            end++;
                        }

                        AddStrip(chunks, key, run.Kind, centers, tangents, arc, segments,
                            cursor, end + 1, color, phase, halfThickness);
                        cursor = end + 1;
                    }

                    stats.Cables++;
                }
            }

            ApplyChunks(network, chunks, ref stats);
            EnsureSparkEffects(network);
            StatsByInstance[network] = stats;
            return stats;
        }

        /// <summary>
        /// Искры по проводам — часть сети, а не отдельный ручной шаг: компонент
        /// и общие материалы создаются при любой пересборке и при смене профилей.
        /// </summary>
        public static void EnsureSparkEffects(CableNetwork network)
        {
            if (network == null || Application.isPlaying) return;
            if (!IsEditableInPrefabContext(network)) return;

            CableWireSparks sparks = network.GetComponent<CableWireSparks>();
            if (sparks == null)
                sparks = Undo.AddComponent<CableWireSparks>(network.gameObject);
            if (sparks == null) return;

            CableDefaults.EnsureSparkMaterials(out Material core, out Material glow);
            sparks.Bind(core, glow);
            EditorUtility.SetDirty(sparks);
        }

        // ============================================================
        // Геометрия
        // ============================================================

        private static void ApplyBundleOffset(ref Vector3 a, ref Vector3 b, int bundle, int bundleIndex,
            float spread, System.Random rng)
        {
            if (bundle <= 1 || spread <= 0.0001f) return;

            Vector3 axis = b - a;
            float length = axis.magnitude;
            if (length < 1e-4f) return;
            axis /= length;

            Vector3 side = Vector3.Cross(axis, Vector3.up);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(axis, Vector3.right);
            side.Normalize();
            Vector3 up = Vector3.Cross(side, axis).normalized;

            float step = Mathf.PI * 2f / bundle;
            float jitter = ((float)rng.NextDouble() - 0.5f) * step * 0.2f;
            float angle = bundleIndex * step + jitter;
            Vector3 offset = side * (Mathf.Cos(angle) * spread) + up * (Mathf.Sin(angle) * spread);
            a += offset;
            b += offset;
        }

        /// <summary>
        /// Закручивает конкретный трос пучка вокруг оси пролёта: угол растёт по длине дуги
        /// (витков на метр), у каждого троса свои направление/скорость и хаотическое биение
        /// угла и радиуса, поэтому провода переплетаются, а не идут ровной спиралью.
        /// </summary>
        private static void BuildTwistedCenters(Vector3 a, Vector3 b, Vector3 ctrl, Vector3 downLocal,
            int segments, int stationCount, float twist, float twistDirection, float twistSpeed,
            float baseAngle, float wobblePhase, float wobblePhase2, float radiusPhase, float chaos,
            float spread, Vector3[] centers, Vector3[] tangents, float[] arc)
        {
            var baseCenters = new Vector3[stationCount];
            var baseTangents = new Vector3[stationCount];
            var baseArc = new float[stationCount];

            baseCenters[0] = a;
            baseTangents[0] = CableCurve.Tangent(a, ctrl, b, 0f);
            baseArc[0] = 0f;
            for (int s = 1; s < stationCount; s++)
            {
                float t = s / (float)segments;
                baseCenters[s] = CableCurve.Evaluate(a, ctrl, b, t);
                baseTangents[s] = CableCurve.Tangent(a, ctrl, b, t);
                baseArc[s] = baseArc[s - 1] + Vector3.Distance(baseCenters[s - 1], baseCenters[s]);
            }

            Vector3 upLocal = -downLocal;
            if (upLocal.sqrMagnitude < 1e-6f) upLocal = Vector3.up;
            upLocal.Normalize();

            for (int s = 0; s < stationCount; s++)
            {
                float t = s / (float)segments;
                float endWeight = Mathf.Sin(Mathf.PI * t);

                float angle = baseAngle
                    + twistDirection * twistSpeed * twist * baseArc[s] * Mathf.PI * 2f
                    + chaos * endWeight * (
                        Mathf.Sin(t * Mathf.PI * 2f + wobblePhase) * 0.65f +
                        Mathf.Sin(t * Mathf.PI * 4.7f + wobblePhase2) * 0.45f);
                float radius = spread * (1f + chaos * endWeight * 0.3f *
                    Mathf.Sin(t * Mathf.PI * 3f + radiusPhase));

                Vector3 tangent = baseTangents[s];
                Vector3 side = Vector3.Cross(tangent, upLocal);
                if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(tangent, Vector3.right);
                side.Normalize();
                Vector3 up = Vector3.Cross(side, tangent).normalized;

                centers[s] = baseCenters[s]
                    + side * (Mathf.Cos(angle) * radius)
                    + up * (Mathf.Sin(angle) * radius);
            }

            arc[0] = 0f;
            tangents[0] = ResolveTwistedTangent(centers, segments, 0, baseTangents[0]);
            for (int s = 1; s < stationCount; s++)
            {
                arc[s] = arc[s - 1] + Vector3.Distance(centers[s - 1], centers[s]);
                tangents[s] = ResolveTwistedTangent(centers, segments, s, baseTangents[s]);
            }
        }

        private static Vector3 ResolveTwistedTangent(Vector3[] centers, int segments, int station, Vector3 fallback)
        {
            Vector3 previous = centers[Mathf.Max(0, station - 1)];
            Vector3 next = centers[Mathf.Min(segments, station + 1)];
            Vector3 delta = next - previous;
            return delta.sqrMagnitude > 1e-8f ? delta.normalized : fallback;
        }

        /// <summary>
        /// Радиус кольца пучка. Если «Радиус разброса» профиля меньше, чем нужно для
        /// выбранной толщины и числа тросов, увеличиваем его — иначе тросы сливаются в один.
        /// </summary>
        private static float ResolveBundleSpread(int bundle, float thickness, float profileSpread)
        {
            if (bundle <= 1) return 0f;

            float sin = Mathf.Sin(Mathf.PI / bundle);
            float minSpread = sin > 1e-4f
                ? thickness * 0.675f / sin
                : thickness * bundle * 0.25f;
            return Mathf.Max(Mathf.Max(0f, profileSpread), minSpread);
        }

        private static Color32 MakeVertexColor(CableProfile profile, float thickness, System.Random rng)
        {
            float jitter = 1f + ((float)rng.NextDouble() * 2f - 1f) * profile.TintVariation;
            Color tint = profile.Tint;
            float halfThickness = Mathf.Clamp01((thickness * 0.5f) / 0.25f);

            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(tint.r * jitter * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(tint.g * jitter * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(tint.b * jitter * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(halfThickness * 255f), 0, 255));
        }

        private static void AddStrip(Dictionary<Vector2Int, ChunkMesh> chunks, Vector2Int key, CableKind kind,
            Vector3[] centers, Vector3[] tangents, float[] arc, int segments,
            int stationFrom, int stationTo, Color32 color, float phase, float halfThickness)
        {
            if (!chunks.TryGetValue(key, out ChunkMesh chunk))
            {
                chunk = new ChunkMesh();
                chunks.Add(key, chunk);
            }

            List<int> triangles = chunk.GetIndices(kind);
            int baseVertex = chunk.Vertices.Count;

            for (int s = stationFrom; s <= stationTo; s++)
            {
                float t = s / (float)segments;
                float swayWeight = 4f * t * (1f - t);
                Vector3 center = centers[s];
                Vector3 tangent = tangents[s];

                chunk.Vertices.Add(center);
                chunk.Normals.Add(tangent);
                chunk.Uv0.Add(new Vector2(arc[s], -1f));
                chunk.Uv1.Add(new Vector2(phase, swayWeight));
                chunk.Uv2.Add(new Vector2(halfThickness, 0f));
                chunk.Colors.Add(color);

                chunk.Vertices.Add(center);
                chunk.Normals.Add(tangent);
                chunk.Uv0.Add(new Vector2(arc[s], 1f));
                chunk.Uv1.Add(new Vector2(phase, swayWeight));
                chunk.Uv2.Add(new Vector2(halfThickness, 0f));
                chunk.Colors.Add(color);

                chunk.Encapsulate(center);
            }

            int stationCount = stationTo - stationFrom + 1;
            for (int i = 0; i < stationCount - 1; i++)
            {
                int v0 = baseVertex + i * 2;
                int v1 = v0 + 1;
                int v2 = v0 + 2;
                int v3 = v0 + 3;

                triangles.Add(v0);
                triangles.Add(v2);
                triangles.Add(v1);

                triangles.Add(v1);
                triangles.Add(v2);
                triangles.Add(v3);
            }

            chunk.Triangles += Mathf.Max(0, stationCount - 1) * 2;
        }

        // ============================================================
        // Чанки и ассеты
        // ============================================================

        private static void ApplyChunks(CableNetwork network, Dictionary<Vector2Int, ChunkMesh> chunks, ref BuildStats stats)
        {
            Transform root = network.transform;
            var usedKeys = new HashSet<Vector2Int>(chunks.Keys);

            for (int i = root.childCount - 1; i >= 0; i--)
            {
                Transform child = root.GetChild(i);
                if (!child.name.StartsWith(CableNetwork.ChunkPrefix)) continue;
                if (!TryParseKey(child.name, out Vector2Int key) || !usedKeys.Contains(key))
                    Object.DestroyImmediate(child.gameObject);
            }

            string folder = GeneratedRoot + "/" + SanitizeName(root.name) + "_" + network.AssetKey;
            EditorUtility.SetDirty(network);

            foreach (KeyValuePair<Vector2Int, ChunkMesh> pair in chunks)
            {
                ChunkMesh data = pair.Value;
                if (data.Vertices.Count == 0) continue;

                var kinds = new List<CableKind>(data.Indices.Keys);
                kinds.Sort();

                var materials = new Material[kinds.Count];
                bool materialsOk = true;
                for (int i = 0; i < kinds.Count; i++)
                {
                    CableProfile profile = network.GetProfile(kinds[i]);
                    if (profile == null || profile.BodyMaterial == null)
                    {
                        materialsOk = false;
                        break;
                    }

                    materials[i] = profile.BodyMaterial;
                }

                if (!materialsOk) continue;

                string chunkName = CableNetwork.ChunkPrefix + pair.Key.x + "_" + pair.Key.y;
                string meshPath = folder + "/" + chunkName + ".asset";

                EnsureFolder(folder);

                Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (mesh == null)
                {
                    mesh = new Mesh { name = chunkName };
                    AssetDatabase.CreateAsset(mesh, meshPath);
                }

                FillMesh(mesh, chunkName, data, kinds);
                EditorUtility.SetDirty(mesh);
                AssetDatabase.SaveAssetIfDirty(mesh);

                Transform chunkTransform = root.Find(chunkName);
                if (chunkTransform == null)
                {
                    var go = new GameObject(chunkName);
                    go.transform.SetParent(root, false);
                    chunkTransform = go.transform;
                }

                chunkTransform.localPosition = Vector3.zero;
                chunkTransform.localRotation = Quaternion.identity;
                chunkTransform.localScale = Vector3.one;

                MeshFilter filter = chunkTransform.GetComponent<MeshFilter>();
                if (filter == null) filter = chunkTransform.gameObject.AddComponent<MeshFilter>();

                MeshRenderer renderer = chunkTransform.GetComponent<MeshRenderer>();
                if (renderer == null) renderer = chunkTransform.gameObject.AddComponent<MeshRenderer>();

                filter.sharedMesh = mesh;
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

                stats.Chunks++;
                stats.Vertices += data.Vertices.Count;
                stats.Triangles += data.Triangles;
            }
        }

        private static void FillMesh(Mesh mesh, string meshName, ChunkMesh data, List<CableKind> kinds)
        {
            mesh.Clear();
            mesh.name = meshName;
            mesh.indexFormat = data.Vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;

            mesh.SetVertices(data.Vertices);
            mesh.SetNormals(data.Normals);
            mesh.SetUVs(0, data.Uv0);
            mesh.SetUVs(1, data.Uv1);
            mesh.SetUVs(2, data.Uv2);
            mesh.SetColors(data.Colors);

            mesh.subMeshCount = kinds.Count;
            for (int i = 0; i < kinds.Count; i++)
                mesh.SetIndices(data.Indices[kinds[i]], MeshTopology.Triangles, i, false);

            // Геометрия расширяется в шейдере (ширина + качание), поэтому границы чанка
            // берём с запасом — иначе тросы будут отсекаться на краях экрана.
            Bounds bounds = data.Bounds;
            bounds.Expand(new Vector3(6f, 6f, 6f));
            mesh.bounds = bounds;

            mesh.UploadMeshData(false);
        }

        // ============================================================
        // Утилиты
        // ============================================================

        private static Vector2Int CellKey(Vector3 local, float cell)
        {
            if (cell <= 0.001f) return Vector2Int.zero;
            return new Vector2Int(Mathf.FloorToInt(local.x / cell), Mathf.FloorToInt(local.z / cell));
        }

        private static bool IsEditableInPrefabContext(CableNetwork network)
        {
            UnityEditor.SceneManagement.PrefabStage stage =
                UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();

            if (stage != null && stage.scene == network.gameObject.scene)
                return true;

            return !PrefabUtility.IsPartOfPrefabAsset(network);
        }

        private static bool TryParseKey(string chunkName, out Vector2Int key)
        {
            key = default;
            string tail = chunkName.Substring(CableNetwork.ChunkPrefix.Length);
            string[] parts = tail.Split('_');
            if (parts.Length != 2) return false;
            if (!int.TryParse(parts[0], out int x)) return false;
            if (!int.TryParse(parts[1], out int z)) return false;
            key = new Vector2Int(x, z);
            return true;
        }

        private static string SanitizeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Cables";

            var builder = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char ch = name[i];
                builder.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '_');
            }

            return builder.Length == 0 ? "Cables" : builder.ToString();
        }

        private static void EnsureFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) return;

            string parent = System.IO.Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(parent)) return;
            parent = parent.Replace('\\', '/');

            if (!AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);

            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
