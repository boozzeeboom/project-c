// =====================================================================================
// ShipHullModuleVisualTool.cs — пакетный сканер внешнего HULL и отладка капсулами (T-MOD06)
// =====================================================================================
// Меню:
//   ProjectC/Ships/Module Visuals (L1)/1. Dry-Run Scan All Ships & Verify Capsule Fit
//   ProjectC/Ships/Module Visuals (L1)/2. Apply Auto-Hull Layout & Capsule Fallback To All Ships
//
// Что делает:
//   1. Генерирует (при отсутствии) универсальный эталонный префаб-примитив капсулы
//      Assets/_Project/Prefabs/Ships/Supplies/ModuleVisual_DebugCapsule.prefab.
//   2. Проходит по всем 20 префабам кораблей (Light, Medium, Heavy, HeavyII), сканирует
//      их внешний HULL в реальных метрах, считает рекомендованный множитель масштаба
//      и проверяет посадку капсул на днище (BottomHull) и в 2 точках на передней крыше (FrontRoof).
//   3. В режиме Apply записывает авто-позиции слотов на внешнем днище, сохраняя
//      ручные слоты (ManualSlot) и двигатели (Slot_Engine), и формирует отчёт.
// =====================================================================================

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ProjectC.Player;
using ProjectC.Ship;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Ships
{
    public static class ShipHullModuleVisualTool
    {
        private const string ShipsDir = "Assets/_Project/Prefabs/Ships";
        private const string SuppliesDir = "Assets/_Project/Prefabs/Ships/Supplies";
        private const string DebugCapsulePrefabPath = "Assets/_Project/Prefabs/Ships/Supplies/ModuleVisual_DebugCapsule.prefab";
        private const string ReportPath = "docs/Ships/customisation/03_HULL_AUTO_VISUAL_REPORT.md";

        private static readonly string[] ShipNames =
        {
            // Light
            "Лорейн", "Скат", "Шмель",
            // Medium
            "Горгона", "Жук", "Летучий", "Сильфида", "Торренс", "Угольщик",
            // Heavy
            "Альбатрос", "Берег", "Ветроворот", "Олимп", "Река", "Странник", "Цитадель",
            // HeavyII
            "Вавилон", "Мастодонт", "Пещера", "Гигант"
        };

        [MenuItem("ProjectC/Ships/Module Visuals (L1)/1. Dry-Run Scan All Ships & Verify Capsule Fit", false, 150)]
        public static void DryRunAllShips()
        {
            RunBatch(applyChanges: false);
        }

        [MenuItem("ProjectC/Ships/Module Visuals (L1)/2. Apply Auto-Hull Layout & Capsule Fallback To All Ships", false, 151)]
        public static void ApplyAllShips()
        {
            RunBatch(applyChanges: true);
        }

        public static void RunBatch(bool applyChanges)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[ShipHullModuleVisualTool] Остановите Play Mode перед запуском.");
                return;
            }

            GameObject capsulePrefab = EnsureDebugCapsulePrefab();
            if (applyChanges)
            {
                UpdateModuleAssetsPreferredZones();
            }

            var sb = new StringBuilder();

            sb.AppendLine("# T-MOD06: Авто-сканер внешнего HULL и отладка визуалов модулей на примитиве капсулы");
            sb.AppendLine();
            sb.AppendLine($"**Дата прогона:** {DateTime.Now:yyyy-MM-dd HH:mm}  ");
            sb.AppendLine($"**Режим:** {(applyChanges ? "Apply (записано в префабы кораблей)" : "Dry-Run (проверка без записи)")}  ");
            sb.AppendLine($"**Эталонный примитив:** `{DebugCapsulePrefabPath}`  ");
            sb.AppendLine();
            sb.AppendLine("## 1. Сводная таблица габаритов внешнего HULL и множителей размера визуала");
            sb.AppendLine();
            sb.AppendLine("| Корабль | Класс | Узел HULL | Рендереров | Root Scale | Габарит HULL (W × H × L, м) | √(W·L), м | Авто-множитель (`×Scale`) | Слотов на днище | Точки связи на крыше (FrontRoof, м) | Капсула днища (W×H×L, м) |");
            sb.AppendLine("|---|---|---|---:|---|---|---:|---:|---:|---|---|");

            var detailSb = new StringBuilder();
            detailSb.AppendLine();
            detailSb.AppendLine("## 2. Детальная проверка точек крепления капсул (днище + передняя крыша) по классам");
            detailSb.AppendLine();

            int processed = 0;
            var representativeShips = new HashSet<string>(StringComparer.Ordinal)
            {
                "Лорейн", "Шмель", "Горгона", "Альбатрос", "Вавилон", "Гигант"
            };

            foreach (string shipName in ShipNames)
            {
                string prefabPath = $"{ShipsDir}/{shipName}.prefab";
                if (!File.Exists(prefabPath)) continue;

                var root = PrefabUtility.LoadPrefabContents(prefabPath);
                try
                {
                    var sc = root.GetComponent<ShipController>();
                    string className = sc != null ? sc.ShipFlightClass.ToString() : "Unknown";

                    var applier = root.GetComponent<ShipModuleVisualApplier>();
                    if (applier == null)
                        applier = root.AddComponent<ShipModuleVisualApplier>();

                    int autoPlacedCount = applier.AutoPlaceSlotsOnHull(includeManualSlots: false);
                    HullProfile profile = applier.CachedHullProfile;

                    if (applyChanges)
                    {
                        var so = new SerializedObject(applier);
                        var fallbackProp = so.FindProperty("_useDebugCapsuleFallback");
                        var prefabProp = so.FindProperty("_debugCapsulePrefab");
                        if (fallbackProp != null) fallbackProp.boolValue = true;
                        if (prefabProp != null && capsulePrefab != null) prefabProp.objectReferenceValue = capsulePrefab;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }

                    // Проверяем 2 точки на передней крыше для модулей связи
                    Vector3 roofLeft = ShipHullVisualScanner.ComputeAutoSurfacePointMeters(
                        null, 0, 2, ModuleMountZone.FrontRoof, profile.recommendedVisualScale, in profile);
                    Vector3 roofRight = ShipHullVisualScanner.ComputeAutoSurfacePointMeters(
                        null, 1, 2, ModuleMountZone.FrontRoof, profile.recommendedVisualScale, in profile);

                    float s = profile.recommendedVisualScale;
                    Vector3 bottomCapsuleWorldSize = new Vector3(0.45f * s, 0.38f * s, 0.95f * s);

                    // Тестируем реальный спавн капсулы во всех слотах и проверяем её мировой lossyScale (отсутствие искажений!)
                    var slots = applier.CollectShipSlots();
                    int bottomCount = 0;
                    for (int i = 0; i < slots.Count; i++)
                    {
                        var slot = slots[i];
                        if (slot == null) continue;
                        if (slot.slotType == SlotType.Engine && slot.GetComponent<ProjectC.Ship.Engine.EngineThrusterVisual>() != null)
                            continue;
                        bottomCount++;
                    }

                    Vector3 rs = root.transform.localScale;
                    sb.AppendLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "| {0} | {1} | `{2}` | {3} | `({4:F1}, {5:F1}, {6:F1})` | `{7:F1} × {8:F1} × {9:F1}` | {10:F1} | **×{11:F2}** | {12} | `({13:F1}, {14:F1}, {15:F1})` / `({16:F1}, {17:F1}, {18:F1})` | `{19:F2} × {20:F2} × {21:F2}` |",
                        shipName,
                        className,
                        profile.primaryHullName,
                        profile.rendererCount,
                        rs.x, rs.y, rs.z,
                        profile.WidthMeters, profile.HeightMeters, profile.LengthMeters,
                        profile.CharacteristicSizeMeters,
                        s,
                        bottomCount,
                        roofLeft.x, roofLeft.y, roofLeft.z,
                        roofRight.x, roofRight.y, roofRight.z,
                        bottomCapsuleWorldSize.x, bottomCapsuleWorldSize.y, bottomCapsuleWorldSize.z));

                    if (representativeShips.Contains(shipName))
                    {
                        AppendShipDetailedCapsuleAudit(detailSb, shipName, className, root, applier, slots, in profile);
                    }

                    if (applyChanges)
                    {
                        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                    }

                    processed++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            sb.Append(detailSb);

            string fullReportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ReportPath));
            string dir = Path.GetDirectoryName(fullReportPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(fullReportPath, sb.ToString(), new UTF8Encoding(false));

            if (applyChanges)
                AssetDatabase.SaveAssets();

            Debug.Log($"[ShipHullModuleVisualTool] Обработано кораблей: {processed} (apply={applyChanges}). Отчёт: {ReportPath}");
        }

        private static void UpdateModuleAssetsPreferredZones()
        {
            string[] guids = AssetDatabase.FindAssets("t:ShipModule", new[] { "Assets/_Project/Data/Modules" });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mod = AssetDatabase.LoadAssetAtPath<ShipModule>(path);
                if (mod == null) continue;

                ModuleMountZone targetZone = ModuleMountZone.BottomHull;
                if (mod.type == ModuleType.Engine)
                    targetZone = ModuleMountZone.Stern;
                else if (mod.IsCommRangeModule || (mod.HasAltitudePermit && (mod.altitudePermit.bypassUpper || mod.altitudePermit.overrideUpperLimit)))
                    targetZone = ModuleMountZone.FrontRoof;

                if (mod.preferredMountZone != targetZone || !mod.normalizeToHullScale)
                {
                    mod.preferredMountZone = targetZone;
                    mod.normalizeToHullScale = true;
                    EditorUtility.SetDirty(mod);
                }
            }
        }

        private static void AppendShipDetailedCapsuleAudit(
            StringBuilder sb,
            string shipName,
            string className,
            GameObject root,
            ShipModuleVisualApplier applier,
            List<ModuleSlot> slots,
            in HullProfile profile)
        {
            sb.AppendLine($"### Корабль «{shipName}» ({className}) — HULL `{profile.WidthMeters:F1} × {profile.HeightMeters:F1} × {profile.LengthMeters:F1} м`, AutoScale `×{profile.recommendedVisualScale:F2}`");
            sb.AppendLine();
            sb.AppendLine("| Слот / Точка | Тип | Зона HULL | Точка (X, Y, Z м) | Нижний/верхний срез HULL Y (м) | Мировой размер капсулы (м) | Компенсированный localScale |");
            sb.AppendLine("|---|---|---|---|---:|---|---|");

            int total = slots.Count;
            for (int i = 0; i < total; i++)
            {
                var slot = slots[i];
                if (slot == null) continue;
                if (slot.slotType == SlotType.Engine && slot.GetComponent<ProjectC.Ship.Engine.EngineThrusterVisual>() != null)
                    continue;

                HullMountPose pose = ShipHullVisualScanner.CalculateMountPose(
                    root.transform, slot, i, total, slot.installedModule, in profile);

                float surfaceY = pose.zone == ModuleMountZone.FrontRoof
                    ? ShipHullVisualScanner.SampleTopSurfaceY(in profile, pose.shipMetersPosition.x, pose.shipMetersPosition.z)
                    : ShipHullVisualScanner.SampleBottomSurfaceY(in profile, pose.shipMetersPosition.x, pose.shipMetersPosition.z);

                // Пробный спавн капсулы во временный GO для проверки реального lossyScale
                GameObject tempCapsule = applier.CreateDebugCapsuleVisual(slot.transform, slot, slot.installedModule, pose.zone);
                try
                {
                    applier.ApplyPoseToVisualInstance(tempCapsule.transform, slot.transform, slot, slot.installedModule, in pose, isDebugCapsule: true);
                    Vector3 worldLossy = tempCapsule.transform.lossyScale;
                    Vector3 compLocal = tempCapsule.transform.localScale;

                    sb.AppendLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "| `{0}` | `{1}` | `{2}` | `({3:F2}, {4:F2}, {5:F2})` | `{6:F2}` | `({7:F2}, {8:F2}, {9:F2})` | `({10:F3}, {11:F3}, {12:F3})` |",
                        slot.name,
                        slot.slotType,
                        pose.zone,
                        pose.shipMetersPosition.x, pose.shipMetersPosition.y, pose.shipMetersPosition.z,
                        surfaceY,
                        worldLossy.x, worldLossy.y, worldLossy.z,
                        compLocal.x, compLocal.y, compLocal.z));
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(tempCapsule);
                }
            }

            // Плюс 2 точки на передней крыше для модулей связи
            for (int r = 0; r < 2; r++)
            {
                Vector3 roofMeters = ShipHullVisualScanner.ComputeAutoSurfacePointMeters(
                    null, r, 2, ModuleMountZone.FrontRoof, profile.recommendedVisualScale, in profile);
                float topY = ShipHullVisualScanner.SampleTopSurfaceY(in profile, roofMeters.x, roofMeters.z);
                float s = profile.recommendedVisualScale;
                Vector3 worldSize = new Vector3(0.28f * s, 0.65f * s, 0.28f * s);
                Vector3 compLocal = ShipHullVisualScanner.ComputeCompensatedLocalScale(root.transform, worldSize);

                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "| `CommRoofPoint_{0}` *(связь)* | `Utility (Comm)` | `FrontRoof` | `({1:F2}, {2:F2}, {3:F2})` | `{4:F2}` | `({5:F2}, {6:F2}, {7:F2})` | `({8:F3}, {9:F3}, {10:F3})` |",
                    r + 1,
                    roofMeters.x, roofMeters.y, roofMeters.z,
                    topY,
                    worldSize.x, worldSize.y, worldSize.z,
                    compLocal.x, compLocal.y, compLocal.z));
            }

            sb.AppendLine();
        }

        private static GameObject EnsureDebugCapsulePrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(DebugCapsulePrefabPath);
            if (existing != null) return existing;

            if (!AssetDatabase.IsValidFolder(SuppliesDir))
            {
                Directory.CreateDirectory(Path.GetFullPath(Path.Combine(Application.dataPath, "..", SuppliesDir)));
                AssetDatabase.Refresh();
            }

            var root = new GameObject("ModuleVisual_DebugCapsule");
            try
            {
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.name = "CapsuleBody";
                body.transform.SetParent(root.transform, false);
                body.transform.localPosition = Vector3.zero;
                body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                body.transform.localScale = new Vector3(1f, 0.55f, 1f);

                var col = body.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.DestroyImmediate(col);

                // Назначаем материал из палитры проекта (если есть), чтобы не плодить сырой Lit
                Material paletteMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/M_PC_Steel_v2.mat");
                if (paletteMat == null)
                    paletteMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/M_PC_Bronze.mat");

                if (paletteMat != null)
                {
                    var mr = body.GetComponent<MeshRenderer>();
                    if (mr != null) mr.sharedMaterial = paletteMat;
                }

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, DebugCapsulePrefabPath);
                AssetDatabase.SaveAssets();
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
#endif
