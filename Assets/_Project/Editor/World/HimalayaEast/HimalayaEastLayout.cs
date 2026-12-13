// HimalayaEastLayout.cs (T-HIMALAYA01) — раскладка центральной ветки 1-0…10-0 и ответвлений
// + скульптура террейна к востоку от Примума (гималайская гряда и отроги).
// Дизайн: docs/dev/T-HIMALAYA01_EAST_BRANCHES.md. Меню: ProjectC/World/Himalaya East/…
// Паттерн высоты — как TerrainWaterDeepen (T-WATER02): GetHeights индексируется [z,x],
// внутренняя сетка world[x,z] в метрах, защита дисками поселений, SetHeights целиком.

using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using ProjectC.Editor.FarmGenerator;

namespace ProjectC.EditorTools.HimalayaEast
{
    /// <summary>Детерминированный RNG (xorshift64): раскладка не зависит от рантайма System.Random.</summary>
    internal struct Rng
    {
        private ulong _s;
        public Rng(ulong seed) { _s = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; }
        public double Next01()
        {
            _s ^= _s << 13; _s ^= _s >> 7; _s ^= _s << 17;
            return (_s >> 11) * (1.0 / 9007199254740992.0);
        }
        public double Range(double a, double b) => a + (b - a) * Next01();
        public int RangeInt(int a, int b) => a + (int)(Next01() * (b - a)); // [a, b)
        public bool Coin() => Next01() < 0.5;
        public double PickSign() => Coin() ? 1.0 : -1.0;
    }

    public sealed class FarmSite
    {
        public string Code;          // "1-0", "3-4"
        public Vector2 XZ;
        public float YawDeg;
        public string NamespaceId;   // "Himalaya_1_0"
        public string DisplayName;
        public string Role;          // Центральный узел / Склад / Производство / Добыча
        public FarmMarketTheme Theme;
        public int Seed;
        public int Houses;
        public int Industrial;
        public int Pads;
        public bool IsCentral;
        public int CentralIndex;     // 1..10
        public int BranchIndex;      // 0 = центральная, далее 1..n
    }

    public sealed class LayoutData
    {
        public readonly List<FarmSite> Sites = new List<FarmSite>();
        public readonly List<FarmSite> Centrals = new List<FarmSite>();
        public readonly Dictionary<int, List<FarmSite>> Branches = new Dictionary<int, List<FarmSite>>();
        public readonly List<Vector2> CrestPoints = new List<Vector2>();
    }

    internal sealed class ProtectedDisc { public Vector2 C; public float R; public string Name; }
    internal sealed class Bump { public float X, Z, Amp, Sigma; }

    public static partial class HimalayaEastBuilder
    {
        private const ulong LayoutSeed = 20261213UL;
        private const string TerrainGuid = "196ca9d2684de5f4db5e95878bf42e80"; // канонический Terrain_0_0 (T-WATER02)
        private const float MapSize = 80000f;
        private const string ContainerName = "HimalayaEast_Generated";

        // Ручные поселения (замер bounds-центров 2026-12-13) — террейн здесь НЕ меняем.
        internal static readonly ProtectedDisc[] ProtectedSettlements =
        {
            new ProtectedDisc { Name = "PRIMUM", C = new Vector2(39460f, 40000f), R = 3000f },
            new ProtectedDisc { Name = "Farm0_0", C = new Vector2(45402f, 39554f), R = 1750f },
            new ProtectedDisc { Name = "Farm0_1", C = new Vector2(45299f, 37614f), R = 1450f },
            new ProtectedDisc { Name = "Farm0_2", C = new Vector2(46802f, 36455f), R = 1650f },
            new ProtectedDisc { Name = "Farm0_3", C = new Vector2(46753f, 35352f), R = 1550f },
            new ProtectedDisc { Name = "Farm0_4", C = new Vector2(47714f, 34877f), R = 1850f },
            new ProtectedDisc { Name = "MegaFarm", C = new Vector2(56538f, 24630f), R = 2300f },
            new ProtectedDisc { Name = "Secund", C = new Vector2(35044f, 49744f), R = 2900f },
        };

        // Существующие паромные коридоры (ParomRoute_01/02, якоря-якоря) — не трогаем.
        private static readonly Vector2[][] ExistingRoutePts =
        {
            new[] { new Vector2(40246f, 40007f), new Vector2(40334f, 40007f), new Vector2(45375f, 39392f) },
            new[]
            {
                new Vector2(47810f, 34950f), new Vector2(46866f, 35385f), new Vector2(47219f, 36320f),
                new Vector2(46895f, 36540f), new Vector2(45367f, 37556f), new Vector2(45530f, 37556f),
                new Vector2(45420f, 39381f),
            },
        };

