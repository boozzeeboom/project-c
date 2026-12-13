// FarmSupportsV2.cs (T-HIMALAYA01 pilot) — НОВЫЙ генератор опор ИМЕННО для ферм.
// Городской FarmPlatformSupportTool/PlatformSupportTrussBuilder НЕ трогаем (он для города):
// по итогам пилота на ферме 1-0 он строит опоры не под всеми площадками (у хаба — ни одной)
// и точки ставит не от кромок палуб. Здесь опоры строятся строго из-под каждой площадки:
// углы/середины кромок палубы (хаб — по окружности), 4-ногая ферма с кольцами и диагоналями
// до террейна, бетонный фундамент в грунте. Меши слиты в один на ферму (сталь/бетон).
// Меню: Tools/ProjectC/World/Farm Supports V2/Build under selected farm.

using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectC.EditorTools
{
    /// <summary>Строитель плоских (flat-shaded) боксов/балок в один меш.</summary>
    public sealed class BoxMeshBuilder
    {
        private readonly List<Vector3> _verts = new List<Vector3>();
        private readonly List<Vector3> _norms = new List<Vector3>();
        private readonly List<int> _tris = new List<int>();

        public int VertexCount => _verts.Count;

        private void AddFace(Vector3 p1, Vector3 p2, Vector3 p3, Vector3 p4, Vector3 insidePoint)
        {
            Vector3 center = (p1 + p2 + p3 + p4) * 0.25f;
            Vector3 n = Vector3.Cross(p2 - p1, p4 - p1);
            if (n.sqrMagnitude < 1e-10f) return;
            n.Normalize();
            if (Vector3.Dot(n, center - insidePoint) < 0f)
            {
                Vector3 tmp = p2; p2 = p4; p4 = tmp;
                n = -n;
            }
            int b = _verts.Count;
            _verts.Add(p1); _verts.Add(p2); _verts.Add(p3); _verts.Add(p4);
            for (int i = 0; i < 4; i++) _norms.Add(n);
            _tris.Add(b); _tris.Add(b + 1); _tris.Add(b + 2);
            _tris.Add(b); _tris.Add(b + 2); _tris.Add(b + 3);
        }

        /// <summary>Балка квадратного сечения от a к b.</summary>
        public void AddBeam(Vector3 a, Vector3 b, float thickness)
        {
            Vector3 dir = b - a;
            float len = dir.magnitude;
            if (len < 1e-4f) return;
            dir /= len;
            Vector3 up = Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up;
            Vector3 s1 = Vector3.Cross(dir, up).normalized * (thickness * 0.5f);
            Vector3 s2 = Vector3.Cross(dir, s1).normalized * (thickness * 0.5f);
            Vector3 mid = (a + b) * 0.5f;
            Vector3 a0 = a - s1 - s2, a1 = a + s1 - s2, a2 = a + s1 + s2, a3 = a - s1 + s2;
            Vector3 b0 = b - s1 - s2, b1 = b + s1 - s2, b2 = b + s1 + s2, b3 = b - s1 + s2;
            AddFace(a0, a1, b1, b0, mid);
            AddFace(a1, a2, b2, b1, mid);
            AddFace(a2, a3, b3, b2, mid);
            AddFace(a3, a0, b0, b3, mid);
            AddFace(a3, a2, a1, a0, mid);
            AddFace(b0, b1, b2, b3, mid);
        }

        /// <summary>Прямоугольный бокс с центром и повором.</summary>
        public void AddBox(Vector3 center, Vector3 size, Quaternion rot)
        {
            var c = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                var lp = new Vector3(
                    (i & 1) == 0 ? -size.x * 0.5f : size.x * 0.5f,
                    (i & 2) == 0 ? -size.y * 0.5f : size.y * 0.5f,
                    (i & 4) == 0 ? -size.z * 0.5f : size.z * 0.5f);
                c[i] = center + rot * lp;
            }
            AddFace(c[0], c[1], c[3], c[2], center);
            AddFace(c[4], c[6], c[7], c[5], center);
            AddFace(c[0], c[4], c[5], c[1], center);
            AddFace(c[2], c[3], c[7], c[6], center);
            AddFace(c[0], c[2], c[6], c[4], center);
            AddFace(c[1], c[5], c[7], c[3], center);
        }

        public Mesh BuildMesh(string name)
        {
            var mesh = new Mesh { name = name };
            // КРИТИЧНО: меш фермы >65535 вершин (48 башен ≈122k). Без UInt32 индексы башен
            // после 65535-й вершины клампятся в одну точку — ноги последних площадок не рендерятся,
            // остаются только бетонные фундаменты (корень жалобы пилота 1-0: «нет опор, только бетон»).
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(_verts);
            mesh.SetNormals(_norms);
            mesh.SetTriangles(_tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    public static class FarmPlatformSupportV2Tool
    {
        private const string StructuralMaterialPath = "Assets/_Project/Materials/Iron/M_PC_IronRust.mat";
        private const string ConcreteMaterialPath = "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat";

        [MenuItem("Tools/ProjectC/World/Farm Supports V2/Build under selected farm", false, 940)]
        public static void BuildMenu()
        {
            string result = Build(Selection.activeGameObject);
            if (result.IndexOf("ERROR", StringComparison.Ordinal) >= 0) Debug.LogError(result);
            else Debug.Log(result);
        }

        [MenuItem("Tools/ProjectC/World/Farm Supports V2/Remove V2 under selected farm", false, 941)]
        public static void RemoveMenu()
        {
            string result = RemoveV2(Selection.activeGameObject);
            if (result.IndexOf("ERROR", StringComparison.Ordinal) >= 0) Debug.LogError(result);
            else Debug.Log(result);
        }

        public static string RemoveV2(GameObject selected)
        {
            var farmRoot = ResolveFarmRoot(selected);
            if (farmRoot == null) return "[FarmSupportsV2] ERROR: выделите корень фермы.";
            var parent = farmRoot.transform.parent;
            if (parent == null) return "[FarmSupportsV2] ERROR: у фермы нет родителя.";
            int removed = 0;
            foreach (string suffix in new[] { "_SupportsV2", "_AdaptiveSupports" })
            {
                var g = parent.Find(farmRoot.name + suffix);
                if (g != null) { Undo.DestroyObjectImmediate(g.gameObject); removed++; }
            }
            EditorSceneManager.MarkSceneDirty(farmRoot.scene);
            return $"[FarmSupportsV2] «{farmRoot.name}»: удалено групп опор: {removed}.";
        }

        /// <summary>Построить опоры V2 под всеми площадками фермы (включая хаб).
        /// Старые группы (V2 и адаптивные городского генератора) под этой фермой заменяются.</summary>
        public static string Build(GameObject selected)
        {
            var farmRoot = ResolveFarmRoot(selected);
            if (farmRoot == null) return "[FarmSupportsV2] ERROR: выделите корень фермы (инстанс префаба).";
            var platformsGroup = farmRoot.transform.Find("Platforms");
            if (platformsGroup == null) return $"[FarmSupportsV2] ERROR: у «{farmRoot.name}» нет группы Platforms — это не ферма FarmGenerator.";
            bool underWorldRoot = false;
            for (Transform p = farmRoot.transform.parent; p != null; p = p.parent)
                if (p.name.StartsWith("WorldRoot_", StringComparison.Ordinal)) { underWorldRoot = true; break; }
            if (!underWorldRoot) return $"[FarmSupportsV2] ERROR: «{farmRoot.name}» не под WorldRoot_* — бейк опор запрещён (Floating Origin).";
            var terrain = FindTerrain();
            if (terrain == null) return "[FarmSupportsV2] ERROR: в сцене нет Terrain_0_0.";

            // Сносим прежние опоры этой фермы (V2 и городского генератора).
            var parent = farmRoot.transform.parent;
            foreach (string suffix in new[] { "_SupportsV2", "_AdaptiveSupports" })
            {
                var old = parent.Find(farmRoot.name + suffix);
                if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            }

            var steel = new BoxMeshBuilder();
            var concrete = new BoxMeshBuilder();
            int towers = 0, skippedLow = 0;
            var sb = new StringBuilder();

            foreach (Transform holder in platformsGroup)
            {
                if (holder.name == "Props") continue;
                // Прямоугольник палубы — из меша Visual/LOD1 (его bounds в локальной системе холдера
                // точны: Visual/LOD1 без смещений). Мировой AABB повёрнутой палубы даёт углы ВНЕ палубы.
                var lod1 = holder.Find("Visual/LOD1");
                var lodMf = lod1 != null ? lod1.GetComponent<MeshFilter>() : null;
                Vector3 mn, mx;
                float deckBottomY;
                if (lodMf != null && lodMf.sharedMesh != null)
                {
                    var lb = lodMf.sharedMesh.bounds;
                    mn = lb.min; mx = lb.max;
                    deckBottomY = holder.TransformPoint(new Vector3(0f, lb.min.y, 0f)).y + 0.1f;
                }
                else
                {
                    // Фолбэк: AABB всех рендереров холдера в его локальной системе.
                    var rends = holder.GetComponentsInChildren<Renderer>(true);
                    if (rends.Length == 0) continue;
                    mn = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                    mx = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                    float worldMinY = float.MaxValue;
                    foreach (var r in rends)
                    {
                        worldMinY = Mathf.Min(worldMinY, r.bounds.min.y);
                        for (int i = 0; i < 8; i++)
                        {
                            var corner = new Vector3(
                                (i & 1) == 0 ? r.bounds.min.x : r.bounds.max.x,
                                (i & 2) == 0 ? r.bounds.min.y : r.bounds.max.y,
                                (i & 4) == 0 ? r.bounds.min.z : r.bounds.max.z);
                            var lp = holder.InverseTransformPoint(corner);
                            mn = Vector3.Min(mn, lp); mx = Vector3.Max(mx, lp);
                        }
                    }
                    deckBottomY = worldMinY + 0.1f;
                }
                // СЕКЦИИ: только главная палуба холдера. Причальные пады для кораблей (Dockings/Pad_*)
                // ЛЕВИТИРУЮТ по замыслу мира — опор под ними быть НЕ должно (фидбек юзера пилота 1-0,
                // предыдущая версия ошибочно строила под падами башни).
                var sections = new List<(string label, Vector3 mn, Vector3 mx, float deckY, bool hub)>();
                sections.Add((holder.name, mn, mx, deckBottomY,
                    holder.name.IndexOf("Hub", StringComparison.OrdinalIgnoreCase) >= 0));
                int built = 0, pointCount = 0;
                var secLog = new StringBuilder();
                foreach (var sec in sections)
                {
                    var pts = sec.hub ? TowerPointsLocal(holder.name, sec.mn, sec.mx)
                                      : TowerPointsForRect(sec.mn, sec.mx, 1.6f);
                    pointCount += pts.Count;
                    int secBuilt = 0;
                    foreach (var lp in pts)
                    {
                        // lp — локальные XZ холдера; для DockPad mn/mx уже в системе холдера.
                        var wp = holder.TransformPoint(new Vector3(lp.x, 0f, lp.y));
                        var center = new Vector3(wp.x, sec.deckY, wp.z);
                        if (AppendTower(steel, concrete, v => v, center, sec.deckY, 1.35f, out _, out _))
                        {
                            secBuilt++; built++; towers++;
                        }
                        else skippedLow++;
                    }
                    secLog.Append($" [{sec.label}: {secBuilt}/{pts.Count}]");
                }
                sb.AppendLine($"  {holder.name}: башен {built} (точек {pointCount}){secLog}");
            }

            var group = new GameObject(farmRoot.name + "_SupportsV2");
            group.transform.SetParent(parent, false);
            CreateMerged(group.transform, "Steel", steel, StructuralMaterialPath);
            CreateMerged(group.transform, "Concrete", concrete, ConcreteMaterialPath);
            // Коллайдеры опорам НЕ нужны (решение по пилоту 1-0) — только визуал.
            EditorSceneManager.MarkSceneDirty(farmRoot.scene);
            sb.Insert(0, $"[FarmSupportsV2] «{farmRoot.name}»: башен построено {towers}, пропущено (низко) {skippedLow}.\n");
            return sb.ToString();
        }

        /// <summary>Точки башен для одного прямоугольного участка палубы (локальные XZ холдера).
        /// Правило пилота 1-0 (фидбек юзера): НЕ больше 4 башен на секцию. Длинные участки
        /// (причальные палубы) режутся на секции ≤32 м; башни стоят по углам секций, углы
        /// соседних секций общие — на секцию всё равно приходится 4 угловые башни.</summary>
        public static List<Vector2> TowerPointsForRect(Vector3 mn, Vector3 mx, float inset)
        {
            var pts = new List<Vector2>();
            float sizeX = mx.x - mn.x, sizeZ = mx.z - mn.z;
            int secX = Mathf.Max(1, Mathf.CeilToInt(sizeX / 32f));
            int secZ = Mathf.Max(1, Mathf.CeilToInt(sizeZ / 32f));
            var xs = new List<float>();
            var zs = new List<float>();
            for (int i = 0; i <= secX; i++)
            {
                float x = mn.x + sizeX * i / secX;
                xs.Add(i == 0 ? x + inset : (i == secX ? x - inset : x));
            }
            for (int j = 0; j <= secZ; j++)
            {
                float z = mn.z + sizeZ * j / secZ;
                zs.Add(j == 0 ? z + inset : (j == secZ ? z - inset : z));
            }
            foreach (float x in xs)
                foreach (float z in zs)
                    pts.Add(new Vector2(x, z));
            return pts;
        }

        private static List<Vector2> TowerPointsLocal(string holderName, Vector3 mn, Vector3 mx)
        {
            var pts = new List<Vector2>();
            float cx = (mn.x + mx.x) * 0.5f, cz = (mn.z + mx.z) * 0.5f;
            float hx = (mx.x - mn.x) * 0.5f, hz = (mx.z - mn.z) * 0.5f;
            if (holderName.IndexOf("Hub", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                // Круглая палуба хаба: ровно 4 башни по диагоналям (квадрат с отступом от кромки круга).
                float s = Mathf.Min(hx, hz) - 3.6f;
                s = Mathf.Max(s, 1f);
                float diag = s * 0.7071f;
                pts.Add(new Vector2(cx - diag, cz - diag));
                pts.Add(new Vector2(cx + diag, cz - diag));
                pts.Add(new Vector2(cx - diag, cz + diag));
                pts.Add(new Vector2(cx + diag, cz + diag));
                return pts;
            }
            return TowerPointsForRect(mn, mx, 1.6f);
        }

        /// <summary>Добавить одну башню в билдеры. Точки билдеров — после конверсии toSpace (мир→пространство билдера).
        /// Возвращает false, если просвет &lt; 2 м (башня не нужна). Коллайдер — центр/размер в МИРОВЫХ координатах.</summary>
        public static bool AppendTower(BoxMeshBuilder steel, BoxMeshBuilder concrete, Func<Vector3, Vector3> toSpace,
            Vector3 topCenterWorld, float topY, float halfTop, out Vector3 colCenterWorld, out Vector3 colSize)
        {
            colCenterWorld = Vector3.zero; colSize = Vector3.zero;
            float halfBot = halfTop * 0.8f;
            // Рельеф под всеми углами башни: на склоне фундамент по центру выглядел
            // «бетонным пандусом» без ног (юзер пилота 1-0). Фундамент тянется от низа
            // самого высокого угла до верха самого низкого — ноги гарантированно входят в него.
            float tMin = float.MaxValue, tMax = float.MinValue;
            var offs = new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };
            foreach (var o in offs)
            {
                float t = SampleTerrainHeight(topCenterWorld.x + o.x * halfBot, topCenterWorld.z + o.y * halfBot);
                tMin = Mathf.Min(tMin, t); tMax = Mathf.Max(tMax, t);
            }
            float tCentre = SampleTerrainHeight(topCenterWorld.x, topCenterWorld.z);
            tMin = Mathf.Min(tMin, tCentre); tMax = Mathf.Max(tMax, tCentre);
            if (topY - tMax < 1.2f) return false; // террейн достаёт до палубы — башня не нужна
            float groundY = tMin - 2.5f;
            float height = topY - groundY;

            Vector3[] top = new Vector3[4], bot = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                top[i] = new Vector3(topCenterWorld.x + offs[i].x * halfTop, topY, topCenterWorld.z + offs[i].y * halfTop);
                bot[i] = new Vector3(topCenterWorld.x + offs[i].x * halfBot, groundY, topCenterWorld.z + offs[i].y * halfBot);
                steel.AddBeam(toSpace(top[i]), toSpace(bot[i]), 0.6f);
            }
            Func<int, float, Vector3> legAt = (i, y) =>
            {
                float t = Mathf.Clamp01((y - groundY) / Mathf.Max(height, 0.01f));
                return Vector3.Lerp(bot[i], top[i], t);
            };
            float levelStep = 3.5f;
            var levels = new List<float>();
            for (float y = groundY + 3.5f; y < topY - 0.5f; y += levelStep) levels.Add(y);
            levels.Add(topY);
            for (int li = 0; li + 1 < levels.Count; li++)
            {
                float y0 = levels[li], y1 = levels[li + 1];
                for (int i = 0; i < 4; i++)
                {
                    int j = (i + 1) % 4;
                    steel.AddBeam(toSpace(legAt(i, y0)), toSpace(legAt(j, y0)), 0.3f);
                    // X-раскосы на каждой грани каждого яруса.
                    steel.AddBeam(toSpace(legAt(i, y0)), toSpace(legAt(j, y1)), 0.22f);
                    steel.AddBeam(toSpace(legAt(j, y0)), toSpace(legAt(i, y1)), 0.22f);
                }
            }
            // Верхняя плита под палубой (перекрывает низ палубы — контакт гарантирован).
            steel.AddBox(toSpace(new Vector3(topCenterWorld.x, topY + 0.1f, topCenterWorld.z)),
                new Vector3(halfTop * 2f + 1.6f, 0.3f, halfTop * 2f + 1.6f), Quaternion.identity);
            // Фундамент: от tMin-2.5 (ниже самой низкой точки) до tMax+0.7 (выше самой высокой).
            float footTop = tMax + 0.7f, footBot = groundY;
            float footH = Mathf.Max(footTop - footBot, 1f);
            concrete.AddBox(toSpace(new Vector3(topCenterWorld.x, (footTop + footBot) * 0.5f, topCenterWorld.z)),
                new Vector3(halfBot * 2f + 2.6f, footH, halfBot * 2f + 2.6f), Quaternion.identity);

            colCenterWorld = new Vector3(topCenterWorld.x, (topY + groundY) * 0.5f, topCenterWorld.z);
            colSize = new Vector3(halfTop * 2f + 0.5f, height, halfTop * 2f + 0.5f);
            return true;
        }

        /// <summary>Создать меш-дочерний объект в пространстве билдеров (parent — identity или якорь: вершины уже локальные).</summary>
        public static GameObject CreateMerged(Transform parent, string name, BoxMeshBuilder builder, string materialPath)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = builder.BuildMesh(name);
            var mr = go.AddComponent<MeshRenderer>();
            var mat = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (mat != null) mr.sharedMaterial = mat;
            return go;
        }

        private static GameObject ResolveFarmRoot(GameObject selected)
        {
            if (selected == null) return null;
            var outermost = PrefabUtility.GetOutermostPrefabInstanceRoot(selected);
            return outermost != null ? outermost : selected;
        }

        private static Terrain _terrain;
        private static Terrain FindTerrain()
        {
            if (_terrain != null) return _terrain;
            var go = GameObject.Find("Terrain_0_0");
            _terrain = go != null ? go.GetComponent<Terrain>() : null;
            return _terrain;
        }

        /// <summary>Билинейный сэмпл высот Terrain_0_0 по GetHeight (GetInterpolatedHeight в ассете сломан — паттерн VeilFactoryTerrainSampler).</summary>
        public static float SampleTerrainHeight(float worldX, float worldZ)
        {
            var terr = FindTerrain();
            if (terr == null || terr.terrainData == null) return 0f;
            var data = terr.terrainData;
            var tp = terr.transform.position;
            float lx = worldX - tp.x, lz = worldZ - tp.z;
            int res = data.heightmapResolution;
            int last = res - 1;
            float fx = Mathf.Clamp01(lx / data.size.x) * last;
            float fz = Mathf.Clamp01(lz / data.size.z) * last;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, last);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, last);
            int x1 = Mathf.Min(x0 + 1, last);
            int z1 = Mathf.Min(z0 + 1, last);
            float tx = fx - x0, tz = fz - z0;
            float a = Mathf.Lerp(data.GetHeight(x0, z0), data.GetHeight(x1, z0), tx);
            float b = Mathf.Lerp(data.GetHeight(x0, z1), data.GetHeight(x1, z1), tx);
            return tp.y + Mathf.Lerp(a, b, tz);
        }
    }
}
