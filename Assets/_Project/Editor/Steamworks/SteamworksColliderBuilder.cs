// SteamworksColliderBuilder.cs (T-STEAM52, упрощение — T-STEAM53)
// Замена concave MeshCollider'ов префабов Steamworks набором BoxCollider'ов.
//
// Спецификация (согласована с пользователем): фундамент, несущие стены с проёмами
// дверей, перекрытие 2-го этажа с проёмом лестницы, лестница, крыша.
// Схема — минимальная, без разрезов окон и мелочей:
//   стена без проёма — 1 бокс; стена с дверью — 3 бокса (лево / право / вверх);
//   лестница — 1 наклонный бокс; крыша — 1 бокс;
//   перекрытие — 2–3 бокса вокруг проёма лестницы (2, если полоса у дальней
//   стены вырождена, иначе 3).
// Мебель, декор, стекло, механизмы, ограждения лестницы и створки дверей —
// без новых коллайдеров (у створок остаётся свой BoxCollider, у двери — trigger).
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
using Unity.AI.Navigation;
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
        private const float StairThickness = 0.40f;
        private const float MinBoxSize = 0.02f;

        /// <summary>Дочерний объект COL с единственным наклонным боксом лестницы.</summary>
        public const string StairColliderName = "COL_STAIRS";

        /// <summary>Дочерний объект COL с единственным боксом крыши (T-NAVROOF01).
        /// Крыша исключена из навмеша PrimumNavFrame модификатором на этом объекте,
        /// но остаётся в физике; прочие боксы COL в навмеш попадают как раньше.</summary>
        public const string RoofColliderName = "COL_ROOF";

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
            /// <summary>Поворот в пространстве модели; нужен только наклонной лестнице.</summary>
            public Quaternion rotation;
            public bool rotated;
            public string name;
        }

        private struct Stairs
        {
            public int steps;
            public float rise;
            public float tread;
            public float sx0, sx1, sy0, sy1;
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
                if (box.rotated)
                {
                    // Наклонный бокс (лестница): BoxCollider сам не поворачивается,
                    // поэтому вешаем его на дочерний объект с поворотом модели→root.
                    if (box.size.x < MinBoxSize || box.size.y < MinBoxSize || box.size.z < MinBoxSize)
                        continue;
                    var stairGo = new GameObject(string.IsNullOrEmpty(box.name) ? StairColliderName : box.name);
                    stairGo.transform.SetParent(col.transform, false);
                    stairGo.layer = col.layer;
                    stairGo.transform.localPosition = toRoot.MultiplyPoint3x4(box.center);
                    stairGo.transform.localRotation = toRoot.rotation * box.rotation;
                    var stairCollider = stairGo.AddComponent<BoxCollider>();
                    stairCollider.center = Vector3.zero;
                    stairCollider.size = box.size;
                    added++;
                    continue;
                }

                var local = ToRoot(toRoot, box);
                if (local.size.x < MinBoxSize || local.size.y < MinBoxSize || local.size.z < MinBoxSize)
                    continue;

                // T-NAVROOF01: крыша — отдельный дочерний объект COL_ROOF с NavMeshModifier,
                // чтобы печь PrimumNavFrame её не видела (верх бокса плоский — иначе NPC на крышах).
                // Остальные боксы COL модификатора не получают и в навмеш попадают как раньше.
                if (box.name == RoofColliderName)
                {
                    var roofGo = new GameObject(RoofColliderName);
                    roofGo.transform.SetParent(col.transform, false);
                    roofGo.layer = col.layer;
                    var roofMod = roofGo.AddComponent<NavMeshModifier>();
                    roofMod.ignoreFromBuild = true;
                    roofMod.applyToChildren = false;
                    var roofCollider = roofGo.AddComponent<BoxCollider>();
                    roofCollider.center = local.center;
                    roofCollider.size = local.size;
                    added++;
                    continue;
                }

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
            var boxes = col.GetComponentsInChildren<BoxCollider>(true);
            var shape = ShapeFrom(entry, problems);
            var planProblems = new List<string>();
            int expected = Plan(shape, planProblems).Count;
            if (boxes.Length != expected)
            {
                problems.Add(entry.id + ": в COL боксов " + boxes.Length +
                             ", по схеме T-STEAM53 ожидалось " + expected);
                ok = false;
            }

            // T-STEAM54: визуальная лестница в префабе справа (+X), FBX зеркалит X кита.
            // Счётчик боксов зеркало не ловит — проверяем сторону явно, в осях префаба.
            if (shape.floors >= 2)
            {
                var stairGo = col.Find(StairColliderName);
                if (stairGo == null)
                {
                    problems.Add(entry.id + ": нет " + StairColliderName);
                    ok = false;
                }
                else
                {
                    Vector3 stairRootLocal = prefab.transform.worldToLocalMatrix.MultiplyPoint3x4(
                        stairGo.localToWorldMatrix.MultiplyPoint3x4(Vector3.zero));
                    if (stairRootLocal.x < 0.5f)
                    {
                        problems.Add(entry.id + ": лестница не справа (root X " +
                                     stairRootLocal.x.ToString("F2") + "), ожидался +X — зеркало T-STEAM54");
                        ok = false;
                    }
                }
            }

            // T-NAVROOF01: крыша обязана жить на COL_ROOF с NavMeshModifier (игнор печи),
            // иначе её плоский верх снова запечётся в навмеш PrimumNavFrame.
            var roof = col.transform.Find(RoofColliderName);
            var roofMod = roof != null ? roof.GetComponent<NavMeshModifier>() : null;
            if (roof == null || roofMod == null || !roofMod.ignoreFromBuild)
            {
                problems.Add(entry.id + ": нет " + RoofColliderName +
                             " с NavMeshModifier.ignoreFromBuild (T-NAVROOF01)");
                ok = false;
            }

            var model = FindDeep(prefab.transform, "Model");
            if (model == null) model = prefab.transform;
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
                    // Точка — в локальных осях префаба; у наклонной лестницы бокс
                    // живёт на дочернем COL_STAIRS, поэтому переводим в оси бокса.
                    Matrix4x4 toBox = b.transform.worldToLocalMatrix * prefab.transform.localToWorldMatrix;
                    Vector3 local = toBox.MultiplyPoint3x4(point) - b.center;
                    Vector3 half = b.size * 0.5f;
                    if (Mathf.Abs(local.x) < half.x && Mathf.Abs(local.y) < half.y && Mathf.Abs(local.z) < half.z)
                    {
                        problems.Add(entry.id + ": проём двери перекрыт боксом #" + i +
                                     " (" + b.transform.name + ", center " + b.center + ", size " + b.size + ")");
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
                   new Vector3(w + RoofPad * 2f, d + RoofPad * 2f, roofTop - zTop), RoofColliderName);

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

        /// <summary>
        /// Перекрытие внутри контура стен (без захода под стены): проём лестницы
        /// касается правой стены (см. StairGeometry про зеркало FBX), поэтому
        /// боксов 2–3 — главный слева от проёма на всю глубину, полоса перед
        /// подходом к лестнице и полоса над верхней площадкой (она же закрывает
        /// посадку с лестницы; если площадка вырождена — полосы нет).
        /// Раньше перекрытие шло от наружных стен и давало 4 бокса с тонкой
        /// полосой у стены.
        /// </summary>
        private static void AddSlabWithHole(List<Box> boxes, float x0, float x1, float y0, float y1,
            float z0, float z1, Stairs stairs)
        {
            float t = WallThickness;
            float ix0 = x0 + t, ix1 = x1 - t;
            float iy0 = y0 + t, iy1 = y1 - t;
            float hx0 = Mathf.Clamp(stairs.holeX0, ix0 + 0.05f, ix1 - 0.05f);
            float hy0 = Mathf.Clamp(stairs.holeY0, iy0, iy1);
            float hy1 = Mathf.Clamp(stairs.holeY1, iy0, iy1);
            float zc = (z0 + z1) * 0.5f;
            float h = z1 - z0;
            // Главный кусок слева от проёма — на всю глубину.
            AddBox(boxes, new Vector3((ix0 + hx0) * 0.5f, (iy0 + iy1) * 0.5f, zc),
                   new Vector3(hx0 - ix0, iy1 - iy0, h));
            // Полоса перед подходом к лестнице (над входом на лестницу).
            if (hy0 - iy0 > 0.05f)
                AddBox(boxes, new Vector3((hx0 + ix1) * 0.5f, (iy0 + hy0) * 0.5f, zc),
                       new Vector3(ix1 - hx0, hy0 - iy0, h));
            // Полоса над верхней площадкой: на неё выходят с лестницы.
            if (iy1 - hy1 > 0.05f)
                AddBox(boxes, new Vector3((hx0 + ix1) * 0.5f, (hy1 + iy1) * 0.5f, zc),
                       new Vector3(ix1 - hx0, iy1 - hy1, h));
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

            // T-STEAM54: в ките лестница слева (add_stairs side="left"), но экспорт
            // FBX зеркалит X — в префабе визуальные ступени справа. Замер по
            // вершинам Wood_Ochre: STW_02 x[2.24..3.29], STW_05 x[3.99..5.04],
            // слева вершин нет. Поэтому здесь лестница у правой стены, иначе
            // наклонный бокс и проём перекрытия оказываются зеркально напротив
            // видимой лестницы. Глубина (Y) не зеркалится — двери на месте.
            float sx0 = x1 - t - 0.16f - StairWidth;
            float sx1 = sx0 + StairWidth;
            float sy0 = innerY0 + StairApproach;
            float sy1 = sy0 + run;
            if (sy1 > innerY1 - StairLandingDepth + 0.05f)
            {
                sy1 = innerY1 - StairLandingDepth + 0.05f;
                sy0 = sy1 - run;
            }
            var stairs = new Stairs();
            stairs.steps = n;
            stairs.rise = rise;
            stairs.tread = tread;
            stairs.sx0 = sx0;
            stairs.sx1 = sx1;
            stairs.sy0 = sy0;
            stairs.sy1 = sy1;
            stairs.bottom = b;
            stairs.top = z2;
            // Проём перекрытия для коллайдера: у правой стены (полоса меша у стены
            // уже, чем шаг персонажа), слева — с запасом на ограждение меша,
            // сзади — до верха ступеней: дальше посадку закрывает полоса
            // перекрытия над верхней площадкой.
            stairs.holeX0 = sx0 - 0.10f;
            stairs.holeX1 = x1 - t;
            stairs.holeY0 = sy0 - 0.20f;
            stairs.holeY1 = sy1;
            return stairs;
        }

        /// <summary>
        /// Лестница — один наклонный бокс вместо 16–17 ступеней-столбиков,
        /// площадки и ограждений. Верхняя грань — плоскость через передние
        /// верхние углы ступеней, поднятая на полподъёма (ступени выше/ниже
        /// плоскости не более чем на ~0.1 м) и продолженная вперёд до уровня
        /// пола, чтобы на подходе не было ступеньки в первую ступень.
        /// Наклон кита ~36–42° — ниже slopeLimit персонажа (45°).
        /// </summary>
        private static void AddStairs(List<Box> boxes, Stairs stairs)
        {
            float offset = stairs.rise * 0.5f;
            float yTop = stairs.sy1;
            float zTop = stairs.top + offset;
            float zLine0 = stairs.bottom + stairs.rise + offset;
            float dy = yTop - stairs.sy0;
            float dz = zTop - zLine0;
            float angle = Mathf.Atan2(dz, dy);
            float tan = Mathf.Tan(angle);
            float extY = tan > 0.001f ? (zLine0 - stairs.bottom) / tan : 0f;
            float yStart = stairs.sy0 - extY;

            float lenDy = yTop - yStart;
            float lenDz = zTop - stairs.bottom;
            float length = Mathf.Sqrt(lenDy * lenDy + lenDz * lenDz);

            // Нормаль верхней грани в плоскости YZ: (-sin, cos); центр — под гранью.
            float sin = Mathf.Sin(angle);
            float cos = Mathf.Cos(angle);
            float cx = (stairs.sx0 + stairs.sx1) * 0.5f;
            float cy = (yStart + yTop) * 0.5f + sin * StairThickness * 0.5f;
            float cz = (stairs.bottom + zTop) * 0.5f - cos * StairThickness * 0.5f;

            // Поворот в пространстве модели: локальная Y — вдоль подъёма, Z — нормаль.
            var rotation = Quaternion.Euler(angle * Mathf.Rad2Deg, 0f, 0f);
            AddBox(boxes, new Vector3(cx, cy, cz),
                   new Vector3(stairs.sx1 - stairs.sx0, length, StairThickness),
                   rotation, StairColliderName);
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

        private static void AddBox(List<Box> boxes, Vector3 center, Vector3 size, string name = null)
        {
            if (Mathf.Abs(size.x) < MinBoxSize || Mathf.Abs(size.y) < MinBoxSize || Mathf.Abs(size.z) < MinBoxSize)
                return;
            boxes.Add(new Box { center = center, size = size, rotation = Quaternion.identity, name = name });
        }

        private static void AddBox(List<Box> boxes, Vector3 center, Vector3 size, Quaternion rotation, string name)
        {
            if (Mathf.Abs(size.x) < MinBoxSize || Mathf.Abs(size.y) < MinBoxSize || Mathf.Abs(size.z) < MinBoxSize)
                return;
            boxes.Add(new Box { center = center, size = size, rotation = rotation, rotated = true, name = name });
        }

        /// <summary>
        /// Модель → префаб: поворот на 90° (модель: Y глубина, Z вверх; префаб:
        /// Y вверх, Z глубина). Размеры бокса обязаны переставляться по осям
        /// вместе с центром — раньше модули клались в те же слоты, и Y/Z
        /// оказывались перепутаны: фундамент торчал башней вверх, стены
        /// лежали горизонтальными ломтиками (T-STEAM52; починено в T-STEAM53).
        /// </summary>
        private static Box ToRoot(Matrix4x4 matrix, Box box)
        {
            Vector3 center = matrix.MultiplyPoint3x4(box.center);
            Vector3 ax = matrix.MultiplyVector(new Vector3(1f, 0f, 0f));
            Vector3 ay = matrix.MultiplyVector(new Vector3(0f, 1f, 0f));
            Vector3 az = matrix.MultiplyVector(new Vector3(0f, 0f, 1f));
            var size = new Vector3(
                Mathf.Abs(ax.x) * box.size.x + Mathf.Abs(ay.x) * box.size.y + Mathf.Abs(az.x) * box.size.z,
                Mathf.Abs(ax.y) * box.size.x + Mathf.Abs(ay.y) * box.size.y + Mathf.Abs(az.y) * box.size.z,
                Mathf.Abs(ax.z) * box.size.x + Mathf.Abs(ay.z) * box.size.y + Mathf.Abs(az.z) * box.size.z);
            return new Box
            {
                center = center,
                size = size,
                rotation = Quaternion.identity,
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