        private static readonly string[] BranchNewThemes = { "Лесозаготовка", "Поля и теплицы", "Волокно", "Сад", "Скот", "Пасека", "Травы" };

        // ---------------- Раскладка ----------------

        // Центральная ось — строго на восток: Примум (40000) → 0-0 (Z=39668) → далее на восток
        // с малым меандром ±600 м вокруг Z≈39600 (без ухода на юг/север).
        private static float CrestZ(float x)
        {
            float dx = x - 45402f;
            return 39550f + Mathf.Sin(dx / 3400f) * 600f + Mathf.Sin(dx / 1200f + 1.7f) * 200f;
        }

        private static float CrestTangentYaw(float x)
        {
            float dz = CrestZ(x + 300f) - CrestZ(x - 300f);
            return Mathf.Atan2(600f, dz) * Mathf.Rad2Deg; // направление на восток вдоль гребня
        }

        private static string ThemeRu(FarmMarketTheme t)
        {
            switch (t)
            {
                case FarmMarketTheme.Timber: return "Лесозаготовка";
                case FarmMarketTheme.Crops: return "Поля и теплицы";
                case FarmMarketTheme.Fiber: return "Волокно";
                case FarmMarketTheme.Orchard: return "Сад";
                case FarmMarketTheme.Livestock: return "Скот";
                case FarmMarketTheme.Apiary: return "Пасека";
                case FarmMarketTheme.Artisan: return "Ремёсла";
                case FarmMarketTheme.Carpentry: return "Столярка";
                case FarmMarketTheme.Herbal: return "Травы";
                default: return t.ToString();
            }
        }

