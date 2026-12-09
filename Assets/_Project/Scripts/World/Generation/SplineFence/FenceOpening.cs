using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.Generation
{
    /// <summary>
    /// Арочный проём в кирпичном заборе: панель между двумя столбами заменяется порталом
    /// (два пилона + кирпичная арка + надсводная стена).
    ///
    /// Почему запись живёт на SplineFence, а не отдельным объектом в сцене: забор целиком
    /// генерируется из сплайна, и «дырка», нарисованная в сцене, исчезла бы при следующей
    /// пересборке. Поэтому проём — это данные генератора, а сцена лишь показывает результат.
    ///
    /// Панель адресуется парой (runIndex, panelIndex) — это ровно тот номер, что виден в
    /// имени коллайдера BC_wall_&lt;run&gt;_&lt;panel&gt;. Если сплайн поправили и индексы
    /// съехали, anchorLocal даёт инструменту запасной путь: проём перепривязывается к
    /// ближайшей панели (см. FenceOpenings.Resolve).
    ///
    /// Ширину проёма не задаём: она равна световому пролёту панели (расстояние между
    /// пилонами минус их сечение). Художник выбирает сектор — этим и задаётся ширина.
    /// </summary>
    [Serializable]
    public sealed class FenceOpening
    {
        [Tooltip("Прогон FencePath.runs, в котором стоит проём.")]
        public int runIndex;

        [Tooltip("Панель прогона между столбами. Совпадает с номером в BC_wall_<run>_<panel>. " +
                 "При centeredOnPillar сюда пишется индекс узла (номер столба).")]
        public int panelIndex;

        [Tooltip("Арка центром на столбе: проход ставится на узел pillarIndex, а не на панель. " +
                 "Ширина — по пути прогона от узла в обе стороны (середины соседних панелей).")]
        public bool centeredOnPillar;

        [Tooltip("Индекс узла раскладки (столба), который является центром арки. " +
                 "Совпадает с номером в BC_pillar_<run>_<pillarIndex>. Только внутренние узлы.")]
        public int pillarIndex = -1;

        [Tooltip("Центр панели в локальных координатах корня забора на момент постановки. " +
                 "Страховка на случай, если индексы съехали после правки сплайна.")]
        public Vector3 anchorLocal;

        [Tooltip("Погонный метр центра панели от начала прогона, м (диагностика).")]
        public float centerDistance;

        [Tooltip("Высота пят арки от земли, м. Это высота прохода у пилонов. Дефолт при постановке " +
                 "считается от высоты забора (см. CreateDefault).")]
        public float springHeight = 1.55f;

        [Tooltip("Подъём арки над пятами, м. Дефолт — примерно clear/6, чтобы широкие пролёты " +
                 "не получали плоскую дугу (T-FENCE-ARCH03).")]
        public float archRise = 0.45f;

        [Tooltip("Верх кладки перекрытия в середине пролёта от земли, м (под шапкой). К краям " +
                 "пролёта верх сходит диагональными плечами к полотну забора (T-FENCE-ARCH03); " +
                 "ниже короны арки + кольца + полосы кладки не опускается.")]
        public float pierHeight = 2.45f;

        [Tooltip("Расстояние между центрами пилонов по пути забора, м. 0 — автоматически: " +
                 "вся панель, для арки-центра — среднее соседних панелей. Заданная ширина " +
                 "ставится симметрично вокруг центра проёма; по бокам остаются отрезки стены.")]
        public float openingWidth;

        [Tooltip("Смещение центра проёма вдоль забора от штатного места (середина панели " +
                 "или столб), м. Плюс — к следующей панели, минус — назад. При ширине 0 " +
                 "арка подгоняется под отрезки стены не короче 0,35 м от столбов.")]
        public float centerOffset;

        [Tooltip("Выключенный проём не строится: панель остаётся обычной стеной.")]
        public bool enabled = true;

        /// <summary>Проём с параметрами по умолчанию под конкретную панель и тип забора.</summary>
        public static FenceOpening CreateDefault(int runIndex, int panelIndex,
                                                 MasonryFenceStyle.MasonryPanel panel,
                                                 FenceTypeDefinition type)
        {
            float pierWidth = type != null
                ? MasonryFenceStyle.GatePierWidth(type)
                : 0.38f;
            float clear = Mathf.Max(0.5f, panel.span - pierWidth);

            return CreateAdapted(runIndex, panelIndex, -1, false, panel.Center,
                                 panel.startDistance + panel.span * 0.5f, clear, type);
        }

        /// <summary>
        /// Арка центром на столбе (T-FENCE-ARCH05): узел <paramref name="pillarIndex"/>
        /// между соседними панелями становится центром прохода, пилоны встают по
        /// серединам соседних панелей (ширина по пути = среднее длин панелей).
        /// </summary>
        public static FenceOpening CreateCentered(int runIndex, int pillarIndex,
                                                  MasonryFenceStyle.MasonryPanel left,
                                                  MasonryFenceStyle.MasonryPanel right,
                                                  FenceTypeDefinition type)
        {
            float pierWidth = type != null
                ? MasonryFenceStyle.GatePierWidth(type)
                : 0.38f;
            float lenL = Mathf.Max(0.1f, left.endDistance - left.startDistance);
            float lenR = Mathf.Max(0.1f, right.endDistance - right.startDistance);
            float widthPath = (lenL + lenR) * 0.5f;
            widthPath = Mathf.Min(widthPath, 2f * (lenL - 0.35f), 2f * (lenR - 0.35f));
            float clear = Mathf.Max(0.5f, widthPath - pierWidth);

            return CreateAdapted(runIndex, pillarIndex, pillarIndex, true, right.start,
                                 right.startDistance, clear, type);
        }

        private static FenceOpening CreateAdapted(int runIndex, int panelIndex, int pillarIndex,
                                                  bool centered, Vector3 anchor, float centerDistance,
                                                  float clear, FenceTypeDefinition type)
        {
            float height = type != null ? type.height : 1.4f;
            float ring = type != null
                ? Mathf.Clamp(MasonryFenceStyle.BrickCell(type) * 1.6f, 0.14f, 0.36f)
                : 0.28f;
            float margin = type != null ? MasonryFenceStyle.SpandrelMargin(type) : 0.26f;

            // Адаптация к размеру забора (T-FENCE-ARCH03): замок (верх прохода в центре)
            // — не ниже 2,0 м и не больше чем на 0,45 м выше полотна; подъём арки
            // пропорционален пролёту (clear/6), но пята не ниже 1,55 м.
            float targetCrown = Mathf.Max(2.0f, height + 0.45f);
            float rise = Mathf.Clamp(clear / 6f, 0.22f, 1.35f);
            rise = Mathf.Min(rise, Mathf.Max(0.15f, targetCrown - 1.55f));
            float spring = Mathf.Max(0.8f, targetCrown - rise);

            return new FenceOpening
            {
                runIndex = runIndex,
                panelIndex = panelIndex,
                centeredOnPillar = centered,
                pillarIndex = pillarIndex,
                anchorLocal = anchor,
                centerDistance = centerDistance,
                springHeight = spring,
                archRise = rise,
                // ровно минимальный верх плато, который примет TryComputeOpening:
                // замок + кольцо + полоса кладки над ним (SpandrelMargin)
                pierHeight = targetCrown + ring + margin,
                enabled = true
            };
        }
    }

    /// <summary>
    /// Привязка проёмов к панелям раскладки. Индексы (run, panel) — основной ключ, anchorLocal —
    /// запасной: после правки сплайна панели могли переехать, и проём должен поехать с ними,
    /// а не исчезнуть.
    /// </summary>
    public static class FenceOpenings
    {
        private const float AnchorTolerance = 3f;

        public static Dictionary<(int run, int panel), FenceOpening> Resolve(
            FencePath path,
            IReadOnlyList<List<MasonryFenceStyle.MasonryPanel>> layout,
            IReadOnlyList<FenceOpening> openings,
            List<string> warnings)
        {
            var result = new Dictionary<(int run, int panel), FenceOpening>();
            if (layout == null || openings == null) return result;

            // Панели, уже занятые проёмами: панельный проём занимает свою панель,
            // арка-центр (T-FENCE-ARCH05) — половины обеих соседних с узлом
            var claimed = new HashSet<(int run, int panel)>();

            for (int i = 0; i < openings.Count; i++)
            {
                FenceOpening opening = openings[i];
                if (opening == null || !opening.enabled) continue;

                if (!TryResolveTarget(layout, opening, out int run, out int panel, out string note))
                {
                    warnings?.Add(opening.centeredOnPillar
                        ? $"Проём #{i}: столб не найден (прогон {opening.runIndex}, столб {opening.pillarIndex}) — пропущен. " +
                          "Выберите столб BC_pillar в сцене и поставьте проём заново."
                        : $"Проём #{i}: панель не найдена (прогон {opening.runIndex}, " +
                          $"панель {opening.panelIndex}) — пропущен. Выберите секцию в сцене и поставьте проём заново.");
                    continue;
                }

                int firstClaimed = opening.centeredOnPillar ? panel - 1 : panel;
                int lastClaimed = opening.centeredOnPillar ? panel : panel;
                bool conflict = false;
                for (int p = firstClaimed; p <= lastClaimed; p++)
                    if (claimed.Contains((run, p))) conflict = true;

                if (conflict)
                {
                    warnings?.Add($"Проём #{i}: панель {run}/{panel} уже занята другим проёмом — этот пропущен.");
                    continue;
                }

                for (int p = firstClaimed; p <= lastClaimed; p++)
                    claimed.Add((run, p));

                if (!string.IsNullOrEmpty(note)) warnings?.Add(note);
                result[(run, panel)] = opening;
            }

            return result;
        }

        /// <summary>Позиция узла k прогона (k-я панель стартует в нём; k == Count — конец прогона).</summary>
        private static bool NodePosition(IReadOnlyList<List<MasonryFenceStyle.MasonryPanel>> layout,
                                         int run, int node, out Vector3 position)
        {
            position = default;
            if (run < 0 || run >= layout.Count || layout[run] == null) return false;
            var panels = layout[run];
            if (node < 0 || node > panels.Count) return false;

            position = node < panels.Count ? panels[node].start : panels[panels.Count - 1].end;
            return true;
        }

        /// <summary>Привязка арки-центра: узел должен быть внутренним (есть панели с обеих сторон).</summary>
        private static bool TryResolvePillarNode(IReadOnlyList<List<MasonryFenceStyle.MasonryPanel>> layout,
                                                 FenceOpening opening, out int run, out int node, out string note)
        {
            run = opening.runIndex;
            node = opening.pillarIndex;
            note = null;

            bool hasAnchor = opening.anchorLocal.sqrMagnitude > 1e-6f;

            if (NodePosition(layout, run, node, out Vector3 pos) &&
                layout[run].Count > 1 && node >= 1 && node < layout[run].Count)
            {
                if (!hasAnchor) return true;

                float avgSpan = (layout[run][node - 1].span + layout[run][node].span) * 0.5f;
                float tolerance = Mathf.Max(1.2f, avgSpan * 0.9f);
                if (HorizontalDistance(pos, opening.anchorLocal) <= tolerance)
                    return true;
            }

            if (!hasAnchor) return false;

            float best = float.MaxValue;
            int bestRun = -1, bestNode = -1;

            for (int r = 0; r < layout.Count; r++)
            {
                var panels = layout[r];
                if (panels == null) continue;

                for (int n = 1; n < panels.Count; n++)
                {
                    float distance = HorizontalDistance(panels[n].start, opening.anchorLocal);
                    if (distance >= best) continue;

                    best = distance;
                    bestRun = r;
                    bestNode = n;
                }
            }

            if (bestRun < 0 || best > AnchorTolerance) return false;

            note = $"Проём: столб ({opening.runIndex},{opening.pillarIndex}) не совпал с раскладкой — " +
                   $"перепривязан к столбу ({bestRun},{bestNode}) по позиции (Δ {best:F2} м).";

            run = bestRun;
            node = bestNode;
            return true;
        }

        private static bool TryResolveTarget(IReadOnlyList<List<MasonryFenceStyle.MasonryPanel>> layout,
                                             FenceOpening opening, out int run, out int panel, out string note)
        {
            if (opening.centeredOnPillar)
                return TryResolvePillarNode(layout, opening, out run, out panel, out note);

            run = opening.runIndex;
            panel = opening.panelIndex;
            note = null;

            bool hasAnchor = opening.anchorLocal.sqrMagnitude > 1e-6f;

            // 1. Прямое попадание по индексам (якорь только подтверждает, что панель та же).
            if (run >= 0 && run < layout.Count && layout[run] != null &&
                panel >= 0 && panel < layout[run].Count)
            {
                if (!hasAnchor) return true;

                float tolerance = Mathf.Max(1.2f, layout[run][panel].span * 0.9f);
                if (HorizontalDistance(layout[run][panel].Center, opening.anchorLocal) <= tolerance)
                    return true;
            }

            // 2. Индексы не сошлись — ищем ближайшую панель по якорю среди всех прогонов.
            if (!hasAnchor) return false;

            float best = float.MaxValue;
            int bestRun = -1, bestPanel = -1;

            for (int r = 0; r < layout.Count; r++)
            {
                List<MasonryFenceStyle.MasonryPanel> panels = layout[r];
                if (panels == null) continue;

                for (int p = 0; p < panels.Count; p++)
                {
                    float distance = HorizontalDistance(panels[p].Center, opening.anchorLocal);
                    if (distance >= best) continue;

                    best = distance;
                    bestRun = r;
                    bestPanel = p;
                }
            }

            if (bestRun < 0 || best > AnchorTolerance) return false;

            note = $"Проём: индексы ({opening.runIndex},{opening.panelIndex}) не совпали с раскладкой — " +
                   $"перепривязан к панели ({bestRun},{bestPanel}) по позиции (Δ {best:F2} м).";

            run = bestRun;
            panel = bestPanel;
            return true;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
