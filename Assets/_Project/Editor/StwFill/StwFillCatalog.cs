// T-STWFILL01: каталог домов Steamworks с габаритами для планировщика кварталов.

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProjectC.Editor.StwFill
{
    /// <summary>Один дом каталога STW: префаб + замеренный габарит в осях префаба.</summary>
    public sealed class StwBuildingDef
    {
        public string Path;
        public string Name;
        public string Category;
        public GameObject Prefab;

        /// <summary>Габарит в плане: x — ширина фасада, y — глубина от фасада вглубь.</summary>
        public Vector2 Footprint;

        /// <summary>Низ префаба относительно пивота (у STW = 0).</summary>
        public float BaseY;

        public bool HasFrontDoor;

        // T-STWFILL03: куда крепить табличку (замер по геометрии префаба, см. StwFillSignPlate).
        public bool HasSignSlot;
        public bool SignIsBracket;
        public Vector3 SignPoint;

        public float Width => Footprint.x;
        public float Depth => Footprint.y;

        public bool IsLarge => Width >= 14f || Depth >= 13f;
    }

    /// <summary>
    /// Сканирует Assets/_Project/Prefabs/Steamworks и меряет габариты префабов.
    /// Фасад STW смотрит в +Z, низ префаба стоит на пивоте — это контракт каталога.
    /// </summary>
    public static class StwFillCatalog
    {
        private static readonly Dictionary<string, StwBuildingDef> Cache = new();

        public static List<StwBuildingDef> Load(string folder)
        {
            var result = new List<StwBuildingDef>();

            if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder))
            {
                Debug.LogError($"[StwFill] Папка каталога не найдена: {folder}");
                return result;
            }

            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { folder });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!path.EndsWith(".prefab", System.StringComparison.OrdinalIgnoreCase)) continue;

                StwBuildingDef def = Get(path);
                if (def != null) result.Add(def);
            }

            result.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            return result;
        }

        public static StwBuildingDef Get(string path)
        {
            if (Cache.TryGetValue(path, out StwBuildingDef cached) && cached != null && cached.Prefab != null)
                return cached;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning($"[StwFill] Не загрузился префаб: {path}");
                return null;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (!TryMeasure(root.transform, out Bounds bounds))
                {
                    Debug.LogWarning($"[StwFill] У префаба нет рендереров: {path}");
                    return null;
                }

                string category = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path) ?? string.Empty);
                Transform door = FindDeep(root.transform, "DOOR_DOORLEAF_FRONT");
                var def = new StwBuildingDef
                {
                    Path = path,
                    Name = System.IO.Path.GetFileNameWithoutExtension(path),
                    Category = string.IsNullOrEmpty(category) ? "Other" : category,
                    Prefab = prefab,
                    Footprint = new Vector2(Mathf.Max(0.5f, bounds.size.x), Mathf.Max(0.5f, bounds.size.z)),
                    BaseY = bounds.min.y,
                    HasFrontDoor = door != null
                };

                if (door != null)
                {
                    Vector3 doorLocal = root.transform.InverseTransformPoint(door.position);
                    StwFillSignPlate.SignSlot slot = StwFillSignPlate.MeasureSignSlot(root.transform, doorLocal);
                    def.HasSignSlot = slot.Found;
                    def.SignIsBracket = slot.IsBracket;
                    def.SignPoint = slot.Point;
                }

                Cache[path] = def;
                return def;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Габарит в локальных осях префаба (мировые bounds переводятся обратно).</summary>
        private static bool TryMeasure(Transform root, out Bounds bounds)
        {
            bounds = new Bounds(Vector3.zero, Vector3.zero);
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            bool has = false;
            Matrix4x4 toLocal = root.worldToLocalMatrix;

            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;

                Bounds wb = renderer.bounds;
                Vector3 c = wb.center;
                Vector3 e = wb.extents;

                for (int i = 0; i < 8; i++)
                {
                    var corner = c + new Vector3(
                        (i & 1) == 0 ? -e.x : e.x,
                        (i & 2) == 0 ? -e.y : e.y,
                        (i & 4) == 0 ? -e.z : e.z);

                    Vector3 local = toLocal.MultiplyPoint3x4(corner);
                    if (!has)
                    {
                        bounds = new Bounds(local, Vector3.zero);
                        has = true;
                    }
                    else
                    {
                        bounds.Encapsulate(local);
                    }
                }
            }

            return has;
        }

        public static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), name);
                if (found != null) return found;
            }

            return null;
        }
    }
}
