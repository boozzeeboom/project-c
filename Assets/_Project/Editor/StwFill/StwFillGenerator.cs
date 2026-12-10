// T-STWFILL01: сборка сцены района: покрытие улиц/проулков, дома, номера квартал-дом.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using ProjectC.World;
using ProjectC.World.Generation;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ProjectC.Editor.StwFill
{
    /// <summary>Итог генерации/превью для окна и лога.</summary>
    public sealed class StwFillReport
    {
        public StwCityPlan Plan;
        public bool DryRun;
        public string RootName;
        public string Style;
        public int Quarters;
        public int Buildings;
        public int Roads;
        public int Alleys;
        public int Signs;
        public int Plates;
        public int Skipped;
        public float Seconds;
        public string NextQuarterId;

        public readonly List<string> Warnings = new();

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine(DryRun ? "[StwFill] Превью (сцена не тронута)" : $"[StwFill] Готово: {RootName}");

            if (Plan != null)
            {
                sb.AppendLine($"  {(string.IsNullOrEmpty(Style) ? "район" : Style)}, " +
                              $"область {Plan.AreaSize.x:0.#} x {Plan.AreaSize.y:0.#} м");
                sb.AppendLine($"  кварталов {Quarters}, домов {Buildings}, улиц {Roads}, проулков {Alleys}, табличек {Signs}" +
                              (Plates > 0 ? $", из них пластин на фасадах {Plates}" : string.Empty));
            }

            sb.AppendLine($"  время {Seconds:0.00} с");
            if (!string.IsNullOrEmpty(NextQuarterId)) sb.AppendLine($"  следующий квартал: {NextQuarterId}");
            if (Skipped > 0) sb.AppendLine($"  пропущено домов (пересечения/лимит): {Skipped}");
            if (Warnings.Count > 0)
            {
                for (int i = 0; i < Warnings.Count; i++) sb.AppendLine("  ⚠ " + Warnings[i]);
            }

            if (Plan != null && Plan.Quarters.Count > 0)
            {
                sb.Append("  номера: ");
                int show = Mathf.Min(Plan.Quarters.Count, 8);
                for (int i = 0; i < show; i++)
                {
                    StwQuarterPlan q = Plan.Quarters[i];
                    if (i > 0) sb.Append(", ");
                    sb.Append($"{q.Id} ({q.Buildings.Count})");
                }
                if (Plan.Quarters.Count > show) sb.Append(" …");
                sb.AppendLine();
            }

            return sb.ToString();
        }
    }

    public static class StwFillGenerator
    {
        private const string GeneratedRoot = "Assets/_Project/Generated/StwFill";

        // ============================================================
        // Превью и генерация
        // ============================================================

        public static StwFillReport Preview(StwFillSettings settings)
        {
            var report = new StwFillReport { DryRun = true };
            var watch = Stopwatch.StartNew();

            try
            {
                settings.EnsureDefaults();
                report.Style = settings.style.ToString();
                List<StwBuildingDef> catalog = StwFillCatalog.Load(settings.catalogFolder);
                report.Plan = StwFillPlanner.Build(settings, catalog);
                FillReport(report);
                SetNextQuarter(report, settings);
                WarnAboutTakenHouseIds(report, settings);
            }
            catch (Exception exception)
            {
                report.Warnings.Add(exception.Message);
                Debug.LogException(exception);
            }

            watch.Stop();
            report.Seconds = (float)watch.Elapsed.TotalSeconds;
            return report;
        }

        public static StwFillReport Generate(StwFillSettings settings)
        {
            var report = new StwFillReport { DryRun = false };
            var watch = Stopwatch.StartNew();
            string rootName = null;
            GameObject createdRoot = null;

            try
            {
                settings.EnsureDefaults();
                report.Style = settings.style.ToString();

                if (settings.area == null)
                {
                    report.Warnings.Add("Не задана область: выберите объект-плоскость (GENERATIVE_fill_test1).");
                    return report;
                }

                List<StwBuildingDef> catalog = StwFillCatalog.Load(settings.catalogFolder);
                StwCityPlan plan = StwFillPlanner.Build(settings, catalog);
                report.Plan = plan;
                FillReport(report);
                SetNextQuarter(report, settings);

                if (plan.Quarters.Count == 0)
                {
                    report.Warnings.Add("План пуст — сцена не тронута.");
                    return report;
                }

                if (report.Buildings > 1200)
                    report.Warnings.Add($"Домов {report.Buildings}: около {report.Buildings * 25} рендереров — " +
                                        "сцена будет тяжёлой, лучше генерировать районами.");

                Transform parent = ResolveOutputParent(settings.area);
                if (!IsUnderWorldRoot(parent))
                    report.Warnings.Add("Район создаётся вне WorldRoot — Floating Origin его не сдвинет.");

                GameObject prefabRoot = FindPrefabInstanceRoot(settings.area);
                if (prefabRoot != null && prefabRoot != settings.area)
                    report.Warnings.Add("Область лежит внутри префаба — район создан снаружи, " +
                                        $"под «{(parent != null ? parent.name : "сцена")}», а не override'ом префаба.");

                rootName = settings.area.name + settings.outputRootSuffix;
                Transform existing = FindSibling(parent, settings.area, rootName);

                if (existing != null && !LooksGenerated(existing))
                {
                    report.Warnings.Add($"«{rootName}» уже есть и не похож на сгенерированный район — " +
                                        "переименуйте область или уберите объект вручную.");
                    return report;
                }

                if (existing != null && !settings.replaceExisting)
                {
                    report.Warnings.Add($"«{rootName}» уже существует, а замена выключена.");
                    return report;
                }

                // T-STWFILL02: у каждого района своя буква префикса. Повтор номеров чужих
                // районов молча схлопывал дома в HouseMarker-группировках рантайма — блокируем.
                List<string> collisions = FindHouseIdCollisions(plan, existing);
                if (collisions.Count > 0)
                {
                    report.Warnings.Add($"Номера домов уже заняты в сцене ({collisions.Count} совпадений, " +
                                        $"напр. {collisions[0]}): задайте уникальную букву района " +
                                        "в поле «Префикс квартала». Генерация отменена, сцена не тронута.");
                    return report;
                }

                int undoGroup = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Steamworks Fill");

                if (existing != null) Undo.DestroyObjectImmediate(existing.gameObject);
                DeleteGeneratedFolder(rootName);

                var root = new GameObject(rootName);
                createdRoot = root;
                Undo.RegisterCreatedObjectUndo(root, "Steamworks Fill");
                root.transform.SetParent(parent, false);
                root.transform.position = settings.area.transform.position;
                root.transform.rotation = settings.area.transform.rotation;
                root.transform.localScale = Vector3.one;
                root.layer = settings.area.layer;

                report.RootName = root.name;

                // Высоты земли считаем ДО покрытия и домов, чтобы луч не попал в собственный район.
                SampleGroundHeights(root.transform, plan, settings);

                Transform roadsRoot = NewChild(root.transform, "ROADS");
                Transform alleysRoot = NewChild(root.transform, "ALLEYS");
                Transform quartersRoot = NewChild(root.transform, "QUARTERS");

                string meshFolder = EnsureGeneratedFolder(rootName);
                BuildRoads(plan, settings, roadsRoot, meshFolder, report);
                BuildAlleys(plan, settings, alleysRoot, meshFolder, report);
                BuildBuildings(plan, settings, quartersRoot, report);

                if (settings.writeManifest) WriteManifest(plan, settings, meshFolder);

                Undo.CollapseUndoOperations(undoGroup);
                AssetDatabase.SaveAssets();
                EditorSceneManager.MarkSceneDirty(root.scene);
                Selection.activeGameObject = root;
            }
            catch (Exception exception)
            {
                if (createdRoot != null) Object.DestroyImmediate(createdRoot);
                if (!string.IsNullOrEmpty(rootName)) DeleteGeneratedFolder(rootName);
                report.Warnings.Add(exception.ToString());
                Debug.LogException(exception);
            }

            watch.Stop();
            report.Seconds = (float)watch.Elapsed.TotalSeconds;
            return report;
        }

        public static string Remove(StwFillSettings settings)
        {
            if (settings == null || settings.area == null) return "[StwFill] Не задана область.";

            string rootName = settings.area.name + settings.outputRootSuffix;
            Transform existing = FindSibling(ResolveOutputParent(settings.area), settings.area, rootName);
            if (existing == null) return $"[StwFill] «{rootName}» не найден.";
            if (!LooksGenerated(existing))
                return $"[StwFill] «{rootName}» не похож на сгенерированный район — не трогаю.";

            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Steamworks Fill: снос");
            Undo.DestroyObjectImmediate(existing.gameObject);
            Undo.CollapseUndoOperations(undoGroup);

            DeleteGeneratedFolder(rootName);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(settings.area.scene);
            return $"[StwFill] «{rootName}» снесён.";
        }

        private static void FillReport(StwFillReport report)
        {
            StwCityPlan plan = report.Plan;
            if (plan == null) return;

            report.Warnings.AddRange(plan.Warnings);
            report.Quarters = plan.Quarters.Count;

            int buildings = 0;
            int alleys = plan.Alleys.Count;

            for (int i = 0; i < plan.Quarters.Count; i++)
            {
                StwQuarterPlan quarter = plan.Quarters[i];
                buildings += quarter.Buildings.Count;
                alleys += quarter.Alleys.Count;
            }

            report.Buildings = buildings;
            report.Roads = plan.Roads.Count;
            report.Alleys = alleys;
        }

        private static void SetNextQuarter(StwFillReport report, StwFillSettings settings)
        {
            if (report.Plan == null) return;
            report.NextQuarterId = settings.quarterPrefix + (settings.quarterStartIndex + report.Quarters);
        }

        /// <summary>T-STWFILL02: превью предупреждает о занятых номерах; генерация по тому же списку отменяется.</summary>
        private static void WarnAboutTakenHouseIds(StwFillReport report, StwFillSettings settings)
        {
            Transform excludedRoot = null;
            if (settings.area != null)
            {
                string rootName = settings.area.name + settings.outputRootSuffix;
                excludedRoot = FindSibling(ResolveOutputParent(settings.area), settings.area, rootName);
            }

            List<string> collisions = FindHouseIdCollisions(report.Plan, excludedRoot);
            if (collisions.Count == 0) return;

            report.Warnings.Add($"Номера домов ({collisions.Count}) уже заняты в сцене, напр. {collisions[0]}: " +
                                "этому району нужна своя буква в поле «Префикс квартала» " +
                                "(генерация будет отменена).");
        }

        /// <summary>Номера плана, уже занятые HouseMarker в открытой сцене (кроме заменяемого района).</summary>
        private static List<string> FindHouseIdCollisions(StwCityPlan plan, Transform excludedRoot)
        {
            var collisions = new List<string>();
            if (plan == null) return collisions;

            var planned = new HashSet<string>(StringComparer.Ordinal);
            for (int q = 0; q < plan.Quarters.Count; q++)
            {
                StwQuarterPlan quarter = plan.Quarters[q];
                for (int b = 0; b < quarter.Buildings.Count; b++)
                {
                    string houseId = quarter.Buildings[b].HouseId;
                    if (!string.IsNullOrEmpty(houseId)) planned.Add(houseId);
                }
            }

            if (planned.Count == 0) return collisions;

            var taken = new HashSet<string>(StringComparer.Ordinal);
            HouseMarker[] markers = Object.FindObjectsByType<HouseMarker>(FindObjectsInactive.Exclude);
            for (int i = 0; i < markers.Length; i++)
            {
                HouseMarker marker = markers[i];
                if (marker == null || string.IsNullOrEmpty(marker.houseId)) continue;
                if (excludedRoot != null && marker.transform.IsChildOf(excludedRoot)) continue;
                taken.Add(marker.houseId);
            }

            foreach (string houseId in planned)
                if (taken.Contains(houseId)) collisions.Add(houseId);

            collisions.Sort(StringComparer.Ordinal);
            return collisions;
        }

        // ============================================================
        // Покрытие
        // ============================================================

        private static void BuildRoads(StwCityPlan plan, StwFillSettings settings, Transform parent,
                                       string meshFolder, StwFillReport report)
        {
            int built = 0;

            for (int i = 0; i < plan.Roads.Count; i++)
            {
                StwRoadPlan road = plan.Roads[i];
                float lift = (road.IsAlley ? settings.alleyLift : settings.roadLift) + i * 0.0004f;
                RoadPath path = BuildRoadPath(road, lift);

                if (path == null)
                {
                    report.Warnings.Add($"Улица «{road.Name}» не построена (точек {road.Points.Count}).");
                    continue;
                }

                var geometry = RoadGeometrySettings.Default;
                geometry.surface = !road.IsAlley && settings.curbs ? RoadSurface.PlaneWithCurbs : RoadSurface.Plane;
                geometry.width = road.Width;
                geometry.curbWidth = 0.25f;
                geometry.curbHeight = 0.15f;
                geometry.roadMaterial = road.IsAlley ? settings.alleyMaterial : settings.roadMaterial;
                geometry.curbMaterial = settings.curbMaterial;
                geometry.generateColliders = settings.roadColliders && !road.IsAlley;
                geometry.colliderThickness = 0.4f;
                geometry.colliderStep = 2f;

                RoadBuildOutput output = RoadMeshBuilder.Build(path, geometry);
                if (output.mesh == null)
                {
                    report.Warnings.Add($"Улица «{road.Name}»: геометрия пустая.");
                    output.Release();
                    continue;
                }

                string assetName = $"road_{i:000}_{Sanitize(road.Name)}";
                Mesh mesh = SaveMesh(output.mesh, meshFolder, assetName);
                output.mesh = null;

                var go = new GameObject(assetName);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                go.layer = settings.buildingLayer;
                go.isStatic = false;

                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = output.materials;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;

                if (settings.roadColliders && output.colliders.Count > 0)
                {
                    var colliderRoot = NewChild(parent, assetName + "_COLLIDER");
                    colliderRoot.gameObject.layer = settings.roadColliderLayer;

                    for (int c = 0; c < output.colliders.Count; c++)
                        CreateCollider(output.colliders[c], colliderRoot, settings.roadColliderLayer);
                }

                built++;
            }

            report.Roads = built;
        }

        private static void BuildAlleys(StwCityPlan plan, StwFillSettings settings, Transform parent,
                                        string meshFolder, StwFillReport report)
        {
            var builder = new FenceMeshBuilder("StwFillAlleys", 1);
            float y = settings.alleyLift;

            for (int i = 0; i < plan.Alleys.Count; i++)
                AddGroundQuad(builder, plan.Alleys[i], y);

            for (int q = 0; q < plan.Quarters.Count; q++)
            {
                List<StwAlleyQuad> alleys = plan.Quarters[q].Alleys;
                for (int i = 0; i < alleys.Count; i++) AddGroundQuad(builder, alleys[i], y);
            }

            if (builder.IsEmpty) return;

            Mesh mesh = builder.Build();
            mesh = SaveMesh(mesh, meshFolder, "alleys");

            var go = new GameObject("ALLEY_PLANES");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.layer = settings.buildingLayer;
            go.isStatic = false;

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = settings.alleyMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }

        private static void AddGroundQuad(FenceMeshBuilder builder, StwAlleyQuad quad, float y)
        {
            var a = new Vector3(quad.A.x, y, quad.A.y);
            var b = new Vector3(quad.B.x, y, quad.B.y);
            var c = new Vector3(quad.C.x, y, quad.C.y);
            var d = new Vector3(quad.D.x, y, quad.D.y);

            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (normal.y < 0f) builder.AddQuad(0, a, d, c, b);
            else builder.AddQuad(0, a, b, c, d);
        }

        private static RoadPath BuildRoadPath(StwRoadPlan road, float y)
        {
            var cleaned = new List<Vector2>(road.Points.Count);
            for (int i = 0; i < road.Points.Count; i++)
            {
                if (cleaned.Count == 0 || Vector2.Distance(cleaned[cleaned.Count - 1], road.Points[i]) > 0.001f)
                    cleaned.Add(road.Points[i]);
            }

            if (road.Closed && cleaned.Count > 2 &&
                Vector2.Distance(cleaned[0], cleaned[cleaned.Count - 1]) < 0.001f)
                cleaned.RemoveAt(cleaned.Count - 1);

            if (cleaned.Count < 2) return null;

            var path = new RoadPath
            {
                up = Vector3.up,
                closed = road.Closed
            };

            float distance = 0f;
            path.frames.Add(new RoadFrame { position = new Vector3(cleaned[0].x, y, cleaned[0].y), distance = 0f });

            for (int i = 1; i < cleaned.Count; i++)
            {
                distance += Vector2.Distance(cleaned[i - 1], cleaned[i]);
                path.frames.Add(new RoadFrame
                {
                    position = new Vector3(cleaned[i].x, y, cleaned[i].y),
                    distance = distance
                });
            }

            if (road.Closed) distance += Vector2.Distance(cleaned[cleaned.Count - 1], cleaned[0]);
            path.splineLength = Mathf.Max(0.01f, distance);

            var pathSettings = RoadPathSettings.Default;
            pathSettings.halfWidth = Mathf.Max(0.1f, road.Width * 0.5f);
            pathSettings.maxStep = 2f;
            pathSettings.maxDeviation = 0.01f;
            pathSettings.miterLimit = 3f;
            pathSettings.sharpAngleDeg = 20f;

            path.RecomputeFrames(pathSettings, true);
            return path.IsValid ? path : null;
        }

        private static void CreateCollider(FenceBoxSpec spec, Transform parent, int layer)
        {
            var go = new GameObject(spec.name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = spec.center;
            go.transform.localScale = Vector3.one;
            go.layer = layer;
            go.isStatic = false;

            Vector3 axisX = spec.axisX.sqrMagnitude > 1e-8f ? spec.axisX.normalized : Vector3.right;
            Vector3 axisZ = Vector3.Cross(axisX, spec.axisY);
            if (axisZ.sqrMagnitude < 1e-8f) axisZ = Vector3.forward;
            axisZ.Normalize();

            Vector3 axisY = Vector3.Cross(axisZ, axisX);
            if (axisY.sqrMagnitude < 1e-8f) axisY = Vector3.up;
            axisY.Normalize();

            go.transform.localRotation = Quaternion.LookRotation(axisZ, axisY);

            var box = go.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = new Vector3(Mathf.Abs(spec.size.x), Mathf.Abs(spec.size.y), Mathf.Abs(spec.size.z));
        }

        // ============================================================
        // Дома и номера
        // ============================================================

        private static void SampleGroundHeights(Transform root, StwCityPlan plan, StwFillSettings settings)
        {
            for (int q = 0; q < plan.Quarters.Count; q++)
            {
                List<StwPlacedBuilding> buildings = plan.Quarters[q].Buildings;
                for (int b = 0; b < buildings.Count; b++)
                {
                    StwPlacedBuilding building = buildings[b];
                    building.GroundY = settings.snapToSurface ? SampleGround(root, building.Position, settings) : 0f;
                }
            }
        }

        private static float SampleGround(Transform root, Vector2 position, StwFillSettings settings)
        {
            Vector3 world = root.TransformPoint(new Vector3(position.x, 0f, position.y));
            Vector3 origin = world + Vector3.up * 200f;

            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 1200f, settings.surfaceMask,
                                QueryTriggerInteraction.Ignore))
                return root.InverseTransformPoint(hit.point).y;

            return 0f;
        }

        private static void BuildBuildings(StwCityPlan plan, StwFillSettings settings, Transform parent,
                                           StwFillReport report)
        {
            int placed = 0;
            int skipped = plan.SkippedBuildings;

            for (int q = 0; q < plan.Quarters.Count; q++)
            {
                StwQuarterPlan quarter = plan.Quarters[q];
                Transform quarterRoot = NewChild(parent, quarter.Id);

                for (int b = 0; b < quarter.Buildings.Count; b++)
                {
                    StwPlacedBuilding building = quarter.Buildings[b];
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(building.Def.Prefab, quarterRoot);
                    if (instance == null)
                    {
                        skipped++;
                        continue;
                    }

                    instance.name = $"{building.Def.Name}_{building.HouseId}";
                    instance.transform.localPosition = new Vector3(building.Position.x,
                        building.GroundY + settings.groundLift, building.Position.y);
                    instance.transform.localRotation = Quaternion.Euler(0f, building.YawDeg, 0f);
                    instance.transform.localScale = Vector3.one;

                    // Слои уже стоят на префабе (T-STEAM52): переписывать детей нельзя —
                    // это давало десятки тысяч оверрайдов m_Layer в сцене и сбивало слой дверей.
                    instance.layer = settings.buildingLayer;
                    instance.isStatic = false;

                    if (settings.addHouseNumbers)
                        AddHouseNumber(instance, building, quarter, settings, report);

                    placed++;
                }
            }

            report.Buildings = placed;
            report.Skipped = skipped;
        }

        private static void AddHouseNumber(GameObject house, StwPlacedBuilding building, StwQuarterPlan quarter,
                                           StwFillSettings settings, StwFillReport report)
        {
            Transform door = StwFillCatalog.FindDeep(house.transform, "DOOR_DOORLEAF_FRONT");
            // T-STWFILL02: localPosition двери — от её родителя, а табличке и mapPoint нужны
            // оси дома. Сейчас дверь — прямой ребёнок корня, но не завязываемся на вложенность:
            // промежуточный узел с поворотом/оффсетом дал бы зеркало и сдвиг внутрь стены.
            Vector3 doorLocal = door != null
                ? house.transform.InverseTransformPoint(door.position)
                : new Vector3(0f, 1.3f, building.Def.Depth * 0.5f - 0.1f);

            var marker = house.AddComponent<HouseMarker>();
            marker.houseId = building.HouseId;
            marker.number = building.Number;
            marker.chunkId = quarter.Id;
            marker.city = settings.cityName;
            marker.mapPoint = house.transform.TransformPoint(doorLocal);
            marker.hasMapPoint = true;

            if (!settings.addHouseSigns) return;

            var sign = new GameObject($"HouseSign_{building.HouseId}");
            sign.transform.SetParent(house.transform, false);
            sign.layer = settings.buildingLayer;

            // T-STWFILL03: сначала настоящая пластина на фасаде (слот префаба из каталога).
            bool plated = false;
            if (settings.signPlates)
            {
                var created = new List<GameObject>();
                plated = StwFillSignPlate.Assemble(house.transform, sign, building.Def, settings,
                    building.HouseId, created);
                if (plated) report.Plates++;
            }

            if (!plated)
            {
                // Фолбэк: летающий TMP (T-STWFILL02). Меш TMP смотрит нормалью в -Z, поэтому
                // с identity-поворотом текст читается со стороны стены, а с улицы виден зеркально.
                // Разворачиваем на 180° к улице (+Z). Z — за наружную плоскость стены.
                float wallZ = Mathf.Max(doorLocal.z, building.Def.Depth * 0.5f) + 0.06f;
                sign.transform.localPosition = new Vector3(doorLocal.x, Mathf.Max(doorLocal.y + 2.2f, settings.signHeight), wallZ);
                sign.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

                var text = sign.AddComponent<TextMeshPro>();
                text.text = building.HouseId;
                text.fontSize = 3f;
                text.alignment = TextAlignmentOptions.Center;
                text.color = Color.white;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                text.enableAutoSizing = false;
                text.rectTransform.sizeDelta = new Vector2(10f, 3f);

                // Табличка создана после запекания LOD1 — без регистрации она не гаснет вместе с домом.
                ProjectC.EditorTools.Steamworks.SteamworksLodBaker.AddToLod0(house, sign.GetComponent<MeshRenderer>());
            }

            report.Signs++;
        }

        private static void WriteManifest(StwCityPlan plan, StwFillSettings settings, string folder)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# квартал\tдом\tпрефаб\tx\tz");

            for (int q = 0; q < plan.Quarters.Count; q++)
            {
                StwQuarterPlan quarter = plan.Quarters[q];
                for (int b = 0; b < quarter.Buildings.Count; b++)
                {
                    StwPlacedBuilding building = quarter.Buildings[b];
                    sb.AppendLine($"{quarter.Id}\t{building.HouseId}\t{building.Def.Name}\t" +
                                  $"{building.Position.x:0.00}\t{building.Position.y:0.00}");
                }
            }

            string path = $"{folder}/house_numbers.txt";
            string projectRoot = System.IO.Path.GetDirectoryName(Application.dataPath) ?? string.Empty;
            System.IO.File.WriteAllText(System.IO.Path.Combine(projectRoot, path), sb.ToString(), Encoding.UTF8);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }

        // ============================================================
        // Файлы, папки, утилиты
        // ============================================================

        private static Mesh SaveMesh(Mesh mesh, string folder, string name)
        {
            string path = $"{folder}/{Sanitize(name)}.asset";
            AssetDatabase.DeleteAsset(path);
            mesh.name = name;
            AssetDatabase.CreateAsset(mesh, path);
            return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }

        private static string EnsureGeneratedFolder(string rootName)
        {
            EnsureFolder("Assets/_Project", "Generated");
            EnsureFolder("Assets/_Project/Generated", "StwFill");
            EnsureFolder(GeneratedRoot, Sanitize(rootName));
            return $"{GeneratedRoot}/{Sanitize(rootName)}";
        }

        private static void DeleteGeneratedFolder(string rootName)
        {
            string path = $"{GeneratedRoot}/{Sanitize(rootName)}";
            if (AssetDatabase.IsValidFolder(path)) AssetDatabase.DeleteAsset(path);
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (AssetDatabase.IsValidFolder($"{parent}/{name}")) return;
            if (!AssetDatabase.IsValidFolder(parent)) return;
            AssetDatabase.CreateFolder(parent, name);
        }

        private static Transform NewChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.isStatic = false;
            return go.transform;
        }

        private static Transform FindSibling(Transform parent, GameObject area, string name)
        {
            if (parent != null)
            {
                for (int i = 0; i < parent.childCount; i++)
                {
                    Transform child = parent.GetChild(i);
                    if (child != area.transform && child.name == name) return child;
                }
                return null;
            }

            GameObject[] roots = area.scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
                if (roots[i] != area && roots[i].name == name) return roots[i].transform;

            return null;
        }

        /// <summary>
        /// Родитель сгенерированного района. Если область добавлена внутрь инстанса префаба
        /// (например, в PRIMUM_CITY), район ставится снаружи — сиблингом инстанса, а не override'ом.
        /// </summary>
        private static Transform ResolveOutputParent(GameObject area)
        {
            GameObject instanceRoot = FindPrefabInstanceRoot(area);
            if (instanceRoot != null && instanceRoot != area)
                return instanceRoot.transform.parent; // null — сцена: район ставится сиблингом инстанса

            return area.transform.parent;
        }

        /// <summary>Ближайший инстанс префаба вверх по родителям (включая добавленных внутрь детей).</summary>
        private static GameObject FindPrefabInstanceRoot(GameObject area)
        {
            for (Transform current = area.transform; current != null; current = current.parent)
            {
                if (!PrefabUtility.IsPartOfPrefabInstance(current.gameObject)) continue;

                GameObject outermost = PrefabUtility.GetOutermostPrefabInstanceRoot(current.gameObject);
                return outermost != null ? outermost : current.gameObject;
            }

            return null;
        }

        private static bool IsUnderWorldRoot(Transform transform)
        {
            for (Transform current = transform; current != null; current = current.parent)
                if (current.name.StartsWith("WorldRoot", StringComparison.Ordinal))
                    return true;

            return false;
        }

        /// <summary>Наш район всегда содержит группу QUARTERS — по ней и узнаём своё.</summary>
        private static bool LooksGenerated(Transform root)
        {
            return root != null && (root.Find("QUARTERS") != null || root.Find("ROADS") != null);
        }

        private static string Sanitize(string value)
        {
            if (string.IsNullOrEmpty(value)) return "unnamed";

            char[] invalid = System.IO.Path.GetInvalidFileNameChars();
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
    }
}
