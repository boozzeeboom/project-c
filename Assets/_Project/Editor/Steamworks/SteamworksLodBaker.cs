// SteamworksLodBaker.cs (T-STEAM52)
// LOD1 для префабов Steamworks: один меш на дом в вершинных цветах (ProjectC/PrimumHlod),
// чтобы на 100+ метрах дом рисовался одним draw call вместо ~26.
//
// Интерьер в LOD1 не попадает: треугольник выбрасывается, если его центроид лежит
// внутри внутренней коробки дома (|x| < w/2 - t, |y| < d/2 - t, между полом и потолком).
// Так уходят мебель, внутренние грани стен, лестницы и перекрытие; фасад, крыша,
// окна, дверные створки (закрытые) и наружные механизмы остаются.
//
// LOD0 — существующие рендереры префаба, LOD1 — запечённый меш, дальше cull.
// Меню:
//   ProjectC/Steamworks/LOD/1. Bake + Apply (All)
//   ProjectC/Steamworks/LOD/2. Verify (All)

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectC.EditorTools.Steamworks
{
    public static class SteamworksLodBaker
    {
        public const string LodChildName = "LOD1";
        private const string OutDir = "Assets/_Project/Generated/Steamworks/LOD";
        private const string MaterialPath = "Assets/_Project/Generated/Steamworks/STW_HLOD_L1.mat";
        private const string ShaderName = "ProjectC/PrimumHlod";
        private const string MenuPath = "ProjectC/Steamworks/LOD/";
        private const float WallThickness = 0.30f;

        // Порог перехода LOD0 -> LOD1: ~100 м для дома высотой 8-10 м при fov 60.
        private const float Lod0ScreenHeight = 0.07f;
        private const float Lod1ScreenHeight = 0.014f;

        private sealed class Stats
        {
            public int kept;
            public int dropped;
            public int verts;
        }

        [MenuItem(MenuPath + "1. Bake + Apply (All)", false, 530)]
        public static void BakeAll()
        {
            if (!EditorUtility.DisplayDialog("Steamworks: LOD1",
                    "Запечь LOD1 (без интерьера) для всех префабов Steamworks и повесить LODGroup?\n" +
                    "LOD0 остаётся прежним, LOD1 — один меш в вершинных цветах.", "Запечь", "Отмена"))
                return;

            var problems = new List<string>();
            int ok = 0, totalTris = 0;
            foreach (var entry in LoadEntries())
            {
                var prefab = LoadPrefab(entry, problems);
                if (prefab == null) continue;
                var instance = UnityEngine.Object.Instantiate(prefab);
                try
                {
                    int tris = BuildOnRoot(instance.transform, entry, problems);
                    PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath(entry));
                    ok++;
                    totalTris += tris;
                    Debug.Log("[Steamworks] LOD1 " + entry.id + ": " + tris + " тр.");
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
            Report(problems, "LOD1: " + ok + " префабов, " + totalTris + " тр.");
        }

        [MenuItem(MenuPath + "2. Verify (All)", false, 531)]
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
            Report(problems, "Проверено LOD1: " + ok + "/" + total);
        }

        // =================================================================
        // Сборка
        // =================================================================

        public static int BuildOnRoot(Transform root, SteamworksPrefabBuilder.Entry entry, List<string> problems)
        {
            var shape = SteamworksColliderBuilder.ShapeFrom(entry, problems);
            var model = FindDeep(root, "Model");
            if (model == null) model = root;

            var oldLod = root.Find(LodChildName);
            if (oldLod != null) UnityEngine.Object.DestroyImmediate(oldLod.gameObject);
            var oldGroup = root.GetComponent<LODGroup>();
            if (oldGroup != null) UnityEngine.Object.DestroyImmediate(oldGroup);

            var stats = new Stats();
            Mesh baked = BakeMesh(root, model, shape, entry.id, stats);
            if (baked == null || baked.vertexCount == 0)
            {
                problems.Add(entry.id + ": LOD1 пуст");
                if (baked != null) UnityEngine.Object.DestroyImmediate(baked);
                return 0;
            }
            int triangleCount = baked.triangles.Length / 3;
            Mesh mesh = SaveMeshInPlace(baked, OutDir + "/" + entry.id + "_LOD1.asset");

            var lodGo = new GameObject(LodChildName);
            lodGo.transform.SetParent(root, false);
            lodGo.layer = root.gameObject.layer;
            lodGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            var lodRenderer = lodGo.AddComponent<MeshRenderer>();
            lodRenderer.sharedMaterial = LoadOrCreateMaterial(problems);
            lodRenderer.shadowCastingMode = ShadowCastingMode.On;
            lodRenderer.receiveShadows = true;
            lodRenderer.lightProbeUsage = LightProbeUsage.BlendProbes;

            var group = root.gameObject.AddComponent<LODGroup>();
            group.animateCrossFading = false;
            group.fadeMode = LODFadeMode.None;

            var lod0 = new List<Renderer>();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.transform.IsChildOf(lodGo.transform)) continue;
                lod0.Add(renderer);
            }

            group.SetLODs(new[]
            {
                new LOD(Lod0ScreenHeight, lod0.ToArray()),
                new LOD(Lod1ScreenHeight, new Renderer[] { lodRenderer }),
                new LOD(0f, new Renderer[0]),
            });
            group.RecalculateBounds();

            return triangleCount;
        }

        /// <summary>
        /// Добавить рендерер, созданный уже после запекания LOD1 (например, TMP-табличку
        /// с номером дома), в LOD0 группы. Иначе он не попадает ни в один LOD и рисуется
        /// на любой дистанции после того, как дом уже скрыт (T-STEAM52, плейтест).
        /// </summary>
        public static void AddToLod0(GameObject root, Renderer renderer)
        {
            if (root == null || renderer == null) return;
            var group = root.GetComponent<LODGroup>();
            if (group == null) return;
            var lods = group.GetLODs();
            if (lods.Length == 0) return;

            var list = new List<Renderer>(lods[0].renderers);
            if (list.Contains(renderer)) return;
            list.Add(renderer);
            lods[0] = new LOD(lods[0].screenRelativeTransitionHeight, list.ToArray());
            group.SetLODs(lods);
            group.RecalculateBounds();
        }

        private static Mesh BakeMesh(Transform root, Transform model, SteamworksColliderBuilder.Shape shape,
            string id, Stats stats)
        {
            float w = shape.width > 0.1f ? shape.width : 8f;
            float d = shape.depth > 0.1f ? shape.depth : 6f;
            float b = shape.baseHeight > 0.01f ? shape.baseHeight : 0.18f;
            float fh = shape.floorHeight > 0.1f ? shape.floorHeight : 3.20f;
            float z1 = b + fh;
            float zTop = shape.floors >= 2 ? z1 + 0.20f + fh : z1;

            float halfX = w * 0.5f - WallThickness - 0.02f;
            float halfY = d * 0.5f - WallThickness - 0.02f;
            float zBottom = b + 0.02f;
            float zCeiling = zTop - 0.02f;

            Matrix4x4 rootInv = root.worldToLocalMatrix;
            Matrix4x4 modelInv = model.worldToLocalMatrix;

            var positions = new List<Vector3>(1 << 14);
            var normals = new List<Vector3>(1 << 14);
            var colors = new List<Color32>(1 << 14);
            var surfaces = new List<Vector2>(1 << 14);
            var triangles = new List<int>(1 << 15);

            var tmp = new Mesh { indexFormat = IndexFormat.UInt32 };
            var single = new CombineInstance[1];
            try
            {
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null) continue;
                    var source = filter.sharedMesh;
                    var materials = renderer.sharedMaterials;
                    int subCount = Mathf.Min(source.subMeshCount, materials.Length);

                    Matrix4x4 toRoot = rootInv * renderer.localToWorldMatrix;
                    Matrix4x4 toModel = modelInv * renderer.localToWorldMatrix;
                    bool flip = toRoot.determinant < 0f;

                    for (int s = 0; s < subCount; s++)
                    {
                        var material = materials[s];
                        if (material == null) continue;

                        Color32 color;
                        byte cls;
                        Color32 surf;
                        PrimumHlodBaker.Classify(material, out color, out cls, out surf);

                        // Кит-графы отдают «сырые» параметры (у Steel_v2 _Metallic = 3.94, у IronRust 1.63):
                        // в LOD1 это даёт зеркало неба на весь фасад и дома «светятся» на дистанции.
                        // На 100+ м поверхность читается как матовая — режем металл и глянец.
                        surf.r = (byte)Mathf.Min(surf.r, 64);   // metallic <= 0.25
                        surf.g = (byte)Mathf.Min(surf.g, 89);   // smoothness <= 0.35
                        // Альфа вершины — класс эмиссии (0 обычное, 85 окно, 255 лампа), как в
                        // PrimumHlodBaker: иначе у всех вершин 255 и шейдер зажигает эмиссию ×2.4.
                        color.a = cls;

                        // Фонари в LOD1 не нужны (T-STEAM52, плейтест): квад лампы — это
                        // sub-pixel точка, но с эмиссией ×2.4 и bloom'ом она видна за километр,
                        // когда сам дом уже не читается. Вблизи фонарь остаётся в LOD0.
                        if (cls == 255) continue;

                        tmp.Clear();
                        single[0] = new CombineInstance
                        {
                            mesh = source,
                            subMeshIndex = s,
                            transform = Matrix4x4.identity,
                        };
                        tmp.CombineMeshes(single, true, false, false);
                        var vertices = tmp.vertices;
                        var sourceNormals = tmp.normals;
                        if (sourceNormals == null || sourceNormals.Length != vertices.Length)
                        {
                            tmp.RecalculateNormals();
                            sourceNormals = tmp.normals;
                        }
                        var indices = tmp.GetTriangles(0);

                        var remap = new int[vertices.Length];
                        for (int i = 0; i < remap.Length; i++) remap[i] = -1;

                        for (int t = 0; t + 2 < indices.Length; t += 3)
                        {
                            int a = indices[t];
                            int c = indices[t + 1];
                            int e = indices[t + 2];

                            Vector3 pa = vertices[a];
                            Vector3 pc = vertices[c];
                            Vector3 pe = vertices[e];
                            Vector3 centroid = toModel.MultiplyPoint3x4((pa + pc + pe) / 3f);

                            if (Mathf.Abs(centroid.x) < halfX && Mathf.Abs(centroid.y) < halfY &&
                                centroid.z > zBottom && centroid.z < zCeiling)
                            {
                                stats.dropped++;
                                continue;
                            }

                            if (flip)
                            {
                                int swap = c;
                                c = e;
                                e = swap;
                            }

                            triangles.Add(Append(positions, normals, colors, surfaces, remap, a,
                                vertices, sourceNormals, toRoot, color, surf));
                            triangles.Add(Append(positions, normals, colors, surfaces, remap, c,
                                vertices, sourceNormals, toRoot, color, surf));
                            triangles.Add(Append(positions, normals, colors, surfaces, remap, e,
                                vertices, sourceNormals, toRoot, color, surf));
                            stats.kept++;
                        }
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tmp);
            }

            if (positions.Count == 0) return null;

            var mesh = new Mesh { name = id + "_LOD1" };
            mesh.indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, surfaces);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            stats.verts = positions.Count;
            return mesh;
        }

        private static int Append(List<Vector3> positions, List<Vector3> normals, List<Color32> colors,
            List<Vector2> surfaces, int[] remap, int sourceIndex, Vector3[] vertices, Vector3[] normalsSource,
            Matrix4x4 toRoot, Color32 color, Color32 surf)
        {
            if (remap[sourceIndex] >= 0) return remap[sourceIndex];
            int index = positions.Count;
            positions.Add(toRoot.MultiplyPoint3x4(vertices[sourceIndex]));
            normals.Add(toRoot.MultiplyVector(normalsSource[sourceIndex]).normalized);
            colors.Add(color);
            surfaces.Add(new Vector2(surf.r / 255f, surf.g / 255f));
            remap[sourceIndex] = index;
            return index;
        }

        // =================================================================
        // Ассеты, проверка, помощники
        // =================================================================

        private static Mesh SaveMeshInPlace(Mesh baked, string path)
        {
            string folder = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(folder);

            // Пересоздание ассета обнулило бы ссылку из префаба — копируем данные на месте.
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(baked, path);
                return baked;
            }
            int triCount = baked.triangles.Length / 3;
            EditorUtility.CopySerialized(baked, existing);
            UnityEngine.Object.DestroyImmediate(baked);
            existing.name = Path.GetFileNameWithoutExtension(path);
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssets();
            Debug.Log("[Steamworks] LOD1 обновлён на месте: " + path + " (" + triCount + " тр.)");
            return existing;
        }

        private static Material LoadOrCreateMaterial(List<string> problems)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material != null) return material;

            var shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                problems.Add("нет шейдера " + ShaderName);
                return null;
            }
            EnsureFolder(Path.GetDirectoryName(MaterialPath)?.Replace('\\', '/'));
            material = new Material(shader) { name = "STW_HLOD_L1" };
            AssetDatabase.CreateAsset(material, MaterialPath);
            AssetDatabase.SaveAssets();
            return material;
        }

        private static bool VerifyOne(GameObject prefab, SteamworksPrefabBuilder.Entry entry, List<string> problems)
        {
            bool ok = true;
            var group = prefab.GetComponent<LODGroup>();
            if (group == null)
            {
                problems.Add(entry.id + ": нет LODGroup");
                return false;
            }
            var lods = group.GetLODs();
            if (lods.Length < 2 || lods[0].renderers == null || lods[0].renderers.Length < 5)
            {
                problems.Add(entry.id + ": LOD0 не заполнен (" +
                             (lods.Length > 0 && lods[0].renderers != null ? lods[0].renderers.Length : 0) + ")");
                ok = false;
            }

            var lod = prefab.transform.Find(LodChildName);
            if (lod == null)
            {
                problems.Add(entry.id + ": нет " + LodChildName);
                return false;
            }
            var filter = lod.GetComponent<MeshFilter>();
            var renderer = lod.GetComponent<MeshRenderer>();
            if (filter == null || filter.sharedMesh == null)
            {
                problems.Add(entry.id + ": у LOD1 нет меша");
                return false;
            }
            if (filter.sharedMesh.vertexCount == 0)
            {
                problems.Add(entry.id + ": меш LOD1 пуст");
                ok = false;
            }
            if (filter.sharedMesh.subMeshCount != 1)
            {
                problems.Add(entry.id + ": у LOD1 " + filter.sharedMesh.subMeshCount + " сабмешей");
                ok = false;
            }
            if (renderer == null || renderer.sharedMaterial == null)
            {
                problems.Add(entry.id + ": у LOD1 нет материала");
                ok = false;
            }
            else if (renderer.sharedMaterial.shader == null ||
                     renderer.sharedMaterial.shader.name != ShaderName)
            {
                problems.Add(entry.id + ": материал LOD1 не " + ShaderName);
                ok = false;
            }
            return ok;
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

        private static Transform FindDeep(Transform parent, string name)
        {
            if (parent == null) return null;
            foreach (var child in parent.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == name) return child;
            }
            return null;
        }

        private static void EnsureFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent)) return;
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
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
