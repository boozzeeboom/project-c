using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.Generation
{
    /// <summary>
    /// Кирпичный забор: стена-призма + столбы-простенки + шапка + оголовки.
    ///
    /// Кирпич — это МАТЕРИАЛ, а не геометрия (§7.1): кладку рисует M_PC_Brick в object space,
    /// поэтому настоящие блоки не строим (иначе ~75 тыс. трис на 100 м забора).
    /// Отсюда три обязательных следствия, которые и реализованы здесь:
    ///
    ///   1. ПОЛОТНО ВСЕГДА ПРЯМАЯ ХОРДА между столбами (§5.4). Если стрелка хорды больше
    ///      panelChordError — панель укорачивается и ставится лишний столб. Это адаптивность
    ///      к дуге без всякого флага: длину панели диктует геометрия пути.
    ///   2. ДЛИНА ПОЛОТНА КРАТНА brickCell = 1/brickScale (§7.3): остаток (< половины столба)
    ///      прячется внутри столба, поэтому швы кладки не съезжают относительно столбов.
    ///   3. СЕКЦИЯ = ЦЕПОЧКА ПОЧТИ СОНАПРАВЛЕННЫХ ПАНЕЛЕЙ (§7.2). Локальная X секции идёт вдоль
    ///      стены, значит ряды кладки параллельны стене. Панели с расхождением больше
    ///      sectionAlignDeg уходят в следующую секцию.
    ///
    /// Меш секции строится в ЛОКАЛЬНЫХ координатах СЕКЦИИ, а секция ставится в корень забора
    /// через FenceSectionMesh.localPosition/localRotation. Поэтому кладка выровнена по стене,
    /// даже если сам корень повёрнут: object space для шейдера — это секция, а не корень.
    ///
    /// Углы: прогон режется miter'ом (§5.3) штатно в FencePath, а столб в узле ставится один —
    /// угловой (по биссектрисе). Торец прогона, примыкающий к такому углу, своего столба не получает
    /// (его роль играет угловой), иначе на 90° в узле стояли бы две коробки 0.38 почти друг в друге.
    /// </summary>
    public sealed class MasonryFenceStyle : IFenceStyle
    {
        private const int MaxPanelsPerRun = 4000;
        private const float MinPanelLength = 0.5f;

        /// <summary>Одна панель: столб слева + прямая стена между столбами. Выдаётся Layout().</summary>
        public struct MasonryPanel
        {
            /// <summary>Центр левого столба (локальные координаты корня забора).</summary>
            public Vector3 start;

            /// <summary>Центр правого столба.</summary>
            public Vector3 end;

            /// <summary>Горизонтальное единичное направление хорды.</summary>
            public Vector3 dir;

            /// <summary>Расстояние между центрами столбов, м.</summary>
            public float span;

            /// <summary>Погонный метр начала панели (левый столб) от начала прогона, м.</summary>
            public float startDistance;

            /// <summary>Погонный метр конца панели (правый столб) от начала прогона, м.</summary>
            public float endDistance;

            /// <summary>Длина полотна после привязки к brickCell, м (≤ span).</summary>
            public float wallLength;

            /// <summary>На старте панели стоит столб. false — там угловой столб угла.</summary>
            public bool startHasPillar;

            /// <summary>На конце панели стоит столб. false — там угловой столб угла.</summary>
            public bool endHasPillar;

            /// <summary>Центр панели в локальных координатах корня забора.</summary>
            public Vector3 Center => (start + end) * 0.5f;
        }

        // ============================================================
        // IFenceStyle
        // ============================================================

        public void Build(FencePath path, FenceTypeDefinition t, FenceBuildOutput output)
        {
            Build(path, t, null, output);
        }

        public void Build(FencePath path, FenceTypeDefinition t, IReadOnlyList<FenceOpening> openings,
                          FenceBuildOutput output)
        {
            if (path == null || path.runs.Count == 0)
            {
                output.warnings.Add("Masonry: нет прогонов — геометрия не построена.");
                return;
            }

            Material primary = t.primaryMaterial;
            if (primary == null)
                output.warnings.Add("Masonry: не задан primaryMaterial — полотно получит пустой слот материала.");

            Material[] materials = t.secondaryMaterial != null
                ? new[] { primary, t.secondaryMaterial }
                : new[] { primary };

            // 0 — полотно (кладка), 1 — столбы/оголовки/шапка (бетон)
            int trimSubmesh = materials.Length > 1 ? 1 : 0;

            // 1. Раскладка всех прогонов. Проёмы адресуются номерами панелей, поэтому панели
            //    нужны до выбора, какую из них строить порталом.
            var layout = new List<List<MasonryPanel>>(path.runs.Count);

            for (int r = 0; r < path.runs.Count; r++)
            {
                FenceRun run = path.runs[r];

                if (run.FrameCount < 2)
                {
                    layout.Add(new List<MasonryPanel>());
                    output.warnings.Add($"Masonry: прогон {r} короче двух кадров — пропущен.");
                    continue;
                }

                List<MasonryPanel> runPanels = Layout(run, t, output.warnings);
                layout.Add(runPanels);

                if (runPanels.Count == 0)
                    output.warnings.Add($"Masonry: прогон {r} не дал ни одной панели — пропущен.");
            }

            Dictionary<(int run, int panel), FenceOpening> assigned =
                FenceOpenings.Resolve(path, layout, openings, output.warnings);

            var slots = new Dictionary<(int run, int panel), OpeningSlot>();

            foreach (KeyValuePair<(int run, int panel), FenceOpening> pair in assigned)
            {
                if (pair.Key.run < 0 || pair.Key.run >= layout.Count) continue;

                List<MasonryPanel> runPanels = layout[pair.Key.run];
                if (pair.Key.panel < 0 || pair.Key.panel >= runPanels.Count) continue;

                if (!TryComputeOpening(runPanels[pair.Key.panel], pair.Value, t, out OpeningDims dims, output.warnings))
                    continue;

                slots[pair.Key] = new OpeningSlot { opening = pair.Value, dims = dims };
            }

            // Угловые узлы, уже занятые пилонами порталов: портал как первая панель прогона
            // (runAfter) или как последняя панель предыдущего (runBefore). Угловой столб в
            // таком узле не строится — там стоит пилон (T-FENCE-ARCH02).
            var occupiedCorners = new HashSet<int>();
            for (int c = 0; c < path.corners.Count; c++)
            {
                FenceCorner corner = path.corners[c];
                if (corner.kind != FenceJointKind.Sharp) continue;

                bool beforeOccupied = corner.runBefore >= 0 && corner.runBefore < layout.Count &&
                    layout[corner.runBefore].Count > 0 &&
                    slots.ContainsKey((corner.runBefore, layout[corner.runBefore].Count - 1));
                bool afterOccupied = corner.runAfter >= 0 && slots.ContainsKey((corner.runAfter, 0));

                if (beforeOccupied || afterOccupied)
                    occupiedCorners.Add(corner.knotIndex);
            }

            for (int r = 0; r < path.runs.Count; r++)
            {
                FenceRun run = path.runs[r];
                List<MasonryPanel> panels = layout[r];
                if (panels.Count == 0) continue;

                BuildSections(path, run, panels, slots, occupiedCorners, t, materials, trimSubmesh, output);
                AddColliders(path, run, panels, slots, occupiedCorners, t, output);
            }
        }

        // ============================================================
        // Раскладка: столбы и панели
        // ============================================================

        /// <summary>Модуль кладки, м. Берётся из масштаба материала: _Brick_Scale = 5.8 → 0.172 м.</summary>
        public static float BrickCell(FenceTypeDefinition t)
        {
            float scale = t != null ? t.brickScale : 5.8f;
            return 1f / Mathf.Clamp(scale, 0.1f, 100f);
        }

        /// <summary>
        /// Ширина пилона портала, м. Портал выше забора, и на обычном столбе (0,38 м)
        /// он выглядит случайно — пилон на треть шире, но не больше чем на 0,24 м:
        /// шире — уже световой пролёт при том же шаге секции (T-FENCE-ARCH02).
        /// </summary>
        public static float GatePierWidth(FenceTypeDefinition t)
        {
            float post = t != null ? t.postSize : 0.38f;
            return Mathf.Clamp(post * 1.35f, post, post + 0.24f);
        }

        /// <summary>Полоса кладки над кольцом арки до верха надсводной стены, м (~1,5 ряда кладки).</summary>
        public static float SpandrelMargin(FenceTypeDefinition t)
        {
            return Mathf.Clamp(BrickCell(t) * 1.5f, 0.20f, 0.30f);
        }

        /// <summary>Панели прогона: где столбы, какая длина полотна, у каких торцов столба нет.</summary>
        public static List<MasonryPanel> Layout(FenceRun run, FenceTypeDefinition t, List<string> warnings)
        {
            var panels = new List<MasonryPanel>();

            float cell = BrickCell(t);
            List<float> pillars = PillarDistances(run, t, warnings);
            if (pillars.Count < 2) return panels;

            // Шов замкнутого прогона: столб стоит один раз — на конце прогона, начало под ним проходит.
            // Торец у резкого угла тоже без своего столба — там угловой.
            bool startSuppressed = run.startTrim > 1e-4f || run.closedLoop;
            bool endSuppressed = run.endTrim > 1e-4f;

            for (int i = 0; i < pillars.Count - 1; i++)
            {
                FenceFrame a = run.Sample(pillars[i]);
                FenceFrame b = run.Sample(pillars[i + 1]);

                Vector3 dir = b.position - a.position;
                dir.y = 0f;

                float span = dir.magnitude;
                if (span < 1e-3f) continue;
                dir /= span;

                bool startHasPillar = !(i == 0 && startSuppressed);
                bool endHasPillar = !(i == pillars.Count - 2 && endSuppressed);

                float wallLength = span;

                // Привязка к модулю кладки — только если остаток спрячется в столбе.
                if (endHasPillar)
                {
                    float snapped = Mathf.Floor(span / cell) * cell;
                    if (snapped >= cell && span - snapped < t.postSize * 0.5f)
                        wallLength = snapped;
                }

                panels.Add(new MasonryPanel
                {
                    start = a.position,
                    end = b.position,
                    dir = dir,
                    span = span,
                    startDistance = pillars[i],
                    endDistance = pillars[i + 1],
                    wallLength = Mathf.Max(cell * 0.5f, wallLength),
                    startHasPillar = startHasPillar,
                    endHasPillar = endHasPillar
                });
            }

            return panels;
        }

        /// <summary>
        /// Погонные метры столбов: шаг ≤ postSpacing, но панель укорачивается, пока стрелка её хорды
        /// не влезет в panelChordError. Огрызок панели в конце прогона не оставляем.
        /// </summary>
        public static List<float> PillarDistances(FenceRun run, FenceTypeDefinition t, List<string> warnings)
        {
            var list = new List<float> { 0f };

            float length = run.Length;
            if (length < 1e-3f) return list;

            float spacing = Mathf.Clamp(t.postSpacing, 0.6f, 8f);
            float cell = BrickCell(t);
            float minPanel = Mathf.Max(MinPanelLength, cell * 3f);
            float error = Mathf.Max(0.002f, t.panelChordError);

            float d = 0f;
            int guard = 0;

            while (length - d > 1e-3f)
            {
                float remaining = length - d;
                float step = Mathf.Min(spacing, remaining);

                // последняя панель добирает остаток, чтобы не было огрызка
                if (remaining - step > 1e-3f && remaining - step < minPanel)
                    step = remaining;

                step = FitToChord(run, d, step, error, minPanel);
                if (step <= 1e-3f) break;

                d = Mathf.Min(length, d + step);
                list.Add(d);

                if (++guard > MaxPanelsPerRun)
                {
                    warnings?.Add($"Masonry: прогон {run.index} требует больше {MaxPanelsPerRun} панелей — " +
                                  "раскладка прервана, проверьте postSpacing/panelChordError.");
                    break;
                }
            }

            if (list[list.Count - 1] < length - 1e-3f) list.Add(length);

            return list;
        }

        private static float FitToChord(FenceRun run, float from, float step, float error, float minPanel)
        {
            // стрелка хорды растёт как L²/R, поэтому шаг на 0.7 уменьшает её вдвое — сходится быстро
            while (step > minPanel + 1e-4f)
            {
                if (ChordError(run, from, step) <= error) return step;
                step = Mathf.Max(minPanel, step * 0.7f);
            }

            return step;
        }

        /// <summary>Стрелка прогиба хорды панели: максимальное горизонтальное отклонение пути от прямой.</summary>
        private static float ChordError(FenceRun run, float from, float step)
        {
            Vector3 a = run.Sample(from).position;
            Vector3 b = run.Sample(from + step).position;
            a.y = 0f;
            b.y = 0f;

            Vector3 dir = b - a;
            float length = dir.magnitude;
            if (length < 1e-4f) return 0f;
            dir /= length;

            int samples = Mathf.Clamp(Mathf.CeilToInt(length / 0.05f), 4, 64);
            float worst = 0f;

            for (int i = 1; i < samples; i++)
            {
                Vector3 p = run.Sample(from + step * i / samples).position;
                p.y = 0f;

                Vector3 rel = p - a;
                Vector3 perp = rel - dir * Vector3.Dot(rel, dir);

                float distance = perp.magnitude;
                if (distance > worst) worst = distance;
            }

            return worst;
        }

        // ============================================================
        // Геометрия по секциям
        // ============================================================

        /// <summary>Поворот секции: локальная X = направление стены, Y = вверх, Z = поперёк стены.</summary>
        private static Quaternion SectionRotation(Vector3 dir)
        {
            Vector3 forward = Vector3.Cross(dir, Vector3.up);
            if (forward.sqrMagnitude < 1e-8f) forward = Vector3.forward;

            return Quaternion.LookRotation(forward.normalized, Vector3.up);
        }

        /// <summary>
        /// Предыдущая панель — портал? Её правый пилон уже стоит в узле начала панели i:
        /// обычная панель здесь свой столб, а портал — свой левый пилон, не рисует
        /// (иначе две коробки в одном центре, T-FENCE-ARCH02). Замкнутый прогон
        /// замыкает узел на последнюю панель.
        /// </summary>
        private static bool PrevPanelIsOpening(Dictionary<(int run, int panel), OpeningSlot> slots,
                                               FenceRun run, int i, int panelCount)
        {
            if (slots == null) return false;
            if (i > 0) return slots.ContainsKey((run.index, i - 1));

            return run.closedLoop && panelCount > 0 && slots.ContainsKey((run.index, panelCount - 1));
        }

        private static void BuildSections(FencePath path, FenceRun run, List<MasonryPanel> panels,
                                          Dictionary<(int run, int panel), OpeningSlot> slots,
                                          HashSet<int> occupiedCorners,
                                          FenceTypeDefinition t, Material[] materials, int trimSubmesh,
                                          FenceBuildOutput output)
        {
            float alignDeg = Mathf.Clamp(t.sectionAlignDeg, 0.05f, 45f);

            int sectionIndex = 0;
            int cursor = 0;

            while (cursor < panels.Count)
            {
                Vector3 sectionDir = panels[cursor].dir;
                int end = cursor + 1;

                while (end < panels.Count && Vector3.Angle(sectionDir, panels[end].dir) <= alignDeg)
                    end++;

                Vector3 origin = panels[cursor].start;
                Quaternion rotation = SectionRotation(sectionDir);
                Quaternion inverse = Quaternion.Inverse(rotation);

                string name = $"Fence_run{run.index}_s{sectionIndex}";
                var builder = new FenceMeshBuilder(name, materials.Length);

                for (int i = cursor; i < end; i++)
                {
                    bool prevIsOpening = PrevPanelIsOpening(slots, run, i, panels.Count);

                    if (slots != null && slots.TryGetValue((run.index, i), out OpeningSlot slot))
                        AddOpeningPanel(builder, panels[i], slot, t, 0, trimSubmesh, origin, inverse,
                                        drawLeftPier: !prevIsOpening);
                    else
                        AddPanel(builder, panels[i], t, trimSubmesh, origin, inverse,
                                 suppressStartPillar: prevIsOpening);
                }

                // угловой столб стоит в узле, то есть в начале прогона — только в его первой секции;
                // узел, занятый пилоном портала, пропускается в AddCornerPillars
                if (sectionIndex == 0)
                    AddCornerPillars(builder, path, run, occupiedCorners, t, trimSubmesh, origin, inverse);

                // замыкающий столб последней панели: стартовые уже нарисованы в своих панелях
                if (end >= panels.Count)
                {
                    MasonryPanel last = panels[panels.Count - 1];
                    bool lastPanelIsOpening = slots != null && slots.ContainsKey((run.index, panels.Count - 1));
                    if (last.endHasPillar && !lastPanelIsOpening)
                        AddPillar(builder, inverse * (last.end - origin), inverse * last.dir, t, trimSubmesh);
                }

                if (!builder.IsEmpty)
                {
                    output.sections.Add(new FenceSectionMesh
                    {
                        name = name,
                        mesh = builder.Build(),
                        materials = materials,
                        localPosition = origin,
                        localRotation = rotation
                    });

                    output.TotalQuads += builder.QuadCount;
                }

                sectionIndex++;
                cursor = end;
            }
        }

        private static void AddPanel(FenceMeshBuilder b, MasonryPanel p, FenceTypeDefinition t, int trimSubmesh,
                                     Vector3 origin, Quaternion inverse, bool suppressStartPillar = false)
        {
            Vector3 a = inverse * (p.start - origin);
            Vector3 e = inverse * (p.end - origin);
            Vector3 dir = inverse * p.dir;

            // suppressStartPillar: в этом узле уже стоит правый пилон предыдущего портала
            if (p.startHasPillar && !suppressStartPillar)
                AddPillar(b, a, dir, t, trimSubmesh);

            // Ступень по столбу (§5.5): панель горизонтальна, подъём берётся по нижнему торцу,
            // чтобы на уклоне стена не висела в воздухе.
            float baseY = Mathf.Min(a.y, e.y);
            Vector3 baseCenter = new Vector3(a.x, baseY, a.z);
            Vector3 mid = baseCenter + dir * (p.wallLength * 0.5f);

            // полотно — экструдированная стена; кладку рисует материал
            b.AddBox(0,
                mid + Vector3.up * (t.height * 0.5f),
                dir, Vector3.up,
                new Vector3(p.wallLength, t.height, t.thickness));

            // шапка поверх полотна, свес — по толщине стены
            if (t.copingHeight > 0.0005f)
            {
                float copingThickness = t.thickness + Mathf.Max(0f, t.copingOverhang) * 2f;

                b.AddBox(trimSubmesh,
                    mid + Vector3.up * (t.height + t.copingHeight * 0.5f),
                    dir, Vector3.up,
                    new Vector3(p.wallLength, t.copingHeight, copingThickness));
            }
        }

        private static void AddPillar(FenceMeshBuilder b, Vector3 baseCenter, Vector3 axisX, FenceTypeDefinition t,
                                      int submesh)
        {
            b.AddBox(submesh,
                baseCenter + Vector3.up * (t.postHeight * 0.5f),
                axisX, Vector3.up,
                new Vector3(t.postSize, t.postHeight, t.postSize));

            if (t.capHeight > 0.0005f && t.capSize > 0.0005f)
                b.AddBox(submesh,
                    baseCenter + Vector3.up * (t.postHeight + t.capHeight * 0.5f),
                    axisX, Vector3.up,
                    new Vector3(t.capSize, t.capHeight, t.capSize));
        }

        private static void AddCornerPillars(FenceMeshBuilder b, FencePath path, FenceRun run,
                                             HashSet<int> occupiedCorners, FenceTypeDefinition t,
                                             int submesh, Vector3 origin, Quaternion inverse)
        {
            for (int c = 0; c < path.corners.Count; c++)
            {
                FenceCorner corner = path.corners[c];
                if (corner.kind != FenceJointKind.Sharp) continue;
                if (corner.runAfter != run.index) continue;
                if (occupiedCorners != null && occupiedCorners.Contains(corner.knotIndex)) continue;

                AddPillar(b, inverse * (corner.position - origin), inverse * corner.bisector, t, submesh);
            }
        }

        // ============================================================
        // Коллайдеры: бокс на столб (с оголовком) и бокс на панель
        // ============================================================

        private static void AddColliders(FencePath path, FenceRun run, List<MasonryPanel> panels,
                                         Dictionary<(int run, int panel), OpeningSlot> slots,
                                         HashSet<int> occupiedCorners,
                                         FenceTypeDefinition t, FenceBuildOutput output)
        {
            float wallHeight = Mathf.Max(t.height, t.colliderHeight);
            float pillarHeight = t.postHeight + Mathf.Max(0f, t.capHeight);
            var pillarSize = new Vector3(t.postSize, pillarHeight, t.postSize);

            for (int i = 0; i < panels.Count; i++)
            {
                MasonryPanel p = panels[i];
                bool prevIsOpening = PrevPanelIsOpening(slots, run, i, panels.Count);

                if (slots != null && slots.TryGetValue((run.index, i), out OpeningSlot slot))
                {
                    AddOpeningColliders(run, i, p, slot, t, output, drawLeftPier: !prevIsOpening);
                    continue;
                }

                // узел занят правым пилоном предыдущего портала — свой столб не нужен
                if (p.startHasPillar && !prevIsOpening)
                    output.colliders.Add(FenceBoxSpec.Create(
                        $"BC_pillar_{run.index}_{i:000}",
                        p.start + Vector3.up * (pillarHeight * 0.5f),
                        p.dir, Vector3.up, pillarSize));

                // панель перекрывается сплошняком до центра следующего столба — без зазора на
                // «съеденный» остаток привязки к brickCell
                float baseY = Mathf.Min(p.start.y, p.end.y);

                var center = new Vector3(
                    (p.start.x + p.end.x) * 0.5f,
                    baseY + wallHeight * 0.5f,
                    (p.start.z + p.end.z) * 0.5f);

                output.colliders.Add(FenceBoxSpec.Create(
                    $"BC_wall_{run.index}_{i:000}",
                    center, p.dir, Vector3.up,
                    new Vector3(p.span, wallHeight, t.thickness)));
            }

            // замыкающий столб прогона
            MasonryPanel last = panels[panels.Count - 1];
            bool lastPanelIsOpening = slots != null && slots.ContainsKey((run.index, panels.Count - 1));
            if (last.endHasPillar && !lastPanelIsOpening)
                output.colliders.Add(FenceBoxSpec.Create(
                    $"BC_pillar_{run.index}_{panels.Count:000}",
                    last.end + Vector3.up * (pillarHeight * 0.5f),
                    last.dir, Vector3.up, pillarSize));

            // угловые столбы, принадлежащие этому прогону (corner.runAfter == run.index);
            // узлы, занятые пилонами порталов с любой стороны, пропускаются
            for (int c = 0; c < path.corners.Count; c++)
            {
                FenceCorner corner = path.corners[c];
                if (corner.kind != FenceJointKind.Sharp) continue;
                if (corner.runAfter != run.index) continue;
                if (occupiedCorners != null && occupiedCorners.Contains(corner.knotIndex)) continue;

                output.colliders.Add(FenceBoxSpec.Create(
                    $"BC_corner_{corner.knotIndex:000}",
                    corner.position + Vector3.up * (pillarHeight * 0.5f),
                    corner.bisector, Vector3.up, pillarSize));
            }
        }

        // ============================================================
        // Арочный проём: панель → портал (пилоны + арка + надсводная стена)
        // ============================================================

        /// <summary>Проём, уже привязанный к конкретной панели прогона.</summary>
        private sealed class OpeningSlot
        {
            public FenceOpening opening;
            public OpeningDims dims;
        }

        /// <summary>Габариты портала, посчитанные один раз на панель (геометрия и коллайдеры видят одно и то же).</summary>
        private struct OpeningDims
        {
            public float span;
            public float clear;
            public float baseY;
            public float springRel;
            public float rise;
            public float radius;
            public float archCenterY;
            public float crownY;
            public float ring;
            public float depth;
            public float pierTopY;
            public float spandrelTopY;

            /// <summary>Ширина пилона (шире обычного столба, см. GatePierWidth).</summary>
            public float pierWidth;

            /// <summary>Эффективная высота оголовка/шапки: 0, если элемент не строится.</summary>
            public float capHeight;
            public float copingHeight;
        }

        private static bool TryComputeOpening(MasonryPanel p, FenceOpening opening, FenceTypeDefinition t,
                                              out OpeningDims d, List<string> warnings)
        {
            d = default;

            float pierWidth = GatePierWidth(t);
            float clear = p.span - pierWidth;
            if (clear < 1.2f)
            {
                warnings?.Add($"Проём на панели {p.span:F2} м: световой проход {clear:F2} м < 1.2 м — " +
                              "панель останется обычной стеной.");
                return false;
            }

            float baseY = Mathf.Min(p.start.y, p.end.y);
            float spring = Mathf.Clamp(opening.springHeight, 0.35f, 8f);
            float rise = Mathf.Clamp(opening.archRise, 0.06f, clear * 0.5f);
            float radius = (clear * clear * 0.25f + rise * rise) / (2f * rise);
            float crown = baseY + spring + rise;
            float ring = Mathf.Clamp(BrickCell(t) * 1.6f, 0.14f, 0.36f);

            float capH = t.capHeight > 0.0005f && t.capSize > 0.0005f ? t.capHeight : 0f;
            float copingH = t.copingHeight > 0.0005f ? t.copingHeight : 0f;

            // Высокий портал, но верхи выровнены в одну линию (T-FENCE-ARCH02): верх
            // оголовка пилона == верх шапки свода. Кирпич пилона поднимается ровно
            // настолько, чтобы после оголовка выйти на уровень шапки; надсводная стена
            // тянется до низа шапки. Нижняя граница — корона с кольцом и полосой кладки
            // margin, а также обычный столб забора: портал не ниже соседних столбов.
            float pierTopFromArch = crown + ring + SpandrelMargin(t) + copingH - capH;
            float pierTop = Mathf.Max(baseY + opening.pierHeight,
                Mathf.Max(pierTopFromArch, baseY + t.postHeight));
            float spandrelTop = pierTop + capH - copingH;

            d = new OpeningDims
            {
                span = p.span,
                clear = clear,
                baseY = baseY,
                springRel = spring,
                rise = rise,
                radius = radius,
                archCenterY = baseY + spring + rise - radius,
                crownY = crown,
                ring = ring,
                depth = t.thickness + 0.10f,
                pierTopY = pierTop,
                spandrelTopY = spandrelTop,
                pierWidth = pierWidth,
                capHeight = capH,
                copingHeight = copingH
            };

            if (crown - baseY < 1.6f)
                warnings?.Add($"Проём на панели {p.span:F2} м: высота в замке {crown - baseY:F2} м — " +
                              "ниже 1.6 м, пройти можно только пригнувшись.");

            return true;
        }

        /// <summary>Верхняя граница свода (низ кладки над проёмом) в точке x от левого пилона.</summary>
        private static float ArchBottom(in OpeningDims d, float x)
        {
            float dx = x - d.span * 0.5f;
            float sq = d.radius * d.radius - dx * dx;
            return d.archCenterY + Mathf.Sqrt(Mathf.Max(0f, sq));
        }

        private static void AddOpeningPanel(FenceMeshBuilder b, MasonryPanel p, OpeningSlot slot,
                                            FenceTypeDefinition t, int brickSubmesh, int trimSubmesh,
                                            Vector3 origin, Quaternion inverse, bool drawLeftPier = true)
        {
            OpeningDims d = slot.dims;

            Vector3 a = inverse * (p.start - origin);

            Vector3 dir = inverse * p.dir;
            dir.y = 0f;

            if (dir.sqrMagnitude < 1e-8f)
            {
                AddPanel(b, p, t, trimSubmesh, origin, inverse);
                return;
            }

            dir.Normalize();

            Vector3 across = Vector3.Cross(dir, Vector3.up);
            if (across.sqrMagnitude < 1e-8f) across = Vector3.forward;
            across.Normalize();

            Vector3 leftBase = new Vector3(a.x, d.baseY, a.z);
            float span = p.span;
            float halfDepth = t.thickness * 0.5f;

            Vector3 P(float x, float y, float z) =>
                leftBase + dir * x + Vector3.up * (y - d.baseY) + across * z;

            // --- пилоны: кирпич, цоколь и оголовок — бетон (сабмеш шапки) ---
            // левый пилон может отсутствовать: узел уже занят правым пилоном предыдущего портала
            if (drawLeftPier)
                AddGatePier(b, leftBase, dir, t, d, brickSubmesh, trimSubmesh);
            AddGatePier(b, leftBase + dir * span, dir, t, d, brickSubmesh, trimSubmesh);

            // --- надсводная стена: полосы от кривой арки до верха ---
            float x0 = d.pierWidth * 0.5f;
            float x1 = span - d.pierWidth * 0.5f;
            int steps = Mathf.Clamp(Mathf.CeilToInt(d.clear / 0.03f), 12, 160);

            for (int i = 0; i < steps; i++)
            {
                float xa = Mathf.Lerp(x0, x1, i / (float)steps);
                float xb = Mathf.Lerp(x0, x1, (i + 1) / (float)steps);

                float ya = Mathf.Min(d.spandrelTopY, ArchBottom(d, xa));
                float yb = Mathf.Min(d.spandrelTopY, ArchBottom(d, xb));

                b.AddQuad(brickSubmesh,
                    P(xa, ya, halfDepth), P(xb, yb, halfDepth),
                    P(xb, d.spandrelTopY, halfDepth), P(xa, d.spandrelTopY, halfDepth));

                b.AddQuad(brickSubmesh,
                    P(xb, yb, -halfDepth), P(xa, ya, -halfDepth),
                    P(xa, d.spandrelTopY, -halfDepth), P(xb, d.spandrelTopY, -halfDepth));

                b.AddQuad(brickSubmesh,
                    P(xa, ya, -halfDepth), P(xb, yb, -halfDepth),
                    P(xb, yb, halfDepth), P(xa, ya, halfDepth));
            }

            // --- клинчатая арка: кирпичные камни по кривой ---
            float phiRight = Mathf.Atan2(d.radius - d.rise, d.clear * 0.5f);
            float phiLeft = Mathf.Atan2(d.radius - d.rise, -d.clear * 0.5f);
            float arcLength = d.radius * (phiLeft - phiRight);
            int voussoirs = Mathf.Clamp(Mathf.RoundToInt(arcLength / Mathf.Max(0.20f, BrickCell(t) * 2.4f)), 7, 41);
            if ((voussoirs & 1) == 0) voussoirs++;

            float segment = (phiLeft - phiRight) / voussoirs;
            float ringInner = d.radius - 0.04f;   // ниже софита стены: нет z-fighting, кольцо читается ступенью

            Vector3 archBase = new Vector3(
                leftBase.x + dir.x * (span * 0.5f),
                d.archCenterY,
                leftBase.z + dir.z * (span * 0.5f));

            for (int i = 0; i < voussoirs; i++)
            {
                float angle = phiRight + segment * (i + 0.5f);
                Vector3 radial = dir * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle);
                Vector3 tangent = -dir * Mathf.Sin(angle) + Vector3.up * Mathf.Cos(angle);

                // камни с зазором и через камень глубже: швы читаются с фронта,
                // а не только по нижнему срезу кольца (T-FENCE-ARCH02)
                float stoneDepth = d.depth + ((i & 1) == 0 ? 0.03f : 0f);

                b.AddBox(brickSubmesh,
                    archBase + radial * (ringInner + d.ring * 0.5f),
                    tangent, radial,
                    new Vector3(d.radius * segment * 0.94f, d.ring, stoneDepth));
            }

            // замковый камень: чуть крупнее и выше остальных
            b.AddBox(brickSubmesh,
                archBase + Vector3.up * (ringInner + d.ring * 0.55f),
                -dir, Vector3.up,
                new Vector3(d.radius * segment * 1.45f, d.ring * 1.16f, d.depth * 1.10f));

            // --- импосты на пятах: бетонная полка, на которой стоит арка ---
            // полка выходит из грани пилона на 10 см в проём, остальное утоплено в пилон
            float impostWidth = Mathf.Max(0.16f, d.pierWidth * 0.42f);
            float impostHeight = Mathf.Max(0.08f, d.ring * 0.30f);
            float impostDepth = Mathf.Max(d.depth, t.postSize) + 0.02f;
            float impostX = d.pierWidth * 0.5f + 0.10f - impostWidth * 0.5f;
            float springY = d.baseY + d.springRel;

            b.AddBox(trimSubmesh,
                P(impostX, springY - impostHeight * 0.5f, 0f), dir, Vector3.up,
                new Vector3(impostWidth, impostHeight, impostDepth));

            b.AddBox(trimSubmesh,
                P(span - impostX, springY - impostHeight * 0.5f, 0f), dir, Vector3.up,
                new Vector3(impostWidth, impostHeight, impostDepth));

            // --- шапка над надсводной стеной (между пилонами) ---
            if (t.copingHeight > 0.0005f)
                b.AddBox(trimSubmesh,
                    P(span * 0.5f, d.spandrelTopY + t.copingHeight * 0.5f, 0f), dir, Vector3.up,
                    new Vector3(d.clear, t.copingHeight,
                        t.thickness + Mathf.Max(0f, t.copingOverhang) * 2f));
        }

        private static void AddGatePier(FenceMeshBuilder b, Vector3 baseCenter, Vector3 dir,
                                        FenceTypeDefinition t, in OpeningDims d,
                                        int brickSubmesh, int trimSubmesh)
        {
            float pierHeight = d.pierTopY - d.baseY;
            if (pierHeight <= 1e-3f) return;

            float plinthHeight = Mathf.Max(0.14f, t.capHeight * 2.4f);

            b.AddBox(brickSubmesh,
                baseCenter + Vector3.up * (pierHeight * 0.5f), dir, Vector3.up,
                new Vector3(d.pierWidth, pierHeight, d.pierWidth));

            b.AddBox(trimSubmesh,
                baseCenter + Vector3.up * (plinthHeight * 0.5f), dir, Vector3.up,
                new Vector3(d.pierWidth + 0.10f, plinthHeight, d.pierWidth + 0.10f));

            if (t.capHeight > 0.0005f && t.capSize > 0.0005f)
            {
                // оголовок не уже пилона, иначе он целиком тонет в кирпиче
                float capSize = Mathf.Max(t.capSize, d.pierWidth + 0.07f);
                b.AddBox(trimSubmesh,
                    baseCenter + Vector3.up * (pierHeight + t.capHeight * 0.5f), dir, Vector3.up,
                    new Vector3(capSize, t.capHeight, capSize));
            }
        }

        private static void AddOpeningColliders(FenceRun run, int panelIndex, MasonryPanel p, OpeningSlot slot,
                                                FenceTypeDefinition t, FenceBuildOutput output,
                                                bool drawLeftPier = true)
        {
            OpeningDims d = slot.dims;
            float span = p.span;

            float pierHeight = d.pierTopY - d.baseY + d.capHeight;
            var pierSize = new Vector3(d.pierWidth, pierHeight, d.pierWidth);

            Vector3 leftBase = new Vector3(p.start.x, d.baseY, p.start.z);

            // левый коллайдер не нужен, если узел уже перекрыт правым пилоном предыдущего портала
            if (drawLeftPier)
                output.colliders.Add(FenceBoxSpec.Create(
                    $"BC_wall_{run.index}_{panelIndex:000}_L",
                    leftBase + Vector3.up * (pierHeight * 0.5f),
                    p.dir, Vector3.up, pierSize));

            output.colliders.Add(FenceBoxSpec.Create(
                $"BC_wall_{run.index}_{panelIndex:000}_R",
                leftBase + p.dir * span + Vector3.up * (pierHeight * 0.5f),
                p.dir, Vector3.up, pierSize));

            // Кладка над аркой: от короны до верха. Ниже короны проход свободен, поэтому
            // бокс не мешает пройти, но не даёт пролезть сквозь стену сверху.
            // leftBase.y уже равен baseY — crownY абсолютный, поэтому вверх только относительная часть
            float topHeight = d.spandrelTopY - d.crownY + d.copingHeight;
            if (topHeight > 1e-3f)
                output.colliders.Add(FenceBoxSpec.Create(
                    $"BC_wall_{run.index}_{panelIndex:000}_TOP",
                    leftBase + p.dir * (span * 0.5f) + Vector3.up * ((d.crownY - d.baseY) + topHeight * 0.5f),
                    p.dir, Vector3.up,
                    new Vector3(d.clear, topHeight, Mathf.Max(t.thickness, 0.05f))));
        }
    }
}
