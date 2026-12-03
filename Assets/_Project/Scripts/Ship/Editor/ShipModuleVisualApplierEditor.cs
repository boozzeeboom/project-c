// =====================================================================================
// ShipModuleVisualApplierEditor.cs — инспектор авто-сканера HULL и превью капсул (T-MOD06)
// =====================================================================================
// Позволяет на любом корабле в 1 клик:
//   1. Просканировать внешний HULL и увидеть его реальные габариты (W × H × L, м) и AutoScale.
//   2. Автоматически разложить все AutoHull-слоты снаружи на днище и передней крыше.
//   3. Включить превью всех слотов на примитивах капсул (днище + 2 точки связи на передней крыше).
// =====================================================================================

#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProjectC.Ship.Editor
{
    [CustomEditor(typeof(ShipModuleVisualApplier))]
    public class ShipModuleVisualApplierEditor : UnityEditor.Editor
    {
        private readonly List<GameObject> _editorPreviews = new();

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space(10);

            var applier = (ShipModuleVisualApplier)target;
            HullProfile profile = applier.CachedHullProfile;
            if (!profile.isValid)
                profile = applier.ScanHullProfile();

            EditorGUILayout.LabelField("🚢 Сканер внешнего HULL и авто-слоты (T-MOD06)", EditorStyles.boldLabel);

            if (profile.isValid)
            {
                EditorGUILayout.HelpBox(
                    $"Основной узел HULL: '{profile.primaryHullName}' (рендереров: {profile.rendererCount}, точек контура: {profile.sampledPointCount})\n" +
                    $"Габариты HULL (метры): Ширина {profile.WidthMeters:F2} м × Высота {profile.HeightMeters:F2} м × Длина {profile.LengthMeters:F2} м\n" +
                    $"Характерный размер √(W·L): {profile.CharacteristicSizeMeters:F2} м → Авто-множитель модуля: ×{profile.recommendedVisualScale:F2}",
                    MessageType.Info);
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("🔍 Скан HULL", GUILayout.Height(26)))
            {
                Undo.RecordObject(applier, "Scan Ship HULL");
                applier.ScanHullProfile();
                EditorUtility.SetDirty(applier);
                SceneView.RepaintAll();
            }

            if (GUILayout.Button("📐 Разложить Auto-слоты по HULL", GUILayout.Height(26)))
            {
                var slots = applier.CollectShipSlots();
                foreach (var s in slots)
                {
                    if (s != null)
                    {
                        Undo.RecordObject(s, "Auto-Place ModuleSlot");
                        Undo.RecordObject(s.transform, "Auto-Place ModuleSlot Transform");
                    }
                }

                int moved = applier.AutoPlaceSlotsOnHull(includeManualSlots: false);
                foreach (var s in slots)
                {
                    if (s != null)
                    {
                        EditorUtility.SetDirty(s);
                        EditorUtility.SetDirty(s.transform);
                    }
                }
                EditorUtility.SetDirty(applier);
                SceneView.RepaintAll();
                Debug.Log($"[ShipModuleVisualApplier] На '{applier.name}' автоматически разложено слотов по внешнему HULL: {moved}");
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("🧪 Превью всех слотов (Капсулы: днище + крыша)", GUILayout.Height(28)))
            {
                SpawnAllSlotCapsulesPreview(applier);
            }

            if (GUILayout.Button("✕ Очистить превью", GUILayout.Height(28), GUILayout.Width(135)))
            {
                ClearAllPreviews(applier);
            }
            EditorGUILayout.EndHorizontal();
        }

        private void SpawnAllSlotCapsulesPreview(ShipModuleVisualApplier applier)
        {
            ClearAllPreviews(applier);

            HullProfile profile = applier.ScanHullProfile();
            var slots = applier.CollectShipSlots();
            int total = slots.Count;

            // 1. Спавним капсулы для всех не-двигательных слотов (днище снаружи)
            for (int i = 0; i < total; i++)
            {
                var slot = slots[i];
                if (slot == null) continue;
                if (slot.slotType == SlotType.Engine && slot.GetComponent<Engine.EngineThrusterVisual>() != null)
                    continue;

                Transform parent = ShipModuleVisualApplier.ResolveSocket(slot, slot.installedModule);
                HullMountPose pose = ShipHullVisualScanner.CalculateMountPose(
                    applier.transform, slot, i, total, slot.installedModule, in profile);

                GameObject go = applier.CreateDebugCapsuleVisual(parent, slot, slot.installedModule, pose.zone);
                go.name = $"[PREVIEW] {slot.name} ({pose.zone})";
                go.hideFlags = HideFlags.DontSave;
                applier.ApplyPoseToVisualInstance(go.transform, parent, slot, slot.installedModule, in pose, isDebugCapsule: true);
                ShipModuleVisualApplier.ApplyColliderMode(go, ModuleColliderMode.None);
                _editorPreviews.Add(go);
            }

            // 2. Спавним 2 проверочные капсулы на передней крыше (точки для модулей связи)
            for (int r = 0; r < 2; r++)
            {
                Vector3 roofMeters = ShipHullVisualScanner.ComputeAutoSurfacePointMeters(
                    null, r, 2, ModuleMountZone.FrontRoof, profile.recommendedVisualScale, in profile);
                Vector3 roofRootLocal = ShipHullVisualScanner.ShipMetersToRootLocal(profile.rootAbsScale, roofMeters);

                var pose = new HullMountPose
                {
                    zone = ModuleMountZone.FrontRoof,
                    shipMetersPosition = roofMeters,
                    rootLocalPosition = roofRootLocal,
                    shipLocalRotation = Quaternion.identity,
                    worldScale = Vector3.one * profile.recommendedVisualScale,
                    hullScaleFactor = profile.recommendedVisualScale
                };

                GameObject roofGo = applier.CreateDebugCapsuleVisual(applier.transform, null, null, ModuleMountZone.FrontRoof);
                roofGo.name = $"[PREVIEW] CommRoofPoint_{r + 1} (FrontRoof)";
                roofGo.hideFlags = HideFlags.DontSave;
                applier.ApplyPoseToVisualInstance(roofGo.transform, applier.transform, null, null, in pose, isDebugCapsule: true);
                ShipModuleVisualApplier.ApplyColliderMode(roofGo, ModuleColliderMode.None);
                _editorPreviews.Add(roofGo);
            }

            SceneView.RepaintAll();
        }

        private void ClearAllPreviews(ShipModuleVisualApplier applier)
        {
            for (int i = _editorPreviews.Count - 1; i >= 0; i--)
            {
                if (_editorPreviews[i] != null)
                    DestroyImmediate(_editorPreviews[i]);
            }
            _editorPreviews.Clear();

            if (applier != null)
            {
                var transforms = applier.GetComponentsInChildren<Transform>(true);
                for (int i = transforms.Length - 1; i >= 0; i--)
                {
                    var t = transforms[i];
                    if (t != null && t.name.StartsWith("[PREVIEW]", System.StringComparison.Ordinal))
                        DestroyImmediate(t.gameObject);
                }
            }

            SceneView.RepaintAll();
        }

        private void OnDisable()
        {
            if (target is ShipModuleVisualApplier applier)
                ClearAllPreviews(applier);
        }
    }
}
#endif