        public static LayoutData BuildLayout()
        {
            var rng = new Rng(LayoutSeed);
            var layout = new LayoutData();

            // Гребень центральной гряды (полилиния каждые ~900 м).
            layout.CrestPoints.Add(new Vector2(40600f, CrestZ(41800f) + 120f));
            for (float x = 41800f; x <= 79600f; x += 900f)
                layout.CrestPoints.Add(new Vector2(x, CrestZ(x)));

            // Центральные узлы 1-0 … 10-0 — от 0-0 (45402, 39668) на восток.
            var committed = new List<Vector2> { new Vector2(45402f, 39668f) };
            float curX = 45402f;
            var hubThemes = new[]
            {
                FarmMarketTheme.Crops, FarmMarketTheme.Timber, FarmMarketTheme.Fiber,
                FarmMarketTheme.Orchard, FarmMarketTheme.Artisan, FarmMarketTheme.Livestock,
            };
            for (int k = 1; k <= 10; k++)
            {
                curX += (float)rng.Range(3050.0, 3380.0);
                float off = (float)(rng.Range(120.0, 320.0) * rng.PickSign());
                var xz = new Vector2(curX, CrestZ(curX) + off);
                var site = new FarmSite
                {
                    Code = k + "-0",
                    XZ = xz,
                    YawDeg = CrestTangentYaw(curX) + (float)rng.Range(-18.0, 18.0),
                    NamespaceId = "Himalaya_" + k + "_0",
                    Role = "Центральный узел",
                    Theme = hubThemes[rng.RangeInt(0, hubThemes.Length)],
                    Seed = 7100 + k * 131,
                    Houses = 8, Industrial = 4, Pads = 3,
                    IsCentral = true, CentralIndex = k, BranchIndex = 0,
                };
                site.DisplayName = "Центральная " + site.Code;
                layout.Sites.Add(site);
                layout.Centrals.Add(site);
                committed.Add(xz);
            }

            // Ответвления: направление север/юг по сиду, 4–8 ферм, валидация расстояний.
            var baseThemes = new[]
            {
                FarmMarketTheme.Timber, FarmMarketTheme.Crops, FarmMarketTheme.Fiber,
                FarmMarketTheme.Orchard, FarmMarketTheme.Livestock, FarmMarketTheme.Apiary, FarmMarketTheme.Herbal,
            };
            foreach (var central in layout.Centrals)
            {
                int k = central.CentralIndex;
                List<Vector2> best = null;
                List<Vector2> bestPartial = null;
                string lastFail = "";
                for (int attempt = 0; attempt < 40 && best == null; attempt++)
                {
                    double side;
                    if (attempt == 0) side = rng.PickSign();
                    else if (attempt == 1) side = -1.0; // вторая попытка — гарантированно противоположная сторона
                    else side = rng.PickSign();
                    var dir = new Vector2((float)rng.Range(-0.30, 0.52), (float)side).normalized;
                    int n = rng.RangeInt(4, 9);
                    var pts = new List<Vector2>();
                    var walk = new List<Vector2>(committed) { central.XZ };
                    var pos = central.XZ;
                    var d = dir;
                    bool ok = true;
                    for (int i = 1; i <= n; i++)
                    {
                        float ang = (float)rng.Range(-0.10, 0.10);
                        float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                        d = new Vector2(d.x * ca - d.y * sa, d.x * sa + d.y * ca).normalized;
                        pos = pos + d * (float)rng.Range(2700.0, 3350.0);
                        if (pos.x < 1700f || pos.x > 78300f || pos.y < 1700f || pos.y > 78300f) { ok = false; lastFail = $"margin i={i} pos=({pos.x:F0},{pos.y:F0})"; break; }
                        bool bad = false;
                        foreach (var p in ProtectedSettlements)
                            if (Vector2.Distance(pos, p.C) < Mathf.Max(2400f, p.R + 650f)) { bad = true; lastFail = $"protected {p.Name} i={i} pos=({pos.x:F0},{pos.y:F0})"; break; }
                        if (bad) { ok = false; break; }
                        foreach (var c in walk)
                            if (Vector2.Distance(pos, c) < 1900f) { bad = true; lastFail = $"walk i={i} pos=({pos.x:F0},{pos.y:F0}) near=({c.x:F0},{c.y:F0})"; break; }
                        if (bad) { ok = false; break; }
                        pts.Add(pos);
                        walk.Add(pos);
                    }
                    if (ok) best = pts;
                    else if (bestPartial == null || pts.Count > bestPartial.Count) bestPartial = pts;
                }
                if (best == null) best = bestPartial; // укороченная ветка — только после всех попыток
                if (best == null || best.Count < 4)
                    Debug.LogWarning($"[HimalayaEast] ветка {k}-0 укорочена/пуста: ферм={(best != null ? best.Count.ToString() : "0")}, последняя неудача: {lastFail}");
                var branch = new List<FarmSite>();
                var baseTheme = baseThemes[rng.RangeInt(0, baseThemes.Length)];
                int n2 = best != null ? best.Count : 0;
                for (int i = 1; i <= n2; i++)
                {
                    string role; FarmMarketTheme theme; int houses, ind, pads;
                    if (i == 1) { role = "Склад"; theme = baseTheme; houses = 3; ind = 5; pads = 2; }
                    else if (i == n2) { role = "Добыча"; theme = baseTheme; houses = 4; ind = 2; pads = 1; }
                    else
                    {
                        role = "Производство";
                        theme = (i % 3 == 0) ? FarmMarketTheme.Artisan : FarmMarketTheme.Carpentry;
                        if (baseTheme == FarmMarketTheme.Timber && theme == FarmMarketTheme.Artisan) theme = FarmMarketTheme.Carpentry;
                        houses = 5; ind = 4; pads = 2;
                    }
                    var prev = i == 1 ? central.XZ : best[i - 2];
                    var next = i == n2 ? best[i - 1] + (best[i - 1] - prev) : best[i];
                    var move = (next - prev);
                    float yaw = Mathf.Atan2(move.x, move.y) * Mathf.Rad2Deg + (float)rng.Range(-25.0, 25.0);
                    var site = new FarmSite
                    {
                        Code = k + "-" + i,
                        XZ = best[i - 1],
                        YawDeg = yaw,
                        NamespaceId = "Himalaya_" + k + "_" + i,
                        Role = role,
                        Theme = theme,
                        Seed = 7100 + k * 131 + i * 17,
                        Houses = houses, Industrial = ind, Pads = pads,
                        IsCentral = false, CentralIndex = k, BranchIndex = i,
                    };
                    site.DisplayName = k + "-" + i + " · " + role + " (" + ThemeRu(theme) + ")";
                    layout.Sites.Add(site);
                    branch.Add(site);
                    committed.Add(best[i - 1]);
                }
                layout.Branches[k] = branch;
            }
            return layout;
        }

        // ---------------- Меню 1: превью ----------------

