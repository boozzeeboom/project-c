// StationLodBaker.cs (T-STLOD01)
// LOD1 для префабов станций узла Primum_staationsprefabs (WorldScene_0_0):
// один меш в вершинных цветах (ProjectC/PrimumHlod) на префаб + LODGroup на
// корне, по образцу SteamworksLodBaker (T-STEAM52).
//
// Отличия от домов Steamworks:
// - интерьера нет, поэтому запекаем всю статичную геометрию под Model/
//   и замороженные муверы вне Model (DockCrane: CarriageRoot/...);
// - роторы/спиннеры механизмов остаются анимированными в LOD1 (их
//   рендереры входят в оба уровня), позиционные муверы (damper/piston/
//   slide, тарелка SatDish) запекаются в базовой позе;
// - cull-уровня нет: станции — ориентиры вне городского HLOD, LOD1 живёт
//   на любой дистанции (цена — 1 draw call на станцию).
// Муверы ищутся по сериализованным ссылкам компонентов-механизмов корня,
// а не по именам узлов.
// Меню:
//   ProjectC/Stations/LOD/1. Bake + Apply (Primum Stations)
//   ProjectC/Stations/LOD/2. Verify (Primum Stations)

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectC.EditorTools.Stations
{
    public static class StationLodBaker
    {
        public const string LodChildName = "LOD1";
        private const string OutDir = "Assets/_Project/Generated/Stations/LOD";
        private const string MaterialPath = "Assets/_Project/Generated/Stations/STN_HLOD_L1.mat";
        private const string ShaderName = "ProjectC/PrimumHlod";
        private const string MenuPath = "ProjectC/Stations/LOD/";

        // Порог перехода LOD0 -> LOD1 как у Steamworks: ~150 м для объекта
        // высотой ~10 м при fov 60 (дистанция растёт с габаритом объекта).
        private const float Lod0ScreenHeight = 0.07f;

        // Класс эмиссии вершины «лампа» в PrimumHlodBaker.Classify: ламповые
        // сабмеши в LOD1 выбрасываются (урок T-STEAM52 — иначе bloom-точки
        // видны за километр при уже нечитаемом объекте).
        private const byte ClassLamp = 255;

        private static readonly string[] PrimumStationPaths =
        {
            "Assets/_Project/Prefabs/Stations/WindTurbine/WindMill_Mega_01.prefab",
            "Assets/_Project/Prefabs/Stations/SatelliteDish/SatDish_CommMega_01.prefab",
            "Assets/_Project/Prefabs/Stations/WaterStorage/WaterStorage_Reservoir_01.prefab",
            "Assets/_Project/Prefabs/Stations/WaterPurifier/Purifier_WaterMega_01.prefab",
            "Assets/_Project/Prefabs/Stations/AirPurifier/Purifier_AirMega_01.prefab",
            "Assets/_Project/Prefabs/Stations/DockCrane/DockCrane_SteamDiesel_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/AIR_Scrubber_Small_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/AIR_IntakeStack_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/AIR_ExhaustStack_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/AIR_FanBank_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/AIR_PressureLock_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/HTR_BoilerHouse_District_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/HTR_BoilerHouse_Small_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/HTR_CoalFeeder_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/HTR_RadiatorBank_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/HTR_SteamVent_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/HTR_HeatAccumulator_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/HTR_BoilerFeedPump_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/PWR_GeneratorHall_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/PWR_Substation_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/PWR_BatteryBank_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/PWR_DieselGenset_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/PWR_DynamoWheel_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/WAT_WaterTower_Mega_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/WAT_PumpStation_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/WAT_CondenserBank_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/WAT_SnowMelter_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/WAT_DewCollector_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/SHL_ShelterPod_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/SHL_GreenhouseRig_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/SHL_FuelDepot_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/SHL_WorkshopShed_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/SHL_BunkerHatch_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/SHL_SignalBeacon_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/WSP_WindbreakWall_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/WSP_WindFence_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/WSP_HailCanopy_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/WSP_StormShutterBank_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/WSP_BlastDeflector_01.prefab",
            "Assets/_Project/Prefabs/Stations/LifeSupport/WSP_BreakwaterTower_01.prefab",
        };

        private sealed class Stats
        {
            public int kept;
            public int droppedLamps;
            public int animatedRenderers;
            public int frozenRenderers;
        }

        [MenuItem(MenuPath + "1. Bake + Apply (Primum Stations)", false, 360)]
        public static void BakeAllInteractive()
        {
            if (!EditorUtility.DisplayDialog("Stations: LOD1",
                    "Запечь LOD1 и повесить LODGroup на " + PrimumStationPaths.Length +
                    " префабов узла Primum_staationsprefabs?\n" +
                    "LOD0 остаётся прежним, роторы остаются анимированными в LOD1.",
                    "Запечь", "Отмена"))
                return;

            var problems = new List<string>();
            int totalTris = BakeAllPaths(PrimumStationPaths, problems);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Report(problems, "LOD1 станций: " + totalTris + " тр. суммарно");
        }

        /// <summary>Запекание без диалога (меню, внешние вызовы). Сцену не трогает.</summary>
        public static int BakeAllPaths(IReadOnlyList<string> paths, List<string> problems)
        {
            int totalTris = 0;
            foreach (var path in paths)
            {
                string id = Path.GetFileNameWithoutExtension(path);
                GameObject contents = null;
                try
                {
                    contents = PrefabUtility.LoadPrefabContents(path);
                    if (contents == null)
                    {
                        problems.Add(id + ": не загружается " + path);
                        continue;
                    }
                    int tris = BuildOnRoot(contents.transform, id, problems);
                    PrefabUtility.SaveAsPrefabAsset(contents, path);
                    totalTris += tris;
                    Debug.Log("[StationsLOD] " + id + ": LOD1 " + tris + " тр.");
                }
                catch (Exception ex)
                {
                    problems.Add(id + ": " + ex.Message);
                }
                finally
                {
                    if (contents != null) PrefabUtility.UnloadPrefabContents(contents);
                }
            }
            return totalTris;
        }

        [MenuItem(MenuPath + "2. Verify (Primum Stations)", false, 361)]
        public static void VerifyAllInteractive()
        {
            var problems = new List<string>();
            int ok = 0;
            foreach (var path in PrimumStationPaths)
            {
                string id = Path.GetFileNameWithoutExtension(path);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                {
                    problems.Add(id + ": нет префаба " + path);
                    continue;
                }
                if (VerifyOne(prefab, id, problems)) ok++;
            }
            Report(problems, "Проверено LOD1 станций: " + ok + "/" + PrimumStationPaths.Length);
        }

        // =================================================================
        // Сборка на корне (вызывается билдерами семейств перед сохранением)
        // =================================================================

        public static int BuildOnRoot(Transform root, string id, List<string> problems)
        {
            Transform model = root.Find("Model");
            if (model == null) model = root;

            var oldLod = root.Find(LodChildName);
            if (oldLod != null) UnityEngine.Object.DestroyImmediate(oldLod.gameObject);
            var oldGroup = root.GetComponent<LODGroup>();
            if (oldGroup != null) UnityEngine.Object.DestroyImmediate(oldGroup);

            var animated = new HashSet<Transform>();
            var frozen = new HashSet<Transform>();
            CollectMovers(root, model, animated, frozen);

            var stats = new Stats();
            Mesh baked = BakeMesh(root, model, animated, frozen, id, stats);
            if (baked == null || baked.vertexCount == 0)
            {
                problems.Add(id + ": LOD1 пуст");
                if (baked != null) UnityEngine.Object.DestroyImmediate(baked);
                return 0;
            }
            int triangleCount = baked.triangles.Length / 3;
            Mesh mesh = SaveMeshInPlace(baked, OutDir + "/" + id + "_LOD1.asset");

            var lodGo = new GameObject(LodChildName);
            lodGo.transform.SetParent(root, false);
            lodGo.layer = root.gameObject.layer;
            lodGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            var lodRenderer = lodGo.AddComponent<MeshRenderer>();
            lodRenderer.sharedMaterial = LoadOrCreateMaterial(problems);
            lodRenderer.shadowCastingMode = ShadowCastingMode.On;
            lodRenderer.receiveShadows = true;
            lodRenderer.lightProbeUsage = LightProbeUsage.BlendProbes;

            // LOD0 — все прежние рендереры (статика, муверы, партиклы, ленты).
            var lod0 = new List<Renderer>();
            // LOD1 — запечённый меш + рендереры анимированных роторов.
            var lod1 = new List<Renderer> { lodRenderer };
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == lodRenderer) continue;
                lod0.Add(renderer);
                if (IsUnderAny(renderer.transform, animated)) lod1.Add(renderer);
            }
            stats.animatedRenderers = lod1.Count - 1;

            var group = root.gameObject.AddComponent<LODGroup>();
            group.animateCrossFading = false;
            group.fadeMode = LODFadeMode.None;
            group.SetLODs(new[]
            {
                new LOD(Lod0ScreenHeight, lod0.ToArray()),
                new LOD(0f, lod1.ToArray()),
            });
            group.RecalculateBounds();

            return triangleCount;
        }

        /// <summary>
        /// Муверы механизмов корня по сериализованным ссылкам: пути со
        /// словом rotor/spinner — анимированные, остальные (damper, piston,
        /// slide, yaw/dish сателлита) — позиционные, запекаются замороженными.
        /// </summary>
        private static void CollectMovers(Transform root, Transform model,
            HashSet<Transform> animated, HashSet<Transform> frozen)
        {
            foreach (var comp in root.GetComponents<Component>())
            {
                if (comp == null || comp is Transform) continue;
                var so = new SerializedObject(comp);
                var it = so.GetIterator();
                while (it.NextVisible(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                    var target = it.objectReferenceValue as Transform;
                    if (target == null)
                    {
                        var go = it.objectReferenceValue as GameObject;
                        if (go != null) target = go.transform;
                    }
                    if (target == null || target == root) continue;
                    // Муверы могут жить вне Model (DockCrane: CarriageRoot/...).
                    if (!target.IsChildOf(root)) continue;

                    string path = it.propertyPath ?? "";
                    if (path.IndexOf("rotor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        path.IndexOf("spinner", StringComparison.OrdinalIgnoreCase) >= 0)
                        animated.Add(target);
                    else
                        frozen.Add(target);
                }
            }

            if (animated.Count == 0 && frozen.Count == 0)
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.Contains("_Rotor") || t.name.Contains("_Fan_"))
                        animated.Add(t);
                    else if (t.name.Contains("_Damper_") || t.name.Contains("_Piston_") ||
                             t.name.Contains("_Slide_"))
                        frozen.Add(t);
                }
            }
        }

        private static bool IsUnderAny(Transform t, HashSet<Transform> set)
        {
            foreach (var m in set)
            {
                if (t == m || t.IsChildOf(m)) return true;
            }
            return false;
        }

        private static Mesh BakeMesh(Transform root, Transform model,
            HashSet<Transform> animated, HashSet<Transform> frozen, string id, Stats stats)
        {
            Matrix4x4 rootInv = root.worldToLocalMatrix;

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
                    // Анимированные роторы в меш не пекутся — они живут в LOD1 сами.
                    if (IsUnderAny(renderer.transform, animated)) continue;
                    // Печём геометрию под Model и замороженные муверы вне Model
                    // (DockCrane). Прочее вне Model (WaterRibbons и т.п.) —
                    // только LOD0, в меш не попадает.
                    if (!renderer.transform.IsChildOf(model) &&
                        !IsUnderAny(renderer.transform, frozen)) continue;

                    var source = filter.sharedMesh;
                    var materials = renderer.sharedMaterials;
                    int subCount = Mathf.Min(source.subMeshCount, materials.Length);

                    Matrix4x4 toRoot = rootInv * renderer.localToWorldMatrix;
                    bool flip = toRoot.determinant < 0f;

                    for (int s = 0; s < subCount; s++)
                    {
                        var material = materials[s];
                        if (material == null) continue;

                        Color32 color;
                        byte cls;
                        Color32 surf;
                        PrimumHlodBaker.Classify(material, out color, out cls, out surf);

                        // Уроки T-STEAM52: сырой metallic из кит-графов даёт
                        // «зеркало неба», а альфа 255 у всех вершин зажигает
                        // эмиссию-«лампу» на всём LOD1.
                        surf.r = (byte)Mathf.Min(surf.r, 64);
                        surf.g = (byte)Mathf.Min(surf.g, 89);
                        color.a = cls;

                        if (cls == ClassLamp)
                        {
                            stats.droppedLamps++;
                            continue;
                        }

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
            material = new Material(shader) { name = "STN_HLOD_L1" };
            AssetDatabase.CreateAsset(material, MaterialPath);
            AssetDatabase.SaveAssets();
            return material;
        }

        private static bool VerifyOne(GameObject prefab, string id, List<string> problems)
        {
            bool ok = true;
            var group = prefab.GetComponent<LODGroup>();
            if (group == null)
            {
                problems.Add(id + ": нет LODGroup");
                return false;
            }
            var lods = group.GetLODs();
            if (lods.Length != 2)
            {
                problems.Add(id + ": LOD-уровней " + lods.Length + ", нужно 2");
                ok = false;
            }
            if (lods.Length > 0 && (lods[0].renderers == null || lods[0].renderers.Length == 0))
            {
                problems.Add(id + ": LOD0 пуст");
                ok = false;
            }

            var lod = prefab.transform.Find(LodChildName);
            if (lod == null)
            {
                problems.Add(id + ": нет " + LodChildName);
                return false;
            }
            var filter = lod.GetComponent<MeshFilter>();
            var renderer = lod.GetComponent<MeshRenderer>();
            if (filter == null || filter.sharedMesh == null)
            {
                problems.Add(id + ": у LOD1 нет меша");
                return false;
            }
            if (filter.sharedMesh.vertexCount == 0)
            {
                problems.Add(id + ": меш LOD1 пуст");
                ok = false;
            }
            if (filter.sharedMesh.subMeshCount != 1)
            {
                problems.Add(id + ": у LOD1 " + filter.sharedMesh.subMeshCount + " сабмешей");
                ok = false;
            }
            if (renderer == null || renderer.sharedMaterial == null)
            {
                problems.Add(id + ": у LOD1 нет материала");
                ok = false;
            }
            else if (renderer.sharedMaterial.shader == null ||
                     renderer.sharedMaterial.shader.name != ShaderName)
            {
                problems.Add(id + ": материал LOD1 не " + ShaderName);
                ok = false;
            }

            if (lods.Length == 2)
            {
                var inLod1 = new HashSet<Renderer>(lods[1].renderers ?? new Renderer[0]);
                foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.transform.IsChildOf(lod.transform)) continue;
                    // Статика и замороженные муверы (в т.ч. вне Model у DockCrane)
                    // обязаны быть в LOD0; в LOD1 допустимы только меш и
                    // анимированные роторы.
                    bool inLod0 = false;
                    foreach (var r0 in lods[0].renderers) if (r0 == r) { inLod0 = true; break; }
                    if (!inLod0)
                    {
                        problems.Add(id + ": рендерер " + r.name + " не в LOD0");
                        ok = false;
                        break;
                    }
                }
                if (!inLod1.Contains(renderer))
                {
                    problems.Add(id + ": меш LOD1 не в LOD1-списке");
                    ok = false;
                }
            }
            return ok;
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
                Debug.Log("[StationsLOD] " + message + " | проблем нет.");
                return;
            }
            Debug.LogWarning("[StationsLOD] " + message + " | проблем: " + problems.Count);
            int limit = Mathf.Min(problems.Count, 100);
            for (int i = 0; i < limit; i++) Debug.LogWarning("[StationsLOD] " + problems[i]);
        }
    }
}
#endif
