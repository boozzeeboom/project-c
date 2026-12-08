// T-STWFILL01: модель плана района, геометрия плана и поиск области-плоскости.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.Editor.StwFill
{
    /// <summary>Дом, поставленный планировщиком. Position/Yaw в локальных осях корня района.</summary>
    public sealed class StwPlacedBuilding
    {
        public StwBuildingDef Def;
        public Vector2 Position;
        public float YawDeg;
        public int Number;
        public string HouseId;
        public float GroundY;
    }

    /// <summary>Плоский четырёхугольник покрытия (проулок, площадка) в осях корня.</summary>
    public sealed class StwAlleyQuad
    {
        public Vector2 A;
        public Vector2 B;
        public Vector2 C;
        public Vector2 D;

        public StwAlleyQuad(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            A = a;
            B = b;
            C = c;
            D = d;
        }
    }

    /// <summary>Квартал: прямоугольник в плане + поставленные дома + внутренние проулки.</summary>
    public sealed class StwQuarterPlan
    {
        public string Id;
        public int Index;
        public Vector2 Center;
        public Vector2 Size;
        public float YawDeg;
        public string Theme;

        public readonly List<StwPlacedBuilding> Buildings = new();
        public readonly List<StwAlleyQuad> Alleys = new();
    }

    /// <summary>Осевая линия улицы для ленты покрытия.</summary>
    public sealed class StwRoadPlan
    {
        public string Name;
        public float Width;
        public bool Closed;

        /// <summary>Проулок: строится материалом проулков, а не улиц.</summary>
        public bool IsAlley;

        public readonly List<Vector2> Points = new();
    }

    /// <summary>Готовый план района: кварталы, улицы, проулки и предупреждения.</summary>
    public sealed class StwCityPlan
    {
        public Vector2 AreaCenter;
        public Vector2 AreaSize;
        public readonly List<StwQuarterPlan> Quarters = new();
        public readonly List<StwRoadPlan> Roads = new();
        public readonly List<StwAlleyQuad> Alleys = new();
        public readonly List<string> Warnings = new();
        public int SkippedBuildings;
    }

    /// <summary>Прямоугольник области-плоскости в осях объекта площади.</summary>
    public static class StwFillArea
    {
        public static bool TryGetRect(GameObject area, out Vector2 center, out Vector2 size, out string error)
        {
            center = Vector2.zero;
            size = Vector2.zero;
            error = string.Empty;

            if (area == null)
            {
                error = "Не задана область: выберите объект-плоскость.";
                return false;
            }

            Vector3 scale = area.transform.lossyScale;
            scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));

            var box = area.GetComponent<BoxCollider>();
            if (box != null)
            {
                center = new Vector2(box.center.x * scale.x, box.center.z * scale.z);
                size = new Vector2(Mathf.Abs(box.size.x * scale.x), Mathf.Abs(box.size.z * scale.z));
            }
            else
            {
                var filter = area.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null)
                {
                    Bounds mb = filter.sharedMesh.bounds;
                    center = new Vector2(mb.center.x * scale.x, mb.center.z * scale.z);
                    size = new Vector2(Mathf.Abs(mb.size.x * scale.x), Mathf.Abs(mb.size.z * scale.z));
                }
                else
                {
                    var renderer = area.GetComponent<Renderer>();
                    if (renderer != null)
                    {
                        Bounds lb = renderer.localBounds;
                        center = new Vector2(lb.center.x * scale.x, lb.center.z * scale.z);
                        size = new Vector2(Mathf.Abs(lb.size.x * scale.x), Mathf.Abs(lb.size.z * scale.z));
                    }
                }
            }

            if (size.x < 8f || size.y < 8f)
            {
                error = "Не удалось прочитать прямоугольник области. Нужен MeshFilter (Plane), BoxCollider или Renderer.";
                return false;
            }

            Vector3 up = area.transform.up;
            if (Vector3.Angle(up, Vector3.up) > 5f)
                error = "Область не горизонтальна — планировщик считает её плоскостью XZ.";

            return true;
        }

        public static bool InsideRect(Vector2 p, Vector2 center, Vector2 size, float margin)
        {
            return Mathf.Abs(p.x - center.x) <= size.x * 0.5f - margin &&
                   Mathf.Abs(p.y - center.y) <= size.y * 0.5f - margin;
        }
    }

    /// <summary>Ориентированный прямоугольник в плане (x,z) с осями локальных X/Z.</summary>
    public readonly struct PlanObb
    {
        public readonly Vector2 Center;
        public readonly Vector2 AxisX;
        public readonly Vector2 AxisZ;
        public readonly float HalfX;
        public readonly float HalfZ;

        private PlanObb(Vector2 center, Vector2 axisX, Vector2 axisZ, float halfX, float halfZ)
        {
            Center = center;
            AxisX = axisX;
            AxisZ = axisZ;
            HalfX = halfX;
            HalfZ = halfZ;
        }

        public static PlanObb Create(Vector2 center, float yawDeg, Vector2 size, float margin = 0f)
        {
            float rad = yawDeg * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);

            return new PlanObb(
                center,
                new Vector2(cos, -sin),
                new Vector2(sin, cos),
                Mathf.Max(0.01f, size.x * 0.5f + margin),
                Mathf.Max(0.01f, size.y * 0.5f + margin));
        }

        public bool Overlaps(PlanObb other)
        {
            Vector2 d = other.Center - Center;

            if (Mathf.Abs(Vector2.Dot(d, AxisX)) > Project(other, AxisX) + HalfX) return false;
            if (Mathf.Abs(Vector2.Dot(d, AxisZ)) > Project(other, AxisZ) + HalfZ) return false;
            if (Mathf.Abs(Vector2.Dot(d, other.AxisX)) > Project(other, other.AxisX) + Project(this, other.AxisX)) return false;
            if (Mathf.Abs(Vector2.Dot(d, other.AxisZ)) > Project(other, other.AxisZ) + Project(this, other.AxisZ)) return false;

            return true;
        }

        private static float Project(PlanObb obb, Vector2 axis)
        {
            return Mathf.Abs(Vector2.Dot(obb.AxisX, axis)) * obb.HalfX +
                   Mathf.Abs(Vector2.Dot(obb.AxisZ, axis)) * obb.HalfZ;
        }

        public void GetCorners(Vector2[] buffer)
        {
            Vector2 ax = AxisX * HalfX;
            Vector2 az = AxisZ * HalfZ;
            buffer[0] = Center - ax - az;
            buffer[1] = Center + ax - az;
            buffer[2] = Center + ax + az;
            buffer[3] = Center - ax + az;
        }
    }

    /// <summary>Пространственный индекс OBB по сетке 16 м — проверка пересечений при плотной застройке.</summary>
    public sealed class PlanObbIndex
    {
        private const float CellSize = 16f;

        private readonly Dictionary<long, List<PlanObb>> _cells = new();
        private readonly Vector2[] _corners = new Vector2[4];

        public int Count { get; private set; }

        public void Add(PlanObb obb)
        {
            obb.GetCorners(_corners);
            float minX = _corners[0].x, maxX = _corners[0].x, minZ = _corners[0].y, maxZ = _corners[0].y;
            for (int i = 1; i < 4; i++)
            {
                minX = Mathf.Min(minX, _corners[i].x);
                maxX = Mathf.Max(maxX, _corners[i].x);
                minZ = Mathf.Min(minZ, _corners[i].y);
                maxZ = Mathf.Max(maxZ, _corners[i].y);
            }

            int x0 = Mathf.FloorToInt(minX / CellSize);
            int x1 = Mathf.FloorToInt(maxX / CellSize);
            int z0 = Mathf.FloorToInt(minZ / CellSize);
            int z1 = Mathf.FloorToInt(maxZ / CellSize);

            for (int x = x0; x <= x1; x++)
            {
                for (int z = z0; z <= z1; z++)
                {
                    long key = ((long)x << 32) | (uint)z;
                    if (!_cells.TryGetValue(key, out List<PlanObb> list))
                    {
                        list = new List<PlanObb>(4);
                        _cells[key] = list;
                    }
                    list.Add(obb);
                }
            }

            Count++;
        }

        public bool Overlaps(PlanObb obb)
        {
            obb.GetCorners(_corners);
            float minX = _corners[0].x, maxX = _corners[0].x, minZ = _corners[0].y, maxZ = _corners[0].y;
            for (int i = 1; i < 4; i++)
            {
                minX = Mathf.Min(minX, _corners[i].x);
                maxX = Mathf.Max(maxX, _corners[i].x);
                minZ = Mathf.Min(minZ, _corners[i].y);
                maxZ = Mathf.Max(maxZ, _corners[i].y);
            }

            int x0 = Mathf.FloorToInt(minX / CellSize);
            int x1 = Mathf.FloorToInt(maxX / CellSize);
            int z0 = Mathf.FloorToInt(minZ / CellSize);
            int z1 = Mathf.FloorToInt(maxZ / CellSize);

            for (int x = x0; x <= x1; x++)
            {
                for (int z = z0; z <= z1; z++)
                {
                    long key = ((long)x << 32) | (uint)z;
                    if (!_cells.TryGetValue(key, out List<PlanObb> list)) continue;

                    for (int i = 0; i < list.Count; i++)
                        if (obb.Overlaps(list[i])) return true;
                }
            }

            return false;
        }
    }

    /// <summary>Детерминированный генератор случайных чисел по seed.</summary>
    public sealed class StwRng
    {
        private readonly System.Random _random;

        public StwRng(int seed)
        {
            _random = new System.Random(seed);
        }

        public float Value => (float)_random.NextDouble();

        public float Range(float min, float max)
        {
            return min + (float)_random.NextDouble() * (max - min);
        }

        public int RangeInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            return _random.Next(minInclusive, maxExclusive);
        }

        public bool Chance(float probability)
        {
            return _random.NextDouble() < probability;
        }

        public T Pick<T>(IList<T> list)
        {
            return list[_random.Next(list.Count)];
        }
    }

    /// <summary>Плоская математика плана: оси поворота Unity Y, полилинии.</summary>
    public static class StwPlanMath
    {
        public static Vector2 AxisX(float yawDeg)
        {
            float rad = yawDeg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(rad), -Mathf.Sin(rad));
        }

        public static Vector2 AxisZ(float yawDeg)
        {
            float rad = yawDeg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
        }

        /// <summary>Yaw объекта, у которого локальный +Z смотрит в direction.</summary>
        public static float YawFromForward(Vector2 direction)
        {
            return Mathf.Atan2(direction.x, direction.y) * Mathf.Rad2Deg;
        }

        public static Vector2 LocalToPlan(StwQuarterPlan quarter, float localX, float localZ)
        {
            return quarter.Center + AxisX(quarter.YawDeg) * localX + AxisZ(quarter.YawDeg) * localZ;
        }

        public static float PolylineLength(IList<Vector2> points, bool closed)
        {
            if (points == null || points.Count < 2) return 0f;

            float total = 0f;
            for (int i = 0; i < points.Count - 1; i++) total += Vector2.Distance(points[i], points[i + 1]);
            if (closed) total += Vector2.Distance(points[points.Count - 1], points[0]);
            return total;
        }

        /// <summary>Точка и касательная на погонном метре полилинии.</summary>
        public static void SamplePolyline(IList<Vector2> points, bool closed, float distance,
                                          out Vector2 position, out Vector2 tangent)
        {
            position = points != null && points.Count > 0 ? points[0] : Vector2.zero;
            tangent = Vector2.up;

            if (points == null || points.Count < 2) return;

            float remaining = Mathf.Max(0f, distance);
            int count = points.Count;
            int segments = closed ? count : count - 1;

            for (int i = 0; i < segments; i++)
            {
                Vector2 a = points[i];
                Vector2 b = points[(i + 1) % count];
                Vector2 delta = b - a;
                float length = delta.magnitude;
                if (length < 1e-5f) continue;

                if (remaining <= length || i == segments - 1)
                {
                    float t = Mathf.Clamp01(remaining / length);
                    position = Vector2.Lerp(a, b, t);
                    tangent = delta / length;
                    return;
                }

                remaining -= length;
            }
        }

        public static Vector2 Perpendicular(Vector2 tangent)
        {
            return new Vector2(-tangent.y, tangent.x);
        }

        public static bool TryGetThemeCategory(string theme, out string category)
        {
            category = theme;
            switch (theme)
            {
                case "Production":
                    category = "Production";
                    return true;
                case "Residential":
                case "Trade":
                case "Metalworks":
                case "Infrastructure":
                case "Civic":
                    return true;
                default:
                    return false;
            }
        }

        public static bool CategoryMatchesTheme(string category, string theme)
        {
            if (theme == "Production") return category == "Production" || category == "Metalworks";
            return category == theme;
        }
    }
}
