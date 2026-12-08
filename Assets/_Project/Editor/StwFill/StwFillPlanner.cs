// T-STWFILL01: планировщик плотных кварталов Steamworks.
//
// Схема: улицы 4-6 м образуют сетку/полосы/кольца, квартал — прямоугольник
// (ширина вдоль улицы, глубина — два ряда домов + проулок 2 м). Дома ставятся
// рядами: крайние ряды фасадом к улице, внутренние — к проулку.

using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.Editor.StwFill
{
    public static class StwFillPlanner
    {
        private const int MaxStreetLines = 48;
        private const int MaxIterations = 24;

        public static StwCityPlan Build(StwFillSettings s, List<StwBuildingDef> catalog)
        {
            var plan = new StwCityPlan();

            if (!StwFillArea.TryGetRect(s.area, out Vector2 areaCenter, out Vector2 areaSize, out string areaError))
            {
                plan.Warnings.Add(areaError);
                return plan;
            }

            if (!string.IsNullOrEmpty(areaError))
                plan.Warnings.Add(areaError);

            if (catalog == null || catalog.Count == 0)
            {
                plan.Warnings.Add("Каталог домов пуст — проверьте папку каталога.");
                return plan;
            }

            plan.AreaCenter = areaCenter;
            plan.AreaSize = areaSize;

            var rng = new StwRng(s.seed);
            var quarterIndex = new PlanObbIndex();

            switch (s.style)
            {
                case StwFillStyle.StraightGrid:
                    LayoutGrid(s, rng, areaCenter, areaSize, plan.Quarters, plan.Roads, quarterIndex, plan.Warnings);
                    break;

                case StwFillStyle.WindingBands:
                    LayoutWinding(s, rng, areaCenter, areaSize, plan, quarterIndex);
                    break;

                case StwFillStyle.RingDistrict:
                    LayoutRing(s, rng, areaCenter, areaSize, plan, quarterIndex);
                    break;

                case StwFillStyle.Mixed:
                    LayoutMixed(s, rng, areaCenter, areaSize, plan, quarterIndex);
                    break;
            }

            var buildingIndex = new PlanObbIndex();
            int budget = s.maxBuildings;
            bool limitHit = false;

            for (int i = 0; i < plan.Quarters.Count; i++)
            {
                if (budget <= 0)
                {
                    limitHit = true;
                    break;
                }

                FillBlock(s, rng, catalog, plan.Quarters[i], buildingIndex, ref budget, ref limitHit);
            }

            if (limitHit)
                plan.Warnings.Add($"Достигнут лимит домов {s.maxBuildings} — часть кварталов осталась пустой.");

            plan.Quarters.RemoveAll(q => q.Buildings.Count == 0);
            AssignNumbers(s, plan);
            return plan;
        }

        // ============================================================
        // Сетка
        // ============================================================

        private static void LayoutGrid(StwFillSettings s, StwRng rng, Vector2 areaCenter, Vector2 areaSize,
                                       List<StwQuarterPlan> quarters, List<StwRoadPlan> roads,
                                       PlanObbIndex quarterIndex, List<string> warnings)
        {
            float yaw = s.gridYaw;
            Vector2 axisX = StwPlanMath.AxisX(yaw);
            Vector2 axisZ = StwPlanMath.AxisZ(yaw);

            float halfU = Mathf.Abs(axisX.x) * areaSize.x * 0.5f + Mathf.Abs(axisX.y) * areaSize.y * 0.5f;
            float halfV = Mathf.Abs(axisZ.x) * areaSize.x * 0.5f + Mathf.Abs(axisZ.y) * areaSize.y * 0.5f;

            float perimeter = Mathf.Clamp(s.perimeterStreetWidth, 2f, Mathf.Max(2f, Mathf.Min(halfU, halfV) * 0.4f));
            float insetU = halfU - perimeter;
            float insetV = halfV - perimeter;

            if (insetU < 8f || insetV < 8f)
            {
                warnings.Add("Область слишком мала для сетки кварталов.");
                return;
            }

            var streetU = new float[MaxStreetLines];
            var streetV = new float[MaxStreetLines];
            for (int i = 0; i < MaxStreetLines; i++)
            {
                streetU[i] = rng.Range(s.streetWidthMin, s.streetWidthMax);
                streetV[i] = rng.Range(s.streetWidthMin, s.streetWidthMax);
            }

            int columns = FitCount(2f * insetU, s.AverageBlockWidth, s.blockWidthMin, s.blockWidthMax,
                                   streetU, s.AverageStreetWidth);
            int rows = FitCount(2f * insetV, s.AverageBlockDepth, s.blockDepthMin, s.blockDepthMax,
                                streetV, s.AverageStreetWidth);

            float blockWidth = BlockSize(2f * insetU, columns, streetU);
            float blockDepth = BlockSize(2f * insetV, rows, streetV);

            if (blockWidth < 10f || blockDepth < 10f)
            {
                warnings.Add("Кварталы сетки получились меньше 10 м — увеличьте область.");
                return;
            }

            var centersU = new float[columns];
            float cursorU = -insetU;
            for (int i = 0; i < columns; i++)
            {
                centersU[i] = cursorU + blockWidth * 0.5f;
                cursorU += blockWidth;
                if (i < columns - 1) cursorU += streetU[i];
            }

            var centersV = new float[rows];
            float cursorV = -insetV;
            for (int j = 0; j < rows; j++)
            {
                centersV[j] = cursorV + blockDepth * 0.5f;
                cursorV += blockDepth;
                if (j < rows - 1) cursorV += streetV[j];
            }

            for (int i = 0; i < columns; i++)
            {
                for (int j = 0; j < rows; j++)
                {
                    Vector2 center = areaCenter + axisX * centersU[i] + axisZ * centersV[j];
                    var quarter = new StwQuarterPlan
                    {
                        Center = center,
                        Size = new Vector2(blockWidth, blockDepth),
                        YawDeg = yaw,
                        Theme = PickTheme(s, rng)
                    };

                    AddQuarter(quarter, areaCenter, areaSize, quarterIndex, quarters);
                }
            }

            float perimeterU = insetU + perimeter * 0.5f;
            float perimeterV = insetV + perimeter * 0.5f;
            var ring = new StwRoadPlan { Name = "perimeter", Width = perimeter, Closed = true };
            ring.Points.Add(areaCenter + axisX * -perimeterU + axisZ * -perimeterV);
            ring.Points.Add(areaCenter + axisX * perimeterU + axisZ * -perimeterV);
            ring.Points.Add(areaCenter + axisX * perimeterU + axisZ * perimeterV);
            ring.Points.Add(areaCenter + axisX * -perimeterU + axisZ * perimeterV);
            roads.Add(ring);

            for (int i = 0; i < columns - 1; i++)
            {
                float boundary = -insetU + (i + 1) * blockWidth;
                for (int k = 0; k < i; k++) boundary += streetU[k];
                float centerU = boundary + streetU[i] * 0.5f;

                var road = new StwRoadPlan
                {
                    Name = $"street_u_{i:00}",
                    Width = streetU[i],
                    Closed = false
                };
                road.Points.Add(areaCenter + axisX * centerU + axisZ * -insetV);
                road.Points.Add(areaCenter + axisX * centerU + axisZ * insetV);
                roads.Add(road);
            }

            for (int j = 0; j < rows - 1; j++)
            {
                float boundary = -insetV + (j + 1) * blockDepth;
                for (int k = 0; k < j; k++) boundary += streetV[k];
                float centerV = boundary + streetV[j] * 0.5f;

                var road = new StwRoadPlan
                {
                    Name = $"street_v_{j:00}",
                    Width = streetV[j],
                    Closed = false
                };
                road.Points.Add(areaCenter + axisX * -insetU + axisZ * centerV);
                road.Points.Add(areaCenter + axisX * insetU + axisZ * centerV);
                roads.Add(road);
            }
        }

        private static int FitCount(float usable, float target, float minSize, float maxSize,
                                    float[] widths, float averageStreet)
        {
            int count = Mathf.Clamp(Mathf.RoundToInt((usable + averageStreet) / (target + averageStreet)), 1, MaxStreetLines - 8);
            for (int iter = 0; iter < MaxIterations; iter++)
            {
                float size = BlockSize(usable, count, widths);
                if (size < minSize * 0.85f && count > 1)
                {
                    count--;
                    continue;
                }

                if (size > maxSize * 1.2f && count < MaxStreetLines - 8)
                {
                    count++;
                    continue;
                }

                break;
            }

            return count;
        }

        private static float BlockSize(float usable, int count, float[] widths)
        {
            float streets = 0f;
            for (int i = 0; i < count - 1 && i < widths.Length; i++) streets += widths[i];
            return (usable - streets) / Mathf.Max(1, count);
        }

        // ============================================================
        // Извилистые полосы
        // ============================================================

        private static void LayoutWinding(StwFillSettings s, StwRng rng, Vector2 areaCenter, Vector2 areaSize,
                                          StwCityPlan plan, PlanObbIndex quarterIndex)
        {
            Vector2 axisX = StwPlanMath.AxisX(s.gridYaw);
            Vector2 axisZ = StwPlanMath.AxisZ(s.gridYaw);

            float halfU = Mathf.Abs(axisX.x) * areaSize.x * 0.5f + Mathf.Abs(axisX.y) * areaSize.y * 0.5f;
            float halfV = Mathf.Abs(axisZ.x) * areaSize.x * 0.5f + Mathf.Abs(axisZ.y) * areaSize.y * 0.5f;

            bool longIsU = halfU >= halfV;
            Vector2 along = longIsU ? axisX : axisZ;
            Vector2 across = longIsU ? axisZ : axisX;
            float lengthHalf = (longIsU ? halfU : halfV) - s.perimeterStreetWidth;
            float widthHalf = (longIsU ? halfV : halfU) - s.perimeterStreetWidth;

            if (lengthHalf < 16f || widthHalf < 16f)
            {
                plan.Warnings.Add("Область слишком мала для извилистых улиц.");
                return;
            }

            // Пологая длинная волна: на короткой крутой дуге 30–40-метровые кварталы наползают.
            float wavelength = rng.Range(150f, 240f);
            float amplitude = Mathf.Clamp(s.windingAmplitude, 0f,
                Mathf.Max(0f, Mathf.Min(widthHalf * 0.35f, wavelength * 0.055f)));
            float phase = rng.Range(0f, Mathf.PI * 2f);

            float edge = -widthHalf;
            float depthLeft = rng.Range(s.blockDepthMin, s.blockDepthMax);
            float streetWidth = rng.Range(s.streetWidthMin, s.streetWidthMax);
            float streetCenter = edge + depthLeft + s.setback + streetWidth * 0.5f;

            for (int guard = 0; guard < 24; guard++)
            {
                if (streetCenter + streetWidth * 0.5f > widthHalf - 2f) break;

                List<Vector2> spine = BuildSpine(areaCenter, along, across, lengthHalf, streetCenter,
                                                 amplitude, wavelength, phase, widthHalf);

                PlaceBand(s, rng, spine, streetWidth, across, -1, depthLeft, areaCenter, areaSize, quarterIndex, plan);

                var road = new StwRoadPlan
                {
                    Name = $"winding_{guard:00}",
                    Width = streetWidth,
                    Closed = false
                };
                road.Points.AddRange(spine);
                plan.Roads.Add(road);

                float depthRight = rng.Range(s.blockDepthMin, s.blockDepthMax);
                bool fitsRight = streetCenter + streetWidth * 0.5f + s.setback + depthRight + s.alleyWidth <= widthHalf - 2f;
                if (!fitsRight) break;

                PlaceBand(s, rng, spine, streetWidth, across, +1, depthRight, areaCenter, areaSize, quarterIndex, plan);

                // Проулок между тылами соседних полос.
                float alleyOffset = streetWidth * 0.5f + s.setback + depthRight + s.alleyWidth * 0.5f;
                List<Vector2> alley = OffsetSpine(spine, across, +1, alleyOffset);
                var alleyRoad = new StwRoadPlan
                {
                    Name = $"winding_alley_{guard:00}",
                    Width = s.alleyWidth,
                    Closed = false,
                    IsAlley = true
                };
                alleyRoad.Points.AddRange(alley);
                plan.Roads.Add(alleyRoad);

                edge = streetCenter + streetWidth * 0.5f + s.setback + depthRight + s.alleyWidth;
                depthLeft = rng.Range(s.blockDepthMin, s.blockDepthMax);
                streetWidth = rng.Range(s.streetWidthMin, s.streetWidthMax);
                streetCenter = edge + depthLeft + s.setback + streetWidth * 0.5f;
            }
        }

        private static List<Vector2> BuildSpine(Vector2 areaCenter, Vector2 along, Vector2 across,
                                                float lengthHalf, float acrossOffset, float amplitude,
                                                float wavelength, float phase, float widthHalf)
        {
            int steps = Mathf.Clamp(Mathf.CeilToInt(2f * lengthHalf / 4f), 8, 200);
            var points = new List<Vector2>(steps + 1);

            for (int i = 0; i <= steps; i++)
            {
                float u = -lengthHalf + 2f * lengthHalf * i / steps;
                float t = (float)i / steps;
                // Max(0, sin): на t=1 sin(pi) приходит как -1e-7, а pow(отрицательного, 0.7f) даёт NaN.
                float window = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Clamp01(t))), 0.7f);
                float v = acrossOffset + amplitude * Mathf.Sin(2f * Mathf.PI * u / wavelength + phase) * window;
                v = Mathf.Clamp(v, -widthHalf + 3f, widthHalf - 3f);

                Vector2 point = areaCenter + along * u + across * v;
                if (float.IsFinite(point.x) && float.IsFinite(point.y)) points.Add(point);
            }

            return points;
        }

        private static List<Vector2> OffsetSpine(List<Vector2> spine, Vector2 across, int side, float offset)
        {
            var result = new List<Vector2>(spine.Count);

            for (int i = 0; i < spine.Count; i++)
            {
                Vector2 tangent;
                if (i == 0) tangent = (spine[1] - spine[0]).normalized;
                else if (i == spine.Count - 1) tangent = (spine[i] - spine[i - 1]).normalized;
                else tangent = (spine[i + 1] - spine[i - 1]).normalized;

                Vector2 normal = StwPlanMath.Perpendicular(tangent);
                if (Vector2.Dot(normal, across) < 0f) normal = -normal;
                result.Add(spine[i] + normal * (side * offset));
            }

            return result;
        }

        /// <summary>Полоса кварталов вдоль улицы: side=-1/+1 — сторона, куда смотрит ряд.</summary>
        private static void PlaceBand(StwFillSettings s, StwRng rng, List<Vector2> spine, float streetWidth,
                                      Vector2 across, int side, float depth, Vector2 areaCenter, Vector2 areaSize,
                                      PlanObbIndex quarterIndex, StwCityPlan plan,
                                      List<StwRoadPlan> avoidRoads = null)
        {
            // Цепочка идёт по собственной линии полосы: на изгибе шаг по осевой улицы
            // сжимал/растягивал кварталы и они наползали друг на друга.
            List<Vector2> bandLine = OffsetSpine(spine, across, side,
                streetWidth * 0.5f + s.setback + depth * 0.5f);

            float total = StwPlanMath.PolylineLength(bandLine, false);
            if (!float.IsFinite(total) || total < 12f || depth < 6f) return;

            float cursor = 0f;
            int guard = 0;

            while (cursor + 8f < total && guard++ < 400)
            {
                float width = rng.Range(s.blockWidthMin, s.blockWidthMax);
                if (cursor + width > total) width = total - cursor;
                if (width < 10f) break;

                StwQuarterPlan placed = null;
                float placedWidth = width;

                // На крутом изгибе длинный квартал упирается в соседнюю полосу — пробуем укоротить.
                for (int attempt = 0; attempt < 3 && placed == null; attempt++)
                {
                    float candidateWidth = attempt == 0 ? width : width * (attempt == 1 ? 0.72f : 0.5f);
                    if (candidateWidth < 9f) break;

                    float mid = cursor + candidateWidth * 0.5f;
                    StwPlanMath.SamplePolyline(bandLine, false, mid, out Vector2 point, out Vector2 tangent);

                    Vector2 normal = StwPlanMath.Perpendicular(tangent);
                    if (Vector2.Dot(normal, across) < 0f) normal = -normal;
                    Vector2 blockZ = normal * side;
                    float yaw = StwPlanMath.YawFromForward(blockZ);

                    var quarter = new StwQuarterPlan
                    {
                        Center = point,
                        Size = new Vector2(candidateWidth, depth),
                        YawDeg = yaw,
                        Theme = PickTheme(s, rng)
                    };

                    if (HitsRoads(quarter, avoidRoads)) continue;
                    if (!AddQuarter(quarter, areaCenter, areaSize, quarterIndex, plan.Quarters)) continue;
                    placed = quarter;
                    placedWidth = candidateWidth;
                }

                if (placed == null)
                {
                    cursor += Mathf.Max(8f, width * 0.5f);
                    continue;
                }

                // Поперечный проулок в разрыве цепочки: от улицы к тылу.
                {
                    Vector2 axisX = StwPlanMath.AxisX(placed.YawDeg);
                    Vector2 axisZ = StwPlanMath.AxisZ(placed.YawDeg);
                    Vector2 front = placed.Center - axisZ * (depth * 0.5f);
                    Vector2 back = placed.Center + axisZ * (depth * 0.5f);
                    Vector2 shift = axisX * (placedWidth * 0.5f);
                    Vector2 a = front + shift;
                    Vector2 b = front + shift + axisX * s.alleyWidth;
                    Vector2 c = back + shift + axisX * s.alleyWidth;
                    Vector2 d = back + shift;

                    if (QuadInside(areaCenter, areaSize, 0.1f, a, b, c, d))
                        plan.Alleys.Add(new StwAlleyQuad(a, b, c, d));
                }

                cursor += placedWidth + s.alleyWidth;
            }
        }

        // ============================================================
        // Кольцевой район
        // ============================================================

        private static void LayoutRing(StwFillSettings s, StwRng rng, Vector2 areaCenter, Vector2 areaSize,
                                       StwCityPlan plan, PlanObbIndex quarterIndex)
        {
            float maxRadius = Mathf.Min(areaSize.x, areaSize.y) * 0.5f - s.perimeterStreetWidth;
            if (maxRadius < 24f)
            {
                plan.Warnings.Add("Область слишком мала для кольцевого района.");
                return;
            }

            float plazaRadius = Mathf.Clamp(maxRadius * 0.16f, 8f, 20f);
            float plazaStreet = rng.Range(s.streetWidthMin, s.streetWidthMax);

            AddCircleRoad(plan.Roads, areaCenter, plazaRadius, plazaStreet, "ring_plaza");

            var bands = new List<Vector3>();
            float edge = plazaRadius + plazaStreet * 0.5f;

            for (int guard = 0; guard < 12; guard++)
            {
                float depth = rng.Range(s.blockDepthMin, s.blockDepthMax);
                float maxDepth = maxRadius - s.perimeterStreetWidth - 2f - edge;
                if (maxDepth < 12f) break;
                if (depth > maxDepth) depth = maxDepth;

                bands.Add(new Vector3(edge, edge + depth, depth));

                float ringWidth = rng.Range(s.streetWidthMin, s.streetWidthMax);
                float ringRadius = edge + depth + ringWidth * 0.5f;
                if (ringRadius + ringWidth * 0.5f > maxRadius - 2f) break;

                AddCircleRoad(plan.Roads, areaCenter, ringRadius, ringWidth, $"ring_{guard:00}");
                edge = ringRadius + ringWidth * 0.5f;
            }

            if (bands.Count == 0)
            {
                float depth = Mathf.Min(s.blockDepthMin, maxRadius - edge - s.perimeterStreetWidth - 4f);
                if (depth < 10f)
                {
                    plan.Warnings.Add("Кольцевой район не вмещает ни одной полосы кварталов.");
                    return;
                }
                bands.Add(new Vector3(edge, edge + depth, depth));
            }

            AddCircleRoad(plan.Roads, areaCenter, maxRadius - s.perimeterStreetWidth * 0.5f,
                          s.perimeterStreetWidth, "ring_perimeter");

            int radialCount = Mathf.Clamp(s.radialStreetCount, 2, 12);
            float radialWidth = s.AverageStreetWidth;
            float innerStart = plazaRadius + plazaStreet * 0.5f;
            float outerEnd = maxRadius - s.perimeterStreetWidth * 0.5f;
            for (int i = 0; i < radialCount && outerEnd > innerStart + 2f; i++)
            {
                float angle = 2f * Mathf.PI * i / radialCount;
                Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var road = new StwRoadPlan { Name = $"radial_{i:00}", Width = radialWidth, Closed = false };
                road.Points.Add(areaCenter + dir * innerStart);
                road.Points.Add(areaCenter + dir * outerEnd);
                plan.Roads.Add(road);
            }

            // Кольцо режем мельче сетки: дуга короче, иначе на полосу приходится 1–2 огромных квартала.
            float targetWidth = Mathf.Clamp(s.blockWidthMin * 0.85f, 18f, 30f);

            for (int b = 0; b < bands.Count; b++)
            {
                float inner = bands[b].x;
                float outer = bands[b].y;
                float depth = bands[b].z;
                float radiusMid = (inner + outer) * 0.5f;
                float angleGap = (radialWidth * 0.5f + s.setback + 0.4f) / radiusMid;

                for (int k = 0; k < radialCount; k++)
                {
                    float a0 = 2f * Mathf.PI * k / radialCount;
                    float a1 = 2f * Mathf.PI * (k + 1) / radialCount;
                    float usableAngle = a1 - a0 - 2f * angleGap;
                    float usableArc = usableAngle * radiusMid;
                    if (usableArc < 12f) continue;

                    int count = Mathf.Max(1, Mathf.FloorToInt(usableArc / Mathf.Max(10f, targetWidth)));
                    float stepAngle = usableAngle / count;

                    for (int j = 0; j < count; j++)
                    {
                        float angle = a0 + angleGap + stepAngle * (j + 0.5f);
                        // Прямоугольник не должен залезать внутренними углами в соседний сектор:
                        // половина ширины <= r_внутр * tan(полшага).
                        float maxWidthAtInner = 2f * Mathf.Max(1f, inner) * Mathf.Tan(stepAngle * 0.5f) * 0.95f;
                        float width = Mathf.Min(stepAngle * radiusMid - s.alleyWidth, maxWidthAtInner);
                        if (width < 10f) continue;

                        Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                        Vector2 center = areaCenter + dir * radiusMid;
                        float yaw = StwPlanMath.YawFromForward(dir);

                        var quarter = new StwQuarterPlan
                        {
                            Center = center,
                            Size = new Vector2(width, depth),
                            YawDeg = yaw,
                            Theme = PickTheme(s, rng)
                        };

                        AddQuarter(quarter, areaCenter, areaSize, quarterIndex, plan.Quarters);

                        if (j < count - 1)
                        {
                            float gapAngle = angle + stepAngle * 0.5f;
                            AddRadialAlley(plan.Alleys, areaCenter, areaSize, inner, outer, gapAngle, s.alleyWidth);
                        }
                    }
                }
            }
        }

        private static void AddCircleRoad(List<StwRoadPlan> roads, Vector2 center, float radius, float width, string name)
        {
            const int segments = 96;
            var road = new StwRoadPlan { Name = name, Width = width, Closed = true };
            for (int i = 0; i < segments; i++)
            {
                float angle = 2f * Mathf.PI * i / segments;
                road.Points.Add(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
            }
            roads.Add(road);
        }

        private static void AddRadialAlley(List<StwAlleyQuad> alleys, Vector2 center, Vector2 areaSize,
                                           float innerRadius, float outerRadius, float angle, float width)
        {
            float half = width * 0.5f / Mathf.Max(1f, (innerRadius + outerRadius) * 0.5f);
            float a0 = angle - half;
            float a1 = angle + half;
            float r0 = innerRadius + 0.2f;
            float r1 = outerRadius - 0.2f;

            Vector2 p00 = center + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r0;
            Vector2 p01 = center + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r0;
            Vector2 p11 = center + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r1;
            Vector2 p10 = center + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r1;

            if (QuadInside(center, areaSize, 0.1f, p00, p01, p11, p10))
                alleys.Add(new StwAlleyQuad(p00, p01, p11, p10));
        }

        // ============================================================
        // Смешанный: сетка + извилистая авеню
        // ============================================================

        private static void LayoutMixed(StwFillSettings s, StwRng rng, Vector2 areaCenter, Vector2 areaSize,
                                        StwCityPlan plan, PlanObbIndex quarterIndex)
        {
            var gridQuarters = new List<StwQuarterPlan>();
            var gridRoads = new List<StwRoadPlan>();
            var gridIndex = new PlanObbIndex();

            LayoutGrid(s, rng, areaCenter, areaSize, gridQuarters, gridRoads, gridIndex, plan.Warnings);

            Vector2 axisX = StwPlanMath.AxisX(s.gridYaw);
            Vector2 axisZ = StwPlanMath.AxisZ(s.gridYaw);
            float halfU = Mathf.Abs(axisX.x) * areaSize.x * 0.5f + Mathf.Abs(axisX.y) * areaSize.y * 0.5f;
            float halfV = Mathf.Abs(axisZ.x) * areaSize.x * 0.5f + Mathf.Abs(axisZ.y) * areaSize.y * 0.5f;

            bool longIsU = halfU >= halfV;
            Vector2 along = longIsU ? axisX : axisZ;
            Vector2 across = longIsU ? axisZ : axisX;
            float lengthHalf = (longIsU ? halfU : halfV) - s.perimeterStreetWidth;
            float widthHalf = (longIsU ? halfV : halfU) - s.perimeterStreetWidth;

            if (lengthHalf < 20f || widthHalf < 24f)
            {
                for (int i = 0; i < gridQuarters.Count; i++) plan.Quarters.Add(gridQuarters[i]);
                plan.Roads.AddRange(gridRoads);
                plan.Warnings.Add("Для смешанного стиля область мала — построена обычная сетка.");
                return;
            }

            float avenueWidth = rng.Range(s.streetWidthMax, s.streetWidthMax + 2f);
            float wavelength = rng.Range(150f, 240f);
            float amplitude = Mathf.Clamp(s.windingAmplitude, 0f,
                Mathf.Max(0f, Mathf.Min(widthHalf * 0.3f, wavelength * 0.055f)));
            float phase = rng.Range(0f, Mathf.PI * 2f);
            float avenueOffset = rng.Range(-0.15f, 0.15f) * widthHalf;

            List<Vector2> avenue = BuildSpine(areaCenter, along, across, lengthHalf, avenueOffset,
                                              amplitude, wavelength, phase, widthHalf);
            float corridorHalf = s.AverageBlockDepth + avenueWidth * 0.5f + s.setback + 1.5f;

            for (int i = 0; i < gridQuarters.Count; i++)
            {
                if (QuarterTouchesCorridor(gridQuarters[i], avenue, corridorHalf)) continue;
                plan.Quarters.Add(gridQuarters[i]);
                quarterIndex.Add(PlanObb.Create(gridQuarters[i].Center, gridQuarters[i].YawDeg, gridQuarters[i].Size, 0.02f));
            }

            plan.Roads.AddRange(gridRoads);

            var avenueRoad = new StwRoadPlan { Name = "avenue", Width = avenueWidth, Closed = false };
            avenueRoad.Points.AddRange(avenue);
            plan.Roads.Add(avenueRoad);

            float depthLeft = rng.Range(s.blockDepthMin, Mathf.Max(s.blockDepthMin, s.AverageBlockDepth));
            float depthRight = rng.Range(s.blockDepthMin, Mathf.Max(s.blockDepthMin, s.AverageBlockDepth));
            PlaceBand(s, rng, avenue, avenueWidth, across, -1, depthLeft, areaCenter, areaSize, quarterIndex, plan, gridRoads);
            PlaceBand(s, rng, avenue, avenueWidth, across, +1, depthRight, areaCenter, areaSize, quarterIndex, plan, gridRoads);
        }

        /// <summary>Не ставить квартал на поперечную улицу (актуально для Mixed: авеню пересекает сетку).</summary>
        private static bool HitsRoads(StwQuarterPlan quarter, List<StwRoadPlan> roads)
        {
            if (roads == null || roads.Count == 0) return false;

            PlanObb obb = PlanObb.Create(quarter.Center, quarter.YawDeg, quarter.Size, 0.3f);

            for (int r = 0; r < roads.Count; r++)
            {
                StwRoadPlan road = roads[r];
                float total = StwPlanMath.PolylineLength(road.Points, road.Closed);
                if (total < 1f) continue;

                float half = road.Width * 0.5f + 0.4f;
                int samples = Mathf.Clamp(Mathf.CeilToInt(total / 3f), 2, 240);

                for (int i = 0; i <= samples; i++)
                {
                    StwPlanMath.SamplePolyline(road.Points, road.Closed, total * i / samples,
                                               out Vector2 point, out _);
                    Vector2 local = point - obb.Center;

                    if (Mathf.Abs(Vector2.Dot(local, obb.AxisX)) <= obb.HalfX + half &&
                        Mathf.Abs(Vector2.Dot(local, obb.AxisZ)) <= obb.HalfZ + half)
                        return true;
                }
            }

            return false;
        }

        private static bool QuarterTouchesCorridor(StwQuarterPlan quarter, List<Vector2> corridor, float halfWidth)
        {
            PlanObb obb = PlanObb.Create(quarter.Center, quarter.YawDeg, quarter.Size, halfWidth);
            float total = StwPlanMath.PolylineLength(corridor, false);
            int samples = Mathf.Clamp(Mathf.CeilToInt(total / 2f), 2, 600);

            for (int i = 0; i <= samples; i++)
            {
                StwPlanMath.SamplePolyline(corridor, false, total * i / samples, out Vector2 p, out _);
                Vector2 local = p - obb.Center;
                if (Mathf.Abs(Vector2.Dot(local, obb.AxisX)) <= obb.HalfX &&
                    Mathf.Abs(Vector2.Dot(local, obb.AxisZ)) <= obb.HalfZ)
                    return true;
            }

            return false;
        }

        // ============================================================
        // Заполнение квартала домами
        // ============================================================

        private static void FillBlock(StwFillSettings s, StwRng rng, List<StwBuildingDef> catalog,
                                      StwQuarterPlan quarter, PlanObbIndex buildingIndex,
                                      ref int budget, ref bool limitHit)
        {
            float usableDepth = quarter.Size.y - 2f * s.setback;
            float usableWidth = quarter.Size.x - 2f * s.blockSideMargin;

            if (usableDepth < s.buildingDepthMin || usableWidth < 6f) return;

            var rowDepths = new List<float>(4);
            float usedDepth = 0f;

            for (int attempt = 0; attempt < 24 && rowDepths.Count < s.maxRowsPerBlock; attempt++)
            {
                float depth = rng.Range(s.buildingDepthMin, s.buildingDepthMax);
                float add = rowDepths.Count == 0 ? depth : s.alleyWidth + depth;

                if (usedDepth + add <= usableDepth + 0.01f)
                {
                    rowDepths.Add(depth);
                    usedDepth += add;
                }
                else
                {
                    break;
                }
            }

            if (rowDepths.Count < s.minRowsPerBlock)
            {
                float single = Mathf.Min(usableDepth, s.buildingDepthMax);
                if (single < s.buildingDepthMin) return;
                rowDepths.Clear();
                rowDepths.Add(single);
                usedDepth = single;
            }

            float cursorZ = -usedDepth * 0.5f;

            for (int row = 0; row < rowDepths.Count; row++)
            {
                float rowDepth = rowDepths[row];
                bool lastRow = row == rowDepths.Count - 1;
                bool outerRow = row == 0 || (lastRow && rowDepths.Count > 1);
                int facadeSign = lastRow && rowDepths.Count > 1 ? 1 : -1;
                float facadeZ = facadeSign < 0 ? cursorZ : cursorZ + rowDepth;

                float cursorX = -usableWidth * 0.5f;
                float endX = usableWidth * 0.5f;
                bool first = true;
                int guard = 0;

                while (endX - cursorX > 6f && guard++ < 40)
                {
                    if (budget <= 0)
                    {
                        limitHit = true;
                        return;
                    }

                    float gap = first ? 0f : rng.Range(s.buildingGapMin, s.buildingGapMax);
                    float maxWidth = endX - cursorX - gap;
                    if (maxWidth < 6f) break;

                    string theme = outerRow ? quarter.Theme : "Residential";
                    StwBuildingDef def = PickBuilding(s, rng, catalog, theme, maxWidth, rowDepth, outerRow);
                    if (def == null) break;

                    first = false;
                    cursorX += gap;
                    float localX = cursorX + def.Width * 0.5f;
                    float localZ = facadeSign < 0
                        ? facadeZ + def.Depth * 0.5f
                        : facadeZ - def.Depth * 0.5f;

                    Vector2 position = StwPlanMath.LocalToPlan(quarter, localX, localZ);
                    float yaw = quarter.YawDeg + (facadeSign < 0 ? 180f : 0f);
                    PlanObb obb = PlanObb.Create(position, yaw, def.Footprint, 0.12f);

                    if (buildingIndex.Overlaps(obb))
                    {
                        budget--;
                        cursorX += def.Width;
                        continue;
                    }

                    buildingIndex.Add(obb);
                    quarter.Buildings.Add(new StwPlacedBuilding
                    {
                        Def = def,
                        Position = position,
                        YawDeg = yaw
                    });

                    budget--;
                    cursorX += def.Width;
                }

                cursorZ += rowDepth;

                if (row < rowDepths.Count - 1)
                {
                    quarter.Alleys.Add(BlockAlley(quarter, -usableWidth * 0.5f, cursorZ,
                                                  usableWidth * 0.5f, cursorZ + s.alleyWidth));
                    cursorZ += s.alleyWidth;
                }
            }
        }

        private static StwAlleyQuad BlockAlley(StwQuarterPlan quarter, float x0, float z0, float x1, float z1)
        {
            return new StwAlleyQuad(
                StwPlanMath.LocalToPlan(quarter, x0, z0),
                StwPlanMath.LocalToPlan(quarter, x1, z0),
                StwPlanMath.LocalToPlan(quarter, x1, z1),
                StwPlanMath.LocalToPlan(quarter, x0, z1));
        }

        private static StwBuildingDef PickBuilding(StwFillSettings s, StwRng rng, List<StwBuildingDef> catalog,
                                                   string theme, float maxWidth, float maxDepth, bool outerRow)
        {
            float total = 0f;
            var weights = new List<float>(catalog.Count);

            for (int i = 0; i < catalog.Count; i++)
            {
                StwBuildingDef def = catalog[i];
                float weight = 0f;

                if (def.Width <= maxWidth + 0.01f && def.Depth <= maxDepth + 0.05f)
                {
                    if (!outerRow && def.IsLarge) weight = 0f;
                    else if (StwPlanMath.CategoryMatchesTheme(def.Category, theme)) weight = 1f;
                    else if (def.Category == "Residential") weight = outerRow ? 0.35f : 0.8f;
                    else if (def.Category == "Trade") weight = outerRow ? 0.22f : 0.15f;
                    else weight = 0.06f;
                }

                weights.Add(weight);
                total += weight;
            }

            if (total <= 0f) return null;

            float roll = rng.Value * total;
            for (int i = 0; i < catalog.Count; i++)
            {
                if (weights[i] <= 0f) continue;
                roll -= weights[i];
                if (roll <= 0f) return catalog[i];
            }

            return catalog[catalog.Count - 1];
        }

        private static string PickTheme(StwFillSettings s, StwRng rng)
        {
            float total = s.weightResidential + s.weightTrade + s.weightProduction +
                          s.weightMetalworks + s.weightInfrastructure + s.weightCivic;

            if (total <= 0f) return "Residential";

            float roll = rng.Value * total;
            roll -= s.weightResidential;
            if (roll <= 0f) return "Residential";
            roll -= s.weightTrade;
            if (roll <= 0f) return "Trade";
            roll -= s.weightProduction;
            if (roll <= 0f) return "Production";
            roll -= s.weightMetalworks;
            if (roll <= 0f) return "Metalworks";
            roll -= s.weightInfrastructure;
            if (roll <= 0f) return "Infrastructure";
            return "Civic";
        }

        // ============================================================
        // Квартал в плане и нумерация
        // ============================================================

        private static bool AddQuarter(StwQuarterPlan quarter, Vector2 areaCenter, Vector2 areaSize,
                                       PlanObbIndex index, List<StwQuarterPlan> quarters)
        {
            PlanObb obb = PlanObb.Create(quarter.Center, quarter.YawDeg, quarter.Size, 0.02f);
            if (!ObbInsideArea(obb, areaCenter, areaSize, 0.15f)) return false;
            if (index.Overlaps(obb)) return false;

            index.Add(obb);
            quarters.Add(quarter);
            return true;
        }

        private static bool QuadInside(Vector2 areaCenter, Vector2 areaSize, float margin,
                                       Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            return StwFillArea.InsideRect(a, areaCenter, areaSize, margin) &&
                   StwFillArea.InsideRect(b, areaCenter, areaSize, margin) &&
                   StwFillArea.InsideRect(c, areaCenter, areaSize, margin) &&
                   StwFillArea.InsideRect(d, areaCenter, areaSize, margin);
        }

        private static bool ObbInsideArea(PlanObb obb, Vector2 areaCenter, Vector2 areaSize, float margin)
        {
            var corners = new Vector2[4];
            obb.GetCorners(corners);

            for (int i = 0; i < corners.Length; i++)
                if (!StwFillArea.InsideRect(corners[i], areaCenter, areaSize, margin))
                    return false;

            return true;
        }

        private static void AssignNumbers(StwFillSettings s, StwCityPlan plan)
        {
            int quarterNumber = s.quarterStartIndex;

            for (int q = 0; q < plan.Quarters.Count; q++)
            {
                StwQuarterPlan quarter = plan.Quarters[q];
                if (quarter.Buildings.Count == 0) continue;

                quarter.Index = quarterNumber;
                quarter.Id = s.quarterPrefix + quarterNumber;

                for (int b = 0; b < quarter.Buildings.Count; b++)
                {
                    StwPlacedBuilding building = quarter.Buildings[b];
                    building.Number = b + 1;
                    building.HouseId = $"{quarter.Id}-{building.Number:00}";
                }

                quarterNumber++;
            }
        }
    }
}
