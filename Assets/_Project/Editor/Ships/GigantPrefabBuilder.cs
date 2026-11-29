// T-GIGANT01: сборка префаба «Гигант» из подготовленного FBX.
// Меню: ProjectC → Ships → Gigant → 1. Import FBX / 2. Build Prefab / 3. Verify.
// Визуал: Gigant_VIS.fbx (5 групп: SHIP_DECKS/WALLS/INTERIOR/HULL/STAIRS).
// Коллайдеры — из Tools/Blender/ShipGigant/_out/colliders.json (боксы, пространство Blender).
// Двери в префаб НЕ ставятся: только манифест docs/dev/gigant/Gigant_Doors.json.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools
{
    public static class GigantPrefabBuilder
    {
        private const string PrefabPath = "Assets/_Project/Prefabs/Ships/Гигант.prefab";
        private const string FbxPath = "Assets/_Project/Art/Models/Ships/Gigant/Gigant_VIS.fbx";
        private const string CollidersJsonRelative = "Tools/Blender/ShipGigant/_out/colliders.json";
        private const string StatsJsonRelative = "Tools/Blender/ShipGigant/_out/dryrun_stats.json";
        private const string ReportRelative = "_analysis/gigant_build_report.txt";

        private const string MainVisualName = "MainVisual";
        private const string ModelRootName = "Gigant_VIS";
        private const string CollidersRootName = "SHIP_COLLIDERS";

        private static readonly string[] PlaceholderChildren = { "Platform", "Door" };

        private static string ProjectRoot =>
            Directory.GetParent(Application.dataPath)!.FullName;

        // ------------------------------------------------------------------ 1
        [MenuItem("ProjectC/Ships/Gigant/1. Import FBX", false, 300)]
        public static void ImportFbx()
        {
            if (!File.Exists(Path.Combine(ProjectRoot, FbxPath)))
            {
                Debug.LogError("[Gigant] Нет FBX: " + FbxPath + " — сначала запустите Blender-подготовку.");
                return;
            }

            AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ImportRecursive);
            var importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError("[Gigant] ModelImporter не найден для " + FbxPath);
                return;
            }

            // Blender-сцена в сантиметрах: файл приходит в 0.01 м, компенсируем до метров.
            importer.globalScale = 100f;
            importer.useFileScale = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.isReadable = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.generateSecondaryUV = false;
            importer.bakeAxisConversion = false;
            importer.indexFormat = ModelImporterIndexFormat.UInt16;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.weldVertices = true;
            importer.SaveAndReimport();
            AssetDatabase.Refresh();

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (model == null)
            {
                Debug.LogError("[Gigant] FBX не импортировался: " + FbxPath);
                return;
            }
            Debug.Log("[Gigant] FBX импортирован, детей: " + model.transform.childCount);
        }

        // ------------------------------------------------------------------ 2
        [MenuItem("ProjectC/Ships/Gigant/2. Build Prefab (apply)", false, 301)]
        public static void BuildPrefab()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (model == null)
            {
                Debug.LogError("[Gigant] Нет FBX-ассета. Сначала шаг 1.");
                return;
            }

            var boxes = LoadColliders(out string colliderError);
            if (boxes == null || boxes.Count == 0)
            {
                Debug.LogError("[Gigant] Коллайдеры не загружены: " + colliderError);
                return;
            }
            if (!TryLoadAxis(out float noseBy, out float sternBy))
            {
                Debug.LogError("[Gigant] Нет nose_y/stern_y в " + StatsJsonRelative);
                return;
            }

            var sb = new StringBuilder();
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.transform.localScale = Vector3.one;
                root.transform.localPosition = Vector3.zero;
                root.transform.localRotation = Quaternion.identity;
                root.tag = "Ship";
                root.layer = 0;

                foreach (var name in PlaceholderChildren)
                {
                    var t = root.transform.Find(name);
                    if (t != null)
                    {
                        sb.AppendLine("remove placeholder: " + name);
                        UnityEngine.Object.DestroyImmediate(t.gameObject);
                    }
                }

                StripStubVisual(root.transform.Find("PilotSeat"), keepCollider: true);
                StripStubVisual(root.transform.Find("Exchanger"), keepCollider: true);
                var engineVisuals = root.transform.Find("Slot_Engine/EngineVisuals");
                if (engineVisuals != null)
                {
                    StripStubVisual(engineVisuals.Find("Cylinder"));
                    StripStubVisual(engineVisuals.Find("Cube"));
                }

                var oldVisual = root.transform.Find(MainVisualName);
                if (oldVisual != null) UnityEngine.Object.DestroyImmediate(oldVisual.gameObject);
                var main = new GameObject(MainVisualName);
                main.transform.SetParent(root.transform, false);
                main.layer = 0;

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
                instance.name = ModelRootName;
                instance.transform.SetParent(main.transform, false);
                instance.transform.localPosition = Vector3.zero;
                // FBX приходит в Blender-осях (Z вверх): переводим в Unity Y-up.
                instance.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                instance.transform.localScale = Vector3.one;
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                var rawBounds = ComputeBounds(instance.transform);
                var rawCenter = main.transform.InverseTransformPoint(rawBounds.center);
                instance.transform.localPosition -= new Vector3(rawCenter.x, 0f, rawCenter.z);
                FlattenModelRoot(instance.transform, main.transform, sb);

                if (!TryResolveAxis(main.transform, noseBy, sternBy, out AxisMap map, out string axisError))
                {
                    Debug.LogError("[Gigant] Ось модели не распознана: " + axisError);
                    return;
                }
                sb.AppendLine("axis: noseZ=" + map.NoseZ.ToString("F2") + " sternZ=" + map.SternZ.ToString("F2")
                              + " slope=" + map.Slope.ToString("F3"));

                RemoveProbes(main.transform, sb);
                var stats = ApplyPalette(main.transform);
                sb.AppendLine("visual renderers=" + stats.renderers + " materials=" + stats.materials
                              + " tris=" + stats.tris + " verts=" + stats.verts);

                BuildColliders(root.transform, boxes, map, sb);
                RepositionAnchors(root.transform, map, sb);

                var bounds = ComputeBounds(main.transform);
                sb.AppendLine("bounds size=" + bounds.size.ToString("F2") + " center=" + bounds.center.ToString("F2"));

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                sb.AppendLine("saved " + PrefabPath);
                Debug.Log("[Gigant] Префаб собран.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            WriteReport(sb);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Verify();
        }

        // ------------------------------------------------------------------ 3
        [MenuItem("ProjectC/Ships/Gigant/3. Verify (read-only)", false, 302)]
        public static void Verify()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (go == null)
            {
                Debug.LogError("[Gigant] Нет префаба " + PrefabPath);
                return;
            }

            var sb = new StringBuilder();
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            var colliders = go.GetComponentsInChildren<Collider>(true);
            int tris = 0, verts = 0;
            var mats = new HashSet<Material>();
            int nullSlots = 0;
            foreach (var r in renderers)
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    var mesh = mf.sharedMesh;
                    for (int s = 0; s < mesh.subMeshCount; s++) tris += (int)(mesh.GetIndexCount(s) / 3);
                    verts += mf.sharedMesh.vertexCount;
                }
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) nullSlots++;
                    else mats.Add(m);
                }
            }

            int missing = 0;
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                foreach (var c in t.GetComponents<Component>())
                    if (c == null) missing++;

            var groups = new Dictionary<string, int>();
            var main = go.transform.Find(MainVisualName);
            if (main != null)
                foreach (Transform child in main)
                    groups[child.name] = child.GetComponentsInChildren<Renderer>(true).Length;

            sb.AppendLine("prefab scale=" + go.transform.localScale);
            sb.AppendLine("renderers=" + renderers.Length + " colliders=" + colliders.Length
                          + " materials=" + mats.Count + " nullSlots=" + nullSlots);
            sb.AppendLine("tris=" + tris + " verts=" + verts);
            sb.AppendLine("missingScripts=" + missing);
            foreach (var kv in groups) sb.AppendLine("group " + kv.Key + " renderers=" + kv.Value);
            sb.AppendLine("doorControllers=" + CountComponents(go, "DoorController"));

            bool ok = missing == 0 && nullSlots == 0 && renderers.Length > 0;
            sb.Insert(0, ok ? "VERIFY: OK\n" : "VERIFY: PROBLEMS\n");
            WriteReport(sb.ToString());
            if (ok) Debug.Log("[Gigant] Verify OK: " + renderers.Length + " renderers, " + colliders.Length + " colliders");
            else Debug.LogWarning("[Gigant] Verify нашёл проблемы, см. " + ReportRelative);
        }

        // ------------------------------------------------------------- helpers
        private static void StripStubVisual(Transform t, bool keepCollider = false)
        {
            if (t == null) return;
            foreach (var mf in t.GetComponents<MeshFilter>()) UnityEngine.Object.DestroyImmediate(mf);
            foreach (var mr in t.GetComponents<MeshRenderer>()) UnityEngine.Object.DestroyImmediate(mr);
            if (!keepCollider)
                foreach (var c in t.GetComponents<Collider>()) UnityEngine.Object.DestroyImmediate(c);
        }

        // Пять групп (SHIP_DECKS/WALLS/INTERIOR/HULL/STAIRS) поднимаем прямо под MainVisual:
        // в префабе должно быть ровно 5 родительских групп, без пустой обёртки FBX.
        private static void FlattenModelRoot(Transform modelRoot, Transform main, StringBuilder sb)
        {
            var children = new List<Transform>();
            foreach (Transform child in modelRoot) children.Add(child);
            foreach (var child in children)
            {
                child.SetParent(main, true);
                sb.AppendLine("group " + child.name + " renderers="
                              + child.GetComponentsInChildren<Renderer>(true).Length);
            }
            UnityEngine.Object.DestroyImmediate(modelRoot.gameObject);
        }

        private static int CountComponents(GameObject go, string typeName)
        {
            int n = 0;
            foreach (var c in go.GetComponentsInChildren<MonoBehaviour>(true))
                if (c != null && c.GetType().Name == typeName) n++;
            return n;
        }

        private static void RemoveProbes(Transform model, StringBuilder sb)
        {
            foreach (var nm in new[] { "AXIS_PROBE_NOSE", "AXIS_PROBE_STERN" })
            {
                var t = FindDeep(model, nm);
                if (t != null)
                {
                    sb.AppendLine("probe " + nm + " local=" + t.localPosition.ToString("F2"));
                    UnityEngine.Object.DestroyImmediate(t.gameObject);
                }
            }
        }

        private struct AxisMap
        {
            public float NoseBy, SternBy, NoseZ, SternZ, OffX;
            public float Slope => Mathf.Approximately(SternBy, NoseBy) ? 1f : (SternZ - NoseZ) / (SternBy - NoseBy);
            public Vector3 Map(Vector3 b) =>
                new Vector3(OffX + b.x, b.z, Mathf.Lerp(NoseZ, SternZ, Mathf.InverseLerp(NoseBy, SternBy, b.y)));
            public Vector3 MapSize(Vector3 s) => new Vector3(s.x, s.z, Mathf.Abs(Slope) * s.y);
        }

        private static bool TryResolveAxis(Transform model, float noseBy, float sternBy, out AxisMap map, out string error)
        {
            map = default;
            error = null;
            var nose = FindDeep(model, "AXIS_PROBE_NOSE");
            var stern = FindDeep(model, "AXIS_PROBE_STERN");
            if (nose == null || stern == null) { error = "нет зондов"; return false; }
            var lp = model.InverseTransformPoint(nose.position);
            var ls = model.InverseTransformPoint(stern.position);
            if (Mathf.Abs(lp.y - ls.y) > 2f) { error = "зонды не на одной высоте: " + lp + " / " + ls; return false; }
            if (Mathf.Abs(ls.z - lp.z) < 50f) { error = "зонды не разнесены по длине: " + lp + " / " + ls; return false; }
            map = new AxisMap { NoseBy = noseBy, SternBy = sternBy, NoseZ = lp.z, SternZ = ls.z, OffX = lp.x };
            return true;
        }

        private sealed class Box
        {
            public string Cell;
            public Vector3 Center;
            public Vector3 Size;
        }

        private static List<Box> LoadColliders(out string error)
        {
            error = null;
            var path = Path.Combine(ProjectRoot, CollidersJsonRelative);
            if (!File.Exists(path)) { error = "нет файла " + path; return null; }
            var text = File.ReadAllText(path);
            var rx = new Regex("\"center\"\\s*:\\s*\\[([^,]+),\\s*([^,]+),\\s*([^\\]]+)\\]\\s*,\\s*\"size\"\\s*:\\s*\\[([^,]+),\\s*([^,]+),\\s*([^\\]]+)\\]", RegexOptions.Compiled);
            var rxCell = new Regex("\"cell\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
            var cells = rxCell.Matches(text);
            var boxes = new List<Box>();
            var ms = rx.Matches(text);
            for (int i = 0; i < ms.Count; i++)
            {
                var m = ms[i];
                var b = new Box
                {
                    Cell = i < cells.Count ? cells[i].Groups[1].Value : "",
                    Center = new Vector3(P(m.Groups[1].Value), P(m.Groups[2].Value), P(m.Groups[3].Value)),
                    Size = new Vector3(P(m.Groups[4].Value), P(m.Groups[5].Value), P(m.Groups[6].Value)),
                };
                boxes.Add(b);
            }
            if (boxes.Count == 0) error = "0 боксов в JSON";
            return boxes;
        }

        private static float P(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        private static bool TryLoadAxis(out float noseBy, out float sternBy)
        {
            noseBy = 0f; sternBy = 0f;
            var path = Path.Combine(ProjectRoot, StatsJsonRelative);
            if (!File.Exists(path)) return false;
            var text = File.ReadAllText(path);
            var n = Regex.Match(text, "\"nose_y\"\\s*:\\s*([-0-9.eE+]+)");
            var s = Regex.Match(text, "\"stern_y\"\\s*:\\s*([-0-9.eE+]+)");
            if (!n.Success || !s.Success) return false;
            noseBy = P(n.Groups[1].Value);
            sternBy = P(s.Groups[1].Value);
            return Mathf.Abs(sternBy - noseBy) > 1f;
        }

        private struct VisualStats { public int renderers, materials, tris, verts; }

        private static VisualStats ApplyPalette(Transform model)
        {
            var palette = BuildPalette();
            var stats = new VisualStats();
            var used = new HashSet<Material>();
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var name = mats[i] != null ? mats[i].name : null;
                    if (name != null && palette.TryGetValue(name, out var target))
                        mats[i] = target;
                    else if (name != null)
                    {
                        var shortName = name.Replace(" (Instance)", "").Trim();
                        if (palette.TryGetValue(shortName, out target)) mats[i] = target;
                    }
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
                stats.renderers++;
                foreach (var m in mats) if (m != null) used.Add(m);
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    var mesh = mf.sharedMesh;
                    for (int s = 0; s < mesh.subMeshCount; s++) stats.tris += (int)(mesh.GetIndexCount(s) / 3);
                    stats.verts += mf.sharedMesh.vertexCount;
                }
            }
            stats.materials = used.Count;
            return stats;
        }

        private static Dictionary<string, Material> BuildPalette()
        {
            var dict = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (var guid in AssetDatabase.FindAssets("M_PC_ t:Material"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat != null) dict[mat.name] = mat;
            }
            return dict;
        }

        private static void BuildColliders(Transform root, List<Box> boxes, AxisMap map, StringBuilder sb)
        {
            var old = root.Find(CollidersRootName);
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var holder = new GameObject(CollidersRootName);
            holder.transform.SetParent(root, false);
            holder.layer = 0;
            // Один GameObject на клетку (группа/палуба/секция), боксы — компонентами:
            // иерархия в инспекторе читаемая, трансформов на 2k коллайдеров не плодим.
            var cells = new Dictionary<string, Transform>(StringComparer.Ordinal);
            int i = 0;
            foreach (var b in boxes)
            {
                var cellName = string.IsNullOrEmpty(b.Cell) ? "MISC" : b.Cell;
                if (!cells.TryGetValue(cellName, out var cell))
                {
                    var cellGo = new GameObject(cellName);
                    cellGo.layer = 0;
                    cellGo.transform.SetParent(holder.transform, false);
                    cell = cellGo.transform;
                    cells[cellName] = cell;
                }
                var bc = cell.gameObject.AddComponent<BoxCollider>();
                bc.center = map.Map(b.Center);
                bc.size = map.MapSize(b.Size);
                i++;
            }
            sb.AppendLine("colliders=" + i + " cells=" + cells.Count + " root=" + CollidersRootName);
        }

        private static void RepositionAnchors(Transform root, AxisMap map, StringBuilder sb)
        {
            Place(root, "PilotSeat", map, new Vector3(0f, -20f, 33.2f), snapToDeck: false);
            Place(root, "Slot_Engine", map, new Vector3(0f, 196f, 4f), snapToDeck: false);
            Place(root, "Exchanger", map, new Vector3(0f, -20f, 23.0f), snapToDeck: false);
            Place(root, "ShipCargoVisual", map, new Vector3(0f, 0f, 23.0f), snapToDeck: false);
            var cargo = root.Find("ShipCargoVisual");
            if (cargo != null)
            {
                var bc = cargo.GetComponent<BoxCollider>();
                if (bc != null) bc.size = new Vector3(80f, 12f, 300f);
            }

            var crew = root.Find("CrewAnchors");
            if (crew != null)
            {
                Place(crew, "CaptainSpawn", map, new Vector3(0f, -22f, 33.0f), false);
                Place(crew, "CaptainSeatStand", map, new Vector3(0f, -19f, 33.0f), false);
                Place(crew, "Patrol_01", map, new Vector3(-2f, -26f, 33.0f), false);
                Place(crew, "Patrol_02", map, new Vector3(0f, -24f, 33.0f), false);
                Place(crew, "Patrol_03", map, new Vector3(2f, -26f, 33.0f), false);
            }

            Place(root, "Slot_MODULE_LIFT_ENH", map, new Vector3(0f, 70f, 10f), false);
            Place(root, "Slot_MODULE_MEZIY_PITCH", map, new Vector3(2f, 40f, 10f), false);
            Place(root, "Slot_MODULE_MEZIY_ROLL", map, new Vector3(-2f, 40f, 10f), false);
            Place(root, "Slot_MODULE_MEZIY_THRUST", map, new Vector3(0f, 130f, 6f), false);
            Place(root, "Slot_MODULE_MEZIY_YAW", map, new Vector3(3f, 20f, 10f), false);
            Place(root, "Slot_MODULE_PITCH_ENH", map, new Vector3(-3f, 0f, 10f), false);
            Place(root, "Slot_MODULE_ROLL", map, new Vector3(3f, -20f, 10f), false);
            Place(root, "Slot_MODULE_YAW_ENH", map, new Vector3(-3f, -40f, 10f), false);
            Place(root, "Slot_cargo", map, new Vector3(0f, -10f, 22f), false);

            var nav = root.Find("DeckNavSurface");
            if (nav != null) nav.localPosition = new Vector3(0f, 0.05f, 0f);
            sb.AppendLine("anchors repositioned");
        }

        private static void Place(Transform parent, string childName, AxisMap map, Vector3 blenderPos, bool snapToDeck)
        {
            var t = parent.Find(childName);
            if (t == null) return;
            t.localPosition = map.Map(blenderPos);
            t.localRotation = Quaternion.identity;
        }

        private static Bounds ComputeBounds(Transform model)
        {
            var rs = model.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(Vector3.zero, Vector3.zero);
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                var found = FindDeep(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private static void WriteReport(StringBuilder sb)
        {
            WriteReport(sb.ToString());
        }

        private static void WriteReport(string text)
        {
            var path = Path.Combine(ProjectRoot, ReportRelative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
            Debug.Log("[Gigant] отчёт: " + ReportRelative + "\n" + text);
        }
    }
}
