// FarmPartsOptimizer.cs (T-FARMGEN02)
// Семантические BoxCollider'ы (узел COL) + LOD1 (один вершинно-цветной меш, ProjectC/PrimumHlod)
// для префабов Farm_parts. Дизайн: docs/dev/FarmParts/T-FARMGEN02_UNITY_OPTIMIZATION_DESIGN.md.
//
// Координаты таблиц — Unity, оси корня префаба: Unity = (-Bx, Bz, -By), размеры (sx, sz, sy).
// Конверсия Blender rot_deg (JSON v2): rx -> EulerX(+,), ry -> EulerZ(+,), rz -> EulerY(-,)
// (отражение M с det=-1; проверено по геометрии скатов и тестом проёма двери в Verify).
//
// Меню:
//   ProjectC/World/Farm Parts/3. Optimize Existing Prefabs (Colliders+LOD)
//   ProjectC/World/Farm Parts/4. Verify Optimization (Colliders+LOD)
// Основной путь — интеграция в FarmPartsPrefabBuilder.BuildPrefab (порядок: двери -> коллайдеры -> LOD).

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.Ship;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectC.EditorTools.FarmParts
{
    public static class FarmPartsOptimizer
    {
        public const string ColliderRootName = "COL";
        public const string StairColliderName = "COL_STAIRS";
        public const string RoofColliderName = "COL_ROOF";
        public const string LodChildName = "LOD1";

        private const string PrefabDir = "Assets/_Project/Prefabs/Farm_parts";
        private const string LodOutDir = "Assets/_Project/Generated/FarmParts/LOD";
        private const string LodMaterialPath = "Assets/_Project/Generated/FarmParts/FRM_HLOD_L1.mat";
        private const string LodShaderName = "ProjectC/PrimumHlod";
        private const float MinBoxSize = 0.02f;
        private const float Lod0ScreenHeight = 0.07f;
        private const float Lod1ScreenHeight = 0.014f;

        // ------------------------------------------------------------------ spec

        private struct BoxSpec
        {
            public Vector3 Center;
            public Vector3 Size;
            public Vector3 EulerDeg;
            public string Name; // null | COL_ROOF | COL_STAIRS | имя повёрнутого GO
        }

        private struct InteriorBox
        {
            public Vector3 CenterXZ;
            public Vector2 HalfXZ;
            public float YMin;
            public float YMax;
        }

        private enum LodKind { Building, NoCull }

        private sealed class OptSpec
        {
            public BoxSpec[] Boxes;
            public InteriorBox[] Interior;
            public LodKind Lod;
        }

        private static BoxSpec B(float cx, float cy, float cz, float sx, float sy, float sz)
        {
            return new BoxSpec { Center = new Vector3(cx, cy, cz), Size = new Vector3(sx, sy, sz), EulerDeg = Vector3.zero, Name = null };
        }

        private static BoxSpec RF(float cx, float cy, float cz, float sx, float sy, float sz)
        {
            return new BoxSpec { Center = new Vector3(cx, cy, cz), Size = new Vector3(sx, sy, sz), EulerDeg = Vector3.zero, Name = RoofColliderName };
        }

        private static BoxSpec R(float cx, float cy, float cz, float sx, float sy, float sz, float ex, float ey, float ez, string name)
        {
            return new BoxSpec { Center = new Vector3(cx, cy, cz), Size = new Vector3(sx, sy, sz), EulerDeg = new Vector3(ex, ey, ez), Name = name };
        }

        private static InteriorBox IB(float cx, float cz, float hx, float hz, float y0, float y1)
        {
            return new InteriorBox { CenterXZ = new Vector3(cx, 0f, cz), HalfXZ = new Vector2(hx, hz), YMin = y0, YMax = y1 };
        }

        private static OptSpec Spec(BoxSpec[] boxes, LodKind lod, params InteriorBox[] interior)
        {
            return new OptSpec { Boxes = boxes, Interior = interior ?? new InteriorBox[0], Lod = lod };
        }

        private static readonly Dictionary<string, OptSpec> Specs = BuildSpecs();

        private static Dictionary<string, OptSpec> BuildSpecs()
        {
            var d = new Dictionary<string, OptSpec>(StringComparer.Ordinal);

            // ---- HOUSE_CNT_1F: 13 боксов (дизайн §4.1) ----
            d["PM_FRM_PT_HOUSE_CNT_1F"] = Spec(new[]
            {
                B(3.775f, 1.750f, 1.500f, 1.450f, 3.000f, 0.100f),
                B(0.475f, 1.750f, 1.500f, 3.050f, 3.000f, 0.100f),
                B(2.525f, 2.825f, 1.500f, 1.050f, 0.850f, 0.100f),
                B(-1.950f, 1.750f, 1.500f, 1.800f, 3.000f, 0.100f),
                B(-3.675f, 1.750f, 1.500f, 1.650f, 3.000f, 0.100f),
                B(2.900f, 1.750f, -1.500f, 3.200f, 3.000f, 0.100f),
                B(0f, 1.750f, -1.500f, 2.600f, 3.000f, 0.100f),
                B(-2.900f, 1.750f, -1.500f, 3.200f, 3.000f, 0.100f),
                B(4.500f, 1.750f, 0f, 0.100f, 3.000f, 3.000f),
                B(-4.500f, 1.750f, 0f, 0.100f, 3.000f, 3.000f),
                B(0f, 0.170f, 0f, 9.000f, 0.300f, 3.000f),
                RF(0f, 3.340f, 0f, 9.240f, 0.300f, 3.240f),
                B(2.525f, 0.100f, 1.840f, 1.500f, 0.200f, 0.720f),
            }, LodKind.Building, IB(0f, 0f, 4.38f, 1.38f, 0.34f, 3.23f));

            // ---- HOUSE_CNT_2F: 18 боксов (дизайн §4.2) ----
            d["PM_FRM_PT_HOUSE_CNT_2F"] = Spec(new[]
            {
                B(3.763f, 1.750f, 1.500f, 1.475f, 3.000f, 0.100f),
                B(-1.262f, 1.750f, 1.500f, 6.475f, 3.000f, 0.100f),
                B(2.500f, 2.800f, 1.500f, 1.050f, 0.900f, 0.100f),
                B(0f, 1.750f, -1.500f, 9.000f, 3.000f, 0.100f),
                B(4.500f, 1.750f, 0f, 0.100f, 3.000f, 3.000f),
                B(-4.500f, 1.750f, 0f, 0.100f, 3.000f, 3.000f),
                B(0f, 0.170f, 0f, 9.000f, 0.300f, 3.000f),
                B(-0.400f, 3.380f, 0f, 9.800f, 0.260f, 3.150f),
                B(1.413f, 4.950f, 1.500f, 4.575f, 3.000f, 0.100f),
                B(-3.612f, 4.950f, 1.500f, 3.375f, 3.000f, 0.100f),
                B(-1.400f, 6.000f, 1.500f, 1.050f, 0.900f, 0.100f),
                B(-0.800f, 4.950f, -1.500f, 9.000f, 3.000f, 0.100f),
                B(3.700f, 4.950f, 0f, 0.100f, 3.000f, 3.000f),
                B(-5.300f, 4.950f, 0f, 0.100f, 3.000f, 3.000f),
                RF(-0.800f, 6.540f, 0f, 9.200f, 0.300f, 3.200f),
                B(2.500f, 0.100f, 1.860f, 1.500f, 0.200f, 0.720f),
                B(-1.350f, 3.470f, 2.075f, 1.750f, 0.120f, 1.150f),
                R(-4.250f, 1.765f, 2.075f, 5.333f, 0.400f, 1.150f, 0f, 0f, 40.86f, StairColliderName),
            }, LodKind.Building,
                IB(0f, 0f, 4.38f, 1.38f, 0.34f, 3.23f),
                IB(-0.800f, 0f, 4.38f, 1.38f, 3.53f, 6.43f));

            // ---- WAREHOUSE_2F: 31 бокс, марш ступенями (47.4° > slopeLimit) ----
            var wh = new List<BoxSpec>
            {
                B(0f, 0.125f, 0f, 20.500f, 0.250f, 12.500f),
                B(0f, 0.060f, 6.900f, 20.200f, 0.120f, 1.400f),
                B(0f, 0.090f, 7.900f, 4.200f, 0.180f, 3.000f),
                B(0f, 4.625f, -6.000f, 20.000f, 8.750f, 0.140f),
                B(10.000f, 4.625f, 0f, 0.140f, 8.750f, 12.000f),
                B(-10.000f, 4.625f, 0f, 0.140f, 8.750f, 12.000f),
                B(7.000f, 4.625f, 6.000f, 6.000f, 8.750f, 0.140f),
                B(-5.250f, 4.625f, 6.000f, 2.500f, 8.750f, 0.140f),
                B(-8.750f, 4.625f, 6.000f, 2.500f, 8.750f, 0.140f),
                B(0f, 7.225f, 6.000f, 8.000f, 3.550f, 0.140f),
                B(-7.000f, 5.675f, 6.000f, 1.000f, 6.650f, 0.140f),
                B(0.900f, 4.820f, -3.150f, 17.400f, 0.160f, 5.500f),
                B(-8.700f, 4.820f, -3.600f, 1.800f, 0.160f, 4.600f),
                B(-8.550f, 4.820f, -0.850f, 1.500f, 0.080f, 0.900f),
            };
            for (int i = 0; i < 16; i++)
            {
                float yy = 5.4f - 0.2625f * (i + 0.5f);
                float zz = 0.25f + 0.285625f * (i + 0.5f);
                wh.Add(B(-8.550f, zz, -yy, 1.300f, 0.055f, 0.3125f));
            }
            wh.Add(RF(0f, 9.525f, 0f, 20.700f, 1.050f, 12.600f));
            d["PM_FRM_PT_WAREHOUSE_2F"] = Spec(wh.ToArray(), LodKind.Building,
                IB(0f, 0f, 9.84f, 5.84f, 0.27f, 8.98f));

            // ---- PRODUCTION: 11 боксов ----
            d["PM_FRM_PT_PRODUCTION"] = Spec(new[]
            {
                B(0f, 0.125f, 0f, 18.500f, 0.250f, 13.500f),
                B(0f, 0.090f, 7.900f, 5.000f, 0.180f, 2.600f),
                B(6.000f, 4.325f, 6.500f, 6.000f, 8.150f, 0.140f),
                B(-4.250f, 4.325f, 6.500f, 2.500f, 8.150f, 0.140f),
                B(-7.750f, 4.325f, 6.500f, 2.500f, 8.150f, 0.140f),
                B(0f, 6.625f, 6.500f, 6.000f, 3.550f, 0.140f),
                B(-6.000f, 5.375f, 6.500f, 1.000f, 6.050f, 0.140f),
                B(0f, 4.325f, -6.500f, 18.000f, 8.150f, 0.140f),
                B(9.000f, 4.325f, 0f, 0.140f, 8.150f, 13.000f),
                B(-9.000f, 4.325f, 0f, 0.140f, 8.150f, 13.000f),
                RF(0f, 9.000f, 0f, 18.600f, 1.200f, 13.600f),
            }, LodKind.Building, IB(0f, 0f, 8.84f, 6.34f, 0.27f, 8.38f));

            // ---- Новые здания: конверсия farm_parts_v2_colliders.json ----
            d["PM_FRM_PT_WORKSHOP_8X6"] = Spec(new[]
            {
                B(0f, 0.070f, 0f, 8.000f, 0.140f, 6.000f),
                B(3.000f, 1.440f, 3.000f, 2.000f, 2.600f, 0.140f),
                B(1.500f, 2.490f, 3.000f, 1.000f, 0.500f, 0.140f),
                B(0.250f, 1.440f, 3.000f, 1.500f, 2.600f, 0.140f),
                B(-1.200f, 0.720f, 3.000f, 1.400f, 1.160f, 0.140f),
                B(-1.200f, 2.520f, 3.000f, 1.400f, 0.440f, 0.140f),
                B(-2.100f, 1.440f, 3.000f, 0.400f, 2.600f, 0.140f),
                B(-3.000f, 0.720f, 3.000f, 1.400f, 1.160f, 0.140f),
                B(-3.000f, 2.520f, 3.000f, 1.400f, 0.440f, 0.140f),
                B(-3.850f, 1.440f, 3.000f, 0.300f, 2.600f, 0.140f),
                B(0f, 1.440f, -3.000f, 8.000f, 2.600f, 0.140f),
                B(4.000f, 1.440f, 0f, 0.140f, 2.600f, 6.000f),
                B(-4.000f, 1.440f, 0f, 0.140f, 2.600f, 6.000f),
                R(0f, 3.295f, 1.650f, 8.600f, 0.080f, 3.520f, 20.140f, 0f, 0f, RoofColliderName),
                R(0f, 3.295f, -1.650f, 8.600f, 0.080f, 3.520f, -20.140f, 0f, 0f, RoofColliderName),
                B(4.000f, 3.030f, 0f, 0.140f, 0.580f, 4.500f),
                B(4.000f, 3.610f, 0f, 0.140f, 0.580f, 1.500f),
                B(-4.000f, 3.030f, 0f, 0.140f, 0.580f, 4.500f),
                B(-4.000f, 3.610f, 0f, 0.140f, 0.580f, 1.500f),
            }, LodKind.Building, IB(0f, 0f, 3.84f, 2.84f, 0.16f, 2.72f));

            d["PM_FRM_PT_GREENHOUSE_12X8"] = Spec(new[]
            {
                B(0f, 0.070f, 0f, 12.000f, 0.140f, 8.000f),
                B(3.250f, 1.340f, 4.000f, 5.500f, 2.400f, 0.080f),
                B(-3.250f, 1.340f, 4.000f, 5.500f, 2.400f, 0.080f),
                B(0f, 2.390f, 4.000f, 1.000f, 0.300f, 0.080f),
                B(0f, 1.340f, -4.000f, 12.000f, 2.400f, 0.080f),
                B(6.000f, 1.340f, 0f, 0.080f, 2.400f, 8.000f),
                B(-6.000f, 1.340f, 0f, 0.080f, 2.400f, 8.000f),
                R(0f, 3.095f, 2.125f, 12.500f, 0.060f, 4.420f, 15.870f, 0f, 0f, RoofColliderName),
                R(0f, 3.095f, -2.125f, 12.500f, 0.060f, 4.420f, -15.870f, 0f, 0f, RoofColliderName),
            }, LodKind.Building, IB(0f, 0f, 5.90f, 3.90f, 0.16f, 2.52f));

            d["PM_FRM_PT_SAWMILL_12X8"] = Spec(new[]
            {
                B(0f, 0.070f, 0f, 12.000f, 0.140f, 8.000f),
                B(0f, 1.440f, -4.000f, 12.000f, 2.600f, 0.140f),
                B(6.000f, 0.740f, 0f, 0.140f, 1.200f, 8.000f),
                B(-6.000f, 0.740f, 0f, 0.140f, 1.200f, 8.000f),
                R(0f, 3.245f, 2.200f, 12.800f, 0.080f, 4.540f, 14.170f, 0f, 0f, RoofColliderName),
                R(0f, 3.245f, -2.200f, 12.800f, 0.080f, 4.540f, -14.170f, 0f, 0f, RoofColliderName),
                B(6.000f, 1.440f, 4.000f, 0.170f, 2.600f, 0.170f),
                B(2.000f, 1.440f, 4.000f, 0.170f, 2.600f, 0.170f),
                B(-2.000f, 1.440f, 4.000f, 0.170f, 2.600f, 0.170f),
                B(-6.000f, 1.440f, 4.000f, 0.170f, 2.600f, 0.170f),
            }, LodKind.Building, IB(0f, 0f, 5.84f, 3.84f, 0.16f, 2.72f));

            // Купол: interior-вырез НЕ применяем (квадратный бокс вырезал бы диагональные панели кольца)
            d["PM_FRM_PT_ORCHARD_DOME"] = Spec(new[]
            {
                B(0f, 0.070f, 0f, 9.000f, 0.140f, 9.000f),
                B(0f, 0.215f, 0f, 8.400f, 0.150f, 8.400f),
                RF(0f, 4.130f, 0f, 1.560f, 0.200f, 1.560f),
                R(0f, 2.500f, 2.400f, 6.500f, 0.080f, 4.000f, 38.000f, 0f, 0f, RoofColliderName),
                R(0f, 2.500f, -2.400f, 6.500f, 0.080f, 4.000f, -38.000f, 0f, 0f, RoofColliderName),
                R(2.400f, 2.500f, 0f, 4.000f, 0.080f, 6.500f, 0f, 0f, -38.000f, RoofColliderName),
                R(-2.400f, 2.500f, 0f, 4.000f, 0.080f, 6.500f, 0f, 0f, 38.000f, RoofColliderName),
                R(2.940f, 0.590f, 2.940f, 3.444f, 0.900f, 0.140f, 0f, 45.000f, 0f, "WALL_RING_SEG_0"),
                R(-2.940f, 0.590f, 2.940f, 3.444f, 0.900f, 0.140f, 0f, -45.000f, 0f, "WALL_RING_SEG_1"),
                R(-4.157f, 0.590f, 0f, 3.444f, 0.900f, 0.140f, 0f, -90.000f, 0f, "WALL_RING_SEG_2"),
                R(-2.940f, 0.590f, -2.940f, 3.444f, 0.900f, 0.140f, 0f, -135.000f, 0f, "WALL_RING_SEG_3"),
                R(0f, 0.590f, -4.157f, 3.444f, 0.900f, 0.140f, 0f, 180.000f, 0f, "WALL_RING_SEG_4"),
                R(2.940f, 0.590f, -2.940f, 3.444f, 0.900f, 0.140f, 0f, 135.000f, 0f, "WALL_RING_SEG_5"),
                R(4.157f, 0.590f, 0f, 3.444f, 0.900f, 0.140f, 0f, 90.000f, 0f, "WALL_RING_SEG_6"),
            }, LodKind.Building);

            d["PM_FRM_PT_BARN_12X8"] = Spec(new[]
            {
                B(0f, 0.070f, 0f, 12.000f, 0.140f, 8.000f),
                B(4.200f, 1.440f, 4.000f, 3.600f, 2.600f, 0.140f),
                B(1.200f, 2.640f, 4.000f, 2.400f, 0.200f, 0.140f),
                B(-1.262f, 1.440f, 4.000f, 2.525f, 2.600f, 0.140f),
                B(-3.000f, 2.490f, 4.000f, 0.950f, 0.500f, 0.140f),
                B(-4.737f, 1.440f, 4.000f, 2.525f, 2.600f, 0.140f),
                B(0f, 1.440f, -4.000f, 12.000f, 2.600f, 0.140f),
                B(6.000f, 1.440f, 2.400f, 0.140f, 2.600f, 3.200f),
                B(6.000f, 1.440f, -2.400f, 0.140f, 2.600f, 3.200f),
                B(6.000f, 0.720f, 0f, 0.140f, 1.160f, 1.600f),
                B(6.000f, 2.520f, 0f, 0.140f, 0.440f, 1.600f),
                B(-6.000f, 1.440f, 2.400f, 0.140f, 2.600f, 3.200f),
                B(-6.000f, 1.440f, -2.400f, 0.140f, 2.600f, 3.200f),
                B(-6.000f, 0.720f, 0f, 0.140f, 1.160f, 1.600f),
                B(-6.000f, 2.520f, 0f, 0.140f, 0.440f, 1.600f),
                R(0f, 3.395f, 2.175f, 12.700f, 0.080f, 4.570f, 17.950f, 0f, 0f, RoofColliderName),
                R(0f, 3.395f, -2.175f, 12.700f, 0.080f, 4.570f, -17.950f, 0f, 0f, RoofColliderName),
                B(6.000f, 3.080f, 0f, 0.140f, 0.680f, 6.000f),
                B(6.000f, 3.760f, 0f, 0.140f, 0.680f, 2.000f),
                B(-6.000f, 3.080f, 0f, 0.140f, 0.680f, 6.000f),
                B(-6.000f, 3.760f, 0f, 0.140f, 0.680f, 2.000f),
                B(0f, 2.600f, -2.400f, 11.700f, 0.120f, 3.200f),
                R(-5.350f, 1.350f, 0.600f, 1.000f, 0.120f, 3.960f, 38.400f, 0f, 0f, StairColliderName),
            }, LodKind.Building, IB(0f, 0f, 5.84f, 3.84f, 0.16f, 2.72f));

            d["PM_FRM_PT_COOP_6X4"] = Spec(new[]
            {
                B(0f, 0.070f, 0f, 6.000f, 0.140f, 4.000f),
                B(1.700f, 1.510f, 2.000f, 2.600f, 2.740f, 0.140f),
                B(-1.700f, 1.510f, 2.000f, 2.600f, 2.740f, 0.140f),
                B(0f, 2.310f, 2.000f, 0.800f, 1.140f, 0.140f),
                B(0f, 1.260f, -2.000f, 6.000f, 2.240f, 0.140f),
                B(3.000f, 1.260f, 0f, 0.140f, 2.240f, 4.000f),
                B(-3.000f, 1.260f, 0f, 0.140f, 2.240f, 4.000f),
                R(0f, 2.650f, 0f, 6.700f, 0.080f, 4.740f, -7.300f, 0f, 0f, RoofColliderName),
                R(0f, 0.100f, 2.620f, 1.000f, 0.080f, 1.300f, 5.700f, 0f, 0f, "RAMP"),
            }, LodKind.Building, IB(0f, 0f, 2.84f, 1.84f, 0.16f, 2.36f));

            d["PM_FRM_PT_APIARY_SHED_6X4"] = Spec(new[]
            {
                B(0f, 0.070f, 0f, 6.000f, 0.140f, 4.000f),
                B(0f, 1.240f, -2.000f, 6.000f, 2.200f, 0.140f),
                B(3.000f, 1.240f, 0f, 0.140f, 2.200f, 4.000f),
                B(-3.000f, 1.240f, 0f, 0.140f, 2.200f, 4.000f),
                R(0f, 2.645f, 1.150f, 6.600f, 0.070f, 2.410f, 17.150f, 0f, 0f, RoofColliderName),
                R(0f, 2.645f, -1.150f, 6.600f, 0.070f, 2.410f, -17.150f, 0f, 0f, RoofColliderName),
                B(3.000f, 1.240f, 2.000f, 0.150f, 2.200f, 0.150f),
                B(1.000f, 1.240f, 2.000f, 0.150f, 2.200f, 0.150f),
                B(-1.000f, 1.240f, 2.000f, 0.150f, 2.200f, 0.150f),
                B(-3.000f, 1.240f, 2.000f, 0.150f, 2.200f, 0.150f),
            }, LodKind.Building, IB(0f, 0f, 2.84f, 1.84f, 0.16f, 2.32f));

            d["PM_FRM_PT_COOPERAGE_8X6"] = Spec(new[]
            {
                B(0f, 0.070f, 0f, 8.000f, 0.140f, 6.000f),
                B(0f, 0.690f, -3.000f, 8.000f, 1.100f, 0.140f),
                R(0f, 3.295f, 1.675f, 8.700f, 0.080f, 3.560f, 19.870f, 0f, 0f, RoofColliderName),
                R(0f, 3.295f, -1.675f, 8.700f, 0.080f, 3.560f, -19.870f, 0f, 0f, RoofColliderName),
                B(4.000f, 1.440f, 3.000f, 0.180f, 2.600f, 0.180f),
                B(-4.000f, 1.440f, 3.000f, 0.180f, 2.600f, 0.180f),
                B(4.000f, 1.440f, -3.000f, 0.180f, 2.600f, 0.180f),
                B(-4.000f, 1.440f, -3.000f, 0.180f, 2.600f, 0.180f),
            }, LodKind.Building, IB(0f, 0f, 3.84f, 2.84f, 0.16f, 2.72f));

            // ---- Платформы / пад / опора / мосты / лестницы ----
            d["PM_FRM_PT_PLATFORM_RECT_12X8"] = Spec(new[] { B(0f, -0.175f, 0f, 12.000f, 0.350f, 8.000f) }, LodKind.NoCull);
            d["PM_FRM_PT_PLATFORM_RECT_18X12"] = Spec(new[] { B(0f, -0.175f, 0f, 18.000f, 0.350f, 12.000f) }, LodKind.NoCull);
            d["PM_FRM_PT_PLATFORM_RECT_24X16"] = Spec(new[] { B(0f, -0.175f, 0f, 24.000f, 0.350f, 16.000f) }, LodKind.NoCull);

            var round = new List<BoxSpec> { B(0f, -0.180f, 0f, 10.400f, 0.360f, 10.400f) };
            for (int i = 0; i < 12; i++)
            {
                float phi = i * 30f * Mathf.Deg2Rad;
                round.Add(R(7.100f * Mathf.Sin(phi), -0.180f, 7.100f * Mathf.Cos(phi),
                    4.680f, 0.360f, 3.850f, 0f, i * 30f, 0f, "COL_SEG" + i));
            }
            d["PM_FRM_PT_PLATFORM"] = Spec(round.ToArray(), LodKind.NoCull);

            d["PM_FRM_PT_DOCKING_PAD"] = Spec(new[]
            {
                B(0f, -0.190f, 0f, 18.000f, 0.380f, 9.500f),
                B(0f, -0.190f, 5.375f, 15.500f, 0.380f, 1.250f),
                B(0f, -0.190f, -5.375f, 15.500f, 0.380f, 1.250f),
                R(8.165f, -0.190f, 5.165f, 1.900f, 0.380f, 0.650f, 0f, -45.000f, 0f, "COL_PAD_C0"),
                R(-8.165f, -0.190f, 5.165f, 1.900f, 0.380f, 0.650f, 0f, 45.000f, 0f, "COL_PAD_C1"),
                R(8.165f, -0.190f, -5.165f, 1.900f, 0.380f, 0.650f, 0f, 45.000f, 0f, "COL_PAD_C2"),
                R(-8.165f, -0.190f, -5.165f, 1.900f, 0.380f, 0.650f, 0f, -45.000f, 0f, "COL_PAD_C3"),
                B(5.600f, 0.550f, -6.000f, 6.800f, 1.100f, 0.080f),
                B(-5.600f, 0.550f, -6.000f, 6.800f, 1.100f, 0.080f),
                B(9.000f, 0.550f, 0f, 0.080f, 1.100f, 12.000f),
                B(-9.000f, 0.550f, 0f, 0.080f, 1.100f, 12.000f),
            }, LodKind.NoCull);

            d["PM_FRM_PT_PLATFORM_SUPPORT"] = Spec(new[] { B(0f, 0.180f, 0f, 5.900f, 0.360f, 5.900f) }, LodKind.NoCull);
            d["PM_FRM_PT_BRIDGE_6M"] = Spec(new[]
            {
                B(0f, -0.060f, 0f, 6.000f, 0.120f, 2.400f),
                B(0f, 0.550f, 1.130f, 6.000f, 1.100f, 0.080f),
                B(0f, 0.550f, -1.130f, 6.000f, 1.100f, 0.080f),
            }, LodKind.NoCull);
            d["PM_FRM_PT_BRIDGE_12M"] = Spec(new[]
            {
                B(0f, -0.060f, 0f, 12.000f, 0.120f, 2.400f),
                B(0f, 0.550f, 1.130f, 12.000f, 1.100f, 0.080f),
                B(0f, 0.550f, -1.130f, 12.000f, 1.100f, 0.080f),
            }, LodKind.NoCull);
            d["PM_FRM_PT_STAIRS_35"] = Spec(new[]
            {
                R(-2.003f, 1.659f, 0f, 5.896f, 0.400f, 2.400f, 0f, 0f, -39.81f, StairColliderName),
                B(-4.800f, 3.540f, 0f, 1.200f, 0.080f, 2.400f),
            }, LodKind.NoCull);

            // ---- Старые пропсы: 1 бокс ----
            d["PM_FRM_PROP_CRATE_L"] = Prop(0f, 0.735f, 0f, 1.440f, 1.470f, 1.240f);
            d["PM_FRM_PROP_CRATE_S"] = Prop(0f, 0.355f, 0f, 0.880f, 0.710f, 0.736f);
            d["PM_FRM_PROP_BARREL"] = Prop(0f, 0.490f, 0f, 0.670f, 0.980f, 0.670f);
            d["PM_FRM_PROP_CONTAINER_S"] = Prop(0f, 0.620f, 0f, 2.560f, 1.240f, 1.360f);
            d["PM_FRM_PROP_PALLET"] = Prop(-0.030f, 0.492f, 0.015f, 1.610f, 0.945f, 1.030f);

            // ---- Новые пропсы: 1 бокс по измеренному AABB FBX (Unity), центр=(cx, cy, cz) ----
            d["PM_FRM_PROP_FENCE_4M"] = Prop(0f, 0.580f, -0.003f, 4.180f, 1.160f, 0.185f);
            d["PM_FRM_PROP_GATE_4M"] = Prop(0f, 0.662f, 0f, 4.280f, 1.325f, 0.280f);
            d["PM_FRM_PROP_CROPBED_2X6"] = Prop(0f, 0.363f, 0f, 6.060f, 0.725f, 2.060f);
            d["PM_FRM_PROP_FLOWERBED_2X6"] = Prop(0f, 0.420f, 0f, 6.060f, 0.840f, 2.060f);
            d["PM_FRM_PROP_TREE_PINE"] = Prop(0f, 2.700f, 0f, 3.200f, 5.400f, 3.043f);
            d["PM_FRM_PROP_TREE_OAK"] = Prop(-0.050f, 2.325f, 0.057f, 4.300f, 4.650f, 3.973f);
            d["PM_FRM_PROP_TREE_FRUIT"] = Prop(0f, 1.800f, 0f, 2.600f, 3.600f, 2.473f);
            d["PM_FRM_PROP_HIVE"] = Prop(0f, 0.468f, 0f, 0.740f, 0.935f, 0.640f);
            d["PM_FRM_PROP_LOGPILE"] = Prop(0f, 0.632f, 0f, 2.600f, 1.265f, 1.410f);
            d["PM_FRM_PROP_HAYBALE"] = Prop(0f, 0.575f, 0f, 1.200f, 1.150f, 1.150f);
            d["PM_FRM_PROP_SAWMILL_FRAME"] = Prop(0.025f, 0.785f, -0.015f, 3.450f, 1.570f, 1.030f);
            d["PM_FRM_PROP_LOOM"] = Prop(0f, 0.852f, 0f, 2.340f, 1.705f, 0.750f);
            d["PM_FRM_PROP_BAKERY_OVEN"] = Prop(0f, 1.540f, 0.185f, 2.550f, 3.080f, 2.120f);
            d["PM_FRM_PROP_DAIRY_BOXES"] = Prop(0f, 0.535f, 0f, 2.700f, 1.070f, 0.850f);
            d["PM_FRM_PROP_WORKBENCH"] = Prop(0f, 0.620f, 0.051f, 2.400f, 1.240f, 0.902f);
            d["PM_FRM_PROP_DRYING_RACK"] = Prop(0f, 0.668f, 0f, 3.100f, 1.326f, 1.650f);
            d["PM_FRM_PROP_HONEY_CRATE"] = Prop(0f, 0.240f, 0f, 0.910f, 0.480f, 0.610f);
            d["PM_FRM_PROP_WOOL_BALE"] = Prop(0f, 0.325f, 0f, 1.050f, 0.650f, 0.650f);
            d["PM_FRM_PROP_FRUIT_CRATE"] = Prop(0f, 0.285f, 0f, 0.910f, 0.570f, 0.610f);
            d["PM_FRM_PROP_TROUGH"] = Prop(0f, 0.215f, 0f, 2.000f, 0.430f, 0.500f);
            d["PM_FRM_PROP_SMOKER"] = Prop(0f, 1.375f, 0.010f, 1.420f, 2.750f, 1.440f);

            return d;
        }

        private static OptSpec Prop(float cx, float cy, float cz, float sx, float sy, float sz)
        {
            return Spec(new[] { B(cx, cy, cz, sx, sy, sz) }, LodKind.NoCull);
        }

        public static bool HasSpec(string partName)
        {
            return Specs.ContainsKey(partName);
        }

        public static int ExpectedBoxCount(string partName)
        {
            OptSpec s;
            return Specs.TryGetValue(partName, out s) ? s.Boxes.Length : -1;
        }

        // ------------------------------------------------------------------ меню

        [MenuItem("ProjectC/World/Farm Parts/3. Optimize Existing Prefabs (Colliders+LOD)", false, 422)]
        public static void OptimizeExisting()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[FarmParts] Остановите Play Mode перед оптимизацией.");
                return;
            }
            if (!EditorUtility.DisplayDialog("Farm Parts: оптимизация",
                    "Пересобрать коллайдеры (COL) и LOD1 всех префабов Farm_parts?\nMeshCollider'ы будут удалены.",
                    "Оптимизировать", "Отмена"))
                return;

            var problems = new List<string>();
            int ok = 0;
            foreach (string path in AllPrefabPaths())
            {
                string partName = Path.GetFileNameWithoutExtension(path);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) { problems.Add("Нет префаба: " + path); continue; }
                var instance = UnityEngine.Object.Instantiate(prefab);
                try
                {
                    ApplyCollidersOnRoot(instance.transform, partName, problems);
                    BakeLodOnRoot(instance.transform, partName, problems);
                    PrefabUtility.SaveAsPrefabAsset(instance, path);
                    ok++;
                }
                catch (Exception ex)
                {
                    problems.Add(partName + ": " + ex.Message);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(instance);
                }
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Report(problems, "Оптимизировано префабов: " + ok);
        }

        [MenuItem("ProjectC/World/Farm Parts/4. Verify Optimization (Colliders+LOD)", false, 423)]
        public static void VerifyExisting()
        {
            var problems = new List<string>();
            int ok = 0;
            var paths = AllPrefabPaths();
            foreach (string path in paths)
            {
                string partName = Path.GetFileNameWithoutExtension(path);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) { problems.Add("Нет префаба: " + path); continue; }
                if (VerifyPrefab(prefab, partName, problems)) ok++;
            }
            Report(problems, "Проверено оптимизации: " + ok + "/" + paths.Count);
        }

        private static List<string> AllPrefabPaths()
        {
            var result = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabDir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetDirectoryName(p).Replace('\\', '/') != PrefabDir) continue;
                if (!Path.GetFileName(p).StartsWith("PM_FRM_", StringComparison.Ordinal)) continue;
                result.Add(p);
            }
            result.Sort(StringComparer.Ordinal);
            return result;
        }

        // ------------------------------------------------------------------ коллайдеры

        public static int ApplyCollidersOnRoot(Transform root, string partName, List<string> problems)
        {
            OptSpec spec;
            if (!Specs.TryGetValue(partName, out spec))
            {
                problems.Add(partName + ": нет ColliderSpec в FarmPartsOptimizer");
                return 0;
            }

            var oldCol = root.Find(ColliderRootName);
            if (oldCol != null) UnityEngine.Object.DestroyImmediate(oldCol.gameObject);

            int removed = 0;
            foreach (var mc in root.GetComponentsInChildren<MeshCollider>(true))
            {
                UnityEngine.Object.DestroyImmediate(mc);
                removed++;
            }
            if (removed > 0)
                Debug.Log("[FarmParts] " + partName + ": удалено MeshCollider " + removed);

            var colGo = new GameObject(ColliderRootName);
            colGo.transform.SetParent(root, false);
            colGo.layer = root.gameObject.layer;

            GameObject roofGo = null;
            int added = 0;
            int rotIndex = 0;
            foreach (var box in spec.Boxes)
            {
                bool rotated = box.EulerDeg != Vector3.zero;
                bool isRoof = box.Name == RoofColliderName;
                if (isRoof && !rotated)
                {
                    if (roofGo == null) roofGo = GetOrCreateRoof(colGo);
                    AddFlatBox(roofGo, box);
                    added++;
                    continue;
                }
                if (rotated)
                {
                    Transform parent = colGo.transform;
                    if (isRoof)
                    {
                        if (roofGo == null) roofGo = GetOrCreateRoof(colGo);
                        parent = roofGo.transform;
                    }
                    string goName = !string.IsNullOrEmpty(box.Name) && !isRoof ? box.Name : "COL_ROT" + rotIndex;
                    rotIndex++;
                    var child = new GameObject(goName);
                    child.transform.SetParent(parent, false);
                    child.layer = colGo.layer;
                    child.transform.localPosition = box.Center;
                    child.transform.localRotation = Quaternion.Euler(box.EulerDeg);
                    var bc = child.AddComponent<BoxCollider>();
                    bc.center = Vector3.zero;
                    bc.size = box.Size;
                    added++;
                    continue;
                }
                AddFlatBox(colGo, box);
                added++;
            }

            AddLeafColliders(root, problems);
            return added;
        }

        private static GameObject GetOrCreateRoof(GameObject colGo)
        {
            var existing = colGo.transform.Find(RoofColliderName);
            if (existing != null) return existing.gameObject;
            var go = new GameObject(RoofColliderName);
            go.transform.SetParent(colGo.transform, false);
            go.layer = colGo.layer;
            var mod = go.AddComponent<NavMeshModifier>();
            mod.ignoreFromBuild = true;
            mod.applyToChildren = true;
            return go;
        }

        private static void AddFlatBox(GameObject host, BoxSpec box)
        {
            if (box.Size.x < MinBoxSize || box.Size.y < MinBoxSize || box.Size.z < MinBoxSize) return;
            var bc = host.AddComponent<BoxCollider>();
            bc.center = box.Center;
            bc.size = box.Size;
        }

        /// <summary>По одному BoxCollider на пивот створки (Pivot_* — прямые дети корня из BuildDoor).</summary>
        private static void AddLeafColliders(Transform root, List<string> problems)
        {
            foreach (Transform child in root)
            {
                if (!child.name.StartsWith("Pivot_", StringComparison.Ordinal)) continue;
                if (!TryLocalBounds(child, out Bounds b))
                {
                    problems.Add(root.name + "/" + child.name + ": у пивота нет геометрии створки");
                    continue;
                }
                var bc = child.GetComponent<BoxCollider>();
                if (bc == null) bc = child.gameObject.AddComponent<BoxCollider>();
                bc.center = b.center;
                bc.size = new Vector3(
                    Mathf.Max(b.size.x, MinBoxSize),
                    Mathf.Max(b.size.y, MinBoxSize),
                    Mathf.Max(b.size.z, MinBoxSize));
                bc.isTrigger = false;
            }
        }

        private static bool TryLocalBounds(Transform target, out Bounds result)
        {
            result = new Bounds(Vector3.zero, Vector3.zero);
            bool has = false;
            var toLocal = target.worldToLocalMatrix;
            foreach (var r in target.GetComponentsInChildren<Renderer>(true))
            {
                Bounds wb = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = wb.center + new Vector3(
                        (i & 1) == 0 ? -wb.extents.x : wb.extents.x,
                        (i & 2) == 0 ? -wb.extents.y : wb.extents.y,
                        (i & 4) == 0 ? -wb.extents.z : wb.extents.z);
                    Vector3 lp = toLocal.MultiplyPoint3x4(corner);
                    if (!has) { result = new Bounds(lp, Vector3.zero); has = true; }
                    else result.Encapsulate(lp);
                }
            }
            return has;
        }

        // ------------------------------------------------------------------ LOD

        public static int BakeLodOnRoot(Transform root, string partName, List<string> problems)
        {
            OptSpec spec;
            if (!Specs.TryGetValue(partName, out spec))
            {
                problems.Add(partName + ": нет OptSpec в FarmPartsOptimizer (LOD)");
                return 0;
            }

            var oldLod = root.Find(LodChildName);
            if (oldLod != null) UnityEngine.Object.DestroyImmediate(oldLod.gameObject);
            var oldGroup = root.GetComponent<LODGroup>();
            if (oldGroup != null) UnityEngine.Object.DestroyImmediate(oldGroup);

            Mesh baked = BakeMesh(root, spec.Interior, partName);
            if (baked == null || baked.vertexCount == 0)
            {
                problems.Add(partName + ": LOD1 пуст");
                if (baked != null) UnityEngine.Object.DestroyImmediate(baked);
                return 0;
            }
            int triangleCount = baked.triangles.Length / 3;
            Mesh mesh = SaveMeshInPlace(baked, LodOutDir + "/" + partName + "_LOD1.asset");

            var lodGo = new GameObject(LodChildName);
            lodGo.transform.SetParent(root, false);
            lodGo.layer = root.gameObject.layer;
            lodGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            var lodRenderer = lodGo.AddComponent<MeshRenderer>();
            lodRenderer.sharedMaterial = LoadOrCreateMaterial(problems);
            lodRenderer.shadowCastingMode = ShadowCastingMode.On;
            lodRenderer.receiveShadows = true;
            lodRenderer.lightProbeUsage = LightProbeUsage.BlendProbes;

            var lod0 = new List<Renderer>();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.transform.IsChildOf(lodGo.transform)) continue;
                lod0.Add(renderer);
            }

            var group = root.gameObject.AddComponent<LODGroup>();
            group.animateCrossFading = false;
            group.fadeMode = LODFadeMode.None;
            if (spec.Lod == LodKind.Building)
            {
                group.SetLODs(new[]
                {
                    new LOD(Lod0ScreenHeight, lod0.ToArray()),
                    new LOD(Lod1ScreenHeight, new Renderer[] { lodRenderer }),
                    new LOD(0f, new Renderer[0]),
                });
            }
            else
            {
                group.SetLODs(new[]
                {
                    new LOD(Lod0ScreenHeight, lod0.ToArray()),
                    new LOD(0f, new Renderer[] { lodRenderer }),
                });
            }
            group.RecalculateBounds();
            return triangleCount;
        }

        private static Mesh BakeMesh(Transform root, InteriorBox[] interior, string id)
        {
            Matrix4x4 rootInv = root.worldToLocalMatrix;

            var positions = new List<Vector3>(1 << 12);
            var normals = new List<Vector3>(1 << 12);
            var colors = new List<Color32>(1 << 12);
            var surfaces = new List<Vector2>(1 << 12);
            var triangles = new List<int>(1 << 13);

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
                    bool flip = toRoot.determinant < 0f;

                    for (int s = 0; s < subCount; s++)
                    {
                        var material = materials[s];
                        if (material == null) continue;

                        Color32 color;
                        byte cls;
                        Color32 surf;
                        PrimumHlodBaker.Classify(material, out color, out cls, out surf);
                        surf.r = (byte)Mathf.Min(surf.r, 64);
                        surf.g = (byte)Mathf.Min(surf.g, 89);
                        color.a = cls;
                        if (cls == 255) continue;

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
                            int a = indices[t];
                            int c = indices[t + 1];
                            int e = indices[t + 2];

                            Vector3 centroid = toRoot.MultiplyPoint3x4((vertices[a] + vertices[c] + vertices[e]) / 3f);
                            if (IsInsideInterior(centroid, interior)) continue;

                            if (flip)
                            {
                                int swap = c;
                                c = e;
                                e = swap;
                            }

                            triangles.Add(Append(positions, normals, colors, surfaces, remap, a, vertices, sourceNormals, toRoot, color, surf));
                            triangles.Add(Append(positions, normals, colors, surfaces, remap, c, vertices, sourceNormals, toRoot, color, surf));
                            triangles.Add(Append(positions, normals, colors, surfaces, remap, e, vertices, sourceNormals, toRoot, color, surf));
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

        private static bool IsInsideInterior(Vector3 p, InteriorBox[] interior)
        {
            if (interior == null) return false;
            for (int i = 0; i < interior.Length; i++)
            {
                var b = interior[i];
                if (Mathf.Abs(p.x - b.CenterXZ.x) < b.HalfXZ.x &&
                    Mathf.Abs(p.z - b.CenterXZ.z) < b.HalfXZ.y &&
                    p.y > b.YMin && p.y < b.YMax)
                    return true;
            }
            return false;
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
            var material = AssetDatabase.LoadAssetAtPath<Material>(LodMaterialPath);
            if (material != null) return material;

            var shader = Shader.Find(LodShaderName);
            if (shader == null)
            {
                problems.Add("нет шейдера " + LodShaderName);
                return null;
            }
            EnsureFolder(Path.GetDirectoryName(LodMaterialPath)?.Replace('\\', '/'));
            material = new Material(shader) { name = "FRM_HLOD_L1" };
            AssetDatabase.CreateAsset(material, LodMaterialPath);
            AssetDatabase.SaveAssets();
            return material;
        }

        // ------------------------------------------------------------------ проверка

        private sealed class ActualBox
        {
            public Vector3 Center;
            public Vector3 Size;
            public Quaternion Rotation;
            public string Group; // null | COL_ROOF | COL_STAIRS | имя GO
            public bool Used;
        }

        public static bool VerifyPrefab(GameObject prefab, string partName, List<string> problems)
        {
            bool ok = true;
            OptSpec spec;
            if (!Specs.TryGetValue(partName, out spec))
            {
                problems.Add(partName + ": нет OptSpec в FarmPartsOptimizer");
                return false;
            }

            int meshColliders = prefab.GetComponentsInChildren<MeshCollider>(true).Length;
            if (meshColliders > 0)
            {
                problems.Add(partName + ": осталось MeshCollider " + meshColliders + " (нужны только боксы COL)");
                ok = false;
            }

            var col = prefab.transform.Find(ColliderRootName);
            var actual = new List<ActualBox>();
            if (col == null)
            {
                problems.Add(partName + ": нет " + ColliderRootName);
                ok = false;
            }
            else
            {
                foreach (var bc in col.GetComponentsInChildren<BoxCollider>(true))
                    actual.Add(ReadActualBox(bc, col));
            }

            if (col != null && actual.Count != spec.Boxes.Length)
            {
                problems.Add(partName + ": в COL боксов " + actual.Count + ", по таблице ожидалось " + spec.Boxes.Length);
                ok = false;
            }

            foreach (var want in spec.Boxes)
            {
                ActualBox found = null;
                foreach (var got in actual)
                {
                    if (got.Used) continue;
                    if (GroupOf(want) != got.Group) continue;
                    if (!Near(want.Center, got.Center, 0.02f)) continue;
                    if (!Near(want.Size, got.Size, 0.02f)) continue;
                    if (Quaternion.Angle(got.Rotation, Quaternion.Euler(want.EulerDeg)) > 1.0f) continue;
                    found = got;
                    break;
                }
                if (found == null)
                {
                    problems.Add(partName + ": нет бокса по таблице center=" + want.Center + " size=" + want.Size + " euler=" + want.EulerDeg + " name=" + (want.Name ?? "-"));
                    ok = false;
                }
                else found.Used = true;
            }

            bool hasRoofSpec = false;
            foreach (var b in spec.Boxes) if (b.Name == RoofColliderName) { hasRoofSpec = true; break; }
            if (hasRoofSpec && col != null)
            {
                var roofGo = col.Find(RoofColliderName);
                var mod = roofGo != null ? roofGo.GetComponent<NavMeshModifier>() : null;
                if (roofGo == null || mod == null || !mod.ignoreFromBuild)
                {
                    problems.Add(partName + ": нет COL_ROOF с NavMeshModifier.ignoreFromBuild");
                    ok = false;
                }
            }

            foreach (Transform child in prefab.transform)
            {
                if (!child.name.StartsWith("Pivot_", StringComparison.Ordinal)) continue;
                var bc = child.GetComponent<BoxCollider>();
                if (bc == null || bc.isTrigger)
                {
                    problems.Add(partName + "/" + child.name + ": нет не-триггерного BoxCollider створки");
                    ok = false;
                }
            }

            if (col != null && !CheckDoorPoints(prefab, col, actual, partName, problems)) ok = false;
            if (!CheckLod(prefab, spec, partName, problems)) ok = false;
            return ok;
        }

        private static string GroupOf(BoxSpec want)
        {
            if (want.Name == RoofColliderName) return RoofColliderName;
            if (want.Name == StairColliderName) return StairColliderName;
            if (want.EulerDeg != Vector3.zero) return want.Name ?? "";
            return null;
        }

        private static ActualBox ReadActualBox(BoxCollider bc, Transform col)
        {
            var t = bc.transform;
            var a = new ActualBox();
            if (t == col)
            {
                // Плоский бокс на самом COL (center/size коллайдера — в осях корня).
                a.Center = bc.center;
                a.Size = bc.size;
                a.Rotation = Quaternion.identity;
                a.Group = null;
            }
            else if (t.parent == col && t.name == RoofColliderName)
            {
                // Плоский бокс крыши на COL_ROOF GO.
                a.Center = bc.center;
                a.Size = bc.size;
                a.Rotation = Quaternion.identity;
                a.Group = RoofColliderName;
            }
            else
            {
                // Повёрнутый бокс на дочернем GO: центр — localPosition (родители COL/COL_ROOF в нуле).
                a.Center = t.localPosition;
                a.Size = bc.size;
                a.Rotation = t.localRotation;
                a.Group = IsUnderNamed(t, RoofColliderName, col) ? RoofColliderName : t.name;
            }
            return a;
        }

        private static bool IsUnderNamed(Transform t, string name, Transform stop)
        {
            for (var p = t; p != null && p != stop; p = p.parent)
                if (p.name == name) return true;
            return false;
        }

        private static bool Near(Vector3 a, Vector3 b, float tol)
        {
            return Mathf.Abs(a.x - b.x) <= tol && Mathf.Abs(a.y - b.y) <= tol && Mathf.Abs(a.z - b.z) <= tol;
        }

        private static bool CheckDoorPoints(GameObject prefab, Transform col, List<ActualBox> actual, string partName, List<string> problems)
        {
            bool ok = true;
            foreach (var door in prefab.GetComponentsInChildren<DoorController>(true))
            {
                var zone = door.gameObject;
                var bc = zone.GetComponent<BoxCollider>();
                if (bc == null || !bc.isTrigger)
                {
                    problems.Add(partName + "/" + zone.name + ": нет триггерного BoxCollider зоны");
                    ok = false;
                    continue;
                }
                Vector3 point = zone.transform.localPosition + bc.center +
                                new Vector3(0f, -bc.size.y * 0.5f + 1.0f, 0f);
                foreach (var box in actual)
                {
                    Vector3 local = Quaternion.Inverse(box.Rotation) * (point - box.Center);
                    Vector3 half = box.Size * 0.5f;
                    if (Mathf.Abs(local.x) < half.x && Mathf.Abs(local.y) < half.y && Mathf.Abs(local.z) < half.z)
                    {
                        problems.Add(partName + ": проём двери " + zone.name + " перекрыт боксом COL (center " + box.Center + ", size " + box.Size + ")");
                        ok = false;
                        break;
                    }
                }
            }
            return ok;
        }

        private static bool CheckLod(GameObject prefab, OptSpec spec, string partName, List<string> problems)
        {
            bool ok = true;
            var group = prefab.GetComponent<LODGroup>();
            if (group == null)
            {
                problems.Add(partName + ": нет LODGroup");
                return false;
            }
            var lods = group.GetLODs();
            int expectedLevels = spec.Lod == LodKind.Building ? 3 : 2;
            if (lods.Length != expectedLevels)
            {
                problems.Add(partName + ": LOD-уровней " + lods.Length + ", ожидалось " + expectedLevels);
                ok = false;
            }
            else
            {
                if (Mathf.Abs(lods[0].screenRelativeTransitionHeight - Lod0ScreenHeight) > 0.001f)
                {
                    problems.Add(partName + ": порог LOD0 " + lods[0].screenRelativeTransitionHeight + ", ожидался " + Lod0ScreenHeight);
                    ok = false;
                }
                if (spec.Lod == LodKind.Building &&
                    Mathf.Abs(lods[1].screenRelativeTransitionHeight - Lod1ScreenHeight) > 0.001f)
                {
                    problems.Add(partName + ": порог LOD1 " + lods[1].screenRelativeTransitionHeight + ", ожидался " + Lod1ScreenHeight);
                    ok = false;
                }
            }
            if (group.fadeMode != LODFadeMode.None)
            {
                problems.Add(partName + ": fadeMode не None");
                ok = false;
            }

            var lodGo = prefab.transform.Find(LodChildName);
            if (lodGo == null)
            {
                problems.Add(partName + ": нет " + LodChildName);
                return false;
            }
            var filter = lodGo.GetComponent<MeshFilter>();
            var renderer = lodGo.GetComponent<MeshRenderer>();
            if (filter == null || filter.sharedMesh == null || filter.sharedMesh.vertexCount == 0)
            {
                problems.Add(partName + ": у LOD1 нет меша");
                ok = false;
            }
            else if (filter.sharedMesh.subMeshCount != 1)
            {
                problems.Add(partName + ": у LOD1 " + filter.sharedMesh.subMeshCount + " сабмешей");
                ok = false;
            }
            if (renderer == null || renderer.sharedMaterial == null ||
                renderer.sharedMaterial.shader == null ||
                renderer.sharedMaterial.shader.name != LodShaderName)
            {
                problems.Add(partName + ": материал LOD1 не " + LodShaderName);
                ok = false;
            }

            int totalMeshRenderers = prefab.GetComponentsInChildren<MeshRenderer>(true).Length;
            int lod0Count = lods.Length > 0 && lods[0].renderers != null ? lods[0].renderers.Length : 0;
            if (lod0Count != totalMeshRenderers - 1)
            {
                problems.Add(partName + ": в LOD0 рендереров " + lod0Count + ", ожидалось " + (totalMeshRenderers - 1));
                ok = false;
            }
            return ok;
        }

        // ------------------------------------------------------------------ утилиты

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
            var errors = new List<string>();
            foreach (var p in problems)
                if (!p.StartsWith("[ok]")) errors.Add(p);
            Debug.Log("[FarmParts] " + message + "\n" + string.Join("\n", problems.ToArray()));
            if (errors.Count > 0)
                Debug.LogError("[FarmParts] проблем: " + errors.Count);
        }
    }
}
#endif