        [MenuItem("ProjectC/World/Himalaya East/1. Preview Layout + Terrain (dry-run)", false, 1)]
        public static void PreviewMenu()
        {
            var layout = BuildLayout();
            var sb = new StringBuilder();
            sb.AppendLine("[HimalayaEast] PREVIEW (dry-run, ничего не применено)");
            sb.AppendLine("Ферм всего: " + layout.Sites.Count + " (центральных " + layout.Centrals.Count + ")");
            foreach (var s in layout.Sites)
                sb.AppendLine($"  {s.Code,-5} XZ=({s.XZ.x:F0},{s.XZ.y:F0}) yaw={s.YawDeg:F0} {s.Role} / {ThemeRu(s.Theme)} ns={s.NamespaceId} seed={s.Seed}");
            foreach (var kv in layout.Branches)
            {
                var b = kv.Value;
                if (b.Count == 0) { sb.AppendLine($"  ветка {kv.Key}-0: ПУСТА (валидатор не нашёл ход)"); continue; }
                float dirZ = b[0].XZ.y - layout.Centrals[kv.Key - 1].XZ.y;
                sb.AppendLine($"  ветка {kv.Key}-0: ферм={b.Count}, направление={(dirZ >= 0 ? "север" : "юг")}");
            }
            string assetPath = AssetDatabase.GUIDToAssetPath(TerrainGuid);
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(assetPath);
            if (data == null) { sb.AppendLine("TerrainData НЕ найден по GUID " + TerrainGuid); Debug.Log(sb.ToString()); return; }
            var layers = new List<string>();
            foreach (var l in data.terrainLayers) layers.Add(l != null ? l.name : "<null>");
            sb.AppendLine("TerrainData: " + assetPath + " size=" + data.size + " res=" + data.heightmapResolution + " alphamap=" + data.alphamapResolution + " layers=[" + string.Join(",", layers) + "]");
            var h = ComputeSculptedHeights(data, layout, out var stats);
            sb.AppendLine(stats);
            int res = data.heightmapResolution;
            foreach (var c in layout.Centrals)
                sb.AppendLine($"  central {c.Code} XZ=({c.XZ.x:F0},{c.XZ.y:F0}) padH(финал)={SampleGrid(h, c.XZ.x, c.XZ.y, data):F0}");
            Debug.Log(sb.ToString());
        }

        // ---------------- Меню 2: скульптура террейна ----------------

        [MenuItem("ProjectC/World/Himalaya East/2. Sculpt Terrain (Apply)", false, 2)]
        public static void SculptMenu()
        {
            var layout = BuildLayout();
            string assetPath = AssetDatabase.GUIDToAssetPath(TerrainGuid);
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(assetPath);
            if (data == null) { Debug.LogError("[HimalayaEast] TerrainData не найден по GUID"); return; }
            int res = data.heightmapResolution;
            var h = ComputeSculptedHeights(data, layout, out var stats);
            var norm = new float[res, res]; // обратно в раскладку GetHeights [z,x]
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                    norm[z, x] = h[x, z] / data.size.y;
            data.SetHeights(0, 0, norm);
            EditorUtility.SetDirty(data);
            UpdateEastAlphamap(data, h);
            AssetDatabase.SaveAssets();
            Debug.Log("[HimalayaEast] APPLIED: террейн пересечён.\n" + stats);
        }

        // ---------------- Скульптура: ядро ----------------

        private sealed class SculptStats
        {
            public int ChangedCells, TotalCells;
            public float MaxUp, MaxDown;
            public int SeaBefore, SeaAfter;
            public readonly StringBuilder Lines = new StringBuilder();
            public override string ToString() =>
                $"cellsChanged={ChangedCells}/{TotalCells} maxUp=+{MaxUp:F0} maxDown={MaxDown:F0} belowSea {SeaBefore}->{SeaAfter}\n" + Lines;
        }

        private static float[,] ComputeSculptedHeights(TerrainData data, LayoutData layout, out string statsText)
        {
            var rng = new Rng(LayoutSeed ^ 0x5DEECE66DUL);
            int res = data.heightmapResolution;
            float cell = data.size.x / (res - 1);
            var srcN = data.GetHeights(0, 0, res, res); // [z,x], 0..1
            var h = new float[res, res];                 // [x,z], метры
            var orig = new float[res, res];
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                    orig[x, z] = h[x, z] = srcN[z, x] * data.size.y;

            var stats = new SculptStats { TotalCells = res * res };
            var sw = System.Diagnostics.Stopwatch.StartNew();

            // Маска защит: 1 = можно менять, 0 = не трогать.
            var mask = new float[res, res];
            for (int x = 0; x < res; x++) for (int z = 0; z < res; z++) mask[x, z] = 1f;
            foreach (var p in ProtectedSettlements)
                ApplyDiscMask(mask, res, cell, p.C.x, p.C.y, p.R, p.R + 1500f);
            foreach (var route in ExistingRoutePts)
                for (int i = 0; i + 1 < route.Length; i++)
                    ApplySegmentMask(mask, res, cell, route[i], route[i + 1], 800f, 2200f);
            var ruins = GameObject.Find("RuinsValleys");
            int ruinCount = 0;
            if (ruins != null)
            {
                foreach (Transform t in ruins.transform)
                {
                    ApplyDiscMask(mask, res, cell, t.position.x, t.position.z, 260f, 950f);
                    ruinCount++;
                }
            }

            // Регионный гейт по X: запад (Примум/Эверест) не трогаем вообще.
            var gate = new float[res];
            for (int x = 0; x < res; x++) gate[x] = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((x * cell - 40600f) / 2800f));

