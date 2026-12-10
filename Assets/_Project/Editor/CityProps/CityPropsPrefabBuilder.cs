// CityPropsPrefabBuilder.cs (T-CITYPROP01)
// Городской проп-пак: FBX из Blender (props/_src/<CAT>/*.fbx, генератор
// docs/dev/cityprops/cityprop_kit.py) -> префабы PM_PROP_* в props/<CAT>/.
// Оптимизация по принятому пайплайну (T-STEAM52/T-STLOD01):
//   - материалы только процедурные M_PC_* (ремап слота FBX по имени на ассет
//     проекта, как SteamworksPrefabBuilder.SearchAndRemapMaterials);
//   - LOD0: геометрия смерджена по материалу (отдельный меш-ассет на материал,
//     по образцу дверей *_merged / Farms_Merged), 1 рендерер на материал;
//   - LOD1: один меш в вершинных цветах (ProjectC/PrimumHlod, материал
//     PROP_HLOD_L1) + LODGroup 0.07/0 на корне -- запекание как
//     StationLodBaker той же школы (Classify PrimumHlodBaker, капы
//     metallic/smoothness, альфа = класс эмиссии, ламповые сабмеши дропаются);
//   - коллайдеры только Box (1 на проп, узел COL), MeshCollider нет;
//   - слой PRIMUM (8) на всём префабе; нормализация: центр XZ -> 0, низ -> y=0.
// Меню:
//   ProjectC/CityProps/1. Build All From FBX
//   ProjectC/CityProps/2. Verify (All)
//   ProjectC/CityProps/3. Rebake LOD1 (All)

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectC.EditorTools.CityProps
{
    public static class CityPropsPrefabBuilder
    {
        private const string PropsRoot = "Assets/_Project/Prefabs/City/props";
        private const string SrcRoot = PropsRoot + "/_src";
        private const string MeshRoot = PropsRoot + "/Meshes";
        private const string GeneratedMatDir = "Assets/_Project/Generated/CityProps";
        private const string L1MaterialPath = GeneratedMatDir + "/PROP_HLOD_L1.mat";
        private const string L1ShaderName = "ProjectC/PrimumHlod";
        private const string MenuPath = "ProjectC/CityProps/";
        private const string LodChildName = "LOD1";
        private const string ModelName = "Model";
        private const string ColName = "COL";
        private const float Lod0ScreenHeight = 0.07f;
        private const byte ClassLamp = 255;

        // Явный реестр ассетов M_PC_* (имена слотов FBX -> пути проекта).
        // Фолбэк -- поиск по имени вне ARCHIVE (дубли в архивах не берём).
        private static readonly Dictionary<string, string> MaterialPaths = new Dictionary<string, string>
        {
            { "M_PC_Wood", "Assets/_Project/Materials/Wood/M_PC_Wood.mat" },
            { "M_PC_Wood_Dark", "Assets/_Project/Materials/Wood/M_PC_Wood_Dark.mat" },
            { "M_PC_Wood_Pine", "Assets/_Project/Materials/Wood/M_PC_Wood_Pine.mat" },
            { "M_PC_Wood_Ochre", "Assets/_Project/Materials/Wood/M_PC_Wood_Ochre.mat" },
            { "M_PC_Wood_Green", "Assets/_Project/Materials/Wood/M_PC_Wood_Green.mat" },
            { "M_PC_Wood_Red", "Assets/_Project/Materials/Wood/M_PC_Wood_Red.mat" },
            { "M_PC_Wood_White", "Assets/_Project/Materials/Wood/M_PC_Wood_White.mat" },
            { "M_PC_Wood_Blue", "Assets/_Project/Materials/Wood/M_PC_Wood_Blue.mat" },
            { "M_PC_Concrete", "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat" },
            { "M_PC_Concrete_Limewash", "Assets/_Project/Materials/Concrete/M_PC_Concrete_Limewash.mat" },
            { "M_PC_Steel_v2", "Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat" },
            { "M_PC_Steel_v2_Dark", "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat" },
            { "M_PC_Steel_v2_Light", "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Light.mat" },
            { "M_PC_Steel_v2_Safety", "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Safety.mat" },
            { "M_PC_IronRust", "Assets/_Project/Materials/Iron/M_PC_IronRust.mat" },
            { "M_PC_Bronze", "Assets/_Project/Materials/Bronze/M_PC_Bronze.mat" },
            { "M_PC_Bronze_Brass", "Assets/_Project/Materials/Bronze/M_PC_Bronze_Brass.mat" },
            { "M_PC_Bronze_Dark", "Assets/_Project/Materials/Bronze/M_PC_Bronze_Dark.mat" },
            { "M_PC_Plate", "Assets/_Project/Materials/Plate/M_PC_Plate.mat" },
            { "M_PC_Fabric", "Assets/_Project/Materials/Fabric/M_PC_Fabric.mat" },
            { "M_PC_Fabric_Canvas", "Assets/_Project/Materials/Fabric/M_PC_Fabric_Canvas.mat" },
            { "M_PC_Fabric_Cream", "Assets/_Project/Materials/Fabric/M_PC_Fabric_Cream.mat" },
            { "M_PC_Fabric_Bordeaux", "Assets/_Project/Materials/Fabric/M_PC_Fabric_Bordeaux.mat" },
            { "M_PC_Fabric_Green", "Assets/_Project/Materials/Fabric/M_PC_Fabric_Green.mat" },
            { "M_PC_Plastic_Red", "Assets/_Project/Materials/Plastic/M_PC_Plastic_Red.mat" },
            { "M_PC_Plastic_Rubber", "Assets/_Project/Materials/Plastic/M_PC_Plastic_Rubber.mat" },
            { "M_PC_Plastic_Blue", "Assets/_Project/Materials/Plastic/M_PC_Plastic_Blue.mat" },
            { "M_PC_Glass_Green", "Assets/_Project/Materials/Glass/EMPTY_COLOR/M_PC_Glass_Green.mat" },
            { "M_PC_Lantern", "Assets/_Project/Materials/Lantern/M_PC_Lantern.mat" },
            { "M_PC_Tiles_Slate", "Assets/_Project/Materials/Tiles/M_PC_Tiles_Slate.mat" },
            { "M_PC_Foliage", "Assets/_Project/Materials/Foliage/M_PC_Foliage.mat" },
            { "M_PC_Bark", "Assets/_Project/Materials/Bark/M_PC_Bark.mat" },
            { "M_PC_Terrain", "Assets/_Project/Materials/Terrain/M_PC_Terrain.mat" },
            { "M_PC_Brick_Red", "Assets/_Project/Materials/Brick/M_PC_Brick_Red.mat" },
        };

        private sealed class Part
        {
            public Mesh source;
            public int subMeshIndex;
            public Matrix4x4 toRoot;
            public string materialName;
        }

        // ================================================================ меню

        [MenuItem(MenuPath + "1. Build All From FBX", false, 370)]
        public static void BuildAllInteractive()
        {
            if (!EditorUtility.DisplayDialog("CityProps",
                    "Собрать префабы PM_PROP_* из FBX в props/_src (мердж по M_PC_* + LOD1 + BoxCollider)?",
                    "Собрать", "Отмена"))
                return;
            var problems = new List<string>();
            int built = BuildAll(problems);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Report(problems, "CityProps собрано префабов: " + built);
        }

        [MenuItem(MenuPath + "2. Verify (All)", false, 371)]
        public static void VerifyAllInteractive()
        {
            var problems = new List<string>();
            var paths = AllPrefabPaths();
            int ok = 0;
            foreach (var path in paths)
            {
                string id = Path.GetFileNameWithoutExtension(path);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) { problems.Add(id + ": нет префаба"); continue; }
                if (VerifyOne(prefab, id, problems)) ok++;
            }
            Report(problems, "CityProps проверено: " + ok + "/" + paths.Count);
        }

        [MenuItem(MenuPath + "3. Rebake LOD1 (All)", false, 372)]
        public static void RebakeAllInteractive()
        {
            var problems = new List<string>();
            int done = 0;
            foreach (var path in AllPrefabPaths())
            {
                string id = Path.GetFileNameWithoutExtension(path);
                GameObject contents = null;
                try
                {
                    contents = PrefabUtility.LoadPrefabContents(path);
                    if (contents == null) { problems.Add(id + ": не загружается"); continue; }
                    BakeLod1OnRoot(contents.transform, id, CatOf(path), problems);
                    PrefabUtility.SaveAsPrefabAsset(contents, path);
                    done++;
                }
                catch (Exception ex) { problems.Add(id + ": " + ex.Message); }
                finally { if (contents != null) PrefabUtility.UnloadPrefabContents(contents); }
            }
            AssetDatabase.SaveAssets();
            Report(problems, "CityProps LOD1 перепечено: " + done);
        }

        // ================================================================ сборка

        public static List<string> AllFbxPaths()
        {
            var resolved = new List<string>();
            if (!AssetDatabase.IsValidFolder(SrcRoot)) return resolved;
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { SrcRoot }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) resolved.Add(p);
            }
            resolved.Sort(StringComparer.Ordinal);
            return resolved;
        }

        public static int BuildAll(List<string> problems)
        {
            if (!AssetDatabase.IsValidFolder(SrcRoot))
            {
                problems.Add("нет папки исходников " + SrcRoot);
                return 0;
            }
            var resolved = AllFbxPaths();
            return BuildSubset(resolved, 0, resolved.Count, problems);
        }

        /// <summary>Сборка подмножества FBX (батчи по MCP без таймаутов).</summary>
        public static int BuildSubset(List<string> fbxPaths, int start, int count, List<string> problems)
        {
            int built = 0;
            int end = Math.Min(fbxPaths.Count, start + count);
            for (int idx = start; idx < end; idx++)
            {
                string fbxPath = fbxPaths[idx];
                string id = Path.GetFileNameWithoutExtension(fbxPath);
                string cat = CatOf(fbxPath);
                try
                {
                    ConfigureImporter(fbxPath, problems);
                    AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceSynchronousImport);
                    // Сырой FBX -- не префаб: LoadPrefabContents на нём падает
                    // ("is not a prefab file"), поэтому как SteamworksPrefabBuilder:
                    // Instantiate(model) под временный холдер.
                    var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                    if (modelAsset == null) { problems.Add(id + ": FBX не загружается"); continue; }
                    GameObject holder = null;
                    try
                    {
                        holder = new GameObject("_CityPropsHolder");
                        var instance = UnityEngine.Object.Instantiate(modelAsset);
                        instance.name = id;
                        instance.transform.SetParent(holder.transform, false);
                        if (BuildOne(instance.transform, id, cat, problems))
                        {
                            built++;
                            Debug.Log("[CityProps] собран " + id);
                        }
                    }
                    finally
                    {
                        if (holder != null) UnityEngine.Object.DestroyImmediate(holder);
                    }
                }
                catch (Exception ex)
                {
                    problems.Add(id + ": " + ex.Message);
                }
            }
            return built;
        }

        private static void ConfigureImporter(string fbxPath, List<string> problems)
        {
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null) { problems.Add(fbxPath + ": нет ModelImporter"); return; }
            // Повторные запуски не реимпортят уже настроенные FBX (100 файлов --
            // иначе минуты и таймауты MCP); ремап материалов уже применён.
            if (!importer.isReadable && !importer.importAnimation &&
                importer.animationType == ModelImporterAnimationType.None &&
                importer.materialSearch == ModelImporterMaterialSearch.Everywhere &&
                importer.meshCompression == ModelImporterMeshCompression.Off)
                return;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            // Как у Steamworks/Stations: исходники не readable (экономия),
            // копии сабмешей для мержа даёт CombineMeshes (читаемая копия).
            importer.isReadable = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.materialName = ModelImporterMaterialName.BasedOnMaterialName;
            importer.materialSearch = ModelImporterMaterialSearch.Everywhere;
            importer.SearchAndRemapMaterials(ModelImporterMaterialName.BasedOnMaterialName,
                                             ModelImporterMaterialSearch.Everywhere);
            importer.SaveAndReimport();
        }

        private static bool BuildOne(Transform fbxRoot, string id, string cat, List<string> problems)
        {
            int layer = PrimumLayer();

            // 1) Собираем детали по материалам (имя материала слота FBX).
            var groups = new Dictionary<string, List<Part>>(StringComparer.Ordinal);
            var matByName = new Dictionary<string, Material>(StringComparer.Ordinal);
            Matrix4x4 rootInv = fbxRoot.worldToLocalMatrix;

            foreach (var renderer in fbxRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                var source = filter.sharedMesh;
                var materials = renderer.sharedMaterials;
                int subCount = Mathf.Min(source.subMeshCount, materials.Length);
                Matrix4x4 toRoot = rootInv * renderer.localToWorldMatrix;
                for (int s = 0; s < subCount; s++)
                {
                    var slotMat = materials[s];
                    string matName = slotMat != null ? slotMat.name : null;
                    var resolved = ResolveMaterial(matName, problems, id);
                    if (resolved == null) return false;
                    matName = resolved.name;
                    matByName[matName] = resolved;
                    List<Part> list;
                    if (!groups.TryGetValue(matName, out list))
                    {
                        list = new List<Part>();
                        groups[matName] = list;
                    }
                    list.Add(new Part { source = source, subMeshIndex = s, toRoot = toRoot, materialName = matName });
                }
            }
            if (groups.Count == 0)
            {
                problems.Add(id + ": нет геометрии в FBX");
                return false;
            }

            // 2) Мердж по материалу в пространство корня FBX + нормализация.
            var meshDir = MeshRoot + "/" + cat;
            var mergedByMat = new Dictionary<string, Mesh>(StringComparer.Ordinal);
            var matNames = new List<string>(groups.Keys);
            matNames.Sort(StringComparer.Ordinal);
            var allBounds = new Bounds();
            bool firstBounds = true;
            foreach (var matName in matNames)
            {
                Mesh merged = MergeParts(groups[matName], id + "_" + matName);
                if (merged == null || merged.vertexCount == 0)
                {
                    problems.Add(id + ": пустой мердж " + matName);
                    return false;
                }
                mergedByMat[matName] = merged;
                if (firstBounds) { allBounds = merged.bounds; firstBounds = false; }
                else allBounds.Encapsulate(merged.bounds);
            }
            var offset = new Vector3(-allBounds.center.x, -allBounds.min.y, -allBounds.center.z);
            var bounds = new Bounds(allBounds.center + offset, allBounds.size);
            foreach (var kv in mergedByMat)
            {
                TranslateMesh(kv.Value, offset);
                kv.Value.RecalculateBounds();
            }

            // 3) Меш-ассеты LOD0 по материалам.
            var savedByMat = new Dictionary<string, Mesh>(StringComparer.Ordinal);
            foreach (var matName in matNames)
            {
                string meshPath = meshDir + "/" + id + "_" + matName + ".asset";
                savedByMat[matName] = SaveMeshInPlace(mergedByMat[matName], meshPath);
            }

            // 4) Префаб: корень + Model(дети по материалам) + COL.
            var root = new GameObject(id);
            root.layer = layer;
            var model = new GameObject(ModelName);
            model.transform.SetParent(root.transform, false);
            model.layer = layer;
            foreach (var matName in matNames)
            {
                var child = new GameObject(id + "_" + matName);
                child.transform.SetParent(model.transform, false);
                child.layer = layer;
                child.AddComponent<MeshFilter>().sharedMesh = savedByMat[matName];
                var mr = child.AddComponent<MeshRenderer>();
                mr.sharedMaterial = matByName[matName];
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
                mr.lightProbeUsage = LightProbeUsage.BlendProbes;
            }
            var colGo = new GameObject(ColName);
            colGo.transform.SetParent(root.transform, false);
            colGo.layer = layer;
            var box = colGo.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = new Vector3(
                Mathf.Max(bounds.size.x, 0.02f),
                Mathf.Max(bounds.size.y, 0.02f),
                Mathf.Max(bounds.size.z, 0.02f));

            EnsureFolder(PropsRoot + "/" + cat);
            PrefabUtility.SaveAsPrefabAsset(root, PropsRoot + "/" + cat + "/" + id + ".prefab");
            Transform rootT = root.transform;

            // 5) LOD1 + LODGroup на живом корне (перед уничтожением).
            BakeLod1OnRoot(rootT, id, cat, problems);
            PrefabUtility.SaveAsPrefabAsset(root, PropsRoot + "/" + cat + "/" + id + ".prefab");
            UnityEngine.Object.DestroyImmediate(root);
            return true;
        }

        /// <summary>LOD1 одним мешем в вершинных цветах по образцу StationLodBaker.</summary>
        private static void BakeLod1OnRoot(Transform root, string id, string cat, List<string> problems)
        {
            Transform model = root.Find(ModelName);
            if (model == null) model = root;

            var oldLod = root.Find(LodChildName);
            if (oldLod != null) UnityEngine.Object.DestroyImmediate(oldLod.gameObject);
            var oldGroup = root.GetComponent<LODGroup>();
            if (oldGroup != null) UnityEngine.Object.DestroyImmediate(oldGroup);

            Matrix4x4 rootInv = root.worldToLocalMatrix;
            var positions = new List<Vector3>(256);
            var normals = new List<Vector3>(256);
            var colors = new List<Color32>(256);
            var surfaces = new List<Vector2>(256);
            var triangles = new List<int>(768);
            var tmp = new Mesh { indexFormat = IndexFormat.UInt32 };
            var single = new CombineInstance[1];
            try
            {
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!renderer.transform.IsChildOf(model)) continue;
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null) continue;
                    var source = filter.sharedMesh;
                    var materials = renderer.sharedMaterials;
                    int subCount = Mathf.Min(source.subMeshCount, materials.Length);
                    Matrix4x4 toRoot = rootInv * renderer.localToWorldMatrix;
                    bool flip = toRoot.determinant < 0f;
                    for (int s = 0; s < subCount; s++)
                    {
                        var material = materials[s];
                        if (material == null) continue;
                        Color32 color; byte cls; Color32 surf;
                        PrimumHlodBaker.Classify(material, out color, out cls, out surf);
                        // Уроки T-STEAM52: капы PBR + альфа = класс эмиссии,
                        // ламповые сабмеши в LOD1 не попадают.
                        surf.r = (byte)Mathf.Min(surf.r, 64);
                        surf.g = (byte)Mathf.Min(surf.g, 89);
                        color.a = cls;
                        if (cls == ClassLamp) continue;

                        tmp.Clear();
                        single[0] = new CombineInstance { mesh = source, subMeshIndex = s, transform = Matrix4x4.identity };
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
                            int a = indices[t], b = indices[t + 1], c = indices[t + 2];
                            if (flip) { int sw = b; b = c; c = sw; }
                            triangles.Add(AppendVert(positions, normals, colors, surfaces, remap, a, vertices, sourceNormals, toRoot, color, surf));
                            triangles.Add(AppendVert(positions, normals, colors, surfaces, remap, b, vertices, sourceNormals, toRoot, color, surf));
                            triangles.Add(AppendVert(positions, normals, colors, surfaces, remap, c, vertices, sourceNormals, toRoot, color, surf));
                        }
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(tmp); }

            if (positions.Count == 0)
            {
                problems.Add(id + ": LOD1 пуст");
                return;
            }

            var baked = new Mesh { name = id + "_LOD1" };
            baked.indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            baked.SetVertices(positions);
            baked.SetNormals(normals);
            baked.SetColors(colors);
            baked.SetUVs(0, surfaces);
            baked.SetTriangles(triangles, 0);
            baked.RecalculateBounds();

            string meshPath = MeshRoot + "/" + cat + "/" + id + "_LOD1.asset";
            Mesh mesh = SaveMeshInPlace(baked, meshPath);

            var lodGo = new GameObject(LodChildName);
            lodGo.transform.SetParent(root, false);
            lodGo.layer = root.gameObject.layer;
            lodGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            var lodRenderer = lodGo.AddComponent<MeshRenderer>();
            lodRenderer.sharedMaterial = LoadOrCreateL1Material(problems);
            lodRenderer.shadowCastingMode = ShadowCastingMode.On;
            lodRenderer.receiveShadows = true;
            lodRenderer.lightProbeUsage = LightProbeUsage.BlendProbes;

            var lod0 = new List<Renderer>();
            foreach (var r in model.GetComponentsInChildren<Renderer>(true)) lod0.Add(r);

            var group = root.gameObject.AddComponent<LODGroup>();
            group.animateCrossFading = false;
            group.fadeMode = LODFadeMode.None;
            group.SetLODs(new[]
            {
                new LOD(Lod0ScreenHeight, lod0.ToArray()),
                new LOD(0f, new[] { lodRenderer }),
            });
            group.RecalculateBounds();
        }

        private static int AppendVert(List<Vector3> positions, List<Vector3> normals,
            List<Color32> colors, List<Vector2> surfaces, int[] remap, int sourceIndex,
            Vector3[] vertices, Vector3[] normalsSource, Matrix4x4 toRoot,
            Color32 color, Color32 surf)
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

        /// <summary>Мердж деталей одного материала с сохранением UV (LOD0).</summary>
        private static Mesh MergeParts(List<Part> parts, string meshName)
        {
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            var tmp = new Mesh { indexFormat = IndexFormat.UInt32 };
            var single = new CombineInstance[1];
            try
            {
                foreach (var part in parts)
                {
                    tmp.Clear();
                    single[0] = new CombineInstance { mesh = part.source, subMeshIndex = part.subMeshIndex, transform = Matrix4x4.identity };
                    tmp.CombineMeshes(single, true, false, false);
                    var vertices = tmp.vertices;
                    if (vertices == null || vertices.Length == 0) continue;
                    var sourceNormals = tmp.normals;
                    if (sourceNormals == null || sourceNormals.Length != vertices.Length)
                    {
                        tmp.RecalculateNormals();
                        sourceNormals = tmp.normals;
                    }
                    Vector2[] sourceUvs = tmp.uv;
                    if (sourceUvs == null || sourceUvs.Length != vertices.Length)
                        sourceUvs = new Vector2[vertices.Length];
                    var indices = tmp.GetTriangles(0);
                    bool flip = part.toRoot.determinant < 0f;
                    var remap = new int[vertices.Length];
                    for (int i = 0; i < remap.Length; i++) remap[i] = -1;
                    for (int t = 0; t + 2 < indices.Length; t += 3)
                    {
                        int a = indices[t], b = indices[t + 1], c = indices[t + 2];
                        if (flip) { int sw = b; b = c; c = sw; }
                        triangles.Add(AppendLod0(positions, normals, uvs, remap, a, vertices, sourceNormals, sourceUvs, part.toRoot));
                        triangles.Add(AppendLod0(positions, normals, uvs, remap, b, vertices, sourceNormals, sourceUvs, part.toRoot));
                        triangles.Add(AppendLod0(positions, normals, uvs, remap, c, vertices, sourceNormals, sourceUvs, part.toRoot));
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(tmp); }

            if (positions.Count == 0) return null;
            var mesh = new Mesh { name = meshName, indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static int AppendLod0(List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs,
            int[] remap, int sourceIndex, Vector3[] vertices, Vector3[] normalsSource, Vector2[] sourceUvs, Matrix4x4 toRoot)
        {
            if (remap[sourceIndex] >= 0) return remap[sourceIndex];
            int index = positions.Count;
            positions.Add(toRoot.MultiplyPoint3x4(vertices[sourceIndex]));
            normals.Add(toRoot.MultiplyVector(normalsSource[sourceIndex]).normalized);
            uvs.Add(sourceUvs[sourceIndex]);
            remap[sourceIndex] = index;
            return index;
        }

        private static void TranslateMesh(Mesh mesh, Vector3 offset)
        {
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i] += offset;
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
        }

        // ================================================================ проверка

        private static bool VerifyOne(GameObject prefab, string id, List<string> problems)
        {
            bool ok = true;
            int layer = PrimumLayer();
            var group = prefab.GetComponent<LODGroup>();
            if (group == null) { problems.Add(id + ": нет LODGroup"); return false; }
            var lods = group.GetLODs();
            if (lods.Length != 2) { problems.Add(id + ": LOD-уровней " + lods.Length + ", нужно 2"); ok = false; }

            var model = prefab.transform.Find(ModelName);
            if (model == null) { problems.Add(id + ": нет Model"); return false; }

            int boxCount = 0, meshColCount = 0;
            foreach (var tr in prefab.GetComponentsInChildren<Transform>(true))
            {
                if (tr.gameObject.layer != layer)
                {
                    problems.Add(id + ": слой " + tr.name + " = " + tr.gameObject.layer + ", нужен PRIMUM");
                    ok = false;
                    break;
                }
            }
            foreach (var c in prefab.GetComponentsInChildren<Collider>(true))
            {
                if (c is BoxCollider) boxCount++;
                else if (c is MeshCollider) meshColCount++;
            }
            if (boxCount != 1) { problems.Add(id + ": BoxCollider " + boxCount + ", нужен 1"); ok = false; }
            if (meshColCount != 0) { problems.Add(id + ": MeshCollider " + meshColCount + ", нужен 0"); ok = false; }

            int lod0Tris = 0, lod0Renderers = 0;
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                lod0Renderers++;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) { problems.Add(id + ": у " + r.name + " нет меша"); ok = false; continue; }
                if (mf.sharedMesh.subMeshCount != 1) { problems.Add(id + ": " + r.name + " сабмешей " + mf.sharedMesh.subMeshCount); ok = false; }
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.name.StartsWith("M_PC_", StringComparison.Ordinal))
                    {
                        problems.Add(id + ": материал LOD0 не M_PC_*: " + (m != null ? m.name : "null"));
                        ok = false;
                    }
                }
                lod0Tris += mf.sharedMesh.triangles.Length / 3;
            }
            if (lod0Renderers == 0) { problems.Add(id + ": LOD0 пуст"); ok = false; }

            var lodGo = prefab.transform.Find(LodChildName);
            if (lodGo == null) { problems.Add(id + ": нет LOD1"); return false; }
            var lodFilter = lodGo.GetComponent<MeshFilter>();
            var lodRenderer = lodGo.GetComponent<MeshRenderer>();
            if (lodFilter == null || lodFilter.sharedMesh == null || lodFilter.sharedMesh.vertexCount == 0)
            {
                problems.Add(id + ": у LOD1 нет меша"); ok = false;
            }
            else
            {
                if (lodFilter.sharedMesh.subMeshCount != 1) { problems.Add(id + ": у LOD1 сабмешей " + lodFilter.sharedMesh.subMeshCount); ok = false; }
                int lod1Tris = lodFilter.sharedMesh.triangles.Length / 3;
                if (lod1Tris > lod0Tris) { problems.Add(id + ": LOD1 тяжелее LOD0 (" + lod1Tris + " > " + lod0Tris + ")"); ok = false; }
            }
            if (lodRenderer == null || lodRenderer.sharedMaterial == null ||
                lodRenderer.sharedMaterial.name != "PROP_HLOD_L1")
            {
                problems.Add(id + ": материал LOD1 не PROP_HLOD_L1");
                ok = false;
            }
            if (lods.Length == 2)
            {
                if (lods[0].renderers == null || lods[0].renderers.Length == 0) { problems.Add(id + ": LOD0-список пуст"); ok = false; }
                if (lods[1].renderers == null || lods[1].renderers.Length != 1 ||
                    lods[1].renderers[0] != lodRenderer)
                {
                    problems.Add(id + ": LOD1-список не [LOD1-рендерер]");
                    ok = false;
                }
            }
            return ok;
        }

        // ================================================================ хелперы

        private static int PrimumLayer()
        {
            int l = LayerMask.NameToLayer("PRIMUM");
            return l >= 0 ? l : 8;
        }

        private static string CatOf(string assetPath)
        {
            string dir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            return Path.GetFileName(dir);
        }

        private static List<string> AllPrefabPaths()
        {
            var result = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PropsRoot }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (p.StartsWith(PropsRoot + "/", StringComparison.Ordinal) &&
                    !p.Contains("/Meshes/") && !p.Contains("/_src/") &&
                    Path.GetFileName(p).StartsWith("PM_PROP_", StringComparison.Ordinal))
                    result.Add(p);
            }
            result.Sort(StringComparer.Ordinal);
            return result;
        }

        private static Material ResolveMaterial(string slotName, List<string> problems, string id)
        {
            if (string.IsNullOrEmpty(slotName))
            {
                problems.Add(id + ": пустое имя материала слота");
                return null;
            }
            // Слот FBX мог получить суффикс .001 и т.п. -- пробуем как есть и без суффикса.
            string[] candidates = { slotName, slotName.Split('.')[0] };
            foreach (var cand in candidates)
            {
                string path;
                if (MaterialPaths.TryGetValue(cand, out path))
                {
                    var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (m != null) return m;
                    problems.Add(id + ": материал " + cand + " не найден по реестру " + path);
                    return null;
                }
            }
            foreach (var cand in candidates)
            {
                foreach (var guid in AssetDatabase.FindAssets("t:Material " + cand))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    if (Path.GetFileNameWithoutExtension(p) == cand &&
                        p.IndexOf("ARCHIVE", StringComparison.OrdinalIgnoreCase) < 0 &&
                        p.IndexOf("/archive/", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                        if (m != null) return m;
                    }
                }
            }
            problems.Add(id + ": материал слота '" + slotName + "' не из палитры M_PC_*");
            return null;
        }

        private static Material LoadOrCreateL1Material(List<string> problems)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(L1MaterialPath);
            if (material != null) return material;
            var shader = Shader.Find(L1ShaderName);
            if (shader == null)
            {
                problems.Add("нет шейдера " + L1ShaderName);
                return null;
            }
            EnsureFolder(GeneratedMatDir);
            material = new Material(shader) { name = "PROP_HLOD_L1" };
            AssetDatabase.CreateAsset(material, L1MaterialPath);
            AssetDatabase.SaveAssets();
            return material;
        }

        private static Mesh SaveMeshInPlace(Mesh baked, string path)
        {
            string folder = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(folder);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(baked, path);
                return baked;
            }
            EditorUtility.CopySerialized(baked, existing);
            UnityEngine.Object.DestroyImmediate(baked);
            existing.name = Path.GetFileNameWithoutExtension(path);
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssets();
            return existing;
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
                Debug.Log("[CityProps] " + message + " | проблем нет.");
                return;
            }
            Debug.LogWarning("[CityProps] " + message + " | проблем: " + problems.Count);
            int limit = Mathf.Min(problems.Count, 100);
            for (int i = 0; i < limit; i++) Debug.LogWarning("[CityProps] " + problems[i]);
        }
    }
}
#endif
