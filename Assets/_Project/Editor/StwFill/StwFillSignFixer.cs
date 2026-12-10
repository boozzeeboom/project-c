// T-STWFILL02: починка уже сгенерированных районов — таблички HouseSign_*
// разворачиваются к улице и выносятся из стены, районы получают уникальную букву A–M.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ProjectC.World;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectC.Editor.StwFill
{
    /// <summary>
    /// Разовый (идемпотентный) ремонт сцены после генераций StwFill с одним префиксом «Q»:
    /// буква района A–N по порядку суффиксов (`…_генератив_0-1`, `…_0-4-2`, `…_1`, `…_2` …;
    /// район `…_генератив_1` собран без суффикса _FILL и находится по группе QUARTERS),
    /// номера кварталов/домов сохраняются. Обновляются HouseMarker, имя дома, имя и текст
    /// таблички, имя квартала и house_numbers.txt; табличка встаёт по той же формуле, что
    /// в StwFillGenerator (поворот 180° к улице, Z за плоскость фасада) и регистрируется в LOD0.
    /// </summary>
    public static class StwFillSignFixer
    {
        private const string GeneratedRoot = "Assets/_Project/Generated/StwFill";

        [MenuItem("ProjectC/World/Steamworks Fill/Починить таблички и перенумеровать районы (A–N)", false, 452)]
        public static void FixSceneSignsFromMenu()
        {
            Debug.Log(FixSceneSigns());
        }

        public static string FixSceneSigns()
        {
            var report = new StringBuilder();
            var warnings = new List<string>();

            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.GetActiveScene();
            if (!scene.IsValid())
                return "[StwFill] Нет активной сцены — откройте WorldScene_0_0.";

            List<GameObject> districts = FindDistrictRoots(scene.GetRootGameObjects());
            if (districts.Count == 0)
                return "[StwFill] Сгенерированные районы (корень с QUARTERS) в сцене не найдены.";

            districts.Sort(CompareDistrictNames);

            // T-STWFILL03: каталог с замеренными слотами пластин (один раз на запуск).
            var plateSettings = new StwFillSettings();
            plateSettings.EnsureDefaults();
            var defsByName = new Dictionary<string, StwBuildingDef>(StringComparer.Ordinal);
            foreach (StwBuildingDef def in StwFillCatalog.Load(plateSettings.catalogFolder))
                defsByName[def.Name] = def;
            if (defsByName.Count == 0)
                warnings.Add("Каталог префабов пуст — пластины не ставятся, только перенумерация и фолбэк.");

            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Steamworks Fill: таблички и буквы районов");

            int totalHouses = 0;
            int totalSigns = 0;
            int totalPlates = 0;
            var lines = new List<string>();

            for (int d = 0; d < districts.Count; d++)
            {
                string letter = DistrictLetter(d);
                var idMap = new Dictionary<string, string>(StringComparer.Ordinal);
                var quarterMap = new Dictionary<string, string>(StringComparer.Ordinal);

                int quarters = FixDistrict(districts[d], letter, idMap, quarterMap, warnings,
                    defsByName, plateSettings, out int houses, out int signs, out int plates);
                UpdateManifest(districts[d], idMap, quarterMap, warnings);

                totalHouses += houses;
                totalSigns += signs;
                totalPlates += plates;
                lines.Add($"  {letter}  {districts[d].name}: кварталов {quarters}, домов {houses}, табличек {signs}, пластин {plates}");
            }

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);

            report.AppendLine($"[StwFill] Таблички исправлены: районов {districts.Count}, " +
                              $"домов перенумеровано {totalHouses}, табличек {totalSigns}, из них пластин на фасадах {totalPlates}.");
            foreach (string line in lines) report.AppendLine(line);
            foreach (string warning in warnings) report.AppendLine("  ⚠ " + warning);
            report.AppendLine("  Сцена помечена грязной — сохраните её (Ctrl+S).");

            return report.ToString();
        }

        // ============================================================
        // Районы и один район
        // ============================================================

        /// <summary>
        /// Корни сгенерированных районов: объект с прямым ребёнком QUARTERS (так билдер
        /// собирает каждый район). По имени *_FILL искать нельзя: район …_генератив_1
        /// собран без суффикса (T-STWFILL02).
        /// </summary>
        private static List<GameObject> FindDistrictRoots(GameObject[] roots)
        {
            var districts = new List<GameObject>();
            var stack = new Stack<GameObject>();
            foreach (GameObject root in roots) stack.Push(root);

            while (stack.Count > 0)
            {
                GameObject go = stack.Pop();
                if (go.transform.Find("QUARTERS") != null)
                    districts.Add(go);

                // НЕ выходим из района: районы _FILL лежат детьми внутри корня
                // …_генератив_1 (T-STWFILL02) — остановка на первом найденном теряет их.
                for (int i = go.transform.childCount - 1; i >= 0; i--)
                    stack.Push(go.transform.GetChild(i).gameObject);
            }

            return districts;
        }

        private static int FixDistrict(GameObject district, string letter,
                                       Dictionary<string, string> idMap,
                                       Dictionary<string, string> quarterMap,
                                       List<string> warnings,
                                       Dictionary<string, StwBuildingDef> defsByName,
                                       StwFillSettings plateSettings,
                                       out int houses, out int signs, out int plates)
        {
            houses = 0;
            signs = 0;
            plates = 0;

            Transform quartersRoot = district.transform.Find("QUARTERS");
            if (quartersRoot == null)
            {
                warnings.Add($"{district.name}: нет группы QUARTERS");
                return 0;
            }

            var taken = new HashSet<string>(StringComparer.Ordinal);
            int quarters = 0;

            for (int q = 0; q < quartersRoot.childCount; q++)
            {
                Transform quarterRoot = quartersRoot.GetChild(q);
                if (!TryParseTrailingNumber(quarterRoot.name, out int quarterNumber))
                {
                    warnings.Add($"{district.name}/{quarterRoot.name}: не разобран номер квартала");
                    continue;
                }

                string newQuarterId = letter + quarterNumber;
                quarterMap[quarterRoot.name] = newQuarterId;
                quarters++;

                for (int h = 0; h < quarterRoot.childCount; h++)
                {
                    Transform house = quarterRoot.GetChild(h);
                    if (FixHouse(district, house, newQuarterId, idMap, taken, warnings,
                            defsByName, plateSettings, ref plates))
                    {
                        houses++;
                    }
                }

                Undo.RecordObject(quarterRoot.gameObject, "Steamworks Fill: квартал");
                quarterRoot.name = newQuarterId;
            }

            signs = CountFixedSigns(idMap);
            return quarters;
        }

        private static int CountFixedSigns(Dictionary<string, string> idMap)
        {
            // idMap заполняется только для домов с табличкой (см. FixHouse) — там же счётчик.
            return idMap.Count;
        }

        /// <summary>Один дом: перенумеровать, поставить 3D-пластину по слоту префаба (или фолбэк TMP).</summary>
        private static bool FixHouse(GameObject district, Transform house, string newQuarterId,
                                     Dictionary<string, string> idMap, HashSet<string> taken,
                                     List<string> warnings,
                                     Dictionary<string, StwBuildingDef> defsByName,
                                     StwFillSettings plateSettings, ref int plates)
        {
            HouseMarker marker = house.GetComponent<HouseMarker>();

            Transform sign = null;
            for (int i = 0; i < house.childCount; i++)
            {
                if (house.GetChild(i).name.StartsWith("HouseSign_", StringComparison.Ordinal))
                {
                    sign = house.GetChild(i);
                    break;
                }
            }

            string oldId = marker != null && !string.IsNullOrEmpty(marker.houseId)
                ? marker.houseId
                : sign != null ? sign.name.Substring("HouseSign_".Length) : null;

            if (!TryParseHouseId(oldId, out int _, out int houseNumber))
            {
                warnings.Add($"{district.name}/{house.name}: не разобран номер дома '{oldId}'");
                return false;
            }

            string newId = newQuarterId + "-" + houseNumber.ToString("00");
            if (taken.Contains(newId))
            {
                warnings.Add($"{district.name}/{house.name}: номер {newId} уже занят в районе");
                return false;
            }

            taken.Add(newId);

            TextMeshPro text = sign != null ? sign.GetComponent<TextMeshPro>() : null;

            // Имя префаба — дом назван «<префаб>_<старый_номер>»: по нему берём слот из каталога.
            string prefabName = house.name;
            if (house.name.EndsWith("_" + oldId, StringComparison.Ordinal))
                prefabName = house.name.Substring(0, house.name.Length - oldId.Length - 1);

            var undoSet = new HashSet<Object> { house.gameObject, house };
            if (marker != null) undoSet.Add(marker);
            if (sign != null)
            {
                foreach (Component component in sign.GetComponentsInChildren<Component>(true))
                    undoSet.Add(component);
                foreach (Transform descendant in sign.GetComponentsInChildren<Transform>(true))
                    undoSet.Add(descendant.gameObject);
            }
            if (text != null) undoSet.Add(text);
            var undoObjects = new List<Object>(undoSet);
            Undo.RecordObjects(undoObjects.ToArray(), "Steamworks Fill: табличка");

            if (marker != null)
            {
                marker.houseId = newId;
                marker.number = houseNumber;
                marker.chunkId = newQuarterId;
            }

            if (house.name.EndsWith(oldId, StringComparison.Ordinal))
                house.name = house.name.Substring(0, house.name.Length - oldId.Length) + newId;
            else if (house.name.Contains(oldId))
                house.name = house.name.Replace(oldId, newId);
            else
                house.name = house.name + "_" + newId;

            if (sign != null)
            {
                sign.name = "HouseSign_" + newId;

                StwBuildingDef def = null;
                if (defsByName != null) defsByName.TryGetValue(prefabName, out def);

                var created = new List<GameObject>();
                bool plated = def != null && StwFillSignPlate.Assemble(
                    house, sign.gameObject, def, plateSettings, newId, created);
                foreach (GameObject go in created)
                    Undo.RegisterCreatedObjectUndo(go, "Steamworks Fill: табличка-пластина");

                if (plated)
                {
                    plates++;
                }
                else if (text != null)
                {
                    // Фолбэк летающего TMP (T-STWFILL02) — слота/материалов нет.
                    text.text = newId;
                    FixSignTransform(house, sign);
                    Renderer signRenderer = sign.GetComponent<Renderer>();
                    if (signRenderer != null)
                        ProjectC.EditorTools.Steamworks.SteamworksLodBaker.AddToLod0(
                            house.gameObject, signRenderer);
                }
                else
                {
                    // Уже пластина, но каталог недоступен: только обновить тексты детей.
                    foreach (TextMeshPro childText in sign.GetComponentsInChildren<TextMeshPro>(true))
                        childText.text = newId;
                }

                idMap[oldId] = newId;
            }
            else
            {
                warnings.Add($"{district.name}/{house.name}: нет таблички HouseSign_*");
            }

            return true;
        }

        /// <summary>Та же формула, что в StwFillGenerator.AddHouseNumber: 180° к улице, Z за фасад.</summary>
        private static void FixSignTransform(Transform house, Transform sign)
        {
            float depth = MeasureLocalDepth(house, sign);

            Transform door = StwFillCatalog.FindDeep(house, "DOOR_DOORLEAF_FRONT");
            Vector3 doorLocal = door != null
                ? house.InverseTransformPoint(door.position)
                : new Vector3(0f, 1.3f, depth * 0.5f - 0.1f);

            float wallZ = Mathf.Max(doorLocal.z, depth * 0.5f) + 0.06f;
            sign.localPosition = new Vector3(doorLocal.x, sign.localPosition.y, wallZ);
            sign.localRotation = Quaternion.Euler(0f, 180f, 0f);
        }

        /// <summary>Глубина дома в локальных осях (как замер каталога), табличка в замер не входит.</summary>
        private static float MeasureLocalDepth(Transform house, Transform sign)
        {
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool has = false;
            Matrix4x4 toLocal = house.worldToLocalMatrix;

            Renderer[] renderers = house.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;
                if (renderer.transform == sign || renderer.transform.IsChildOf(sign)) continue;

                // T-STWFILL02: НЕЛЬЗЯ мерить через renderer.bounds (мировой AABB):
                // у повёрнутого дома он раздувается до ×1.4 и табличка уезжает на метры.
                // Только localBounds в матрице дома — как в каталоге префабов.
                Matrix4x4 relative = toLocal * renderer.transform.localToWorldMatrix;
                Bounds lb = renderer.localBounds;
                Vector3 center = lb.center;
                Vector3 extents = lb.extents;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = center + new Vector3(
                        (i & 1) == 0 ? -extents.x : extents.x,
                        (i & 2) == 0 ? -extents.y : extents.y,
                        (i & 4) == 0 ? -extents.z : extents.z);
                    Vector3 local = relative.MultiplyPoint3x4(corner);
                    if (!has)
                    {
                        bounds = new Bounds(local, Vector3.zero);
                        has = true;
                    }
                    else
                    {
                        bounds.Encapsulate(local);
                    }
                }
            }

            return has ? bounds.size.z : 0f;
        }

        // ============================================================
        // Манифест house_numbers.txt
        // ============================================================

        private static void UpdateManifest(GameObject district, Dictionary<string, string> idMap,
                                           Dictionary<string, string> quarterMap, List<string> warnings)
        {
            if (idMap.Count == 0) return;

            string relativePath = $"{GeneratedRoot}/{Sanitize(district.name)}/house_numbers.txt";
            string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? string.Empty;
            string absolutePath = Path.Combine(projectRoot, relativePath);
            if (!File.Exists(absolutePath)) return;

            string[] lines = File.ReadAllLines(absolutePath);
            bool changed = false;

            for (int i = 0; i < lines.Length; i++)
            {
                string[] parts = lines[i].Split('\t');
                if (parts.Length < 2) continue;

                string oldQuarter = parts[0].Trim();
                string oldId = parts[1].Trim();
                if (!idMap.TryGetValue(oldId, out string newId)) continue;

                if (quarterMap.TryGetValue(oldQuarter, out string newQuarter))
                    parts[0] = newQuarter;
                parts[1] = newId;
                lines[i] = string.Join("\t", parts);
                changed = true;
            }

            if (!changed) return;

            try
            {
                File.WriteAllLines(absolutePath, lines, Encoding.UTF8);
                AssetDatabase.ImportAsset(relativePath, ImportAssetOptions.ForceUpdate);
            }
            catch (Exception exception)
            {
                warnings.Add($"{district.name}: манифест не обновлён — {exception.Message}");
            }
        }

        private static string Sanitize(string value)
        {
            if (string.IsNullOrEmpty(value)) return "unnamed";

            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool bad = false;
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (c == invalid[j])
                    {
                        bad = true;
                        break;
                    }
                }
                sb.Append(bad ? '_' : c);
            }

            return sb.ToString();
        }

        // ============================================================
        // Имена, буквы, разбор номеров
        // ============================================================

        /// <summary>0 → A, 25 → Z, 26 → AA …</summary>
        private static string DistrictLetter(int index)
        {
            string letter = string.Empty;
            int n = index + 1;
            while (n > 0)
            {
                n--;
                letter = (char)('A' + n % 26) + letter;
                n /= 26;
            }

            return letter;
        }

        /// <summary>
        /// Порядок районов по суффиксу после «_генератив_» как числовому кортежу:
        /// 0-1, 0-2, …, 0-4, 0-4-2, …, 0-6, 0-6-2, 1, 2, 2-2, 3, 3-2, 4-3.
        /// </summary>
        private static int CompareDistrictNames(GameObject a, GameObject b)
        {
            int byToken = CompareDistrictToken(DistrictToken(a.name), DistrictToken(b.name));
            if (byToken != 0) return byToken;
            return string.CompareOrdinal(a.name, b.name);
        }

        private static string DistrictToken(string rootName)
        {
            const string marker = "_генератив_";
            int at = rootName.LastIndexOf(marker, StringComparison.Ordinal);
            string token = at >= 0 ? rootName.Substring(at + marker.Length) : rootName;
            if (token.EndsWith("_FILL", StringComparison.Ordinal))
                token = token.Substring(0, token.Length - "_FILL".Length);
            return token;
        }

        private static int CompareDistrictToken(string a, string b)
        {
            string[] partsA = a.Split('-');
            string[] partsB = b.Split('-');
            int count = Mathf.Min(partsA.Length, partsB.Length);

            for (int i = 0; i < count; i++)
            {
                bool numA = int.TryParse(partsA[i], out int valueA);
                bool numB = int.TryParse(partsB[i], out int valueB);
                int compared = numA && numB
                    ? valueA.CompareTo(valueB)
                    : string.CompareOrdinal(partsA[i], partsB[i]);
                if (compared != 0) return compared;
            }

            return partsA.Length.CompareTo(partsB.Length);
        }

        private static bool TryParseTrailingNumber(string value, out int number)
        {
            number = 0;
            if (string.IsNullOrEmpty(value)) return false;

            int start = value.Length;
            while (start > 0 && char.IsDigit(value[start - 1])) start--;
            if (start == value.Length) return false;

            return int.TryParse(value.Substring(start), out number);
        }

        /// <summary>Формат старого номера: буквы + квартал + «-» + дом, напр. Q3-05.</summary>
        private static bool TryParseHouseId(string houseId, out int quarterNumber, out int houseNumber)
        {
            quarterNumber = 0;
            houseNumber = 0;
            if (string.IsNullOrEmpty(houseId)) return false;

            int dash = houseId.IndexOf('-');
            if (dash <= 0 || dash == houseId.Length - 1) return false;

            if (!TryParseTrailingNumber(houseId.Substring(0, dash), out quarterNumber)) return false;
            return int.TryParse(houseId.Substring(dash + 1), out houseNumber);
        }
    }
}