            // Штампы.
            var bumps = BuildBumps(layout, rng);
            var add = new float[res, res];
            foreach (var b in bumps)
            {
                float rad = b.Sigma * 3f;
                int x0 = Mathf.Max(0, Mathf.FloorToInt((b.X - rad) / cell));
                int x1 = Mathf.Min(res - 1, Mathf.CeilToInt((b.X + rad) / cell));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((b.Z - rad) / cell));
                int z1 = Mathf.Min(res - 1, Mathf.CeilToInt((b.Z + rad) / cell));
                float inv = 1f / (2f * b.Sigma * b.Sigma);
                for (int x = x0; x <= x1; x++)
                {
                    if (gate[x] <= 0f) continue;
                    float dx = x * cell - b.X;
                    for (int z = z0; z <= z1; z++)
                    {
                        float dz = z * cell - b.Z;
                        add[x, z] += b.Amp * Mathf.Exp(-(dx * dx + dz * dz) * inv) * gate[x];
                    }
                }
            }
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                    h[x, z] += add[x, z] * mask[x, z];
            Debug.Log($"[HimalayaEast] compute: mask+bumps {sw.ElapsedMilliseconds} ms (bumps={bumps.Count}) maxH={GridMax(h):F0}");
            sw.Restart();

            // Паромные коридоры новых маршрутов: понижаем только где террейн выше троса.
            var corridorRoutes = BuildCorridorRoutes(layout);
            foreach (var route in corridorRoutes)
            {
                for (int i = 0; i + 1 < route.Count; i++)
                {
                    var a = route[i]; var bpt = route[i + 1];
                    float hA = DiscAvg(h, res, cell, a.x, a.y, 300f);
                    float hB = DiscAvg(h, res, cell, bpt.x, bpt.y, 300f);
                    float segLen = Vector2.Distance(a, bpt);
                    float minX = Mathf.Min(a.x, bpt.x) - 800f, maxX = Mathf.Max(a.x, bpt.x) + 800f;
                    float minZ = Mathf.Min(a.y, bpt.y) - 800f, maxZ = Mathf.Max(a.y, bpt.y) + 800f;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt(minX / cell)), x1 = Mathf.Min(res - 1, Mathf.CeilToInt(maxX / cell));
                    int z0 = Mathf.Max(0, Mathf.FloorToInt(minZ / cell)), z1 = Mathf.Min(res - 1, Mathf.CeilToInt(maxZ / cell));
                    var ab = bpt - a;
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x * cell;
                        for (int z = z0; z <= z1; z++)
                        {
                            if (mask[x, z] <= 0f) continue;
                            float t = Mathf.Clamp01(((px - a.x) * ab.x + (z * cell - a.y) * ab.y) / (ab.sqrMagnitude + 1e-6f));
                            float cx = a.x + ab.x * t, cz = a.y + ab.y * t;
                            float dist = Mathf.Sqrt((px - cx) * (px - cx) + (z * cell - cz) * (z * cell - cz));
                            if (dist > 750f) continue;
                            float cableY = Mathf.Lerp(hA + 10f, hB + 10f, t) - Mathf.Sin(Mathf.PI * t) * segLen * 0.05f;
                            float target = cableY - 70f;
                            if (h[x, z] <= target) continue;
                            float w = (1f - S01(200f, 750f, dist)) * mask[x, z];
                            h[x, z] = h[x, z] + (target - h[x, z]) * w;
                        }
                    }
                }
            }

            Debug.Log($"[HimalayaEast] compute: corridors {sw.ElapsedMilliseconds} ms maxH={GridMax(h):F0}");
            sw.Restart();

            // Посадочные штампы новых ферм: НЕ плато — только пятно под башнями (~60 м), дальше
            // естественный склон гребня/отрога. Сами фермы стоят выше террейна (см. FarmLift),
            // и вниз от настилов идут адаптивные опоры (FarmPlatformSupportTool), как у Примума/ручных ферм.
            foreach (var s in layout.Sites)
            {
                float padH = DiscAvg(h, res, cell, s.XZ.x, s.XZ.y, 70f);
                ApplyPad(h, mask, res, cell, s.XZ.x, s.XZ.y, padH, 60f, 220f);
            }

            // Мягкий потолок и пол (без плоских мез: только экстремумы давятся).
            for (int x = 0; x < res; x++)
                for (int z = 0; z < res; z++)
                {
                    float v = h[x, z];
                    if (v > 4820f) v = 4820f + (v - 4820f) * 0.35f;
                    if (v > 4950f) v = 4950f;
                    if (v < 170f) v = 170f;
                    h[x, z] = v;
                    float d = v - orig[x, z];
                    if (Mathf.Abs(d) > 1f) stats.ChangedCells++;
                    if (d > stats.MaxUp) stats.MaxUp = d;
                    if (d < stats.MaxDown) stats.MaxDown = d;
                    if (orig[x, z] < 450f) stats.SeaBefore++;
                    if (v < 450f) stats.SeaAfter++;
                }
            foreach (var p in ProtectedSettlements)
            {
                float before = SampleGrid(orig, p.C.x, p.C.y, cell, res);
                float after = SampleGrid(h, p.C.x, p.C.y, cell, res);
                stats.Lines.AppendLine($"  protect {p.Name}: было={before:F0} стало={after:F0} Δ={after - before:F1}");
            }
            stats.Lines.AppendLine($"  bumps={bumps.Count} ruinsProtected={ruinCount} corridors={corridorRoutes.Count}");
            Debug.Log($"[HimalayaEast] compute: pads+stats {sw.ElapsedMilliseconds} ms maxH={GridMax(h):F0}");
            statsText = stats.ToString();
            return h;
        }

        private static List<Bump> BuildBumps(LayoutData layout, Rng rng)
        {
            var bumps = new List<Bump>();
            var crest = layout.CrestPoints;
            // Длина гребня и точки по s.
            var cum = new List<float> { 0f };
            for (int i = 1; i < crest.Count; i++) cum.Add(cum[i - 1] + Vector2.Distance(crest[i - 1], crest[i]));
            float crestLen = cum[cum.Count - 1];
            Func<float, Vector2> atS = (s) =>
            {
                for (int i = 1; i < cum.Count; i++)
                    if (cum[i] >= s)
                    {
                        float t = (s - cum[i - 1]) / Mathf.Max(cum[i] - cum[i - 1], 1e-4f);
                        return Vector2.Lerp(crest[i - 1], crest[i], t);
                    }
                return crest[crest.Count - 1];
            };
            Func<float, float> crestAmp = (s) => 1500f + 420f * Mathf.Sin(s / 5100f + 0.7f) + 300f * Mathf.Sin(s / 1650f + 2.1f);

            // 1) Гребень: плотные штампы вдоль линии.
            for (float s = 0f; s <= crestLen; s += 650f)
            {
                var p = atS(s);
                // Нормировка: сумма гауссиан вдоль линии (шаг 650, σ2050) ≈ ×7.9 от амплитуды одного штампа.
                bumps.Add(new Bump { X = p.x, Z = p.y, Amp = crestAmp(s) * 0.13f, Sigma = 2050f });
            }

            var routePts = BuildCorridorRoutes(layout);
            // 2) Зубы-пики гребня: смещены вбок, вне паромных коридоров.
            float s2 = 600f; int peakIdx = 0;
            while (s2 < crestLen - 800f)
            {
                var p = atS(s2);
                var pNext = atS(Mathf.Min(s2 + 400f, crestLen));
                var dir = (pNext - p).normalized;
                var perp = new Vector2(-dir.y, dir.x);
                float off = (float)rng.Range(650.0, 1250.0) * (float)rng.PickSign();
                var pos = p + perp * off;
                if (DistToRoutes(pos, routePts) >= 780f)
                {
                    bool hero = peakIdx % 4 == 2;
                    bumps.Add(new Bump
                    {
                        X = pos.x, Z = pos.y,
                        Amp = hero ? (float)rng.Range(1500.0, 2100.0) : (float)rng.Range(700.0, 1400.0),
                        Sigma = hero ? (float)rng.Range(650.0, 850.0) : (float)rng.Range(480.0, 780.0),
                    });
                }
                peakIdx++;
                s2 += (float)rng.Range(1200.0, 2400.0);
            }

            // 3) Предгорья по обе стороны гребня.
            for (float s = 1500f; s < crestLen; s += 2100f)
            {
                var p = atS(s);
                var pNext = atS(Mathf.Min(s + 400f, crestLen));
                var dir = (pNext - p).normalized;
                var perp = new Vector2(-dir.y, dir.x);
                foreach (float sgn in new[] { -1f, 1f })
                {
                    var pos = p + perp * (sgn * (float)rng.Range(2700.0, 4300.0));
                    if (pos.x < 1000f || pos.x > 79000f || pos.y < 1000f || pos.y > 79000f) continue;
                    bumps.Add(new Bump { X = pos.x, Z = pos.y, Amp = (float)rng.Range(260.0, 560.0), Sigma = (float)rng.Range(950.0, 1450.0) });
                }
            }

            // 4) Отроги по веточным полилиниям.
            foreach (var kv in layout.Branches)
            {
                var branch = kv.Value;
                if (branch.Count == 0) continue;
                var central = layout.Centrals[kv.Key - 1];
                var pts = new List<Vector2> { central.XZ };
                foreach (var f in branch) pts.Add(f.XZ);
                var lastDir = (pts[pts.Count - 1] - pts[pts.Count - 2]).normalized;
                pts.Add(pts[pts.Count - 1] + lastDir * 1400f);
                var cumB = new List<float> { 0f };
                for (int i = 1; i < pts.Count; i++) cumB.Add(cumB[i - 1] + Vector2.Distance(pts[i - 1], pts[i]));
                float lenB = cumB[cumB.Count - 1];
                Func<float, Vector2> atB = (s) =>
                {
                    for (int i = 1; i < cumB.Count; i++)
                        if (cumB[i] >= s)
                        {
                            float t = (s - cumB[i - 1]) / Mathf.Max(cumB[i] - cumB[i - 1], 1e-4f);
                            return Vector2.Lerp(pts[i - 1], pts[i], t);
                        }
                    return pts[pts.Count - 1];
                };
                for (float s = 0f; s <= lenB; s += 650f)
                {
                    var p = atB(s);
                    float amp = Mathf.Lerp(900f, 380f, s / Mathf.Max(lenB, 1f)) * 0.23f; // σ1150, шаг 650 → сумма ≈×4.4
                    bumps.Add(new Bump { X = p.x, Z = p.y, Amp = amp, Sigma = 1150f });
                }
                float sp = 1400f;
                while (sp < lenB - 600f)
                {
                    var p = atB(sp);
                    var pNext = atB(Mathf.Min(sp + 400f, lenB));
                    var dir = (pNext - p).normalized;
                    var perp = new Vector2(-dir.y, dir.x);
                    var pos = p + perp * ((float)rng.Range(650.0, 1200.0) * (float)rng.PickSign());
                    if (DistToRoutes(pos, routePts) >= 680f)
                        bumps.Add(new Bump { X = pos.x, Z = pos.y, Amp = (float)rng.Range(320.0, 620.0), Sigma = (float)rng.Range(380.0, 620.0) });
                    sp += (float)rng.Range(1500.0, 2300.0);
                }
            }
            return bumps;
        }

        private static List<List<Vector2>> BuildCorridorRoutes(LayoutData layout)
        {
            var routes = new List<List<Vector2>>();
            var central = new List<Vector2> { new Vector2(45402f, 39668f) }; // 0-0
            foreach (var c in layout.Centrals) central.Add(c.XZ);
            routes.Add(central);
            foreach (var kv in layout.Branches)
            {
                var r = new List<Vector2> { layout.Centrals[kv.Key - 1].XZ };
                foreach (var f in kv.Value) r.Add(f.XZ);
                if (r.Count > 1) routes.Add(r);
            }
            return routes;
        }

        private static float DistToRoutes(Vector2 p, List<List<Vector2>> routes)
        {
            float best = float.MaxValue;
            foreach (var r in routes)
                for (int i = 0; i + 1 < r.Count; i++)
                    best = Mathf.Min(best, DistToSegment(p, r[i], r[i + 1]));
            return best;
        }

        private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return Vector2.Distance(p, a + ab * t);
        }

        private static void ApplyDiscMask(float[,] mask, int res, float cell, float cx, float cz, float rInner, float rOuter)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt((cx - rOuter) / cell)), x1 = Mathf.Min(res - 1, Mathf.CeilToInt((cx + rOuter) / cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((cz - rOuter) / cell)), z1 = Mathf.Min(res - 1, Mathf.CeilToInt((cz + rOuter) / cell));
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    float d = Mathf.Sqrt((x * cell - cx) * (x * cell - cx) + (z * cell - cz) * (z * cell - cz));
                    if (d >= rOuter) continue;
                    float v = d <= rInner ? 0f : Mathf.SmoothStep(0f, 1f, (d - rInner) / (rOuter - rInner));
                    if (v < mask[x, z]) mask[x, z] = v;
                }
        }

        private static void ApplySegmentMask(float[,] mask, int res, float cell, Vector2 a, Vector2 b, float rInner, float rOuter)
        {
            float minX = Mathf.Min(a.x, b.x) - rOuter, maxX = Mathf.Max(a.x, b.x) + rOuter;
            float minZ = Mathf.Min(a.y, b.y) - rOuter, maxZ = Mathf.Max(a.y, b.y) + rOuter;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(minX / cell)), x1 = Mathf.Min(res - 1, Mathf.CeilToInt(maxX / cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt(minZ / cell)), z1 = Mathf.Min(res - 1, Mathf.CeilToInt(maxZ / cell));
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    float d = DistToSegment(new Vector2(x * cell, z * cell), a, b);
                    if (d >= rOuter) continue;
                    float v = d <= rInner ? 0f : Mathf.SmoothStep(0f, 1f, (d - rInner) / (rOuter - rInner));
                    if (v < mask[x, z]) mask[x, z] = v;
                }
        }

        private static void ApplyPad(float[,] h, float[,] mask, int res, float cell, float cx, float cz, float padH, float rInner, float rOuter)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt((cx - rOuter) / cell)), x1 = Mathf.Min(res - 1, Mathf.CeilToInt((cx + rOuter) / cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((cz - rOuter) / cell)), z1 = Mathf.Min(res - 1, Mathf.CeilToInt((cz + rOuter) / cell));
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    float d = Mathf.Sqrt((x * cell - cx) * (x * cell - cx) + (z * cell - cz) * (z * cell - cz));
                    if (d >= rOuter) continue;
                    float w = d <= rInner ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (d - rInner) / (rOuter - rInner));
                    w *= mask[x, z];
                    h[x, z] = h[x, z] + (padH - h[x, z]) * w;
                }
        }

        internal static float SampleGrid(float[,] h, float wx, float wz, float cell, int res)
        {
            float fx = Mathf.Clamp(wx / cell, 0f, res - 1.001f);
            float fz = Mathf.Clamp(wz / cell, 0f, res - 1.001f);
            int x0 = Mathf.FloorToInt(fx), z0 = Mathf.FloorToInt(fz);
            float tx = fx - x0, tz = fz - z0;
            float a = Mathf.Lerp(h[x0, z0], h[x0 + 1, z0], tx);
            float b = Mathf.Lerp(h[x0, z0 + 1], h[x0 + 1, z0 + 1], tx);
            return Mathf.Lerp(a, b, tz);
        }

        private static float SampleGrid(float[,] h, float wx, float wz, TerrainData data)
        {
            int res = data.heightmapResolution;
            float cell = data.size.x / (res - 1);
            return SampleGrid(h, wx, wz, cell, res);
        }

        private static float DiscAvg(float[,] h, float wx, float wz, float cell, int res, float radius)
        {
            float sum = 0f; int cnt = 0;
            for (int i = -3; i <= 3; i++)
                for (int j = -3; j <= 3; j++)
                {
                    float ox = i / 3f * radius, oz = j / 3f * radius;
                    if (ox * ox + oz * oz > radius * radius) continue;
                    sum += SampleGrid(h, wx + ox, wz + oz, cell, res);
                    cnt++;
                }
            return cnt > 0 ? sum / cnt : SampleGrid(h, wx, wz, cell, res);
        }

        private static float DiscAvg(float[,] h, int res, float cell, float wx, float wz, float radius) =>
            DiscAvg(h, wx, wz, cell, res, radius);

        // GLSL-style smoothstep(edge0, edge1, x) — Unity Mathf.SmoothStep имеет другую сигнатуру (from,to,t)!
        private static float S01(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / Mathf.Max(e1 - e0, 1e-6f));
            return t * t * (3f - 2f * t);
        }

        private static float GridMax(float[,] h)
        {
            float m = float.MinValue;
            foreach (float v in h) if (v > m) m = v;
            return m;
        }

        // Снег альфамапы: только восток (X>40400), запад оставляем как есть.
        private static void UpdateEastAlphamap(TerrainData data, float[,] h)
        {
            int res = data.heightmapResolution;
            float cell = data.size.x / (res - 1);
            int aw = data.alphamapResolution, ah = data.alphamapResolution;
            var maps = data.GetAlphamaps(0, 0, aw, ah); // [z?, x, layer]
            int layers = maps.GetLength(2);
            int snow = -1;
            for (int i = 0; i < layers; i++)
                if (data.terrainLayers[i] != null && data.terrainLayers[i].name.IndexOf("Snow", StringComparison.OrdinalIgnoreCase) >= 0) snow = i;
            if (snow < 0) { Debug.LogWarning("[HimalayaEast] слой Snow не найден в alphamap — снег не обновлён"); return; }
            float texel = data.size.x / aw;
            for (int iz = 0; iz < ah; iz++)
            {
                float wz = (iz + 0.5f) * texel;
                for (int ix = 0; ix < aw; ix++)
                {
                    float wx = (ix + 0.5f) * texel;
                    if (wx < 40400f) continue;
                    float hh = SampleGrid(h, wx, wz, cell, res);
                    float gx = (SampleGrid(h, wx + cell, wz, cell, res) - SampleGrid(h, wx - cell, wz, cell, res)) / (2f * cell);
                    float gz = (SampleGrid(h, wx, wz + cell, cell, res) - SampleGrid(h, wx, wz - cell, cell, res)) / (2f * cell);
                    float slope = Mathf.Sqrt(gx * gx + gz * gz);
                    float snowW = S01(2050f, 2850f, hh) * Mathf.Clamp(1.15f - slope * 1.5f, 0.15f, 1f);
                    if (wx < 42000f) snowW *= Mathf.Clamp01((wx - 40400f) / 1600f);
                    for (int l = 0; l < layers; l++)
                        maps[iz, ix, l] = (l == snow) ? snowW : (1f - snowW) / Mathf.Max(layers - 1, 1);
                }
            }
            data.SetAlphamaps(0, 0, maps);
        }
    }
}
