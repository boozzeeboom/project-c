using System.Collections.Generic;
using System.Text;
using ProjectC.World.Generation;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;

namespace ProjectC.EditorTools
{
    /// <summary>
    /// Self-check арочного проёма: синтетический кирпичный забор в памяти, без сцены и Play Mode.
    /// Проверяет имена коллайдеров, габарит портала, отсутствие NaN, выключение, дубликаты и
    /// перепривязку проёма после «съехавших» индексов.
    ///
    /// Меню: Tools → ProjectC → World → Spline Fence → 0b. Self-check арочного проёма (лог)
    /// </summary>
    public static class SplineFenceOpeningProbe
    {
        private const string BrickTypePath = "Assets/_Project/Data/World/Fences/FT_Fence_Brick_Block.asset";
        private const string BarTypePath = "Assets/_Project/Data/World/Fences/FT_Fence_Bar_Steel.asset";

        [MenuItem("Tools/ProjectC/World/Spline Fence/0b. Self-check арочного проёма (лог)", false, 860)]
        public static void RunMenu() => Debug.Log(RunAll());

        public static string RunAll()
        {
            var sb = new StringBuilder();
            int pass = 0, fail = 0;

            void Check(string name, bool ok, string detail)
            {
                if (ok) pass++;
                else fail++;
                sb.AppendLine($"{(ok ? "PASS" : "FAIL")}  {name}  —  {detail}");
            }

            FenceTypeDefinition type = AssetDatabase.LoadAssetAtPath<FenceTypeDefinition>(BrickTypePath);
            if (type == null)
            {
                Debug.LogError($"[FenceProbe] Нет ассета типа {BrickTypePath}");
                return "FAIL: нет типа кирпичного забора";
            }

            var spline = SplineFactory.CreateLinear(new[] { new float3(0, 0, 0), new float3(10, 0, 0) });
            FencePath path = FencePath.Build(spline, type.ToPathSettings());

            if (path.runs.Count == 0)
                return "FAIL: прямой синтетический сплайн не дал прогона";

            List<MasonryFenceStyle.MasonryPanel> panels = MasonryFenceStyle.Layout(path.runs[0], type, null);
            if (panels.Count < 3)
                return $"FAIL: панелей {panels.Count}, для проверки нужно минимум 3";

            sb.AppendLine($"[FenceProbe] прямая 10 м: прогонов {path.runs.Count}, панелей {panels.Count}, " +
                          $"span {panels[1].span:F2} м, тип «{type.name}»");

            // ---------- T1: проём в средней панели ----------
            {
                FenceOpening opening = FenceOpening.CreateDefault(0, 1, panels[1], type);
                FenceBuildOutput output = FenceStyleBuilder.Build(path, type, new[] { opening });

                try
                {
                    var names = new List<string>();
                    for (int i = 0; i < output.colliders.Count; i++) names.Add(output.colliders[i].name);

                    bool hasL = names.Contains("BC_wall_0_001_L");
                    bool hasR = names.Contains("BC_wall_0_001_R");
                    bool hasTop = names.Contains("BC_wall_0_001_TOP");
                    bool noPlain = !names.Contains("BC_wall_0_001");

                    Check("T1 коллайдеры портала", hasL && hasR && hasTop && noPlain,
                        $"_L={hasL}, _R={hasR}, _TOP={hasTop}, сплошного BC_wall_0_001 нет={noPlain}");

                    float maxY = 0f, minY = float.MaxValue;
                    float maxX = float.MinValue, minX = float.MaxValue;
                    int triangles = 0;
                    bool nan = false;

                    for (int s = 0; s < output.sections.Count; s++)
                    {
                        Mesh mesh = output.sections[s].mesh;
                        if (mesh == null) continue;

                        maxY = Mathf.Max(maxY, mesh.bounds.max.y);
                        minY = Mathf.Min(minY, mesh.bounds.min.y);
                        maxX = Mathf.Max(maxX, mesh.bounds.max.x);
                        minX = Mathf.Min(minX, mesh.bounds.min.x);

                        for (int m = 0; m < mesh.subMeshCount; m++)
                            triangles += (int)(mesh.GetIndexCount(m) / 3);

                        Vector3[] verts = mesh.vertices;
                        for (int v = 0; v < verts.Length; v++)
                        {
                            if (float.IsNaN(verts[v].x) || float.IsNaN(verts[v].y) || float.IsNaN(verts[v].z))
                            {
                                nan = true;
                                break;
                            }
                        }
                    }

                    Check("T1 габарит портала",
                        maxY > 2.45f && maxY < 2.75f && Mathf.Abs(minY) < 0.01f,
                        $"bounds y {minY:F3}…{maxY:F3} м (ожидали 0…~2,62), x {minX:F3}…{maxX:F3} м");

                    Check("T1 меш", triangles > 200 && !nan, $"треугольников {triangles}, NaN={nan}");

                    bool passWarn = output.warnings.Exists(w => w.Contains("световой проход") || w.Contains("панель не найдена"));
                    Check("T1 без предупреждений о проёме", !passWarn,
                        output.warnings.Count == 0 ? "предупреждений нет" : string.Join(" | ", output.warnings));
                }
                finally
                {
                    output.ReleaseMeshes();
                }
            }

            // ---------- T2: выключенный проём ----------
            {
                FenceOpening opening = FenceOpening.CreateDefault(0, 1, panels[1], type);
                opening.enabled = false;
                FenceBuildOutput output = FenceStyleBuilder.Build(path, type, new[] { opening });

                try
                {
                    var names = new List<string>();
                    for (int i = 0; i < output.colliders.Count; i++) names.Add(output.colliders[i].name);

                    Check("T2 выключенный проём = обычная панель",
                        names.Contains("BC_wall_0_001") && !names.Contains("BC_wall_0_001_L"),
                        $"BC_wall_0_001={names.Contains("BC_wall_0_001")}");
                }
                finally
                {
                    output.ReleaseMeshes();
                }
            }

            // ---------- T3: два проёма в одной панели ----------
            {
                FenceOpening first = FenceOpening.CreateDefault(0, 1, panels[1], type);
                FenceOpening second = FenceOpening.CreateDefault(0, 1, panels[1], type);
                FenceBuildOutput output = FenceStyleBuilder.Build(path, type, new[] { first, second });

                try
                {
                    bool duplicateWarn = output.warnings.Exists(w => w.Contains("уже занята"));
                    Check("T3 дубликат панели", duplicateWarn,
                        duplicateWarn ? "предупреждение есть" : "предупреждения нет");
                }
                finally
                {
                    output.ReleaseMeshes();
                }
            }

            // ---------- T4: индексы съехали, проём едет по якорю ----------
            {
                FenceOpening moved = FenceOpening.CreateDefault(0, 99, panels[2], type);
                FenceBuildOutput output = FenceStyleBuilder.Build(path, type, new[] { moved });

                try
                {
                    var names = new List<string>();
                    for (int i = 0; i < output.colliders.Count; i++) names.Add(output.colliders[i].name);

                    bool reboundWarn = output.warnings.Exists(w => w.Contains("перепривязан"));
                    bool landed = names.Contains("BC_wall_0_002_L");

                    Check("T4 перепривязка по якорю", reboundWarn && landed,
                        $"предупреждение={reboundWarn}, портал в панели 2={landed}");
                }
                finally
                {
                    output.ReleaseMeshes();
                }
            }

            // ---------- T5: на прутковом заборе проёмов нет ----------
            {
                FenceTypeDefinition bar = AssetDatabase.LoadAssetAtPath<FenceTypeDefinition>(BarTypePath);
                if (bar == null)
                {
                    Check("T5 Bar предупреждает", false, $"нет ассета {BarTypePath}");
                }
                else
                {
                    FenceOpening opening = FenceOpening.CreateDefault(0, 1, panels[1], type);
                    FenceBuildOutput output = FenceStyleBuilder.Build(path, bar, new[] { opening });

                    try
                    {
                        bool warned = output.warnings.Exists(w => w.Contains("только кирпичный"));
                        Check("T5 Bar предупреждает", warned,
                            warned ? "предупреждение есть" : "предупреждения нет");
                    }
                    finally
                    {
                        output.ReleaseMeshes();
                    }
                }
            }

            // ---------- T6 (ARCH02): столб следующей панели не дублирует правый пилон ----------
            {
                FenceOpening opening = FenceOpening.CreateDefault(0, 1, panels[1], type);
                FenceBuildOutput output = FenceStyleBuilder.Build(path, type, new[] { opening });

                try
                {
                    var names = new List<string>();
                    for (int i = 0; i < output.colliders.Count; i++) names.Add(output.colliders[i].name);

                    bool ok = names.Contains("BC_wall_0_001_R") &&
                              !names.Contains("BC_pillar_0_002") &&
                              names.Contains("BC_pillar_0_003");

                    Check("T6 соседний столб убран (ARCH02)", ok,
                        $"BC_pillar_0_002 (дубль пилона) отсутствует={!names.Contains("BC_pillar_0_002")}, " +
                        $"BC_pillar_0_003 на месте={names.Contains("BC_pillar_0_003")}");
                }
                finally
                {
                    output.ReleaseMeshes();
                }
            }

            // ---------- T7 (ARCH03): пилон ниже плато на величину плеча, пилон шире столба ----------
            float shoulderDiffFlat = float.NaN;
            {
                FenceOpening opening = FenceOpening.CreateDefault(0, 1, panels[1], type);
                FenceBuildOutput output = FenceStyleBuilder.Build(path, type, new[] { opening });

                try
                {
                    float topL = float.NaN, topTop = float.NaN, pierWidth = 0f;
                    for (int i = 0; i < output.colliders.Count; i++)
                    {
                        FenceBoxSpec spec = output.colliders[i];
                        float top = spec.center.y + spec.size.y * 0.5f;
                        if (spec.name == "BC_wall_0_001_L") { topL = top; pierWidth = spec.size.x; }
                        if (spec.name == "BC_wall_0_001_TOP") topTop = top;
                    }

                    shoulderDiffFlat = topTop - topL;
                    bool sloped = !float.IsNaN(topL) && !float.IsNaN(topTop) &&
                                  shoulderDiffFlat > 0.05f && shoulderDiffFlat < 1.2f;
                    bool wider = Mathf.Abs(pierWidth - MasonryFenceStyle.GatePierWidth(type)) < 0.001f &&
                                 pierWidth > type.postSize + 0.01f;

                    Check("T7 скошенные плечи портала (ARCH03)", sloped && wider,
                        $"верх пилона {topL:F3} м ниже верха перекрытия {topTop:F3} м на {shoulderDiffFlat:F3} м, " +
                        $"ширина пилона {pierWidth:F2} м (столб {type.postSize:F2} м)");
                }
                finally
                {
                    output.ReleaseMeshes();
                }
            }

            // ---------- T7b (ARCH03): на склоне плечо то же, что на ровном (baseY не двоится) ----------
            {
                var slopeSpline = SplineFactory.CreateLinear(new[] { new float3(0, 0, 0), new float3(10, 2.5f, 0) });
                FencePath slopePath = FencePath.Build(slopeSpline, type.ToPathSettings());
                List<MasonryFenceStyle.MasonryPanel> slopePanels =
                    MasonryFenceStyle.Layout(slopePath.runs[0], type, null);

                FenceOpening opening = FenceOpening.CreateDefault(0, 1, slopePanels[1], type);
                FenceBuildOutput output = FenceStyleBuilder.Build(slopePath, type, new[] { opening });

                try
                {
                    float topL = float.NaN, topTop = float.NaN;
                    for (int i = 0; i < output.colliders.Count; i++)
                    {
                        FenceBoxSpec spec = output.colliders[i];
                        float top = spec.center.y + spec.size.y * 0.5f;
                        if (spec.name == "BC_wall_0_001_L") topL = top;
                        if (spec.name == "BC_wall_0_001_TOP") topTop = top;
                    }

                    float shoulderDiffSlope = topTop - topL;
                    bool same = !float.IsNaN(shoulderDiffSlope) && !float.IsNaN(shoulderDiffFlat) &&
                                Mathf.Abs(shoulderDiffSlope - shoulderDiffFlat) < 0.02f;

                    Check("T7b плечо портала на склоне (ARCH03)", same,
                        $"панель на y≈{slopePanels[1].start.y:F2} м: плечо {shoulderDiffSlope:F3} м " +
                        $"(на ровном {shoulderDiffFlat:F3} м)");
                }
                finally
                {
                    output.ReleaseMeshes();
                }
            }

            // ---------- T8 (ARCH02): два соседних портала делят пилон ----------
            {
                FenceOpening first = FenceOpening.CreateDefault(0, 1, panels[1], type);
                FenceOpening second = FenceOpening.CreateDefault(0, 2, panels[2], type);
                FenceBuildOutput output = FenceStyleBuilder.Build(path, type, new[] { first, second });

                try
                {
                    var names = new List<string>();
                    for (int i = 0; i < output.colliders.Count; i++) names.Add(output.colliders[i].name);

                    bool ok = names.Contains("BC_wall_0_001_R") &&
                              !names.Contains("BC_wall_0_002_L") &&
                              names.Contains("BC_wall_0_002_R") &&
                              !names.Contains("BC_pillar_0_003");

                    Check("T8 соседние порталы делят пилон (ARCH02)", ok,
                        $"_001_R={names.Contains("BC_wall_0_001_R")}, _002_L отсутствует={!names.Contains("BC_wall_0_002_L")}, " +
                        $"_002_R={names.Contains("BC_wall_0_002_R")}, BC_pillar_0_003 отсутствует={!names.Contains("BC_pillar_0_003")}");
                }
                finally
                {
                    output.ReleaseMeshes();
                }
            }

            // ---------- T9 (ARCH03): адаптация к высокому широкому забору ----------
            {
                FenceTypeDefinition tall = type.ResolveFor(2.5f, 7.5f);
                try
                {
                    FencePath tallPath = FencePath.Build(spline, tall.ToPathSettings());
                    List<MasonryFenceStyle.MasonryPanel> tallPanels =
                        MasonryFenceStyle.Layout(tallPath.runs[0], tall, null);

                    FenceOpening opening = FenceOpening.CreateDefault(0, 0, tallPanels[0], tall);
                    FenceBuildOutput output = FenceStyleBuilder.Build(tallPath, tall, new[] { opening });

                    try
                    {
                        float bottomTop = float.NaN, topL = float.NaN, topTop = float.NaN;
                        for (int i = 0; i < output.colliders.Count; i++)
                        {
                            FenceBoxSpec spec = output.colliders[i];
                            if (spec.name == "BC_wall_0_000_TOP")
                            {
                                bottomTop = spec.center.y - spec.size.y * 0.5f;
                                topTop = spec.center.y + spec.size.y * 0.5f;
                            }
                            if (spec.name == "BC_wall_0_000_L")
                                topL = spec.center.y + spec.size.y * 0.5f;
                        }

                        // замок адаптивного дефолта для забора 2,5 м: max(2,0; 2,5+0,45) = 2,95 м —
                        // низ бокса _TOP стоит ровно на короне; плечо пилона ниже перекрытия
                        bool crownOk = !float.IsNaN(bottomTop) && Mathf.Abs(bottomTop - 2.95f) < 0.2f;
                        bool sloped = !float.IsNaN(topL) && !float.IsNaN(topTop) && topL < topTop - 0.05f;

                        Check("T9 адаптация к забору 2,5 м / шаг 7,5 м (ARCH03)", crownOk && sloped,
                            $"замок ≈{bottomTop:F2} м (целевой 2,95 м), верх пилона {topL:F2} м, " +
                            $"перекрытие {topTop:F2} м, rise={opening.archRise:F2} м, spring={opening.springHeight:F2} м");
                    }
                    finally
                    {
                        output.ReleaseMeshes();
                    }
                }
                finally
                {
                    if (tall != type) UnityEngine.Object.DestroyImmediate(tall);
                }
            }

            // ---------- T10 (ARCH04): в МЕШЕ плечи ниже плато, середина на плато ----------
            {
                FenceOpening opening = FenceOpening.CreateDefault(0, 1, panels[1], type);
                FenceBuildOutput output = FenceStyleBuilder.Build(path, type, new[] { opening });

                try
                {
                    float pw = MasonryFenceStyle.GatePierWidth(type);
                    float xA = panels[1].start.x, xB = panels[1].end.x;
                    float overall = float.MinValue, shoulder = float.MinValue, middle = float.MinValue;

                    for (int s = 0; s < output.sections.Count; s++)
                    {
                        Mesh mesh = output.sections[s].mesh;
                        if (mesh == null) continue;
                        var mtx = Matrix4x4.TRS(output.sections[s].localPosition,
                            output.sections[s].localRotation, Vector3.one);

                        Vector3[] verts = mesh.vertices;
                        for (int v = 0; v < verts.Length; v++)
                        {
                            Vector3 w = mtx.MultiplyPoint(verts[v]);
                            overall = Mathf.Max(overall, w.y);
                            if (w.x >= xA + pw * 0.5f && w.x <= xA + pw * 0.5f + 0.10f)
                                shoulder = Mathf.Max(shoulder, w.y);
                            if (w.x >= (xA + xB) * 0.5f - 0.2f && w.x <= (xA + xB) * 0.5f + 0.2f)
                                middle = Mathf.Max(middle, w.y);
                        }
                    }

                    bool shoulderLower = shoulder > float.MinValue + 1f && shoulder < overall - 0.08f;
                    bool middleOnPlateau = middle > overall - 0.02f;

                    Check("T10 меш: плечи ниже плато (ARCH04)", shoulderLower && middleOnPlateau,
                        $"макс. y общий {overall:F3} м, у пилона {shoulder:F3} м, в середине {middle:F3} м");
                }
                finally
                {
                    output.ReleaseMeshes();
                }
            }

            // ---------- T11 (ARCH05): арка центром на столбе узла 2 ----------
            {
                FenceOpening centered = FenceOpening.CreateCentered(0, 2, panels[1], panels[2], type);
                FenceBuildOutput output = FenceStyleBuilder.Build(path, type, new[] { centered });

                try
                {
                    var specs = new Dictionary<string, FenceBoxSpec>();
                    for (int i = 0; i < output.colliders.Count; i++) specs[output.colliders[i].name] = output.colliders[i];

                    bool archOk = specs.ContainsKey("BC_wall_0_002_L") && specs.ContainsKey("BC_wall_0_002_R") &&
                                  specs.ContainsKey("BC_wall_0_002_TOP");
                    bool nodeGone = !specs.ContainsKey("BC_pillar_0_002");
                    bool stubsOk = specs.ContainsKey("BC_wall_0_001") && specs.ContainsKey("BC_wall_0_002") &&
                                   Mathf.Abs(specs["BC_wall_0_001"].size.x - 1.3f) < 0.05f &&
                                   Mathf.Abs(specs["BC_wall_0_002"].size.x - 1.3f) < 0.05f;
                    bool centeredOk = specs.TryGetValue("BC_wall_0_002_TOP", out FenceBoxSpec top) &&
                                      Mathf.Abs(top.center.x - panels[2].start.x) < 0.02f;

                    Check("T11 арка центром на столбе (ARCH05)", archOk && nodeGone && stubsOk && centeredOk,
                        $"арка={archOk}, столб узла убран={nodeGone}, обрубки 1,3 м={stubsOk}, " +
                        $"центр перекрытия x={(specs.TryGetValue("BC_wall_0_002_TOP", out FenceBoxSpec t2) ? t2.center.x : float.NaN):F2} " +
                        $"(узел {panels[2].start.x:F2})");
                }
                finally
                {
                    output.ReleaseMeshes();
                }
            }

            // ---------- T12 (ARCH05): панельный проём и арка-центр на общей панели ----------
            {
                FenceOpening panelOpening = FenceOpening.CreateDefault(0, 1, panels[1], type);
                FenceOpening centered = FenceOpening.CreateCentered(0, 2, panels[1], panels[2], type);
                FenceBuildOutput output = FenceStyleBuilder.Build(path, type, new[] { panelOpening, centered });

                try
                {
                    var names = new List<string>();
                    for (int i = 0; i < output.colliders.Count; i++) names.Add(output.colliders[i].name);

                    bool conflictWarn = output.warnings.Exists(w => w.Contains("уже занята"));
                    bool panelArchBuilt = names.Contains("BC_wall_0_001_L");
                    bool centeredSkipped = !names.Contains("BC_wall_0_002_L");

                    Check("T12 конфликт на общей панели (ARCH05)", conflictWarn && panelArchBuilt && centeredSkipped,
                        $"предупреждение={conflictWarn}, панельная арка={panelArchBuilt}, арка-центр пропущена={centeredSkipped}");
                }
                finally
                {
                    output.ReleaseMeshes();
                }
            }

            // ---------- T13 (ARCH06): панельный проём с явной шириной 1,9 м ----------
            {
                FenceOpening opening = FenceOpening.CreateDefault(0, 1, panels[1], type);
                opening.openingWidth = 1.9f;
                FenceBuildOutput output = FenceStyleBuilder.Build(path, type, new[] { opening });

                try
                {
                    var specs = new Dictionary<string, FenceBoxSpec>();
                    for (int i = 0; i < output.colliders.Count; i++) specs[output.colliders[i].name] = output.colliders[i];

                    bool archOk = specs.ContainsKey("BC_wall_0_001_L") && specs.ContainsKey("BC_wall_0_001_R") &&
                                  specs.ContainsKey("BC_wall_0_001_TOP");
                    bool stubsOk = specs.TryGetValue("BC_wall_0_001_SL", out FenceBoxSpec sl) &&
                                   specs.TryGetValue("BC_wall_0_001_SR", out FenceBoxSpec sr) &&
                                   Mathf.Abs(sl.size.x - 0.35f) < 0.05f && Mathf.Abs(sr.size.x - 0.35f) < 0.05f;
                    bool noPlain = !specs.ContainsKey("BC_wall_0_001");
                    bool startPillarKept = specs.ContainsKey("BC_pillar_0_001");
                    float centerX = specs.TryGetValue("BC_wall_0_001_TOP", out FenceBoxSpec top) ? top.center.x : float.NaN;
                    bool centeredOk = Mathf.Abs(centerX - (panels[1].start.x + panels[1].span * 0.5f)) < 0.02f;

                    Check("T13 явная ширина в панели (ARCH06)", archOk && stubsOk && noPlain && startPillarKept && centeredOk,
                        $"арка={archOk}, обрубки _SL/_SR по 0,35 м={stubsOk}, сплошной стены нет={noPlain}, " +
                        $"стартовый столб на месте={startPillarKept}, центр x={centerX:F2}");
                }
                finally
                {
                    output.ReleaseMeshes();
                }
            }

            // ---------- T14 (ARCH06): арка-центр с явной шириной 1,8 м ----------
            {
                FenceOpening centered = FenceOpening.CreateCentered(0, 2, panels[1], panels[2], type);
                centered.openingWidth = 1.8f;
                FenceBuildOutput output = FenceStyleBuilder.Build(path, type, new[] { centered });

                try
                {
                    var specs = new Dictionary<string, FenceBoxSpec>();
                    for (int i = 0; i < output.colliders.Count; i++) specs[output.colliders[i].name] = output.colliders[i];

                    bool archOk = specs.ContainsKey("BC_wall_0_002_L") && specs.ContainsKey("BC_wall_0_002_TOP");
                    bool nodeGone = !specs.ContainsKey("BC_pillar_0_002");
                    bool stubsOk = specs.TryGetValue("BC_wall_0_001", out FenceBoxSpec sl) &&
                                   specs.TryGetValue("BC_wall_0_002", out FenceBoxSpec sr) &&
                                   Mathf.Abs(sl.size.x - 1.7f) < 0.05f && Mathf.Abs(sr.size.x - 1.7f) < 0.05f;
                    float centerX = specs.TryGetValue("BC_wall_0_002_TOP", out FenceBoxSpec top) ? top.center.x : float.NaN;
                    bool centeredOk = Mathf.Abs(centerX - panels[2].start.x) < 0.02f;

                    Check("T14 арка-центр с явной шириной (ARCH06)", archOk && nodeGone && stubsOk && centeredOk,
                        $"арка={archOk}, столб узла убран={nodeGone}, обрубки по 1,7 м={stubsOk}, центр x={centerX:F2}");
                }
                finally
                {
                    output.ReleaseMeshes();
                }
            }

            // ---------- T15 (ARCH07): арка-центр, сдвиг +0,8 м от узла ----------
            {
                FenceOpening centered = FenceOpening.CreateCentered(0, 2, panels[1], panels[2], type);
                centered.centerOffset = 0.8f;
                FenceBuildOutput output = FenceStyleBuilder.Build(path, type, new[] { centered });

                try
                {
                    var specs = new Dictionary<string, FenceBoxSpec>();
                    for (int i = 0; i < output.colliders.Count; i++) specs[output.colliders[i].name] = output.colliders[i];

                    bool archOk = specs.ContainsKey("BC_wall_0_002_L") && specs.ContainsKey("BC_wall_0_002_TOP");
                    bool nodeGone = !specs.ContainsKey("BC_pillar_0_002");
                    bool stubsOk = specs.TryGetValue("BC_wall_0_001", out FenceBoxSpec sl) &&
                                   specs.TryGetValue("BC_wall_0_002", out FenceBoxSpec sr) &&
                                   Mathf.Abs(sl.size.x - 2.1f) < 0.05f && Mathf.Abs(sr.size.x - 0.5f) < 0.05f;
                    float centerX = specs.TryGetValue("BC_wall_0_002_TOP", out FenceBoxSpec top) ? top.center.x : float.NaN;
                    bool shiftedOk = Mathf.Abs(centerX - (panels[2].start.x + 0.8f)) < 0.02f;

                    Check("T15 арка-центр со сдвигом (ARCH07)", archOk && nodeGone && stubsOk && shiftedOk,
                        $"арка={archOk}, столб узла убран={nodeGone}, обрубки 2,1/0,5 м={stubsOk}, центр x={centerX:F2} " +
                        $"(узел {panels[2].start.x:F2} + 0,8)");
                }
                finally
                {
                    output.ReleaseMeshes();
                }
            }

            // ---------- T16 (ARCH07): панель 7,5 м, ширина 5 + сдвиг +1,0 ----------
            {
                FenceTypeDefinition tall = type.ResolveFor(2.5f, 7.5f);
                try
                {
                    FencePath tallPath = FencePath.Build(spline, tall.ToPathSettings());
                    List<MasonryFenceStyle.MasonryPanel> tallPanels =
                        MasonryFenceStyle.Layout(tallPath.runs[0], tall, null);

                    FenceOpening opening = FenceOpening.CreateDefault(0, 0, tallPanels[0], tall);
                    opening.openingWidth = 5.0f;
                    opening.centerOffset = 1.0f;
                    FenceBuildOutput output = FenceStyleBuilder.Build(tallPath, tall, new[] { opening });

                    try
                    {
                        var specs = new Dictionary<string, FenceBoxSpec>();
                        for (int i = 0; i < output.colliders.Count; i++) specs[output.colliders[i].name] = output.colliders[i];

                        bool archOk = specs.ContainsKey("BC_wall_0_000_L") && specs.ContainsKey("BC_wall_0_000_TOP");
                        bool stubsOk = specs.TryGetValue("BC_wall_0_000_SL", out FenceBoxSpec sl) &&
                                       specs.TryGetValue("BC_wall_0_000_SR", out FenceBoxSpec sr) &&
                                       Mathf.Abs(sl.size.x - 2.35f) < 0.06f && Mathf.Abs(sr.size.x - 0.35f) < 0.06f;
                        float centerX = specs.TryGetValue("BC_wall_0_000_TOP", out FenceBoxSpec top) ? top.center.x : float.NaN;
                        // центр панели 3,75 + сдвиг 1,0 = 4,75 (ширина клампится отрезком 0,35 справа)
                        bool shiftedOk = Mathf.Abs(centerX - 4.75f) < 0.05f;

                        Check("T16 панельная арка со сдвигом (ARCH07)", archOk && stubsOk && shiftedOk,
                            $"арка={archOk}, обрубки _SL/_SR 2,35/0,35 м={stubsOk}, центр x={centerX:F2} (цель 4,75)");
                    }
                    finally
                    {
                        output.ReleaseMeshes();
                    }
                }
                finally
                {
                    if (tall != type) UnityEngine.Object.DestroyImmediate(tall);
                }
            }

            sb.AppendLine($"[FenceProbe] ИТОГО: {pass} PASS / {fail} FAIL");
            return sb.ToString();
        }
    }
}
