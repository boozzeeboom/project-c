// SteamworksColliderBuilder.cs (T-STEAM52)
// Замена concave MeshCollider'ов префабов Steamworks набором BoxCollider'ов.
//
// Спецификация (согласована с пользователем): фундамент, несущие стены с проёмами
// дверей, перекрытие 2-го этажа с проёмом лестницы, ступени лестницы, крыша.
// Мебель, декор, стекло, механизмы и створки дверей — без новых коллайдеров
// (у створок остаётся свой BoxCollider, у двери — trigger).
//
// Геометрия не выковыривается из мешей: она повторяет правила кита
// docs/dev/steamworks/blender/sw_kit.py (t=0.30, slab=0.20, add_stairs) по
// параметрам каталога (w, d, floors, floor_height, base_height, doors).
// Верх крыши считается по формуле кита roof_frame()/roof_*(); меши только сверяются
// с ней (дымоходы выше крыши — норма).
//
// Меню:
//   ProjectC/Steamworks/Colliders/1. Dry Run (All)
//   ProjectC/Steamworks/Colliders/2. Apply (All)
//   ProjectC/Steamworks/Colliders/3. Verify (All)

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Steamworks
{
    public static class SteamworksColliderBuilder
    {
        public const string ColliderRootName = "COL";

        // Константы кита (sw_kit.py, Building.__init__).
        private const float WallThickness = 0.30f;
        private const float SlabThickness = 0.20f;
        private const float PlinthPad = 0.55f;
        private const float RoofPad = 0.55f;
        private const float StairWidth = 1.05f;
        private const float StairApproach = 0.95f;
        private const float StairLandingDepth = 0.95f;
        private const float MinBoxSize = 0.02f;

        private const string MenuPath = "ProjectC/Steamworks/Colliders/";

        /// <summary>Параметры дома для построения коллайдеров (пространство модели, Z вверх).</summary>
        public sealed class Shape
        {
            public string id;
            public float width;
            public float depth;
            public int floors = 1;
            public float floorHeight = 3.20f;
            public float baseHeight = 0.18f;
            public string roofStyle;
            public float measuredTop;
            public readonly List<DoorCut> doors = new List<DoorCut>();
        }

        public struct DoorCut
        {
            public bool alongX;   // стена идёт вдоль X (фиксированная координата — Y)
            public float fixedCoord;
            public float center;  // центр проёма вдоль стены
            public float width;
            public float height;
        }

        private struct Box
        {
            public Vector3 center;
            public Vector3 size;
        }

        private struct Stairs
        {
            public int steps;
            public float rise;
            public float tread;
            public float sx0, sx1, sy0, sy1;
            public float landingY0, landingY1;
            public float bottom, top;
            public float holeX0, holeX1, holeY0, holeY1;
        }

        // =================================================================
        // Меню
        // =================================================================

        [MenuItem(MenuPath + "1. Dry Run (All)", false, 520)]
        public static void DryRunAll()
        {
            var problems = new List<string>();
            int total = 0;
            int minBoxes = int.MaxValue;
            int maxBoxes = 0;
            string minId = "", maxId = "";
            foreach (var entry in LoadEntries())
            {
                var prefab = LoadPrefab(entry, problems);
                if (prefab == null) continue;
                var shape = ShapeFrom(entry, problems);
                var instance = UnityEngine.Object.Instantiate(prefab);
                try
                {
                    shape.measuredTop = MeasureTop(instance.transform);
                    var boxes = Plan(shape, problems);
                    total += boxes.Count;
                    if (boxes.Count < minBoxes) { minBoxes = boxes.Count; minId = entry.id; }
                    if (boxes.Count > maxBoxes) { maxBoxes = boxes.Count; maxId = entry.id; }
                    Debug.Log("[Steamworks] " + entry.id + ": боксов " + boxes.Count +
                              " (этажей " + shape.floors + ", верх мешей " + shape.measuredTop.ToString("F2") + ")");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(instance);
                }
            }
            Report(problems, "Dry run: " + total + " боксов, минимум " + minId + "=" + minBoxes +
                             ", максимум " + maxId + "=" + maxBoxes);
        }

        [MenuItem(MenuPath + "2. Apply (All)", false, 521)]
        public static void ApplyAll()
        {
            if (!EditorUtility.DisplayDialog("Steamworks: коллайдеры",
                    "Пересобрать коллайдеры всех префабов Steamworks?\n" +
                    "MeshCollider'ы будут удалены, вместо них — COL с BoxCollider'ами.\n" +
                    "Сцена обновится через префабы.", "Пересобрать", "Отмена"))
                return;

            var problems = new List<string>();
            int ok = 0, skipped = 0;
            foreach (var entry in LoadEntries())
            {
                var prefab = LoadPrefab(entry, problems);
                if (prefab == null) { skipped++; continue; }
                var shape = ShapeFrom(entry, problems);
                var instance = UnityEngine.Object.Instantiate(prefab);
                try
                {
                    shape.measuredTop = MeasureTop(instance.transform);
                    int boxes = BuildOnRoot(instance.transform, shape, problems);
                    PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath(entry));
                    ok++;
                    Debug.Log("[Steamworks] " + entry.id + ": COL " + boxes + " боксов");
                }
                catch (Exception ex)
                {
                    problems.Add(entry.id + ": " + ex.Message);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(instance);
                }
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Report(problems, "Коллайдеры: " + ok + " префабов, пропущено " + skipped);
        }

        [MenuItem(MenuPath + "3. Verify (All)", false, 522)]
        public static void VerifyAll()
        {
            var problems = new List<string>();
            int ok = 0, total = 0;
            foreach (var entry in LoadEntries())
            {
                var prefab = LoadPrefab(entry, problems);
                if (prefab == null) continue;
                total++;
                if (VerifyOne(prefab, entry, problems)) ok++;
            }
            Report(problems, "Проверено коллайдеров: " + ok + "/" + total);
        }

        // =================================================================
        // Применение к префабу
        // =================================================================

        /// <summary>Строит COL на root (вызывается из SteamworksPrefabBuilder).</summary>
        public static int BuildOnRoot(Transform root, SteamworksPrefabBuilder.Entry entry, List<string> problems)
        {
            var shape = ShapeFrom(entry, problems);
            shape.measuredTop = MeasureTop(root);
            return BuildOnRoot(root, shape, problems);
        }

        /// <summary>Строит COL на root (вызывается из SteamworksPrefabBuilder).</summary>
        public static int BuildOnRoot(Transform root, Shape shape, List<string> problems)
        {
            var model = FindDeep(root, "Model");
            if (model == null) model = root;

            var oldCol = root.Find(ColliderRootName);
            if (oldCol != null) UnityEngine.Object.DestroyImmediate(oldCol.gameObject);

            int removed = 0;
            // По всему префабу: старый билдер успевал повесить MeshCollider и на створки дверей,
            // которые потом уезжали из Model под DOOR_*.
            foreach (var collider in root.GetComponentsInChildren<MeshCollider>(true))
            {
                UnityEngine.Object.DestroyImmediate(collider);
                removed++;
            }
            if (removed > 0)
                Debug.Log("[Steamworks] " + shape.id + ": удалено MeshCollider " + removed);

            var boxes = Plan(shape, problems);
            var col = new GameObject(ColliderRootName);
            col.transform.SetParent(root, false);
            col.layer = root.gameObject.layer;

            Matrix4x4 toRoot = root.worldToLocalMatrix * model.localToWorldMatrix;
            int added = 0;
            foreach (var box in boxes)
            {
                var local = ToRoot(toRoot, box);
                if (local.size.x < MinBoxSize || local.size.y < MinBoxSize || local.size.z < MinBoxSize)
                    continue;
                var collider = col.AddComponent<BoxCollider>();
                collider.center = local.center;
                collider.size = local.size;
                added++;
            }
            return added;
        }

        private static bool VerifyOne(GameObject prefab, SteamworksPrefabBuilder.Entry entry, List<string> problems)
        {
            bool ok = true;
            int meshColliders = prefab.GetComponentsInChildren<MeshCollider>(true).Length;
            if (meshColliders > 0)
            {
                problems.Add(entry.id + ": осталось MeshCollider " + meshColliders);
                ok = false;
            }

            var col = prefab.transform.Find(ColliderRootName);
            if (col == null)
            {
                problems.Add(entry.id + ": нет " + ColliderRootName);
                return false;
            }
            var boxes = col.GetComponents<BoxCollider>();
            if (boxes.Length < 5)
            {
                problems.Add(entry.id + ": в COL всего " + boxes.Length + " боксов");
                ok = false;
            }

            var model = FindDeep(prefab.transform, "Model");
            if (model == null) model = prefab.transform;
            var shape = ShapeFrom(entry, problems);
            Matrix4x4 toRoot = prefab.transform.worldToLocalMatrix * model.localToWorldMatrix;
            foreach (var door in shape.doors)
            {
                Vector3 point = door.alongX
                    ? new Vector3(door.center, door.fixedCoord, shape.baseHeight + 1.0f)
                    : new Vector3(door.fixedCoord, door.center, shape.baseHeight + 1.0f);
                point = toRoot.MultiplyPoint3x4(point);
                for (int i = 0; i < boxes.Length; i++)
                {
                    var b = boxes[i];
                    Vector3 local = point - b.center;
                    Vector3 half = b.size * 0.5f;
                    if (Mathf.Abs(local.x) < half.x && Mathf.Abs(local.y) < half.y && Mathf.Abs(local.z) < half.z)
                    {
                        problems.Add(entry.id + ": проём двери перекрыт боксом #" + i +
                                     " (center " + b.center + ", size " + b.size + ")");
                        ok = false;
                        break;
                    }
                }
            }
            return ok;
        }

        // =================================================================
        // План коллайдеров (пространство модели: X — ширина, Y — глубина, Z — вверх)
        // =================================================================

        private static List<Box> Plan(Shape s, List<string> problems)
        {
            var boxes = new List<Box>();
            float w = s.width > 0.1f ? s.width : 8f;
            float d = s.depth > 0.1f ? s.depth : 6f;
            float b = s.baseHeight > 0.01f ? s.baseHeight : 0.18f;
            float fh = s.floorHeight > 0.1f ? s.floorHeight : 3.20f;
            int floors = Mathf.Max(1, s.floors);

            float x0 = -w * 0.5f, x1 = w * 0.5f;
            float y0 = -d * 0.5f, y1 = d * 0.5f;
            float z1 = b + fh;
            float z2 = z1 + SlabThickness;
            float z3 = z2 + fh;
            float zTop = floors >= 2 ? z3 : z1;

            // Фундамент: плита с напуском, как GROUND_SLAB.
            AddBox(boxes, new Vector3(0f, 0f, b * 0.5f),
                   new Vector3(w + PlinthPad, d + PlinthPad, b));

            AddFloorWalls(boxes, s, x0, x1, y0, y1, b, z1, true);
            if (floors >= 2)
            {
                AddFloorWalls(boxes, s, x0, x1, y0, y1, z2, z3, false);
                var stairs = StairGeometry(s, x0, x1, y0, y1, z1, z2);
                AddSlabWithHole(boxes, x0, x1, y0, y1, z1, z2, stairs);
                AddStairs(boxes, stairs);
            }

            // Крыша — один объём от верха стен до вершины покрытия (формула roof_frame).
            float roofTop = AnalyticRoofTop(s, zTop);
            if (roofTop < zTop + 0.15f)
            {
                roofTop = s.measuredTop > zTop + 0.15f ? s.measuredTop : zTop + 1.6f;
                problems.Add(s.id + ": стиль крыши '" + s.roofStyle + "' не распознан, верх " +
                             roofTop.ToString("F2"));
            }
            if (s.measuredTop > 0.1f && s.measuredTop < roofTop - 0.40f)
                problems.Add(s.id + ": меши ниже расчётной крыши (" + s.measuredTop.ToString("F2") +
                             " < " + roofTop.ToString("F2") + ")");
            AddBox(boxes, new Vector3(0f, 0f, (zTop + roofTop) * 0.5f),
                   new Vector3(w + RoofPad * 2f, d + RoofPad * 2f, roofTop - zTop));

            return boxes;
        }

        /// <summary>Повторяет roof_frame()/roof_*() из sw_kit.py — только верхняя точка покрытия.</summary>
        private static float AnalyticRoofTop(Shape s, float zTop)
        {
            float d = s.depth > 0.1f ? s.depth : 6f;
            float rh = Mathf.Min(2.8f, Mathf.Max(1.4f, d * 0.42f));
            switch (s.roofStyle)
            {
                case "gable_x":
                case "gable_y":
                    return zTop + rh + 0.12f;          // + колпак конька
                case "hip":
                    return zTop + rh * 0.85f + 0.10f;
                case "flat":
                    return zTop + 0.24f + 0.65f;       // плита + парапет
                case "mansard":
                    return zTop + rh * 0.55f + rh * 0.42f + 0.10f;
                case "saw":
                    return zTop + 0.18f + rh * 0.62f;
                case "dome":
                    // roof_dome() в ките не строит перекрытие: купол — движимый MECH на крыше.
                    return zTop + 0.60f;
                default:
                    return 0f;
            }
        }

        private static void AddFloorWalls(List<Box> boxes, Shape s, float x0, float x1, float y0, float y1,
            float z0, float z1, bool withDoors)
        {
            float t = WallThickness;
            float frontY = y0 + t * 0.5f;
            float backY = y1 - t * 0.5f;
            float leftX = x0 + t * 0.5f;
            float rightX = x1 - t * 0.5f;
            var cuts = withDoors ? s.doors : null;
            // Торцевые стены перекрывают углы, продольные идут между ними.
            AddWall(boxes, true, frontY, x0 + t, x1 - t, z0, z1, cuts);
            AddWall(boxes, true, backY, x0 + t, x1 - t, z0, z1, cuts);
            AddWall(boxes, false, leftX, y0, y1, z0, z1, cuts);
            AddWall(boxes, false, rightX, y0, y1, z0, z1, cuts);
        }

        private static void AddWall(List<Box> boxes, bool alongX, float fixedCoord, float a0, float a1,
            float z0, float z1, List<DoorCut> cuts)
        {
            var holes = new List<DoorCut>();
            if (cuts != null)
            {
                foreach (var cut in cuts)
                {
                    if (cut.alongX == alongX && Mathf.Abs(cut.fixedCoord - fixedCoord) < 0.02f)
                        holes.Add(cut);
                }
            }
            holes.Sort((l, r) => l.center.CompareTo(r.center));

            float cur = a0;
            foreach (var hole in holes)
            {
                float h0 = Mathf.Clamp(hole.center - hole.width * 0.5f, a0 + 0.02f, a1 - 0.02f);
                float h1 = Mathf.Clamp(hole.center + hole.width * 0.5f, a0 + 0.02f, a1 - 0.02f);
                float top = Mathf.Min(z1, z0 + hole.height);
                if (h0 > cur + 0.005f) AddWallPiece(boxes, alongX, fixedCoord, cur, h0, z0, z1);
                if (top < z1 - 0.005f) AddWallPiece(boxes, alongX, fixedCoord, h0, h1, top, z1);
                cur = Mathf.Max(cur, h1);
            }
            if (cur < a1 - 0.005f) AddWallPiece(boxes, alongX, fixedCoord, cur, a1, z0, z1);
        }

        private static void AddWallPiece(List<Box> boxes, bool alongX, float fixedCoord,
            float a0, float a1, float z0, float z1)
        {
            float len = a1 - a0;
            float height = z1 - z0;
            if (len < MinBoxSize || height < MinBoxSize) return;
            float mid = (a0 + a1) * 0.5f;
            float midZ = (z0 + z1) * 0.5f;
            AddBox(boxes,
                alongX ? new Vector3(mid, fixedCoord, midZ) : new Vector3(fixedCoord, mid, midZ),
                alongX ? new Vector3(len, WallThickness, height) : new Vector3(WallThickness, len, height));
        }

        private static void AddSlabWithHole(List<Box> boxes, float x0, float x1, float y0, float y1,
            float z0, float z1, Stairs stairs)
        {
            float hx0 = Mathf.Clamp(stairs.holeX0, x0 + 0.02f, x1 - 0.02f);
            float hx1 = Mathf.Clamp(stairs.holeX1, x0 + 0.02f, x1 - 0.02f);
            float hy0 = Mathf.Clamp(stairs.holeY0, y0 + 0.02f, y1 - 0.02f);
            float hy1 = Mathf.Clamp(stairs.holeY1, y0 + 0.02f, y1 - 0.02f);
            float zc = (z0 + z1) * 0.5f;
            float h = z1 - z0;
            if (hx0 > x0 + 0.02f)
                AddBox(boxes, new Vector3((x0 + hx0) * 0.5f, 0f, zc), new Vector3(hx0 - x0, y1 - y0, h));
            if (hx1 < x1 - 0.02f)
                AddBox(boxes, new Vector3((hx1 + x1) * 0.5f, 0f, zc), new Vector3(x1 - hx1, y1 - y0, h));
            if (hy0 > y0 + 0.02f)
                AddBox(boxes, new Vector3((hx0 + hx1) * 0.5f, (y0 + hy0) * 0.5f, zc),
                       new Vector3(hx1 - hx0, hy0 - y0, h));
            if (hy1 < y1 - 0.02f)
                AddBox(boxes, new Vector3((hx0 + hx1) * 0.5f, (hy1 + y1) * 0.5f, zc),
                       new Vector3(hx1 - hx0, y1 - hy1, h));
        }

        private static Stairs StairGeometry(Shape s, float x0, float x1, float y0, float y1, float z1, float z2)
        {
            float t = WallThickness;
            float b = s.baseHeight > 0.01f ? s.baseHeight : 0.18f;
            float innerY0 = y0 + t;
            float innerY1 = y1 - t;
            float avail = innerY1 - innerY0;
            int n = s.depth >= 6.5f ? 17 : 16;
            float rise = (z2 - b) / n;
            float maxRun = Mathf.Max(2.4f, avail - StairApproach - StairLandingDepth);
            float tread = Mathf.Max(0.19f, Mathf.Min(0.26f, maxRun / n));
            float run = n * tread;

            float sx0 = x0 + t + 0.16f;
            float sx1 = sx0 + StairWidth;
            float sy0 = innerY0 + StairApproach;
            float sy1 = sy0 + run;
            if (sy1 > innerY1 - StairLandingDepth + 0.05f)
            {
                sy1 = innerY1 - StairLandingDepth + 0.05f;
                sy0 = sy1 - run;
            }
            float landingY1 = Mathf.Min(innerY1 - 0.02f, sy1 + StairLandingDepth);
            float landingY0 = sy1 - 0.08f;

            var stairs = new Stairs();
            stairs.steps = n;
            stairs.rise = rise;
            stairs.tread = tread;
            stairs.sx0 = sx0;
            stairs.sx1 = sx1;
            stairs.sy0 = sy0;
            stairs.sy1 = sy1;
            stairs.landingY0 = landingY0;
            stairs.landingY1 = landingY1;
            stairs.bottom = b;
            stairs.top = z2;
            stairs.holeX0 = sx0 - 0.10f;
            stairs.holeX1 = sx1 + 0.10f;
            stairs.holeY0 = sy0 - 0.20f;
            stairs.holeY1 = landingY1 + 0.02f;
            return stairs;
        }

        private static void AddStairs(List<Box> boxes, Stairs stairs)
        {
            float cx = (stairs.sx0 + stairs.sx1) * 0.5f;
            // Ступени кита — сплошные столбики от пола до верха ступени.
            for (int i = 0; i < stairs.steps; i++)
            {
                float top = stairs.bottom + (i + 1) * stairs.rise;
                float yy = stairs.sy0 + (i + 0.5f) * stairs.tread;
                AddBox(boxes, new Vector3(cx, yy, (stairs.bottom + top) * 0.5f),
                       new Vector3(StairWidth, stairs.tread + 0.01f, top - stairs.bottom));
            }
            // Верхняя площадка заподлицо с полом 2-го этажа.
            AddBox(boxes, new Vector3(cx, (stairs.landingY0 + stairs.landingY1) * 0.5f, stairs.top - 0.07f),
                   new Vector3(StairWidth + 0.20f, stairs.landingY1 - stairs.landingY0, 0.14f));
            // Ограждение проёма: спереди и вдоль лестницы, поверх верхней площадки не заходит.
            float hx0 = stairs.sx0 - 0.10f;
            float hx1 = stairs.sx1 + 0.10f;
            float hy0 = stairs.sy0 - 0.20f;
            float guardEnd = stairs.sy1 - 0.15f;
            AddBox(boxes, new Vector3((hx0 + hx1) * 0.5f, hy0, stairs.top + 0.48f),
                   new Vector3(hx1 - hx0, 0.08f, 0.95f));
            if (guardEnd > hy0 + 0.05f)
                AddBox(boxes, new Vector3(hx1, (hy0 + guardEnd) * 0.5f, stairs.top + 0.48f),
                       new Vector3(0.08f, guardEnd - hy0, 0.95f));
        }

        // =================================================================
        // Измерение габарита и данные каталога
        // =================================================================

        /// <summary>Верх всего статического габарита модели — только для сверки с формулой крыши.</summary>
        private static float MeasureTop(Transform root)
        {
            var model = FindDeep(root, "Model");
            if (model == null) model = root;
            Matrix4x4 toModel = model.worldToLocalMatrix;
            bool found = false;
            Bounds bounds = new Bounds();
            foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                Bounds lb = renderer.localBounds;
                Matrix4x4 matrix = toModel * renderer.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = new Vector3(
                        (i & 1) == 0 ? lb.min.x : lb.max.x,
                        (i & 2) == 0 ? lb.min.y : lb.max.y,
                        (i & 4) == 0 ? lb.min.z : lb.max.z);
                    Vector3 p = matrix.MultiplyPoint3x4(corner);
                    if (!found)
                    {
                        bounds = new Bounds(p, Vector3.zero);
                        found = true;
                    }
                    else
                    {
                        bounds.Encapsulate(p);
                    }
                }
            }
            return found ? bounds.max.z : 0f;
        }

        internal static Shape ShapeFrom(SteamworksPrefabBuilder.Entry entry, List<string> problems)
        {
            var shape = new Shape();
            shape.id = entry.id;
            shape.width = entry.w;
            shape.depth = entry.d;
            shape.floors = Mathf.Max(1, entry.floors);
            shape.floorHeight = entry.floor_height > 0.1f ? entry.floor_height : 3.20f;
            shape.baseHeight = entry.base_height > 0.01f ? entry.base_height : 0.18f;
            shape.roofStyle = entry.roof;

            if (entry.doors != null)
            {
                foreach (var door in entry.doors)
                {
                    if (door == null || door.position == null || door.position.Length < 3) continue;
                    bool alongX = door.axis != "y";
                    shape.doors.Add(new DoorCut
                    {
                        alongX = alongX,
                        fixedCoord = alongX ? door.position[1] : door.position[0],
                        center = alongX ? door.position[0] : door.position[1],
                        width = Mathf.Max(0.4f, door.width + 0.10f),
                        height = Mathf.Max(1.0f, door.height + 0.08f),
                    });
                }
            }
            if (shape.doors.Count == 0)
            {
                shape.doors.Add(new DoorCut
                {
                    alongX = true,
                    fixedCoord = -shape.depth * 0.5f + WallThickness * 0.5f,
                    center = 0f,
                    width = 1.30f,
                    height = 2.35f,
                });
                problems.Add(entry.id + ": в каталоге нет дверей — проём по умолчанию");
            }
            return shape;
        }

        private static SteamworksPrefabBuilder.Entry[] LoadEntries()
        {
            var catalog = SteamworksPrefabBuilder.LoadCatalog();
            if (catalog == null || catalog.items == null) return new SteamworksPrefabBuilder.Entry[0];
            return catalog.items;
        }

        private static GameObject LoadPrefab(SteamworksPrefabBuilder.Entry entry, List<string> problems)
        {
            string path = PrefabPath(entry);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) problems.Add("Нет префаба: " + path);
            return prefab;
        }

        private static string PrefabPath(SteamworksPrefabBuilder.Entry entry)
        {
            return "Assets/_Project/Prefabs/Steamworks/" +
                   SteamworksPrefabBuilder.CategoryFolder(entry.kind) + "/" + entry.id + ".prefab";
        }

        // =================================================================
        // Мелкие помощники
        // =================================================================

        private static void AddBox(List<Box> boxes, Vector3 center, Vector3 size)
        {
            if (Mathf.Abs(size.x) < MinBoxSize || Mathf.Abs(size.y) < MinBoxSize || Mathf.Abs(size.z) < MinBoxSize)
                return;
            boxes.Add(new Box { center = center, size = size });
        }

        /// <summary>Модель → префаб: поворот на 90° без масштаба, поэтому размеры переносятся модулями.</summary>
        private static Box ToRoot(Matrix4x4 matrix, Box box)
        {
            Vector3 center = matrix.MultiplyPoint3x4(box.center);
            Vector3 sx = matrix.MultiplyVector(new Vector3(box.size.x, 0f, 0f));
            Vector3 sy = matrix.MultiplyVector(new Vector3(0f, box.size.y, 0f));
            Vector3 sz = matrix.MultiplyVector(new Vector3(0f, 0f, box.size.z));
            return new Box
            {
                center = center,
                size = new Vector3(sx.magnitude, sy.magnitude, sz.magnitude),
            };
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            if (parent == null) return null;
            foreach (var child in parent.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == name) return child;
            }
            return null;
        }

        private static void Report(List<string> problems, string message)
        {
            if (problems.Count == 0)
            {
                Debug.Log("[Steamworks] " + message + " | проблем нет.");
                return;
            }
            Debug.LogWarning("[Steamworks] " + message + " | проблем: " + problems.Count);
            int limit = Mathf.Min(problems.Count, 100);
            for (int i = 0; i < limit; i++) Debug.LogWarning("[Steamworks] " + problems[i]);
        }
    }
}
#endif
