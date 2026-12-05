#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace ProjectC.EditorTools
{
    /// <summary>
    /// T-MERCH81: расстановка 80 именных торговцев PRIMUM (NPC_PRIMUM_MERCHANTS)
    /// по торговым домам трёх торговых аллей: 1 торговец = 1 дом.
    ///
    /// Источник геометрии — скрытые исходные двери PRIMUM_DOORS/&lt;чанк&gt; (ground truth):
    /// у каждого дома есть пара створок витрины «{HouseId}_DOOR_LEAF_… + …_DOOR_LEAF_L_…».
    /// Витрина стоит на фасаде; торговец ставится у витрины со стороны улицы, на запечённый
    /// NavMesh, лицом к покупателю.
    ///
    /// T-MERCH-DIAG: ставить «3 м вглубь дома» нельзя. Исходные двери PRIMUM_DOORS висят на
    /// уровне платформы (y≈2493.9), а пол дома выше на 3.1–4.4 м: NavMesh.SamplePosition
    /// цеплялся за подполье под домом, и торговец оказывался в замкнутом кармане 6–8 м,
    /// откуда не мог выйти к игроку. Теперь точка берётся снаружи витрины.
    ///
    /// Дома аллей (по 2 стороны): S2_TRD_P1_28H (28) + S3_TRD_P2_26H (26) + S4_TRD_P3_26H (26) = 80.
    /// Меню: ProjectC → World → PRIMUM → Торговцы: расставить по торговым домам.
    /// </summary>
    public static class MerchantHousePlacement
    {
        public const string ScenePath = "Assets/_Project/Scenes/World/WorldScene_0_0.unity";
        public const string MerchantsRootName = "NPC_PRIMUM_MERCHANTS";
        public const string DoorsRootName = "PRIMUM_DOORS";
        public const string NavMeshAssetPath =
            "Assets/_Project/Scenes/World/WorldScene_0_0/NavMesh-WorldRoot_0_0.asset";
        public const string ReportRelativePath =
            "docs/world/primum_city/data/merchant_house_placement.csv";

        /// <summary>Отступ от витрины на улицу (наружу от дома), м.</summary>
        private const float StorefrontOffset = 1.5f;
        private const float NavSampleRadius = 1.5f;
        /// <summary>Допуск проверки «торговец у своей витрины» (с учётом привязки к NavMesh), м.</summary>
        private const float VerifyTolerance = 2.5f;
        /// <summary>Старая постановка «вглубь дома» — тоже считается своей витриной при проверке.</summary>
        private const float LegacyInteriorDepth = 3.0f;

        private class AlleyDef
        {
            public string Alley;
            public string Chunk;
            public int ExpectedHouses;
        }

        private static readonly AlleyDef[] Alleys =
        {
            new AlleyDef { Alley = "Торговая_аллея-1", Chunk = "PRIMUM_HOUSES_S2_TRD_P1_28H", ExpectedHouses = 28 },
            new AlleyDef { Alley = "Торговая_аллея-2", Chunk = "PRIMUM_HOUSES_S3_TRD_P2_26H", ExpectedHouses = 26 },
            new AlleyDef { Alley = "Торговая_аллея-3", Chunk = "PRIMUM_HOUSES_S4_TRD_P3_26H", ExpectedHouses = 26 },
        };

        private class House
        {
            public string Alley;
            public string Chunk;
            public string HouseId;
            public string SignId;
            public bool North;
            public int Number;
            public Transform Storefront;
            public int MerchantIndex = -1;
        }

        [MenuItem("ProjectC/World/PRIMUM/Торговцы: расставить по торговым домам (WorldScene_0_0)", false, 411)]
        public static void PlaceMenu()
        {
            if (!PlaceMerchants(true, out string report))
            {
                Debug.LogError("[MerchantHousePlacement] " + report);
                return;
            }
            Debug.Log("[MerchantHousePlacement] " + report);
        }

        [MenuItem("ProjectC/World/PRIMUM/Торговцы: проверить расстановку (WorldScene_0_0)", false, 412)]
        public static void VerifyMenu()
        {
            if (!VerifyPlacement(out string report))
            {
                Debug.LogError("[MerchantHousePlacement] Проверка: " + report);
                return;
            }
            Debug.Log("[MerchantHousePlacement] Проверка: " + report);
        }

        /// <summary>Раскладывает 80 торговцев по домам. Возвращает false и текст ошибки при расхождении.</summary>
        public static bool PlaceMerchants(bool saveScene, out string report)
        {
            var sb = new StringBuilder();
            var scene = FindWorldScene();
            if (!scene.IsValid())
            {
                report = "WorldScene_0_0 не загружена. Откройте " + ScenePath;
                return false;
            }

            var worldRoot = FindRoot(scene, "WorldRoot_0_0");
            var doorsRoot = worldRoot != null ? worldRoot.transform.Find(DoorsRootName) : null;
            if (doorsRoot == null)
            {
                report = "Не найден WorldRoot_0_0/" + DoorsRootName;
                return false;
            }

            if (!TryFindRoot(scene, MerchantsRootName, out GameObject merchantsRoot))
            {
                report = "Не найдена группа " + MerchantsRootName;
                return false;
            }

            var merchants = merchantsRoot.GetComponentsInChildren<ProjectC.Quests.NpcController>(true)
                .Select(c => c.transform)
                .Where(t => t.parent == merchantsRoot.transform)
                .OrderBy(t => t.name, StringComparer.Ordinal)
                .ToList();

            if (!TryBuildHouses(doorsRoot, out List<House> houses, out string buildError))
            {
                report = buildError;
                return false;
            }

            if (merchants.Count != houses.Count)
            {
                report = $"Торговцев {merchants.Count}, домов {houses.Count} — нужно ровно 1:1 (80).";
                return false;
            }

            var navData = AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshAssetPath);
            if (navData == null)
            {
                report = "Не найден ассет NavMesh: " + NavMeshAssetPath;
                return false;
            }

            var navInstance = NavMesh.AddNavMeshData(navData);
            var csv = new StringBuilder();
            csv.AppendLine("merchant;house_id;sign_id;side;alley;x;y;z;yaw;nav");
            int offNav = 0;
            try
            {
                for (int i = 0; i < houses.Count; i++)
                {
                    var house = houses[i];
                    house.MerchantIndex = i;
                    var merchant = merchants[i];

                    float dir = house.North ? 1f : -1f;
                    Vector3 target = house.Storefront.position - new Vector3(0f, 0f, dir * StorefrontOffset);
                    Vector3 placed = target;
                    bool navOk = NavMesh.SamplePosition(target, out NavMeshHit hit, NavSampleRadius, NavMesh.AllAreas);
                    if (navOk) placed = hit.position;
                    else
                    {
                        offNav++;
                        placed.y = house.Storefront.position.y + 0.26f;
                    }

                    Undo.RecordObject(merchant, "Merchant house placement");
                    merchant.position = placed;
                    merchant.rotation = Quaternion.Euler(0f, house.North ? 180f : 0f, 0f);
                    EditorUtility.SetDirty(merchant);

                    csv.AppendLine(string.Join(";",
                        merchant.name,
                        house.HouseId,
                        house.SignId,
                        house.North ? "N" : "S",
                        house.Alley,
                        placed.x.ToString("F2", CultureInfo.InvariantCulture),
                        placed.y.ToString("F2", CultureInfo.InvariantCulture),
                        placed.z.ToString("F2", CultureInfo.InvariantCulture),
                        house.North ? "180" : "0",
                        navOk ? "ok" : "off"));
                }
            }
            finally
            {
                NavMesh.RemoveNavMeshData(navInstance);
            }

            WriteReport(csv.ToString());

            if (saveScene)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }

            int perAlley1 = houses.Count(h => h.Alley == Alleys[0].Alley);
            int perAlley2 = houses.Count(h => h.Alley == Alleys[1].Alley);
            int perAlley3 = houses.Count(h => h.Alley == Alleys[2].Alley);

            sb.AppendLine($"Расставлено {houses.Count} торговцев: аллея-1 {perAlley1}, аллея-2 {perAlley2}, аллея-3 {perAlley3}.");
            sb.AppendLine("Север / юг: " + houses.Count(h => h.North) + " / " + houses.Count(h => !h.North) + ".");
            if (offNav > 0) sb.AppendLine("ВНЕ NavMesh: " + offNav + " (проверьте пекарню NavMesh).");
            sb.AppendLine("Отчёт: " + ReportRelativePath);
            if (saveScene) sb.AppendLine("Сцена сохранена.");
            report = sb.ToString();
            return offNav == 0;
        }

        /// <summary>Проверяет, что каждый торговец стоит у своего дома на NavMesh.</summary>
        public static bool VerifyPlacement(out string report)
        {
            var sb = new StringBuilder();
            var scene = FindWorldScene();
            if (!scene.IsValid())
            {
                report = "WorldScene_0_0 не загружена.";
                return false;
            }

            var worldRoot = FindRoot(scene, "WorldRoot_0_0");
            var doorsRoot = worldRoot != null ? worldRoot.transform.Find(DoorsRootName) : null;
            if (doorsRoot == null || !TryFindRoot(scene, MerchantsRootName, out GameObject merchantsRoot))
            {
                report = "Не найдены " + DoorsRootName + " / " + MerchantsRootName;
                return false;
            }

            var merchants = merchantsRoot.GetComponentsInChildren<ProjectC.Quests.NpcController>(true)
                .Select(c => c.transform)
                .Where(t => t.parent == merchantsRoot.transform)
                .OrderBy(t => t.name, StringComparer.Ordinal)
                .ToList();
            if (!TryBuildHouses(doorsRoot, out List<House> houses, out string buildError))
            {
                report = buildError;
                return false;
            }

            var navData = AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshAssetPath);
            var navInstance = navData != null ? NavMesh.AddNavMeshData(navData) : default;
            int wrongSpot = 0, offNav = 0;
            try
            {
                for (int i = 0; i < Mathf.Min(merchants.Count, houses.Count); i++)
                {
                    var house = houses[i];
                    float dir = house.North ? 1f : -1f;
                    var p = merchants[i].position;
                    Vector3 outside = house.Storefront.position - new Vector3(0f, 0f, dir * StorefrontOffset);
                    Vector3 inside = house.Storefront.position + new Vector3(0f, 0f, dir * LegacyInteriorDepth);
                    float planar = Mathf.Min(
                        new Vector2(p.x - outside.x, p.z - outside.z).magnitude,
                        new Vector2(p.x - inside.x, p.z - inside.z).magnitude);
                    if (planar > VerifyTolerance)
                    {
                        wrongSpot++;
                        sb.AppendLine("Не у дома: " + merchants[i].name + " -> " + house.HouseId + " (" + planar.ToString("F1") + " м)");
                    }
                    if (navData != null && !NavMesh.SamplePosition(p, out _, 1.0f, NavMesh.AllAreas))
                    {
                        offNav++;
                        sb.AppendLine("Вне NavMesh: " + merchants[i].name + " @ " + p.ToString("F1"));
                    }
                }
            }
            finally
            {
                if (navData != null) NavMesh.RemoveNavMeshData(navInstance);
            }

            sb.AppendLine($"Проверено {Mathf.Min(merchants.Count, houses.Count)} пар; не у своего дома: {wrongSpot}; вне NavMesh: {offNav}.");
            report = sb.ToString();
            return wrongSpot == 0 && offNav == 0 && merchants.Count == houses.Count;
        }

        private static bool TryBuildHouses(Transform doorsRoot, out List<House> houses, out string error)
        {
            houses = new List<House>();
            var ext = new List<string>();

            foreach (var def in Alleys)
            {
                var chunk = doorsRoot.Find(def.Chunk);
                if (chunk == null)
                {
                    error = "Не найден чанк дверей " + DoorsRootName + "/" + def.Chunk;
                    return false;
                }

                var chunkHouses = new List<House>();
                foreach (Transform door in chunk)
                {
                    var m = Regex.Match(door.name, @"^(TRD_([NS])_(\d+))_DOOR_LEAF_");
                    if (!m.Success) continue;

                    chunkHouses.Add(new House
                    {
                        Alley = def.Alley,
                        Chunk = def.Chunk,
                        HouseId = m.Groups[1].Value,
                        North = m.Groups[2].Value == "N",
                        Number = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture),
                        SignId = ChunkPrefix(def.Chunk) + "-" + m.Groups[3].Value,
                        Storefront = door,
                    });
                }

                // Один дом = одна пара створок витрины.
                chunkHouses = chunkHouses
                    .GroupBy(h => h.HouseId)
                    .Select(g => g.First())
                    .ToList();

                if (chunkHouses.Count != def.ExpectedHouses)
                {
                    ext.Add($"{def.Chunk}: домов {chunkHouses.Count}, ожидалось {def.ExpectedHouses}");
                }

                // Обход улицы: запад→восток, попеременно север/юг.
                var north = chunkHouses.Where(h => h.North).OrderBy(h => h.Number).ToList();
                var south = chunkHouses.Where(h => !h.North).OrderBy(h => h.Number).ToList();
                for (int i = 0; i < Mathf.Max(north.Count, south.Count); i++)
                {
                    if (i < north.Count) houses.Add(north[i]);
                    if (i < south.Count) houses.Add(south[i]);
                }
            }

            if (ext.Count > 0)
            {
                error = "Состав домов изменился: " + string.Join("; ", ext);
                return false;
            }

            error = null;
            return true;
        }

        private static string ChunkPrefix(string chunkName)
        {
            var m = Regex.Match(chunkName, @"_S(\d+)_");
            return m.Success ? "N" + m.Groups[1].Value : "N?";
        }

        private static void WriteReport(string csv)
        {
            try
            {
                string projectRoot = Path.GetDirectoryName(Application.dataPath);
                string path = Path.Combine(projectRoot, ReportRelativePath);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, csv, new UTF8Encoding(true));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[MerchantHousePlacement] Не удалось записать отчёт: " + e.Message);
            }
        }

        private static Scene FindWorldScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (string.Equals(s.path, ScenePath, StringComparison.OrdinalIgnoreCase)) return s;
            }
            return default;
        }

        private static GameObject FindRoot(Scene scene, string name)
        {
            return TryFindRoot(scene, name, out var go) ? go : null;
        }

        private static bool TryFindRoot(Scene scene, string name, out GameObject go)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == name) { go = root; return true; }
            }
            go = null;
            return false;
        }
    }
}
#endif
