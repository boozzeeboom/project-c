// =====================================================================================
// ShipModuleVisualApplier.cs — визуальный аппликатор модулей корабля (L1)
// =====================================================================================
// Паттерн: см. docs/Ships/customisation/01_MODULE_VISUAL_WITHOUT_BONES.md §3.1.
//
// Компонент вешается на root корабля (рядом с ShipModuleServer и ShipModuleManager).
// Подписывается на ShipModuleServer.OnModuleChanged и спавнит/уничтожает
// visualPrefab модулей под соответствующими ModuleSlot.transform.
//
// «Без костей»: ModuleSlot.transform — это и есть «кость» корабля.
// Никаких Animator, HumanBodyBones, EquipSlotToBone не нужно.
// =====================================================================================

using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ProjectC.Ship
{
    [DisallowMultipleComponent]
    public class ShipModuleVisualApplier : NetworkBehaviour
    {
        [Header("Зависимости (автоопределение)")]
        [Tooltip("Менеджер модулей. Если не задан — ищется GetComponent<ShipModuleManager>().")]
        [SerializeField] private ShipModuleManager _manager;

        [Tooltip("Показывать warning при отсутствии visualPrefab/слота. Default true.")]
        [SerializeField] private bool _logWarnings = true;

        [Header("Авто-сканер внешнего HULL (T-MOD06)")]
        [Tooltip("Автоматически сканировать внешний HULL корабля для расчёта точек крепления (днище/крыша) и масштаба визуала.")]
        [SerializeField] private bool _autoScanHull = true;

        [Tooltip("Эталонный характерный размер HULL (sqrt(W*L), м), при котором множитель масштаба равен 1.0.")]
        [Min(1f)]
        [SerializeField] private float _referenceHullSizeMeters = ShipHullVisualScanner.DefaultReferenceHullSizeMeters;

        [Tooltip("Показатель степени масштабирования от размера HULL (0.62 = плавный рост от 0.4x на малых до ~5x на гигантах).")]
        [Range(0.25f, 1.0f)]
        [SerializeField] private float _hullScaleExponent = ShipHullVisualScanner.DefaultScaleExponent;

        [Tooltip("Минимальный автоматический множитель масштаба визуала модуля.")]
        [Min(0.1f)]
        [SerializeField] private float _minAutoScale = ShipHullVisualScanner.DefaultMinAutoScale;

        [Tooltip("Максимальный автоматический множитель масштаба визуала модуля.")]
        [Min(0.5f)]
        [SerializeField] private float _maxAutoScale = ShipHullVisualScanner.DefaultMaxAutoScale;

        [Header("Отладка вида (Примитив Капсулы)")]
        [Tooltip("Если включено — для установленных модулей без назначенного visualPrefab автоматически создаётся капсула по размеру HULL.")]
        [SerializeField] private bool _useDebugCapsuleFallback = false;

        [Tooltip("Опциональный кастомный префаб для отладки вместо процедурной капсулы.")]
        [SerializeField] private GameObject _debugCapsulePrefab;

        [Tooltip("Рисовать гизмо внешнего HULL, точек на днище и точек связи на передней крыше при выборе корабля.")]
        [SerializeField] private bool _drawHullGizmos = true;

        [SerializeField, HideInInspector]
        private HullProfile _cachedHullProfile;

        // slot.gameObject.name → spawned visual GameObject
        private readonly Dictionary<string, GameObject> _spawned = new();

        private static Material _sharedDebugMaterial;

        /// <summary>Текущий рассчитанный профиль внешнего HULL корабля.</summary>
        public HullProfile CachedHullProfile => _cachedHullProfile;

        // ============================================================
        // Lifecycle
        // ============================================================

        private void Awake()
        {
            if (_manager == null)
                _manager = GetComponent<ShipModuleManager>();

            if (_autoScanHull)
                ScanHullProfile();
        }

        private void Start()
        {
            // Поддержка локального просмотра/офлайн-сцены до или без сетевого спавна
            if (!IsSpawned && _spawned.Count == 0 && _manager != null)
                ApplyAllFromManager();
        }

        public override void OnNetworkSpawn()
        {
            ShipModuleServer.OnModuleChanged += OnModuleChanged;

            // Late-join: применить текущее состояние
            ApplyAllFromManager();
        }

        public override void OnNetworkDespawn()
        {
            ShipModuleServer.OnModuleChanged -= OnModuleChanged;
            DestroyAllVisuals();
        }

        // ============================================================
        // Hull Scanning & Auto Layout API (T-MOD06)
        // ============================================================

        /// <summary>
        /// Просканировать внешний HULL корабля и обновить кэш габаритов и множителя масштаба.
        /// </summary>
        public HullProfile ScanHullProfile()
        {
            ShipHullVisualScanner.ScanShipHull(
                transform,
                out _cachedHullProfile,
                _referenceHullSizeMeters,
                _hullScaleExponent,
                _minAutoScale,
                _maxAutoScale);
            return _cachedHullProfile;
        }

        /// <summary>
        /// Автоматически разложить все AutoHull-слоты корабля по внешнему днищу и передней крыше.
        /// Слоты с placementMode == ManualSlot и двигатели (SlotType.Engine) сохраняют свои места.
        /// </summary>
        public int AutoPlaceSlotsOnHull(bool includeManualSlots = false)
        {
            if (_manager == null)
                _manager = GetComponent<ShipModuleManager>();

            var slots = CollectShipSlots();
            int count = ShipHullVisualScanner.ApplyAutoLayoutToSlots(
                transform,
                slots,
                out _cachedHullProfile,
                includeManualSlots);

            // Пересчитываем рекомендованный масштаб с учётом настроек этого компонента
            _cachedHullProfile.recommendedVisualScale = ShipHullVisualScanner.ComputeAutoScaleMultiplier(
                in _cachedHullProfile,
                _referenceHullSizeMeters,
                _hullScaleExponent,
                _minAutoScale,
                _maxAutoScale);

            return count;
        }

        public List<ModuleSlot> CollectShipSlots()
        {
            if (_manager != null && _manager.slots != null && _manager.slots.Count > 0)
                return _manager.slots;

            return new List<ModuleSlot>(GetComponentsInChildren<ModuleSlot>(true));
        }

        // ============================================================
        // Event → Apply
        // ============================================================

        private void OnModuleChanged(ulong shipNetId)
        {
            if (shipNetId != NetworkObjectId) return;
            ApplyAllFromManager();
        }

        public void ApplyAllFromManager()
        {
            if (_manager == null)
            {
                _manager = GetComponent<ShipModuleManager>();
            }

            if (_manager == null)
            {
                if (_logWarnings)
                    Debug.LogWarning($"[ShipModuleVisualApplier] ShipModuleManager == null on '{name}'", this);
                return;
            }

            if (_autoScanHull && !_cachedHullProfile.isValid)
                ScanHullProfile();

            var slots = CollectShipSlots();
            int totalSlots = slots.Count;

            for (int i = 0; i < totalSlots; i++)
            {
                var slot = slots[i];
                if (slot == null) continue;
                string key = slot.gameObject.name;

                // Для слота двигателя со встроенным EngineThrusterVisual не дублируем меш поверх штатного,
                // если не требуется замена или отладочный показ
                if (slot.slotType == SlotType.Engine &&
                    slot.GetComponent<Engine.EngineThrusterVisual>() != null &&
                    slot.transform.Find("EngineVisuals") != null)
                {
                    continue;
                }

                bool hasPrefab = slot.isOccupied && slot.installedModule.visualPrefab != null;
                bool useFallbackCapsule = slot.isOccupied && !hasPrefab && _useDebugCapsuleFallback;

                if (hasPrefab || useFallbackCapsule)
                {
                    SpawnOrReplaceVisual(slot, i, totalSlots, slot.installedModule);
                }
                else
                {
                    DestroyVisual(key);
                }
            }
        }

        // ============================================================
        // Spawn / Destroy
        // ============================================================

        private void SpawnOrReplaceVisual(ModuleSlot slot, int slotIndex, int totalSlots, ShipModule module)
        {
            string key = slot.gameObject.name;

            // Уничтожить старый визуал если есть
            if (_spawned.TryGetValue(key, out var existing) && existing != null)
                Destroy(existing);

            if (_autoScanHull && !_cachedHullProfile.isValid)
                ScanHullProfile();

            // Найти родительский Transform: слот или дочерний socket
            Transform parent = ResolveSocket(slot, module);

            HullMountPose pose = ShipHullVisualScanner.CalculateMountPose(
                transform, slot, slotIndex, totalSlots, module, in _cachedHullProfile);

            GameObject go;
            bool isDebugCapsule = false;
            if (module != null && module.visualPrefab != null)
            {
                go = Instantiate(module.visualPrefab, parent);
            }
            else
            {
                go = CreateDebugCapsuleVisual(parent, slot, module, pose.zone);
                isDebugCapsule = true;
            }

            go.name = $"[MODULE_VISUAL] {(module != null ? module.moduleId : slot.name)}";

            ApplyPoseToVisualInstance(go.transform, parent, slot, module, in pose, isDebugCapsule);

            // Коллайдеры
            ApplyColliderMode(go, module != null ? module.colliderMode : ModuleColliderMode.None);

            _spawned[key] = go;
        }

        /// <summary>
        /// Применить вычисленную позу крепления HULL (с компенсацией неравномерного lossyScale родителя).
        /// Используется одинаково и в Runtime, и в Edit Mode превью.
        /// </summary>
        public void ApplyPoseToVisualInstance(
            Transform visualTransform,
            Transform parentTransform,
            ModuleSlot slot,
            ShipModule module,
            in HullMountPose pose,
            bool isDebugCapsule)
        {
            bool hasCustomSocket =
                module != null &&
                !string.IsNullOrEmpty(module.visualSocketPath) &&
                parentTransform != slot.transform;

            if (hasCustomSocket)
            {
                visualTransform.localPosition = module.attachPositionOffset;
                visualTransform.localRotation = pose.shipLocalRotation;
            }
            else if (_autoScanHull && slot != null && slot.placementMode == SlotPlacementMode.AutoHull)
            {
                // Ставим точно в рассчитанную точку на внешнем HULL (днище / передняя крыша)
                visualTransform.position = transform.TransformPoint(pose.rootLocalPosition);
                visualTransform.rotation = transform.rotation * pose.shipLocalRotation;
            }
            else
            {
                // Ручной режим слота: отталкиваемся от позиции самого слота + офсетов в метрах корабля
                visualTransform.position = transform.TransformPoint(pose.rootLocalPosition);
                visualTransform.rotation = transform.rotation * pose.shipLocalRotation;
            }

            // Компенсация неравномерного масштаба родителя (чтобы модуль не сплющивался на кораблях со scale (6, 0.9, 12))
            Vector3 desiredWorldScale = pose.worldScale;
            if (isDebugCapsule)
            {
                // Для примитива капсулы задаём аккуратные пропорции:
                // на крыше (антенна связи) — стройный вертикальный обтекатель;
                // на днище — обтекаемая продольная гондола.
                float s = pose.hullScaleFactor;
                desiredWorldScale = pose.zone == ModuleMountZone.FrontRoof
                    ? new Vector3(0.28f * s, 0.65f * s, 0.28f * s)
                    : new Vector3(0.45f * s, 0.38f * s, 0.95f * s);
            }

            visualTransform.localScale = ShipHullVisualScanner.ComputeCompensatedLocalScale(parentTransform, desiredWorldScale);
        }

        /// <summary>
        /// Создать аккуратный отладочный визуал на базе примитива капсулы (T-MOD06).
        /// На днище капсула ориентирована вдоль продольной оси корабля (+Z), на крыше — вертикально (+Y).
        /// </summary>
        public GameObject CreateDebugCapsuleVisual(
            Transform parent,
            ModuleSlot slot,
            ShipModule module,
            ModuleMountZone zone)
        {
            GameObject holder;
            Transform capsuleTransform = null;

            if (_debugCapsulePrefab != null)
            {
                holder = Instantiate(_debugCapsulePrefab, parent);
                if (holder.transform.childCount > 0)
                    capsuleTransform = holder.transform.GetChild(0);
                else
                    capsuleTransform = holder.transform;
            }
            else
            {
                holder = new GameObject("DebugCapsuleRoot");
                holder.transform.SetParent(parent, false);

                var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                capsule.name = "CapsuleMesh";
                capsule.transform.SetParent(holder.transform, false);
                capsuleTransform = capsule.transform;
            }

            if (capsuleTransform != null && capsuleTransform != holder.transform)
            {
                if (zone == ModuleMountZone.FrontRoof)
                {
                    // На крыше (модуль связи): капсула стоит вертикально, нижний торец ровно в оригине
                    // (оригин визуала T-MOD07 лежит на поверхности крепления крыши)
                    capsuleTransform.localPosition = new Vector3(0f, 1f, 0f);
                    capsuleTransform.localRotation = Quaternion.identity;
                    capsuleTransform.localScale = Vector3.one;
                }
                else
                {
                    // На днище: капсула лежит горизонтально вдоль оси Z корабля (обтекаемая подфюзеляжная гондола),
                    // её верхняя точка — в оригине на поверхности днища
                    capsuleTransform.localPosition = new Vector3(0f, -0.5f, 0f);
                    capsuleTransform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    capsuleTransform.localScale = new Vector3(1f, 0.55f, 1f);
                }
            }

            var mr = holder.GetComponentInChildren<MeshRenderer>(true);
            if (mr != null)
            {
                if (mr.sharedMaterial == null)
                {
                    Material mat = GetOrCreateDebugMaterial();
                    if (mat != null) mr.sharedMaterial = mat;
                }

                var mpb = new MaterialPropertyBlock();
                Color tint = GetDebugColor(slot, module, zone);
                mpb.SetColor("_BaseColor", tint);
                mpb.SetColor("_Color", tint);
                mr.SetPropertyBlock(mpb);
            }

            return holder;
        }

        private static Material GetOrCreateDebugMaterial()
        {
            if (_sharedDebugMaterial != null) return _sharedDebugMaterial;
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            if (sh != null)
            {
                _sharedDebugMaterial = new Material(sh)
                {
                    name = "M_ModuleDebugCapsule_Runtime",
                    hideFlags = HideFlags.HideAndDontSave
                };
            }
            return _sharedDebugMaterial;
        }

        private static Color GetDebugColor(ModuleSlot slot, ShipModule module, ModuleMountZone zone)
        {
            if (zone == ModuleMountZone.FrontRoof)
                return new Color(1.0f, 0.78f, 0.20f, 1f); // Янтарный — модули связи / крыша

            if (module != null)
                return module.GetRarityColor();

            if (slot != null)
            {
                return slot.slotType switch
                {
                    SlotType.Propulsion => new Color(0.25f, 0.78f, 1.0f, 1f),
                    SlotType.Utility    => new Color(0.40f, 0.90f, 0.50f, 1f),
                    SlotType.Special    => new Color(0.78f, 0.45f, 1.0f, 1f),
                    SlotType.Engine     => new Color(1.0f, 0.45f, 0.25f, 1f),
                    _                   => new Color(0.75f, 0.80f, 0.88f, 1f)
                };
            }

            return new Color(0.75f, 0.80f, 0.88f, 1f);
        }

        private void DestroyVisual(string key)
        {
            if (_spawned.TryGetValue(key, out var go) && go != null)
                Destroy(go);
            _spawned.Remove(key);
        }

        private void DestroyAllVisuals()
        {
            foreach (var kv in _spawned)
                if (kv.Value != null) Destroy(kv.Value);
            _spawned.Clear();
        }

        // ============================================================
        // Helpers
        // ============================================================

        /// <summary>Найти родительский Transform с учётом visualSocketPath.</summary>
        public static Transform ResolveSocket(ModuleSlot slot, ShipModule module)
        {
            var parent = slot.transform;
            if (module != null && !string.IsNullOrEmpty(module.visualSocketPath))
            {
                var socket = parent.Find(module.visualSocketPath);
                if (socket != null)
                    parent = socket;
                // Если не найден — fallback на сам слот (анти-restrictive)
            }
            return parent;
        }

        /// <summary>Настроить коллайдеры согласно colliderMode.</summary>
        public static void ApplyColliderMode(GameObject go, ModuleColliderMode mode)
        {
            switch (mode)
            {
                case ModuleColliderMode.None:
                    foreach (var col in go.GetComponentsInChildren<Collider>(true))
                        col.enabled = false;
                    break;

                case ModuleColliderMode.Trigger:
                    foreach (var col in go.GetComponentsInChildren<Collider>(true))
                    {
                        col.enabled = true;
                        col.isTrigger = true;
                    }
                    break;

                case ModuleColliderMode.Solid:
                    foreach (var col in go.GetComponentsInChildren<Collider>(true))
                    {
                        col.enabled = true;
                        col.isTrigger = false;
                    }
                    break;
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (!_drawHullGizmos) return;

            if (!_cachedHullProfile.isValid)
                ScanHullProfile();

            if (!_cachedHullProfile.isValid) return;

            Vector3 absScale = ShipHullVisualScanner.GetAbsScale(transform.lossyScale);
            Bounds bm = _cachedHullProfile.boundsMeters;

            // Рисуем ориентированный бокс внешнего HULL корабля
            Matrix4x4 prevMatrix = Gizmos.matrix;
            Vector3 localCenter = ShipHullVisualScanner.ShipMetersToRootLocal(absScale, bm.center);
            Vector3 worldCenter = transform.TransformPoint(localCenter);
            Gizmos.matrix = Matrix4x4.TRS(worldCenter, transform.rotation, Vector3.one);
            Gizmos.color = new Color(0.2f, 0.85f, 1.0f, 0.35f);
            Gizmos.DrawWireCube(Vector3.zero, bm.size);
            Gizmos.matrix = prevMatrix;

            // Рисуем точки крепления слотов на днище и точки связи на передней крыше
            var slots = CollectShipSlots();
            int total = slots.Count;
            float gizmoRadius = Mathf.Clamp(_cachedHullProfile.recommendedVisualScale * 0.22f, 0.12f, 1.5f);

            for (int i = 0; i < total; i++)
            {
                var slot = slots[i];
                if (slot == null) continue;
                if (slot.slotType == SlotType.Engine && slot.GetComponent<Engine.EngineThrusterVisual>() != null)
                    continue;

                var pose = ShipHullVisualScanner.CalculateMountPose(
                    transform, slot, i, total, slot.installedModule, in _cachedHullProfile);
                Vector3 worldPt = transform.TransformPoint(pose.rootLocalPosition);

                Gizmos.color = pose.zone == ModuleMountZone.FrontRoof
                    ? new Color(1.0f, 0.8f, 0.2f, 0.9f)
                    : (slot.placementMode == SlotPlacementMode.ManualSlot
                        ? new Color(0.3f, 1.0f, 0.4f, 0.9f)
                        : new Color(0.2f, 0.75f, 1.0f, 0.9f));

                Gizmos.DrawWireSphere(worldPt, gizmoRadius);
            }

            // Дополнительно показываем 2 эталонные точки для модулей связи на передней крыше
            for (int r = 0; r < 2; r++)
            {
                Vector3 roofMeters = ShipHullVisualScanner.ComputeAutoSurfacePointMeters(
                    null, r, 2, ModuleMountZone.FrontRoof, _cachedHullProfile.recommendedVisualScale, in _cachedHullProfile);
                Vector3 roofLocal = ShipHullVisualScanner.ShipMetersToRootLocal(absScale, roofMeters);
                Vector3 roofWorld = transform.TransformPoint(roofLocal);
                Gizmos.color = new Color(1.0f, 0.65f, 0.1f, 0.85f);
                Gizmos.DrawWireCube(roofWorld + transform.up * (gizmoRadius * 1.2f), new Vector3(gizmoRadius * 0.7f, gizmoRadius * 2.2f, gizmoRadius * 0.7f));
            }
        }
#endif
    }
}
