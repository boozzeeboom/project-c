// =====================================================================================
// ModuleSlotEditor.cs — редакторский превью визуала модуля в Edit Mode
// =====================================================================================
// Позволяет дизайнеру:
//   1. Перетащить ShipModule SO в поле «Preview Module»
//   2. Нажать «▶ Preview» — visualPrefab спавнится как child слота с офсетами
//   3. Менять офсеты в SO → нажать «↻ Refresh» — визуал обновляется на месте
//   4. Нажать «✕ Clear» — превью удаляется
//
// Превью не сохраняется в сцену (HideFlags.DontSave).
// =====================================================================================

#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace ProjectC.Ship
{
    [CustomEditor(typeof(ModuleSlot))]
    public class ModuleSlotEditor : UnityEditor.Editor
    {
        private ShipModule _previewModule;
        private GameObject _previewInstance;
        private bool _forceDebugCapsule;
        private bool _simulateRoofCommMount;
        private bool _showModuleAssetOffsets;

        public override void OnInspectorGUI()
        {
            EditorGUI.BeginChangeCheck();
            DrawDefaultInspector();
            bool inspectorChanged = EditorGUI.EndChangeCheck();

            EditorGUILayout.Space(10);

            var slot = (ModuleSlot)target;
            if (_previewModule == null && slot.installedModule != null)
                _previewModule = slot.installedModule;

            Transform shipRoot = ResolveShipRoot(slot.transform);
            var applier = shipRoot != null ? shipRoot.GetComponent<ShipModuleVisualApplier>() : null;
            HullProfile profile = applier != null ? applier.ScanHullProfile() : ScanFallback(shipRoot);

            // --- Блок 1: Информация о HULL и быстрые действия ---
            EditorGUILayout.LabelField("🧭 Привязка к внешнему HULL (T-MOD06)", EditorStyles.boldLabel);
            if (profile.isValid)
            {
                int slotIdx = FindSlotIndex(shipRoot, slot, out int totalSlots);
                HullMountPose pose = ShipHullVisualScanner.CalculateMountPose(
                    shipRoot, slot, slotIdx, totalSlots, _previewModule, in profile);

                EditorGUILayout.HelpBox(
                    $"HULL: '{profile.primaryHullName}' ({profile.WidthMeters:F1} × {profile.HeightMeters:F1} × {profile.LengthMeters:F1} м)\n" +
                    $"Авто-множитель размера модуля: ×{profile.recommendedVisualScale:F2} (итого для слота: ×{pose.hullScaleFactor:F2})\n" +
                    $"Режим: {slot.placementMode} | Зона: {pose.zone} | Точка (м): ({pose.shipMetersPosition.x:F2}, {pose.shipMetersPosition.y:F2}, {pose.shipMetersPosition.z:F2})",
                    MessageType.None);
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("📍 Прижать к HULL (Auto)", GUILayout.Height(24)))
            {
                SnapSlotToHull(slot, shipRoot, in profile);
                RefreshPreviewIfActive(slot, shipRoot, applier, in profile);
            }

            if (GUILayout.Button("✋ Фиксировать ручную (Manual)", GUILayout.Height(24)))
            {
                Undo.RecordObject(slot, "Set Manual Slot Mode");
                slot.placementMode = SlotPlacementMode.ManualSlot;
                slot.slotPositionOffset = Vector3.zero;
                EditorUtility.SetDirty(slot);
                RefreshPreviewIfActive(slot, shipRoot, applier, in profile);
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("👁 Module Visual Preview", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Можно протестировать как реальный visualPrefab модуля, так и универсальный примитив капсулы (днище / передняя крыша).\n" +
                "Превью не сохраняется в сцену (HideFlags.DontSave).",
                MessageType.Info);

            // --- Preview module field ---
            _previewModule = (ShipModule)EditorGUILayout.ObjectField(
                "Preview Module",
                _previewModule,
                typeof(ShipModule),
                allowSceneObjects: false);

            _forceDebugCapsule = EditorGUILayout.Toggle("Примитив капсулы (Debug)", _forceDebugCapsule);
            _simulateRoofCommMount = EditorGUILayout.Toggle("Тест точки на крыше (Связь)", _simulateRoofCommMount);

            // --- Buttons row ---
            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button("▶ Preview (Модуль / Капсула)", GUILayout.Height(28)))
            {
                ClearPreview();
                SpawnPreview(slot, shipRoot, applier, _previewModule, in profile);
            }

            GUI.enabled = _previewInstance != null;
            if (GUILayout.Button("↻ Refresh", GUILayout.Height(28)))
            {
                ClearPreview();
                SpawnPreview(slot, shipRoot, applier, _previewModule, in profile);
            }

            if (GUILayout.Button("✕ Clear", GUILayout.Height(28)))
            {
                ClearPreview();
            }
            GUI.enabled = true;

            EditorGUILayout.EndHorizontal();

            if (inspectorChanged && _previewInstance != null)
            {
                RefreshPreviewIfActive(slot, shipRoot, applier, in profile);
            }

            // --- Status ---
            if (_previewInstance != null)
            {
                EditorGUILayout.HelpBox(
                    $"Preview active: '{_previewInstance.name}' at slot '{slot.gameObject.name}'",
                    MessageType.None);
            }

            // --- Offset quick-edit (only when preview module is set) ---
            if (_previewModule != null)
            {
                EditorGUILayout.Space(5);
                _showModuleAssetOffsets = EditorGUILayout.Foldout(
                    _showModuleAssetOffsets,
                    "Глобальные настройки ассета ShipModule (для всех кораблей)",
                    true);

                if (_showModuleAssetOffsets)
                {
                    EditorGUI.BeginChangeCheck();

                    var prefZone = (ModuleMountZone)EditorGUILayout.EnumPopup("Preferred Hull Zone", _previewModule.preferredMountZone);
                    var normHull = EditorGUILayout.Toggle("Normalize To Hull Scale", _previewModule.normalizeToHullScale);
                    var pos = EditorGUILayout.Vector3Field("Asset Position Offset", _previewModule.attachPositionOffset);
                    var rot = EditorGUILayout.Vector3Field("Asset Rotation Offset", _previewModule.attachRotationOffset);
                    var scl = EditorGUILayout.Vector3Field("Asset Base Scale", _previewModule.attachScale);
                    var axis = (ModuleAttachAxis)EditorGUILayout.EnumPopup("Attach Axis", _previewModule.attachAxis);
                    var socket = EditorGUILayout.TextField("Socket Path", _previewModule.visualSocketPath);
                    var colMode = (ModuleColliderMode)EditorGUILayout.EnumPopup("Collider Mode", _previewModule.colliderMode);

                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_previewModule, "Edit Module Visual Offsets");
                        _previewModule.preferredMountZone = prefZone;
                        _previewModule.normalizeToHullScale = normHull;
                        _previewModule.attachPositionOffset = pos;
                        _previewModule.attachRotationOffset = rot;
                        _previewModule.attachScale = scl;
                        _previewModule.attachAxis = axis;
                        _previewModule.visualSocketPath = socket;
                        _previewModule.colliderMode = colMode;
                        EditorUtility.SetDirty(_previewModule);

                        RefreshPreviewIfActive(slot, shipRoot, applier, in profile);
                    }
                }
            }
        }

        private static Transform ResolveShipRoot(Transform slotTransform)
        {
            if (slotTransform == null) return null;
            var srr = slotTransform.GetComponentInParent<ShipRootReference>();
            if (srr != null && srr.ShipRoot != null) return srr.ShipRoot;
            var applier = slotTransform.GetComponentInParent<ShipModuleVisualApplier>();
            if (applier != null) return applier.transform;
            return slotTransform.root;
        }

        private static HullProfile ScanFallback(Transform shipRoot)
        {
            ShipHullVisualScanner.ScanShipHull(shipRoot, out HullProfile profile);
            return profile;
        }

        private static int FindSlotIndex(Transform shipRoot, ModuleSlot targetSlot, out int totalSlots)
        {
            if (shipRoot == null)
            {
                totalSlots = 1;
                return 0;
            }

            var slots = shipRoot.GetComponentsInChildren<ModuleSlot>(true);
            totalSlots = Mathf.Max(1, slots.Length);
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == targetSlot)
                    return i;
            }
            return 0;
        }

        private static void SnapSlotToHull(ModuleSlot slot, Transform shipRoot, in HullProfile profile)
        {
            if (slot == null || shipRoot == null || !profile.isValid) return;

            int idx = FindSlotIndex(shipRoot, slot, out int total);
            ModuleMountZone zone = ShipHullVisualScanner.ResolveEffectiveZone(slot, slot.installedModule);
            Vector3 surfaceMeters = ShipHullVisualScanner.ComputeAutoSurfacePointMeters(
                slot, idx, total, zone, profile.recommendedVisualScale, in profile);

            Undo.RecordObject(slot, "Snap ModuleSlot to HULL");
            Undo.RecordObject(slot.transform, "Move ModuleSlot to HULL");

            slot.placementMode = SlotPlacementMode.AutoHull;
            slot.SetBakedHullMetrics(surfaceMeters, profile.recommendedVisualScale);

            Vector3 rootLocal = ShipHullVisualScanner.ShipMetersToRootLocal(
                profile.rootAbsScale, surfaceMeters + slot.slotPositionOffset);
            slot.transform.position = shipRoot.TransformPoint(rootLocal);
            slot.transform.rotation = shipRoot.rotation * Quaternion.Euler(slot.slotRotationOffset);

            EditorUtility.SetDirty(slot);
            EditorUtility.SetDirty(slot.transform);
            SceneView.RepaintAll();
        }

        private void RefreshPreviewIfActive(ModuleSlot slot, Transform shipRoot, ShipModuleVisualApplier applier, in HullProfile profile)
        {
            if (_previewInstance == null) return;
            ClearPreview();
            SpawnPreview(slot, shipRoot, applier, _previewModule, in profile);
        }

        private void SpawnPreview(
            ModuleSlot slot,
            Transform shipRoot,
            ShipModuleVisualApplier applier,
            ShipModule module,
            in HullProfile profile)
        {
            // Найти родителя: слот или socket
            Transform parent = ShipModuleVisualApplier.ResolveSocket(slot, module);
            int slotIdx = FindSlotIndex(shipRoot, slot, out int totalSlots);

            ModuleMountZone prevOverride = slot.mountZoneOverride;
            if (_simulateRoofCommMount)
                slot.mountZoneOverride = ModuleMountZone.FrontRoof;

            HullMountPose pose = ShipHullVisualScanner.CalculateMountPose(
                shipRoot, slot, slotIdx, totalSlots, module, in profile);

            slot.mountZoneOverride = prevOverride;

            bool usePrefab = !_forceDebugCapsule && module != null && module.visualPrefab != null;
            bool isDebugCapsule = !usePrefab;

            if (usePrefab)
            {
                _previewInstance = (GameObject)PrefabUtility.InstantiatePrefab(module.visualPrefab, parent);
            }
            else if (applier != null)
            {
                _previewInstance = applier.CreateDebugCapsuleVisual(parent, slot, module, pose.zone);
            }
            else
            {
                _previewInstance = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                _previewInstance.transform.SetParent(parent, false);
            }

            _previewInstance.hideFlags = HideFlags.DontSave;

            if (applier != null)
            {
                applier.ApplyPoseToVisualInstance(_previewInstance.transform, parent, slot, module, in pose, isDebugCapsule);
            }
            else if (shipRoot != null)
            {
                _previewInstance.transform.position = shipRoot.TransformPoint(pose.rootLocalPosition);
                _previewInstance.transform.rotation = shipRoot.rotation * pose.shipLocalRotation;
                _previewInstance.transform.localScale = ShipHullVisualScanner.ComputeCompensatedLocalScale(parent, pose.worldScale);
            }

            // Colliders
            ShipModuleVisualApplier.ApplyColliderMode(
                _previewInstance,
                module != null ? module.colliderMode : ModuleColliderMode.None);

            string label = module != null && !string.IsNullOrEmpty(module.displayName)
                ? module.displayName
                : $"Capsule ({pose.zone})";
            _previewInstance.name = $"[PREVIEW] {label}";
            EditorGUIUtility.PingObject(_previewInstance);
            SceneView.RepaintAll();
        }

        private void ClearPreview()
        {
            if (_previewInstance != null)
            {
                DestroyImmediate(_previewInstance);
                _previewInstance = null;
                SceneView.RepaintAll();
            }
        }

        private void OnDisable()
        {
            ClearPreview();
        }

        private void OnDestroy()
        {
            ClearPreview();
        }
    }
}
#endif
