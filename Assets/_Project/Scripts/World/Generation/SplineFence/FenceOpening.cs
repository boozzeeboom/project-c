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

        [Tooltip("Панель прогона между столбами. Совпадает с номером в BC_wall_<run>_<panel>.")]
        public int panelIndex;

        [Tooltip("Центр панели в локальных координатах корня забора на момент постановки. " +
                 "Страховка на случай, если индексы съехали после правки сплайна.")]
        public Vector3 anchorLocal;

        [Tooltip("Погонный метр центра панели от начала прогона, м (диагностика).")]
        public float centerDistance;

        [Tooltip("Высота пят арки от земли, м. Это высота прохода у пилонов.")]
        public float springHeight = 1.55f;

        [Tooltip("Подъём арки над пятами, м. 0.45 — пологая кирпичная перемычка.")]
        public float archRise = 0.45f;

        [Tooltip("Верх кирпича пилонов от земли, м (без оголовка). Ниже короны арки + кольца + полосы " +
                 "кладки не опускается; TryComputeOpening поднимает портал так, чтобы верх оголовка " +
                 "пилона совпал с верхом шапки свода (T-FENCE-ARCH02).")]
        public float pierHeight = 2.45f;

        [Tooltip("Выключенный проём не строится: панель остаётся обычной стеной.")]
        public bool enabled = true;

        /// <summary>Проём с параметрами по умолчанию под конкретную панель и тип забора.</summary>
        public static FenceOpening CreateDefault(int runIndex, int panelIndex,
                                                 MasonryFenceStyle.MasonryPanel panel,
                                                 FenceTypeDefinition type)
        {
            float height = type != null ? type.height : 1.4f;
            float pierWidth = type != null
                ? MasonryFenceStyle.GatePierWidth(type)
                : 0.38f;
            float clear = Mathf.Max(0.5f, panel.span - pierWidth);
            float rise = Mathf.Clamp(clear * 0.2f, 0.25f, 0.8f);
            float spring = Mathf.Max(1.4f, height * 1.05f + 0.12f);
            float ring = type != null
                ? Mathf.Clamp(MasonryFenceStyle.BrickCell(type) * 1.6f, 0.14f, 0.36f)
                : 0.28f;
            float margin = type != null ? MasonryFenceStyle.SpandrelMargin(type) : 0.26f;

            return new FenceOpening
            {
                runIndex = runIndex,
                panelIndex = panelIndex,
                anchorLocal = panel.Center,
                centerDistance = panel.startDistance + panel.span * 0.5f,
                springHeight = spring,
                archRise = rise,
                // ровно минимальный верх, который всё равно примет TryComputeOpening:
                // кольцо + полоса кладки над ним (SpandrelMargin)
                pierHeight = spring + rise + ring + margin,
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

            for (int i = 0; i < openings.Count; i++)
            {
                FenceOpening opening = openings[i];
                if (opening == null || !opening.enabled) continue;

                if (!TryResolveTarget(layout, opening, out int run, out int panel, out string note))
                {
                    warnings?.Add($"Проём #{i}: панель не найдена (прогон {opening.runIndex}, " +
                                  $"панель {opening.panelIndex}) — пропущен. Выберите секцию в сцене и поставьте проём заново.");
                    continue;
                }

                var key = (run, panel);
                if (result.ContainsKey(key))
                {
                    warnings?.Add($"Проём #{i}: панель {run}/{panel} уже занята другим проёмом — этот пропущен.");
                    continue;
                }

                if (!string.IsNullOrEmpty(note)) warnings?.Add(note);
                result[key] = opening;
            }

            return result;
        }

        private static bool TryResolveTarget(IReadOnlyList<List<MasonryFenceStyle.MasonryPanel>> layout,
                                             FenceOpening opening, out int run, out int panel, out string note)
        {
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
