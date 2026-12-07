// SatelliteDishModelGenerator.cs (T-SATD01)
// Резервный процедурный генератор того же корпуса, что и
// docs/dev/T-SATD01/build_satellite_dish.py. Нужен, когда облачный Blender
// недоступен: меши собираются в Unity, сохраняются как ассеты и получают
// пивоты подвижных узлов 1:1 с Blender-версией. Когда появится FBX, сборщик
// префаба предпочтёт его, а этот генератор можно не вызывать.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectC.EditorTools.Stations.SatelliteDish
{
    public static class SatelliteDishModelGenerator
    {
        private const string MeshDir = "Assets/_Project/Art/Models/Stations/SatelliteDish/Generated";
        private const float R_DISH = 38f;
        private const float DISH_DEPTH = 10f;
        private const float ELEV_DEG = 34f;
        private const float PIVOT_Z = 214f;
        private const float YAW_Z = 176f;

        private static readonly Vector3 AxisZ = Vector3.zero;
        private static readonly Vector3 AxisX = new Vector3(0f, 90f, 0f);
        private static readonly Vector3 AxisY = new Vector3(-90f, 0f, 0f);

        public static GameObject BuildModel(Dictionary<string, Material> materials, List<string> problems)
        {
            EnsureFolder(MeshDir);

            Material M(string key)
            {
                if (materials.TryGetValue(key, out Material material) && material != null) return material;
                problems.Add("Модель: нет материала " + key);
                return materials.TryGetValue("M_SATD_Steel_Oxide", out Material fallback)
                    ? fallback
                    : null;
            }

            Material oxide = M("M_SATD_Steel_Oxide");
            Material paint = M("M_SATD_Steel_Painted");
            Material dark = M("M_SATD_Steel_Dark");
            Material rust = M("M_SATD_Iron_Rust");
            Material brass = M("M_SATD_Brass");
            Material copper = M("M_SATD_Copper");
            Material bronzeDark = M("M_SATD_Bronze_Dark");
            Material safety = M("M_SATD_Safety");
            Material glass = M("M_SATD_Glass");
            Material light = M("M_SATD_Light");
            Material beacon = M("M_SATD_Beacon");
            Material rubber = M("M_SATD_Rubber");
            Material canvas = M("M_SATD_Canvas");
            Material cream = M("M_SATD_Cream");

            var root = new GameObject("SatDish_Mega_Model");
            try
            {
                var body = new MeshKit(Vector3.zero);
                BuildFoundation(body, oxide, paint, dark, rust, brass, bronzeDark, canvas, cream);
                BuildTower(body, oxide, paint, dark, rust, brass, copper, bronzeDark, canvas, safety, glass, light, cream);
                BuildTurret(body, oxide, paint, dark, brass, safety, beacon);
                AddObject(root, "SatDish_Mega_Body", Vector3.zero, body, "SatDish_Mega_Body", problems);

                var yaw = new MeshKit(new Vector3(0f, 0f, YAW_Z));
                BuildYaw(yaw, oxide, paint, dark, brass, safety, canvas, rubber);
                AddObject(root, "SatDish_Mega_YawBase", new Vector3(0f, 0f, YAW_Z), yaw,
                          "SatDish_Mega_YawBase", problems);

                var bowl = new MeshKit(new Vector3(0f, 0f, PIVOT_Z));
                BuildBowl(bowl, oxide, paint, dark, rust, brass, copper, cream, beacon, rubber);
                AddObject(root, "SatDish_Mega_Bowl", new Vector3(0f, 0f, PIVOT_Z), bowl,
                          "SatDish_Mega_Bowl", problems);

                var gear = new MeshKit(new Vector3(0f, 0f, 174.4f));
                BuildGearRing(gear, brass);
                AddObject(root, "SatDish_Mega_GearRing", new Vector3(0f, 0f, 174.4f), gear,
                          "SatDish_Mega_GearRing", problems);

                var radarPivot = new Vector3(24f, -16f, 189f);
                var radar = new MeshKit(radarPivot);
                BuildRadar(radar, oxide, paint, dark, brass);
                AddObject(root, "SatDish_Mega_RadarDrum", radarPivot, radar,
                          "SatDish_Mega_RadarDrum", problems);

                Vector3 focus = DishPoint(new Vector3(0f, 0f, Focus));
                var marker = new MeshKit(focus);
                marker.Box(focus, new Vector3(0.45f, 0.45f, 0.45f), dark, Vector3.zero);
                AddObject(root, "SatDish_Mega_AimMarker", focus, marker,
                          "SatDish_Mega_AimMarker", problems);

                Vector3[] fanCenters =
                {
                    new Vector3(14f, 10f, 122.5f), new Vector3(-14f, 10f, 122.5f),
                    new Vector3(14f, -10f, 122.5f), new Vector3(-14f, -10f, 122.5f),
                    new Vector3(0f, 18f, 122.5f), new Vector3(0f, -18f, 122.5f),
                };
                for (int i = 0; i < fanCenters.Length; i++)
                {
                    var fan = new MeshKit(fanCenters[i]);
                    BuildFan(fan, fanCenters[i], 4.6f, dark, brass);
                    AddObject(root, $"SatDish_Mega_Fan_{i + 1:00}", fanCenters[i], fan,
                              $"SatDish_Mega_Fan_{i + 1:00}", problems);
                }

                return root;
            }
            catch (Exception ex)
            {
                problems.Add("Ошибка процедурной модели: " + ex);
                UnityEngine.Object.DestroyImmediate(root);
                return null;
            }
        }

        private static void AddObject(GameObject root, string goName, Vector3 pivotB, MeshKit kit,
                                      string meshName, List<string> problems)
        {
            if (kit.VertexCount == 0)
            {
                problems.Add("Пустой меш: " + meshName);
                return;
            }

            string path = MeshDir + "/" + meshName + ".asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool created = mesh == null;
            if (created) mesh = new Mesh();
            kit.ApplyTo(mesh, out Material[] subMaterials);
            mesh.name = meshName;
            if (created)
                AssetDatabase.CreateAsset(mesh, path);
            else
                EditorUtility.SetDirty(mesh);

            var go = new GameObject(goName);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = B2U(pivotB);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = subMaterials;
        }

        // ============================================================
        // Foundation / ground auxiliary dishes
        // ============================================================

        private static void BuildFoundation(MeshKit k, Material oxide, Material paint, Material dark,
                                            Material rust, Material brass, Material bronze,
                                            Material canvas, Material cream)
        {
            k.Cyl(new Vector3(0f, 0f, 3f), 42f, 6f, AxisZ, rust, segs: 8);
            k.Cyl(new Vector3(0f, 0f, 6.4f), 45f, 1.2f, AxisZ, oxide, segs: 8);
            k.Torus(new Vector3(0f, 0f, 6.9f), 44.2f, 0.55f, AxisZ, brass, majorSeg: 8, minorSeg: 6);

            for (int i = 0; i < 8; i++)
            {
                float a = Mathf.PI * 2f * i / 8f;
                var center = new Vector3(51f * Mathf.Cos(a), 51f * Mathf.Sin(a), 1.8f);
                k.Box(center, new Vector3(24f, 3.2f, 2.6f), dark, new Vector3(0f, 0f, a * Mathf.Rad2Deg));
                var anchor = new Vector3(61f * Mathf.Cos(a), 61f * Mathf.Sin(a), 2f);
                k.Box(anchor, new Vector3(5.5f, 5.5f, 4f), rust, new Vector3(0f, 0f, a * Mathf.Rad2Deg));
                k.Cyl(anchor + new Vector3(0f, 0f, 2.8f), 0.45f, 2.6f, AxisZ, brass, segs: 10);
            }

            for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI * 0.25f + Mathf.PI * 0.5f * i;
                var p = new Vector3(34f * Mathf.Cos(a), 34f * Mathf.Sin(a), 8.8f);
                k.Box(p, new Vector3(6f, 4.2f, 4.2f), paint, new Vector3(0f, 0f, a * Mathf.Rad2Deg));
                k.Cyl(p + new Vector3(0f, 0f, 2.6f), 1.4f, 0.6f, AxisZ, dark, segs: 16);
            }

            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? 1f : -1f;
                float sy = (i & 2) == 0 ? 1f : -1f;
                var p = new Vector3(30f * sx, 30f * sy, 8f);
                k.Cyl(p, 3.2f, 4.5f, AxisX, canvas, segs: 20);
                k.Torus(p, 3.2f, 0.22f, AxisX, dark, majorSeg: 24, minorSeg: 5);
            }

            k.Box(new Vector3(0f, -45.8f, 7.8f), new Vector3(9f, 0.5f, 2.2f), brass, Vector3.zero);

            for (int i = 0; i < 2; i++)
            {
                float ang = i == 0 ? 35f : 145f;
                float a = ang * Mathf.Deg2Rad;
                var p = new Vector3(55f * Mathf.Cos(a), 55f * Mathf.Sin(a), 0f);
                k.Cyl(p + new Vector3(0f, 0f, 9f), 1.2f, 18f, AxisZ, dark, segs: 16);
                k.Cyl(p + new Vector3(0f, 0f, 18f), 2.2f, 1.4f, AxisY, paint, segs: 20);

                Vector3 dishPivot = p + new Vector3(0f, 0f, 20f);
                Vector3 euler = new Vector3(-(90f - 38f), 0f, ang + 90f);
                k.Paraboloid(dishPivot, 5.5f, 1.9f, 0.35f, oxide, euler, rings: 6, segs: 32);
                Vector3 rimCenter = Point(dishPivot, new Vector3(0f, 0f, 1.9f), euler);
                k.Torus(rimCenter, 5.5f, 0.22f, AxisZ, brass, euler, majorSeg: 32, minorSeg: 5);
            }
        }

        // ============================================================
        // Tower, boiler, machine hall, upper tower, turret
        // ============================================================

        private static void BuildTower(MeshKit k, Material oxide, Material paint, Material dark,
                                       Material rust, Material brass, Material copper, Material bronze,
                                       Material canvas, Material safety, Material glass, Material light,
                                       Material cream)
        {
            k.Cyl(new Vector3(0f, 0f, 88f), 6.4f, 176f, AxisZ, dark, segs: 40);
            for (int z = 16; z < 176; z += 16)
                k.Torus(new Vector3(0f, 0f, z), 6.9f, 0.35f, AxisZ, brass, majorSeg: 40, minorSeg: 5);

            TowerLattice(k, 8f, 55f, 18f, 14f, 6, oxide, dark, 1.05f, 0.42f);

            k.Cyl(new Vector3(0f, 0f, 34f), 19f, 34f, AxisZ, paint, segs: 48);
            for (int i = 0; i < 16; i++)
            {
                float a = Mathf.PI * 2f * i / 16f;
                k.Box(new Vector3(19.2f * Mathf.Cos(a), 19.2f * Mathf.Sin(a), 34f),
                      new Vector3(1f, 1.4f, 34f), dark, new Vector3(0f, 0f, a * Mathf.Rad2Deg));
            }
            for (int i = 0; i < 5; i++)
            {
                float z = 20f + i * 7f;
                k.Torus(new Vector3(0f, 0f, z), 19.25f, 0.42f, AxisZ, brass, majorSeg: 48, minorSeg: 5);
            }

            k.Cyl(new Vector3(22f, 0f, 40f), 4.2f, 16f, AxisY, rust, segs: 24);
            k.Cyl(new Vector3(-22f, 0f, 40f), 4.2f, 16f, AxisY, rust, segs: 24);
            k.Cyl(new Vector3(0f, 22f, 40f), 4.2f, 16f, AxisX, rust, segs: 24);
            k.Cyl(new Vector3(0f, -22f, 40f), 4.2f, 16f, AxisX, rust, segs: 24);
            Vector3[] drumCaps =
            {
                new Vector3(22f, -8f, 40f), new Vector3(22f, 8f, 40f),
                new Vector3(-22f, -8f, 40f), new Vector3(-22f, 8f, 40f),
                new Vector3(-8f, 22f, 40f), new Vector3(8f, 22f, 40f),
                new Vector3(-8f, -22f, 40f), new Vector3(8f, -22f, 40f),
            };
            for (int i = 0; i < drumCaps.Length; i++)
                k.Sphere(drumCaps[i], 4.25f, bronze, 12, 6);

            for (int i = 0; i < 3; i++)
            {
                float a = Mathf.PI * 2f * i / 3f + 0.4f;
                var p = new Vector3(12f * Mathf.Cos(a), 12f * Mathf.Sin(a), 63f);
                k.Cyl(p, 2.3f, 22f, AxisZ, rust, segs: 24);
                k.Torus(p + new Vector3(0f, 0f, 11f), 2.45f, 0.45f, AxisZ, dark, majorSeg: 24, minorSeg: 5);
                k.Cyl(p + new Vector3(0f, 0f, 12.2f), 2.9f, 0.6f, AxisZ, brass, segs: 24);
            }

            for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI * 0.25f + Mathf.PI * 0.5f * i;
                var p = new Vector3(25f * Mathf.Cos(a), 25f * Mathf.Sin(a), 12.5f);
                k.Cyl(p, 4.2f, 12.5f, AxisZ, canvas, segs: 24);
                k.Sphere(p + new Vector3(0f, 0f, 6.25f), 4.25f, rust, 12, 6);
                k.Torus(p + new Vector3(0f, 0f, 1.5f), 4.3f, 0.28f, AxisZ, brass, majorSeg: 24, minorSeg: 5);
            }

            for (int i = 0; i < 3; i++)
            {
                float z = 28f + i * 6f;
                k.Cyl(new Vector3(0f, -19.4f, z), 1.25f, 0.55f, AxisY, cream, segs: 20);
                k.Torus(new Vector3(0f, -19.7f, z), 1.3f, 0.12f, AxisY, brass, majorSeg: 20, minorSeg: 5);
            }

            for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI * 2f * i / 4f + 0.3f;
                var p = new Vector3(13f * Mathf.Cos(a), 13f * Mathf.Sin(a), 64f);
                k.Cyl(p, 0.72f, 112f, AxisZ, i % 2 == 0 ? copper : brass, segs: 16);
            }

            k.Cyl(new Vector3(0f, 0f, 89f), 21f, 62f, AxisZ, oxide, segs: 48);
            for (int i = 0; i < 20; i++)
            {
                float a = Mathf.PI * 2f * i / 20f;
                k.Box(new Vector3(21.2f * Mathf.Cos(a), 21.2f * Mathf.Sin(a), 89f),
                      new Vector3(1.1f, 1.5f, 62f), dark, new Vector3(0f, 0f, a * Mathf.Rad2Deg));
            }
            for (int i = 0; i < 7; i++)
            {
                float z = 60f + i * 10f;
                if (i == 6) z = 119f;
                k.Torus(new Vector3(0f, 0f, z), 21.3f, 0.46f, AxisZ, brass, majorSeg: 48, minorSeg: 5);
            }

            for (int level = 0; level < 4; level++)
            {
                float z = 70f + level * 12f;
                for (int i = 0; i < 8; i++)
                {
                    float a = Mathf.PI * 2f * i / 8f + Mathf.PI / 8f;
                    var p = new Vector3(21.35f * Mathf.Cos(a), 21.35f * Mathf.Sin(a), z);
                    Vector3 euler = new Vector3(0f, 90f, a * Mathf.Rad2Deg);
                    k.Cyl(p, 2f, 0.55f, AxisZ, glass, euler, segs: 20);
                    k.Torus(p, 2.05f, 0.16f, AxisZ, brass, euler, majorSeg: 20, minorSeg: 5);
                }
            }

            k.Torus(new Vector3(0f, -22.2f, 92f), 9f, 1.1f, AxisY, brass, majorSeg: 48, minorSeg: 6);
            for (int i = 0; i < 18; i++)
            {
                float a = Mathf.PI * 2f * i / 18f;
                k.Box(new Vector3(9.6f * Mathf.Cos(a), -22.2f, 92f + 9.6f * Mathf.Sin(a)),
                      new Vector3(1.5f, 2.2f, 2f), brass, new Vector3(0f, a * Mathf.Rad2Deg, 0f));
            }
            k.Cyl(new Vector3(0f, -22.2f, 92f), 3.4f, 4f, AxisY, dark, segs: 24);

            Catwalk(k, 58f, 20.8f, 26.5f, dark, safety, true);
            Catwalk(k, 88f, 20.8f, 26.5f, dark, safety, false);
            Catwalk(k, 112f, 20.8f, 26.5f, dark, safety, true);
            k.Cyl(new Vector3(0f, 0f, 121f), 23f, 1.6f, AxisZ, dark, segs: 48);

            TowerLattice(k, 120f, YAW_Z, 13f, 10f, 7, oxide, dark, 0.9f, 0.35f);

            for (int i = 0; i < 3; i++)
            {
                float x = i == 0 ? 13f : i == 1 ? -13f : 0f;
                float y = i == 2 ? -13f : 0f;
                float z = 138f + i * 14f;
                float ang = i == 0 ? 90f : i == 1 ? -90f : 180f;
                k.Cyl(new Vector3(x, y, z - 3f), 1.8f, 1.2f, i == 2 ? AxisX : AxisY, paint, segs: 16);
                Vector3 euler = new Vector3(-(90f - 42f), 0f, ang);
                var pivot = new Vector3(x, y, z);
                k.Paraboloid(pivot, 4.2f, 1.4f, 0.3f, oxide, euler, rings: 5, segs: 28);
                Vector3 rim = Point(pivot, new Vector3(0f, 0f, 1.4f), euler);
                k.Torus(rim, 4.2f, 0.18f, AxisZ, brass, euler, majorSeg: 28, minorSeg: 5);
            }

            for (int i = 0; i < 6; i++)
            {
                float a = Mathf.PI * 2f * i / 6f + 0.2f;
                var p = new Vector3(10.5f * Mathf.Cos(a), 10.5f * Mathf.Sin(a), 158f);
                Vector3 euler = new Vector3(0f, 90f, a * Mathf.Rad2Deg);
                k.Cyl(p, 1f, 2.2f, AxisZ, dark, euler, segs: 16);
                k.Cyl(p + new Vector3(Mathf.Cos(a) * 1.4f, Mathf.Sin(a) * 1.4f, 0f),
                      0.8f, 1f, AxisZ, light, euler, segs: 16);
            }

            for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI * 2f * i / 4f + 0.3f;
                var p = new Vector3(8f * Mathf.Cos(a), 8f * Mathf.Sin(a), 180f);
                k.Cyl(p, 0.26f, 16f, AxisZ, brass, segs: 10);
                for (int j = 0; j < 3; j++)
                    k.Cyl(p + new Vector3(0f, 0f, -6f + j * 3f), 0.1f, 2.6f, AxisX, brass, segs: 8);
            }
        }

        private static void BuildTurret(MeshKit k, Material oxide, Material paint, Material dark,
                                        Material brass, Material safety, Material beacon)
        {
            k.Cyl(new Vector3(0f, 0f, 172f), 28f, 8f, AxisZ, paint, segs: 48);
            for (int i = 0; i < 16; i++)
            {
                float a = Mathf.PI * 2f * i / 16f;
                k.Box(new Vector3(28f * Mathf.Cos(a), 28f * Mathf.Sin(a), 172f),
                      new Vector3(1.2f, 2.6f, 8f), dark, new Vector3(0f, 0f, a * Mathf.Rad2Deg));
            }
            Catwalk(k, 168f, 28.5f, 33f, dark, safety, true);

            for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI * 2f * i / 4f + 0.2f;
                var p = new Vector3(30.5f * Mathf.Cos(a), 30.5f * Mathf.Sin(a), 178.5f);
                k.Box(p, new Vector3(4.2f, 3.4f, 5f), dark, new Vector3(0f, 0f, a * Mathf.Rad2Deg));
                k.Cyl(p + new Vector3(0f, 0f, -1.7f), 1.8f, 1.6f, AxisZ, brass, segs: 20);
                k.Sphere(new Vector3(p.x * 1.05f, p.y * 1.05f, 181.5f), 0.35f, beacon, 12, 6);
            }
        }

        // ============================================================
        // Yaw base / gantry
        // ============================================================

        private static void BuildYaw(MeshKit k, Material oxide, Material paint, Material dark,
                                     Material brass, Material safety, Material canvas, Material rubber)
        {
            k.Cyl(new Vector3(0f, 0f, 177.2f), 30f, 2.2f, AxisZ, paint, segs: 64);
            k.Cyl(new Vector3(0f, 0f, 178.7f), 26f, 1.2f, AxisZ, dark, segs: 48);
            for (int i = 0; i < 12; i++)
            {
                float a = Mathf.PI * 2f * i / 12f;
                k.Box(new Vector3(29f * Mathf.Cos(a), 29f * Mathf.Sin(a), 176.7f),
                      new Vector3(1.6f, 3.2f, 2f), dark, new Vector3(0f, 0f, a * Mathf.Rad2Deg));
            }

            for (int side = -1; side <= 1; side += 2)
            {
                float sx = side * 42f;
                var outA = new Vector3(side * 28f, 0f, 177.5f);
                var outB = new Vector3(sx, 0f, 177.5f);
                k.Bar(outA, outB, 1.6f, oxide);
                k.Bar(new Vector3(sx, -14f, 177.5f), new Vector3(sx, 0f, 201f), 1.8f, oxide);
                k.Bar(new Vector3(sx, 14f, 177.5f), new Vector3(sx, 0f, 201f), 1.8f, oxide);
                k.Bar(new Vector3(sx, 0f, 177.5f), new Vector3(sx, 0f, PIVOT_Z), 2.1f, oxide);
                k.Bar(new Vector3(sx, -14f, 188f), new Vector3(sx, 14f, 188f), 0.8f, dark);
                k.Bar(new Vector3(sx, -10f, 198f), new Vector3(sx, 10f, 198f), 0.8f, dark);

                k.Torus(new Vector3(sx, 0f, PIVOT_Z), 42f, 2f, AxisX, paint, majorSeg: 64, minorSeg: 8);
                for (int s = 0; s < 4; s++)
                {
                    float a = Mathf.PI * 0.25f + Mathf.PI * 0.5f * s;
                    var ringPoint = new Vector3(sx, 42f * Mathf.Sin(a), PIVOT_Z + 42f * Mathf.Cos(a));
                    k.Bar(ringPoint, new Vector3(sx, 0f, PIVOT_Z), 0.7f, dark);
                }
                k.Cyl(new Vector3(sx, 0f, PIVOT_Z), 5f, 10f, AxisX, paint, segs: 28);
                k.Cyl(new Vector3(sx - side * 4f, 0f, PIVOT_Z), 2.2f, 12f, AxisX, brass, segs: 20);
            }

            k.Cyl(new Vector3(0f, -25f, 180f), 4f, 5f, AxisX, canvas, segs: 24);
            k.Torus(new Vector3(0f, -25f, 180f), 4f, 0.22f, AxisX, rubber, majorSeg: 24, minorSeg: 5);

            for (int i = 0; i < 20; i++)
            {
                float a = Mathf.PI * 2f * i / 20f;
                k.Cyl(new Vector3(28.4f * Mathf.Cos(a), 28.4f * Mathf.Sin(a), 180.2f),
                      0.08f, 1.7f, AxisZ, safety, segs: 8);
            }
            k.Torus(new Vector3(0f, 0f, 181.1f), 28.4f, 0.075f, AxisZ, safety, majorSeg: 64, minorSeg: 5);
        }

        // ============================================================
        // Dish bowl
        // ============================================================

        private static void BuildBowl(MeshKit k, Material oxide, Material paint, Material dark,
                                      Material rust, Material brass, Material copper, Material cream,
                                      Material beacon, Material rubber)
        {
            Vector3 dishEuler = new Vector3(-(90f - ELEV_DEG), 0f, 0f);
            k.Paraboloid(new Vector3(0f, 0f, PIVOT_Z), R_DISH, DISH_DEPTH, 0.85f,
                         oxide, dishEuler, rings: 9, segs: 64);

            Vector3 rimCenter = DishPoint(new Vector3(0f, 0f, DISH_DEPTH));
            k.Torus(rimCenter, R_DISH, 1.05f, AxisZ, brass, dishEuler, majorSeg: 64, minorSeg: 8);

            for (int i = 0; i < 24; i++)
            {
                float a = Mathf.PI * 2f * i / 24f;
                for (int seg = 0; seg < 9; seg++)
                {
                    float r0 = R_DISH * seg / 9f;
                    float r1 = R_DISH * (seg + 1) / 9f;
                    float z0 = DISH_DEPTH * Mathf.Pow(r0 / R_DISH, 2f) + 0.55f;
                    float z1 = DISH_DEPTH * Mathf.Pow(r1 / R_DISH, 2f) + 0.55f;
                    Vector3 p0 = DishPoint(new Vector3(r0 * Mathf.Cos(a), r0 * Mathf.Sin(a), z0));
                    Vector3 p1 = DishPoint(new Vector3(r1 * Mathf.Cos(a), r1 * Mathf.Sin(a), z1));
                    k.Bar(p0, p1, 0.36f, i % 4 == 0 ? brass : dark, 8);
                }
            }

            float[] ringRadii = { 6f, 12f, 18f, 24f, 30f, 36f };
            for (int i = 0; i < ringRadii.Length; i++)
            {
                float r = ringRadii[i];
                float z = DISH_DEPTH * Mathf.Pow(r / R_DISH, 2f) + 0.58f;
                k.Torus(DishPoint(new Vector3(0f, 0f, z)), r, 0.28f, AxisZ, dark, dishEuler,
                        majorSeg: 64, minorSeg: 5);
            }

            k.Torus(DishPoint(Vector3.zero), 32f, 0.85f, AxisZ, dark, dishEuler,
                    majorSeg: 64, minorSeg: 6);
            for (int i = 0; i < 8; i++)
            {
                float a = Mathf.PI * 2f * i / 8f;
                k.Bar(DishPoint(new Vector3(0f, 0f, -5f)),
                      DishPoint(new Vector3(32f * Mathf.Cos(a), 32f * Mathf.Sin(a), 0f)),
                      0.42f, dark, 8);
            }

            for (int i = 0; i < 16; i++)
            {
                float a = Mathf.PI * 2f * i / 16f;
                k.Bar(DishPoint(new Vector3(0f, 0f, -5f)),
                      DishPoint(new Vector3(R_DISH * 0.96f * Mathf.Cos(a),
                                            R_DISH * 0.96f * Mathf.Sin(a), DISH_DEPTH - 1.2f)),
                      0.55f, rust, 8);
            }
            for (int i = 0; i < 3; i++)
            {
                float r = 12f + i * 11f;
                float z = -4.2f - i * 1.1f;
                k.Torus(DishPoint(new Vector3(0f, 0f, z)), r, 0.32f, AxisZ, rust, dishEuler,
                        majorSeg: 48, minorSeg: 5);
            }

            k.Cyl(DishPoint(new Vector3(0f, 0f, -5f)), 8f, 9f, AxisZ, paint, dishEuler, segs: 40);
            k.Box(DishPoint(new Vector3(0f, -2f, -12f)), new Vector3(23f, 11f, 10f), rust, dishEuler);
            for (int side = -1; side <= 1; side += 2)
            {
                k.Box(DishPoint(new Vector3(side * 14.5f, -1f, -9f)),
                      new Vector3(10f, 8f, 8f), dark, dishEuler);
            }

            float f = Focus;
            float[] strutAngles = { Mathf.PI * 0.5f, Mathf.PI * 7f / 6f, Mathf.PI * 11f / 6f };
            for (int i = 0; i < strutAngles.Length; i++)
            {
                float a = strutAngles[i];
                k.Bar(DishPoint(new Vector3(R_DISH * 0.94f * Mathf.Cos(a),
                                            R_DISH * 0.94f * Mathf.Sin(a), DISH_DEPTH - 0.5f)),
                      DishPoint(new Vector3(0f, 0f, f - 3f)), 0.42f, brass, 10);
            }

            k.Cyl(DishPoint(new Vector3(0f, 0f, f)), 2.4f, 6f, AxisZ, brass, dishEuler, segs: 28);
            k.Cyl(DishPoint(new Vector3(0f, 0f, f - 4f)), 1.2f, 3f, AxisZ, copper, dishEuler, segs: 20);
            k.Torus(DishPoint(new Vector3(0f, 0f, f - 3f)), 2.8f, 0.22f, AxisZ, dark, dishEuler,
                    majorSeg: 28, minorSeg: 5);
            k.Cyl(DishPoint(new Vector3(0f, 0f, f + 3.2f)), 1.9f, 0.5f, AxisZ, cream, dishEuler, segs: 24);

            for (int i = 0; i < 3; i++)
            {
                float a = Mathf.PI * 2f * i / 3f;
                k.Sphere(DishPoint(new Vector3(R_DISH * 0.99f * Mathf.Cos(a),
                                               R_DISH * 0.99f * Mathf.Sin(a), DISH_DEPTH + 1.1f)),
                         0.45f, beacon, 12, 6);
            }

            for (int i = 0; i < 2; i++)
            {
                float a = Mathf.PI * 0.35f + Mathf.PI * i;
                k.Bar(DishPoint(new Vector3(0.9f * Mathf.Cos(a), 0.9f * Mathf.Sin(a), -2f)),
                      DishPoint(new Vector3(0.9f * Mathf.Cos(a), 0.9f * Mathf.Sin(a), f - 2.5f)),
                      0.1f, rubber, 6);
            }
        }

        // ============================================================
        // Gear ring / radar / fans
        // ============================================================

        private static void BuildGearRing(MeshKit k, Material brass)
        {
            k.Ring(new Vector3(0f, 0f, 174.4f), 30.6f, 33f, 1.8f, brass, 96);
            for (int i = 0; i < 96; i++)
            {
                float a = Mathf.PI * 2f * i / 96f;
                float r = 33f + 1.1f - 0.2f;
                k.Box(new Vector3(r * Mathf.Cos(a), r * Mathf.Sin(a), 174.4f),
                      new Vector3(1.9f, 2.2f, 1.8f), brass, new Vector3(0f, 0f, a * Mathf.Rad2Deg));
            }
        }

        private static void BuildRadar(MeshKit k, Material oxide, Material paint, Material dark,
                                       Material brass)
        {
            k.Cyl(new Vector3(24f, -16f, 182.5f), 0.75f, 9f, AxisZ, dark, segs: 16);
            k.Cyl(new Vector3(24f, -16f, 187f), 2f, 1.2f, AxisZ, paint, segs: 20);
            k.Cyl(new Vector3(24f, -16f, 189f), 2.8f, 4f, AxisZ, oxide, segs: 24);
            for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI * 2f * i / 4f;
                k.Bar(new Vector3(24f, -16f, 189.6f),
                      new Vector3(24f + 4.5f * Mathf.Cos(a), -16f + 4.5f * Mathf.Sin(a), 189.6f),
                      0.12f, brass, 6);
            }
            k.Sphere(new Vector3(24f, -16f, 191.2f), 1f, brass, 16, 8);
        }

        private static void BuildFan(MeshKit k, Vector3 center, float radius, Material dark, Material brass)
        {
            k.Cyl(center, radius * 0.2f, 1.4f, AxisZ, dark, segs: 16);
            for (int i = 0; i < 6; i++)
            {
                float a = Mathf.PI * 2f * i / 6f;
                var p = center + new Vector3(Mathf.Cos(a) * radius * 0.55f,
                                             Mathf.Sin(a) * radius * 0.55f, 0f);
                k.Box(p, new Vector3(radius * 0.85f, radius * 0.22f, 0.28f), dark,
                      new Vector3(0f, 0f, a * Mathf.Rad2Deg));
            }
            k.Torus(center, radius * 0.96f, 0.18f, AxisZ, brass, majorSeg: 32, minorSeg: 5);
        }

        // ============================================================
        // Helpers
        // ============================================================

        private static void TowerLattice(MeshKit k, float z0, float z1, float r0, float r1,
                                         int levels, Material legMat, Material ringMat,
                                         float legR, float ringR)
        {
            for (int i = 0; i < 8; i++)
            {
                float a = Mathf.PI * 2f * i / 8f;
                k.Bar(new Vector3(r0 * Mathf.Cos(a), r0 * Mathf.Sin(a), z0),
                      new Vector3(r1 * Mathf.Cos(a), r1 * Mathf.Sin(a), z1), legR, legMat);
            }
            for (int level = 0; level <= levels; level++)
            {
                float t = level / (float)levels;
                float z = Mathf.Lerp(z0, z1, t);
                float r = Mathf.Lerp(r0, r1, t);
                Vector3[] pts = new Vector3[8];
                for (int i = 0; i < 8; i++)
                    pts[i] = new Vector3(r * Mathf.Cos(Mathf.PI * 2f * i / 8f),
                                         r * Mathf.Sin(Mathf.PI * 2f * i / 8f), z);
                for (int i = 0; i < 8; i++)
                    k.Bar(pts[i], pts[(i + 1) % 8], ringR, ringMat);

                if (level == levels) continue;
                float t2 = (level + 1) / (float)levels;
                float z2 = Mathf.Lerp(z0, z1, t2);
                float r2 = Mathf.Lerp(r0, r1, t2);
                Vector3[] pts2 = new Vector3[8];
                for (int i = 0; i < 8; i++)
                    pts2[i] = new Vector3(r2 * Mathf.Cos(Mathf.PI * 2f * i / 8f),
                                          r2 * Mathf.Sin(Mathf.PI * 2f * i / 8f), z2);
                for (int i = 0; i < 8; i++)
                {
                    k.Bar(pts[i], pts2[(i + 1) % 8], 0.28f, ringMat);
                    k.Bar(pts[(i + 1) % 8], pts2[i], 0.28f, ringMat);
                }
            }
        }

        private static void Catwalk(MeshKit k, float z, float rIn, float rOut, Material floor,
                                    Material rail, bool withRails)
        {
            k.Ring(new Vector3(0f, 0f, z), rIn, rOut, 0.42f, floor, 64);
            if (!withRails) return;
            float railR = rOut - 0.55f;
            for (int i = 0; i < 24; i++)
            {
                float a = Mathf.PI * 2f * i / 24f;
                k.Cyl(new Vector3(railR * Mathf.Cos(a), railR * Mathf.Sin(a), z + 0.95f),
                      0.09f, 1.7f, AxisZ, rail, segs: 8);
            }
            k.Torus(new Vector3(0f, 0f, z + 1.05f), railR, 0.075f, AxisZ, rail, majorSeg: 64, minorSeg: 5);
            k.Torus(new Vector3(0f, 0f, z + 1.75f), railR, 0.075f, AxisZ, rail, majorSeg: 64, minorSeg: 5);
        }

        private static float Focus => R_DISH * R_DISH / (4f * DISH_DEPTH);

        private static Vector3 DishPoint(Vector3 local)
        {
            Vector3 rotated = Rotate(new Vector3(-(90f - ELEV_DEG), 0f, 0f), local);
            return rotated + new Vector3(0f, 0f, PIVOT_Z);
        }

        private static Vector3 Point(Vector3 pivot, Vector3 local, Vector3 euler)
        {
            return Rotate(euler, local) + pivot;
        }

        private static Vector3 B2U(Vector3 b) => new Vector3(b.x, b.z, -b.y);

        private static Vector3 Rotate(Vector3 eulerDeg, Vector3 p)
        {
            float rx = eulerDeg.x * Mathf.Deg2Rad;
            float ry = eulerDeg.y * Mathf.Deg2Rad;
            float rz = eulerDeg.z * Mathf.Deg2Rad;
            float cx = Mathf.Cos(rx), sx = Mathf.Sin(rx);
            float cy = Mathf.Cos(ry), sy = Mathf.Sin(ry);
            float cz = Mathf.Cos(rz), sz = Mathf.Sin(rz);

            Vector3 q = new Vector3(p.x, p.y * cx - p.z * sx, p.y * sx + p.z * cx);
            q = new Vector3(q.x * cy + q.z * sy, q.y, -q.x * sy + q.z * cy);
            return new Vector3(q.x * cz - q.y * sz, q.x * sz + q.y * cz, q.z);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent)) return;
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }

        // ============================================================
        // Mesh builder
        // ============================================================

        private sealed class MeshKit
        {
            private readonly Vector3 _pivotB;
            private readonly List<Vector3> _verts = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<Vector2> _uvs = new List<Vector2>();
            private readonly List<Material> _materials = new List<Material>();
            private readonly List<List<int>> _indices = new List<List<int>>();
            private readonly Dictionary<Material, int> _materialLookup = new Dictionary<Material, int>();

            public MeshKit(Vector3 pivotB) { _pivotB = pivotB; }
            public int VertexCount => _verts.Count;

            public void ApplyTo(Mesh mesh, out Material[] materials)
            {
                mesh.Clear();
                mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(_verts);
                mesh.SetNormals(_normals);
                mesh.SetUVs(0, _uvs);
                mesh.subMeshCount = _materials.Count;
                for (int i = 0; i < _materials.Count; i++)
                    mesh.SetTriangles(_indices[i], i, false);
                mesh.RecalculateBounds();
                materials = _materials.ToArray();
            }

            public void Box(Vector3 centerB, Vector3 sizeB, Material material, Vector3 eulerDeg)
            {
                float hx = sizeB.x * 0.5f, hy = sizeB.y * 0.5f, hz = sizeB.z * 0.5f;
                Vector3[] c =
                {
                    new Vector3(-hx, -hy, -hz), new Vector3(hx, -hy, -hz),
                    new Vector3(hx, hy, -hz), new Vector3(-hx, hy, -hz),
                    new Vector3(-hx, -hy, hz), new Vector3(hx, -hy, hz),
                    new Vector3(hx, hy, hz), new Vector3(-hx, hy, hz),
                };
                for (int i = 0; i < 8; i++) c[i] = Rotate(eulerDeg, c[i]) + centerB;

                Vector3 nx = Rotate(eulerDeg, Vector3.right);
                Vector3 ny = Rotate(eulerDeg, Vector3.up);
                Vector3 nz = Rotate(eulerDeg, Vector3.forward);
                Quad(c[0], c[3], c[2], c[1], material, -nz);
                Quad(c[4], c[5], c[6], c[7], material, nz);
                Quad(c[0], c[1], c[5], c[4], material, -ny);
                Quad(c[2], c[3], c[7], c[6], material, ny);
                Quad(c[0], c[4], c[7], c[3], material, -nx);
                Quad(c[1], c[2], c[6], c[5], material, nx);
            }

            public void Cyl(Vector3 centerB, float radius, float depth, Vector3 axisEuler, Material material,
                            Vector3 eulerDeg = default, int segs = 16)
            {
                Vector3 rot = axisEuler + eulerDeg;
                float hz = depth * 0.5f;
                Vector3 axis = Rotate(rot, Vector3.forward);
                Vector3 c0 = centerB - axis * hz;
                Vector3 c1 = centerB + axis * hz;
                Vector3 side;
                for (int i = 0; i < segs; i++)
                {
                    float a0 = Mathf.PI * 2f * i / segs;
                    float a1 = Mathf.PI * 2f * (i + 1) / segs;
                    Vector3 r0 = Rotate(rot, new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f));
                    Vector3 r1 = Rotate(rot, new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f));
                    Vector3 p0 = c0 + r0 * radius;
                    Vector3 p1 = c0 + r1 * radius;
                    Vector3 p2 = c1 + r1 * radius;
                    Vector3 p3 = c1 + r0 * radius;
                    side = Rotate(rot, new Vector3(Mathf.Cos((a0 + a1) * 0.5f),
                                                   Mathf.Sin((a0 + a1) * 0.5f), 0f));
                    Quad(p0, p1, p2, p3, material, side);
                    Tri(c0, p1, p0, material, -axis);
                    Tri(c1, p3, p2, material, axis);
                }
            }

            public void Bar(Vector3 a, Vector3 b, float radius, Material material, int segs = 10)
            {
                Vector3 axis = (b - a);
                float length = axis.magnitude;
                if (length < 0.0001f) return;
                axis /= length;
                Vector3 helper = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > 0.99f ? Vector3.right : Vector3.up;
                Vector3 x = Vector3.Cross(helper, axis).normalized;
                Vector3 y = Vector3.Cross(axis, x);
                for (int i = 0; i < segs; i++)
                {
                    float a0 = Mathf.PI * 2f * i / segs;
                    float a1 = Mathf.PI * 2f * (i + 1) / segs;
                    Vector3 d0 = x * Mathf.Cos(a0) + y * Mathf.Sin(a0);
                    Vector3 d1 = x * Mathf.Cos(a1) + y * Mathf.Sin(a1);
                    Vector3 p0 = a + d0 * radius;
                    Vector3 p1 = a + d1 * radius;
                    Vector3 p2 = b + d1 * radius;
                    Vector3 p3 = b + d0 * radius;
                    Quad(p0, p1, p2, p3, material, (d0 + d1) * 0.5f);
                    Tri(a, p1, p0, material, -axis);
                    Tri(b, p3, p2, material, axis);
                }
            }

            public void Torus(Vector3 centerB, float major, float minor, Vector3 axisEuler, Material material,
                              Vector3 eulerDeg = default, int majorSeg = 48, int minorSeg = 6)
            {
                Vector3 rot = axisEuler + eulerDeg;
                for (int i = 0; i < majorSeg; i++)
                {
                    float u0 = Mathf.PI * 2f * i / majorSeg;
                    float u1 = Mathf.PI * 2f * (i + 1) / majorSeg;
                    for (int j = 0; j < minorSeg; j++)
                    {
                        float v0 = Mathf.PI * 2f * j / minorSeg;
                        float v1 = Mathf.PI * 2f * (j + 1) / minorSeg;
                        Vector3 p00 = TorusPoint(major, minor, u0, v0);
                        Vector3 p10 = TorusPoint(major, minor, u1, v0);
                        Vector3 p11 = TorusPoint(major, minor, u1, v1);
                        Vector3 p01 = TorusPoint(major, minor, u0, v1);
                        Vector3 tubeCenter = new Vector3(major * Mathf.Cos((u0 + u1) * 0.5f),
                                                         major * Mathf.Sin((u0 + u1) * 0.5f), 0f);
                        Vector3 outward = Rotate(rot, (p00 + p10 + p11 + p01) * 0.25f - tubeCenter);
                        Quad(centerB + Rotate(rot, p00), centerB + Rotate(rot, p10),
                             centerB + Rotate(rot, p11), centerB + Rotate(rot, p01), material, outward);
                    }
                }
            }

            private static Vector3 TorusPoint(float major, float minor, float u, float v)
            {
                float rr = major + minor * Mathf.Cos(v);
                return new Vector3(rr * Mathf.Cos(u), rr * Mathf.Sin(u), minor * Mathf.Sin(v));
            }

            public void Sphere(Vector3 centerB, float radius, Material material, int segs = 12, int rings = 6)
            {
                for (int i = 0; i < rings; i++)
                {
                    float p0 = Mathf.PI * i / rings;
                    float p1 = Mathf.PI * (i + 1) / rings;
                    for (int j = 0; j < segs; j++)
                    {
                        float t0 = Mathf.PI * 2f * j / segs;
                        float t1 = Mathf.PI * 2f * (j + 1) / segs;
                        Vector3 a = SpherePoint(p0, t0) * radius + centerB;
                        Vector3 b = SpherePoint(p1, t0) * radius + centerB;
                        Vector3 c = SpherePoint(p1, t1) * radius + centerB;
                        Vector3 d = SpherePoint(p0, t1) * radius + centerB;
                        Quad(a, b, c, d, material, (a + b + c + d) * 0.25f - centerB);
                    }
                }
            }

            private static Vector3 SpherePoint(float phi, float theta)
            {
                return new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta),
                                   Mathf.Sin(phi) * Mathf.Sin(theta),
                                   Mathf.Cos(phi));
            }

            public void Ring(Vector3 centerB, float inner, float outer, float thickness,
                             Material material, int segs = 64)
            {
                float hz = thickness * 0.5f;
                for (int i = 0; i < segs; i++)
                {
                    float a0 = Mathf.PI * 2f * i / segs;
                    float a1 = Mathf.PI * 2f * (i + 1) / segs;
                    Vector3 o0 = new Vector3(Mathf.Cos(a0) * outer, Mathf.Sin(a0) * outer, 0f);
                    Vector3 o1 = new Vector3(Mathf.Cos(a1) * outer, Mathf.Sin(a1) * outer, 0f);
                    Vector3 i0 = new Vector3(Mathf.Cos(a0) * inner, Mathf.Sin(a0) * inner, 0f);
                    Vector3 i1 = new Vector3(Mathf.Cos(a1) * inner, Mathf.Sin(a1) * inner, 0f);
                    Vector3 up = Vector3.forward;
                    Quad(centerB + o0 + up * hz, centerB + o1 + up * hz,
                         centerB + i1 + up * hz, centerB + i0 + up * hz, material, up);
                    Quad(centerB + o0 - up * hz, centerB + i0 - up * hz,
                         centerB + i1 - up * hz, centerB + o1 - up * hz, material, -up);
                    Quad(centerB + o0 - up * hz, centerB + o0 + up * hz,
                         centerB + o1 + up * hz, centerB + o1 - up * hz, material,
                         (o0 + o1) * 0.5f);
                    Quad(centerB + i0 - up * hz, centerB + i1 - up * hz,
                         centerB + i1 + up * hz, centerB + i0 + up * hz, material,
                         -(i0 + i1) * 0.5f);
                }
            }

            public void Paraboloid(Vector3 pivotB, float radius, float depth, float thickness,
                                   Material material, Vector3 eulerDeg, int rings, int segs)
            {
                Vector3 frontNormal = Rotate(eulerDeg, Vector3.forward);
                Vector3 backNormal = -frontNormal;

                for (int i = 0; i < rings; i++)
                {
                    float r0 = radius * i / rings;
                    float r1 = radius * (i + 1) / rings;
                    float z0 = depth * Mathf.Pow(r0 / radius, 2f);
                    float z1 = depth * Mathf.Pow(r1 / radius, 2f);
                    for (int j = 0; j < segs; j++)
                    {
                        float a0 = Mathf.PI * 2f * j / segs;
                        float a1 = Mathf.PI * 2f * (j + 1) / segs;
                        Vector3 p00 = pivotB + Rotate(eulerDeg, new Vector3(r0 * Mathf.Cos(a0), r0 * Mathf.Sin(a0), z0));
                        Vector3 p10 = pivotB + Rotate(eulerDeg, new Vector3(r1 * Mathf.Cos(a0), r1 * Mathf.Sin(a0), z1));
                        Vector3 p11 = pivotB + Rotate(eulerDeg, new Vector3(r1 * Mathf.Cos(a1), r1 * Mathf.Sin(a1), z1));
                        Vector3 p01 = pivotB + Rotate(eulerDeg, new Vector3(r0 * Mathf.Cos(a1), r0 * Mathf.Sin(a1), z0));
                        Quad(p00, p10, p11, p01, material, frontNormal);

                        Vector3 b00 = p00 - Rotate(eulerDeg, Vector3.forward) * thickness;
                        Vector3 b10 = p10 - Rotate(eulerDeg, Vector3.forward) * thickness;
                        Vector3 b11 = p11 - Rotate(eulerDeg, Vector3.forward) * thickness;
                        Vector3 b01 = p01 - Rotate(eulerDeg, Vector3.forward) * thickness;
                        Quad(b00, b01, b11, b10, material, backNormal);
                    }
                }

                for (int j = 0; j < segs; j++)
                {
                    float a0 = Mathf.PI * 2f * j / segs;
                    float a1 = Mathf.PI * 2f * (j + 1) / segs;
                    Vector3 p0 = pivotB + Rotate(eulerDeg, new Vector3(radius * Mathf.Cos(a0), radius * Mathf.Sin(a0), depth));
                    Vector3 p1 = pivotB + Rotate(eulerDeg, new Vector3(radius * Mathf.Cos(a1), radius * Mathf.Sin(a1), depth));
                    Vector3 b0 = p0 - Rotate(eulerDeg, Vector3.forward) * thickness;
                    Vector3 b1 = p1 - Rotate(eulerDeg, Vector3.forward) * thickness;
                    Vector3 outward = Rotate(eulerDeg, new Vector3(Mathf.Cos((a0 + a1) * 0.5f),
                                                                    Mathf.Sin((a0 + a1) * 0.5f), 0f));
                    Quad(p0, p1, b1, b0, material, outward);
                }
            }

            private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Material material,
                              Vector3 desiredNormalB)
            {
                Tri(a, b, c, material, desiredNormalB);
                Tri(a, c, d, material, desiredNormalB);
            }

            private void Tri(Vector3 aB, Vector3 bB, Vector3 cB, Material material,
                             Vector3 desiredNormalB)
            {
                Vector3 a = B2U(aB - _pivotB);
                Vector3 b = B2U(bB - _pivotB);
                Vector3 c = B2U(cB - _pivotB);
                Vector3 desired = B2U(desiredNormalB);
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < 1e-10f) return;
                if (Vector3.Dot(normal, desired) < 0f) (b, c) = (c, b);
                normal = Vector3.Cross(b - a, c - a).normalized;

                int index = _verts.Count;
                _verts.Add(a); _normals.Add(normal); _uvs.Add(new Vector2(a.x, a.z) * 0.02f);
                _verts.Add(b); _normals.Add(normal); _uvs.Add(new Vector2(b.x, b.z) * 0.02f);
                _verts.Add(c); _normals.Add(normal); _uvs.Add(new Vector2(c.x, c.z) * 0.02f);

                if (!_materialLookup.TryGetValue(material, out int sub))
                {
                    sub = _materials.Count;
                    _materialLookup[material] = sub;
                    _materials.Add(material);
                    _indices.Add(new List<int>());
                }
                _indices[sub].Add(index);
                _indices[sub].Add(index + 1);
                _indices[sub].Add(index + 2);
            }
        }
    }
}
#endif
