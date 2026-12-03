// =====================================================================================
// ShipHullVisualScanner.cs — авто-сканер внешнего корпуса (HULL) корабля для Visual L1 (T-MOD06)
// =====================================================================================
// Решает проблему разномасштабных кораблей (от «Лорейн» 5.2 м до «Гигант» 325 м)
// и неравномерного localScale корней префабов (например (6, 0.9, 12)):
//   1. Находит рендереры внешнего корпуса (MainVisual / SHIP_VISUAL_* / Hull* / Platform),
//      исключая слоты модулей, двигатели, двери, интерактив, коллайдерные деревья и LOD1/LOD2.
//   2. Вычисляет габариты HULL в честных метрах корабля (ShipMeters) и строит продольные
//      срезы корпуса по оси Z (реальная ширина днища/крыши, нижний контур BottomY и верхний TopY).
//   3. Рассчитывает универсальный множитель масштаба визуала модуля относительно размера HULL
//      и компенсирует неравномерный lossyScale родителя.
//   4. Определяет внешние точки крепления:
//        - BottomHull (днище снаружи) — для большинства модулей (Propulsion / Utility / Special);
//        - FrontRoof (пара точек в передней части на крыше) — для модулей связи и верхних датчиков;
//        - Stern (корма) — для двигательных гондол.
// =====================================================================================

using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace ProjectC.Ship
{
    /// <summary>
    /// Режим позиционирования слота модуля на корабле (T-MOD06).
    /// </summary>
    public enum SlotPlacementMode
    {
        /// <summary>Автоматический расчёт точки и масштаба по внешнему HULL корабля (+ ручные офсеты слота).</summary>
        AutoHull = 0,

        /// <summary>Ручной режим: использовать ровно Transform слота и его ручные настройки (авто-раскладка не двигает слот).</summary>
        ManualSlot = 1
    }

    /// <summary>
    /// Внешняя зона крепления визуала модуля на корпусе корабля (T-MOD06).
    /// </summary>
    public enum ModuleMountZone
    {
        /// <summary>Определяется автоматически по типу модуля/слота (большинство — на днище, связь — на передней крыше).</summary>
        Auto = 0,

        /// <summary>Внешнее днище корабля (под корпусом).</summary>
        BottomHull = 1,

        /// <summary>Передняя верхняя часть корпуса / крыша рубки (для антенн связи и верхних датчиков).</summary>
        FrontRoof = 2,

        /// <summary>Кормовая часть / бортовые пилоны двигателей.</summary>
        Stern = 3,

        /// <summary>Локальная точка самого Transform слота без привязки к поверхности HULL.</summary>
        SlotLocal = 4
    }

    /// <summary>
    /// Поперечный срез внешнего корпуса по продольной оси Z (в метрах корабля).
    /// Позволяет знать реальную ширину и высоту днища/крыши на носу, миделе и корме.
    /// </summary>
    [Serializable]
    public struct HullSlice
    {
        public bool valid;
        public float zCenterMeters;
        public float minXMeters;
        public float maxXMeters;
        public float minYMeters;
        public float maxYMeters;

        public float WidthMeters => valid ? Mathf.Max(0.1f, maxXMeters - minXMeters) : 0f;
    }

    /// <summary>
    /// Результат сканирования внешнего HULL корабля в метрах относительно корня корабля.
    /// </summary>
    [Serializable]
    public struct HullProfile
    {
        public bool isValid;
        public int rendererCount;
        public int sampledPointCount;
        public string primaryHullName;

        /// <summary>Габариты внешнего HULL в метрах корабля (X = ширина, Y = высота, Z = длина).</summary>
        public Bounds boundsMeters;

        /// <summary>Модуль lossyScale корня корабля на момент сканирования.</summary>
        public Vector3 rootAbsScale;

        /// <summary>Рекомендованный базовый множитель масштаба визуала модуля (в метрах).</summary>
        public float recommendedVisualScale;

        /// <summary>Продольные срезы корпуса от кормы (0) к носу (SlicesCount - 1).</summary>
        public HullSlice[] slices;

        public float WidthMeters  => boundsMeters.size.x;
        public float HeightMeters => boundsMeters.size.y;
        public float LengthMeters => boundsMeters.size.z;

        /// <summary>Характерный горизонтальный размер HULL: sqrt(Width * Length), м.</summary>
        public float CharacteristicSizeMeters =>
            Mathf.Sqrt(Mathf.Max(0.5f, WidthMeters) * Mathf.Max(0.5f, LengthMeters));
    }

    /// <summary>
    /// Итоговая поза крепления визуала модуля (в метрах корабля и в локальных координатах корня/слота).
    /// </summary>
    public struct HullMountPose
    {
        public ModuleMountZone zone;
        public Vector3 shipMetersPosition;
        public Vector3 rootLocalPosition;
        public Quaternion shipLocalRotation;
        public Vector3 worldScale;
        public float hullScaleFactor;
    }

    public static class ShipHullVisualScanner
    {
        public const int SliceCount = 16;
        public const float DefaultReferenceHullSizeMeters = 14f;
        public const float DefaultScaleExponent = 0.62f;
        public const float DefaultMinAutoScale = 0.35f;
        public const float DefaultMaxAutoScale = 5.50f;

        /// <summary>
        /// Минимальное утапливание точки крепления в обшивку, м. Оригин визуала модуля — на поверхности
        /// крепления (T-MOD07), геометрия растёт от оригина от днища/крыши, поэтому утапливаем сам оригин.
        /// </summary>
        private const float SurfaceEmbedMetersMin = 0.02f;

        /// <summary>Дополнительное утапливание на единицу автомасштаба визуала, м.</summary>
        private const float SurfaceEmbedPerScale = 0.03f;

        /// <summary>Максимум сэмплов вершин с одного крупного меша при профилировании кривизны днища/крыши.</summary>
        private const int MaxVerticesPerMeshSample = 2500;

        // =====================================================================
        // 1. Сканирование внешнего HULL корабля
        // =====================================================================

        /// <summary>
        /// Просканировать внешний HULL корабля и вычислить его метрический профиль и продольные срезы.
        /// Не кэширует мировых координат (безопасно для Floating Origin).
        /// </summary>
        public static bool ScanShipHull(
            Transform shipRoot,
            out HullProfile profile,
            float referenceHullSize = DefaultReferenceHullSizeMeters,
            float scaleExponent = DefaultScaleExponent,
            float minAutoScale = DefaultMinAutoScale,
            float maxAutoScale = DefaultMaxAutoScale)
        {
            profile = default;
            if (shipRoot == null) return false;

            Vector3 rootAbsScale = GetAbsScale(shipRoot.lossyScale);
            profile.rootAbsScale = rootAbsScale;
            profile.slices = new HullSlice[SliceCount];

            // Собираем валидные рендереры внешнего корпуса
            var hullRenderers = CollectHullRenderers(shipRoot, out string primaryName);
            profile.primaryHullName = primaryName;
            profile.rendererCount = hullRenderers.Count;

            var samplePointsMeters = new List<Vector3>(1024);
            bool hasBounds = false;
            Bounds boundsMeters = default;

            for (int i = 0; i < hullRenderers.Count; i++)
            {
                var mr = hullRenderers[i];
                if (mr == null) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;

                Mesh mesh = mf.sharedMesh;
                Transform tr = mr.transform;

                // Сначала добавляем 8 углов локального mesh.bounds в метрах корабля
                Bounds mb = mesh.bounds;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;

                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 localCorner = c + new Vector3(e.x * sx, e.y * sy, e.z * sz);
                            Vector3 worldCorner = tr.TransformPoint(localCorner);
                            Vector3 metersPt = WorldToShipMeters(shipRoot, rootAbsScale, worldCorner);
                            EncapsulatePoint(ref boundsMeters, ref hasBounds, metersPt);
                            samplePointsMeters.Add(metersPt);
                        }
                    }
                }

                // Для крупных мешей корпуса (единый FBX или склеенный LOD0) сэмплируем вершины,
                // чтобы точно знать изгиб днища и высоту передней крыши на каждом срезе Z.
                SampleMeshVerticesInShipMeters(shipRoot, rootAbsScale, tr, mesh, samplePointsMeters, ref boundsMeters, ref hasBounds);
            }

            // Fallback: если рендереров нет (например, голый тест-корабль на коллайдерах), берём не-триггерные коллайдеры
            if (!hasBounds)
            {
                var colliders = shipRoot.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < colliders.Length; i++)
                {
                    var col = colliders[i];
                    if (col == null || col.isTrigger || IsExcludedBranch(shipRoot, col.transform)) continue;
                    if (col is BoxCollider box)
                    {
                        Vector3 c = box.center;
                        Vector3 e = box.size * 0.5f;
                        for (int sx = -1; sx <= 1; sx += 2)
                            for (int sy = -1; sy <= 1; sy += 2)
                                for (int sz = -1; sz <= 1; sz += 2)
                                {
                                    Vector3 worldPt = box.transform.TransformPoint(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                                    Vector3 metersPt = WorldToShipMeters(shipRoot, rootAbsScale, worldPt);
                                    EncapsulatePoint(ref boundsMeters, ref hasBounds, metersPt);
                                    samplePointsMeters.Add(metersPt);
                                }
                    }
                }
            }

            if (!hasBounds || boundsMeters.size.sqrMagnitude < 0.01f)
            {
                // Безопасный дефолт (Light корабль 6x2x12 м)
                boundsMeters = new Bounds(Vector3.zero, new Vector3(6f, 2f, 12f));
            }

            profile.isValid = true;
            profile.boundsMeters = boundsMeters;
            profile.sampledPointCount = samplePointsMeters.Count;

            // Заполняем продольные срезы по Z для точного прижатия к днищу и крыше
            BuildLongitudinalSlices(ref profile, samplePointsMeters);

            // Вычисляем рекомендованный масштаб визуала модуля от габарита HULL
            profile.recommendedVisualScale = ComputeAutoScaleMultiplier(
                in profile, referenceHullSize, scaleExponent, minAutoScale, maxAutoScale);

            return true;
        }

        /// <summary>
        /// Вычислить автоматический множитель масштаба визуала модуля относительно фактического габарита HULL.
        /// </summary>
        public static float ComputeAutoScaleMultiplier(
            in HullProfile profile,
            float referenceHullSize = DefaultReferenceHullSizeMeters,
            float scaleExponent = DefaultScaleExponent,
            float minScale = DefaultMinAutoScale,
            float maxScale = DefaultMaxAutoScale)
        {
            if (!profile.isValid) return 1f;
            float refSize = Mathf.Max(1f, referenceHullSize);
            float hullSize = Mathf.Max(1f, profile.CharacteristicSizeMeters);
            float raw = Mathf.Pow(hullSize / refSize, Mathf.Clamp(scaleExponent, 0.2f, 1.2f));
            return Mathf.Clamp(raw, Mathf.Max(0.1f, minScale), Mathf.Max(minScale, maxScale));
        }

        // =====================================================================
        // 2. Расчёт внешних точек крепления (днище + передняя крыша + корма)
        // =====================================================================

        /// <summary>
        /// Определить целевую зону крепления для слота и установленного (или превью) модуля.
        /// </summary>
        public static ModuleMountZone ResolveEffectiveZone(ModuleSlot slot, ShipModule module)
        {
            if (slot != null && slot.mountZoneOverride != ModuleMountZone.Auto)
                return slot.mountZoneOverride;

            if (module != null)
            {
                if (module.preferredMountZone != ModuleMountZone.Auto)
                    return module.preferredMountZone;

                // Модули связи (антенны) и верхние высотные модули автоматически ставятся на переднюю крышу
                if (module.commRangeCoversScene || module.commRangeMultiplier > 1.01f)
                    return ModuleMountZone.FrontRoof;

                if (module.HasAltitudePermit && (module.altitudePermit.bypassUpper || module.altitudePermit.overrideUpperLimit))
                    return ModuleMountZone.FrontRoof;

                if (module.type == ModuleType.Engine)
                    return ModuleMountZone.Stern;
            }

            if (slot != null)
            {
                if (slot.slotType == SlotType.Engine)
                    return ModuleMountZone.Stern;

                string slotName = slot.gameObject.name ?? string.Empty;
                if (slotName.IndexOf("COMM", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    slotName.IndexOf("ROOF", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    slotName.IndexOf("ANTENNA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    slotName.IndexOf("RADAR", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ModuleMountZone.FrontRoof;
                }
            }

            // По умолчанию большинство модулей крепятся снаружи на днище корабля
            return ModuleMountZone.BottomHull;
        }

        /// <summary>
        /// Вычислить полную позу крепления визуала модуля (позицию на внешнем HULL, ориентацию и масштаб).
        /// </summary>
        public static HullMountPose CalculateMountPose(
            Transform shipRoot,
            ModuleSlot slot,
            int slotIndex,
            int totalSlots,
            ShipModule module,
            in HullProfile profile)
        {
            var pose = new HullMountPose();
            Vector3 rootAbsScale = profile.isValid && profile.rootAbsScale.sqrMagnitude > 0.0001f
                ? profile.rootAbsScale
                : GetAbsScale(shipRoot != null ? shipRoot.lossyScale : Vector3.one);

            float autoHullScale = profile.isValid ? profile.recommendedVisualScale : 1f;
            float slotMult = slot != null ? Mathf.Max(0.05f, slot.slotScaleMultiplier) : 1f;
            Vector3 moduleScale = module != null ? module.attachScale : Vector3.one;
            if (moduleScale.sqrMagnitude < 0.0001f) moduleScale = Vector3.one;

            bool useHullScale = module == null || module.normalizeToHullScale;
            float effectiveHullFactor = (useHullScale ? autoHullScale : 1f) * slotMult;
            pose.hullScaleFactor = effectiveHullFactor;

            // Желаемый размер визуала в метрах мира (с поддержкой зеркалирования по знаку X)
            pose.worldScale = new Vector3(
                moduleScale.x * effectiveHullFactor,
                moduleScale.y * effectiveHullFactor,
                moduleScale.z * effectiveHullFactor);

            ModuleMountZone zone = ResolveEffectiveZone(slot, module);
            pose.zone = zone;

            // Если слот переведён дизайнером в ручной режим (ManualSlot) или это слот маршевого двигателя —
            // берём фактическую позицию самого слота + его ручные офсеты.
            bool useManualSlotTransform =
                slot != null &&
                (slot.placementMode == SlotPlacementMode.ManualSlot ||
                 zone == ModuleMountZone.SlotLocal ||
                 zone == ModuleMountZone.Stern);

            Vector3 baseShipMeters;
            if (useManualSlotTransform && shipRoot != null && slot != null)
            {
                baseShipMeters = WorldToShipMeters(shipRoot, rootAbsScale, slot.transform.position);
            }
            else
            {
                baseShipMeters = ComputeAutoSurfacePointMeters(
                    slot, slotIndex, totalSlots, zone, effectiveHullFactor, in profile);
            }

            // Применяем: 1) индивидуальный офсет слота на этом корабле (в метрах), 2) офсет из SO модуля
            Vector3 slotOffsetMeters = slot != null ? slot.slotPositionOffset : Vector3.zero;
            Vector3 moduleOffsetMeters = module != null ? module.attachPositionOffset * effectiveHullFactor : Vector3.zero;

            pose.shipMetersPosition = baseShipMeters + slotOffsetMeters + moduleOffsetMeters;
            pose.rootLocalPosition = ShipMetersToRootLocal(rootAbsScale, pose.shipMetersPosition);

            // Ориентация в локальном пространстве корабля (без бага с двойным мировым поворотом)
            Vector3 slotRotEuler = slot != null ? slot.slotRotationOffset : Vector3.zero;
            Vector3 modRotEuler = module != null ? module.attachRotationOffset : Vector3.zero;
            Quaternion combinedOffsetRot = Quaternion.Euler(slotRotEuler) * Quaternion.Euler(modRotEuler);

            ModuleAttachAxis axis = module != null ? module.attachAxis : ModuleAttachAxis.Slot;
            Quaternion axisRot = axis switch
            {
                ModuleAttachAxis.ShipForward => Quaternion.identity,
                ModuleAttachAxis.ShipDown    => Quaternion.LookRotation(Vector3.down, Vector3.forward),
                ModuleAttachAxis.WorldUp     => shipRoot != null
                    ? Quaternion.Inverse(shipRoot.rotation) * Quaternion.LookRotation(Vector3.forward, Vector3.up)
                    : Quaternion.identity,
                _ => Quaternion.identity
            };

            pose.shipLocalRotation = axisRot * combinedOffsetRot;
            return pose;
        }

        /// <summary>
        /// Вычислить компенсированный localScale для дочернего визуала под parentTransform,
        /// чтобы мировой масштаб в точности равнялся desiredWorldScale даже при неравномерном scale корня корабля.
        /// </summary>
        public static Vector3 ComputeCompensatedLocalScale(Transform parentTransform, Vector3 desiredWorldScale)
        {
            if (parentTransform == null) return desiredWorldScale;
            Vector3 parentAbs = GetAbsScale(parentTransform.lossyScale);
            return new Vector3(
                desiredWorldScale.x / parentAbs.x,
                desiredWorldScale.y / parentAbs.y,
                desiredWorldScale.z / parentAbs.z);
        }

        /// <summary>
        /// Автоматически разложить слоты корабля (кроме ManualSlot и Engine) по внешнему HULL (днище + крыша)
        /// и записать их позиции в Transform слотов.
        /// </summary>
        public static int ApplyAutoLayoutToSlots(
            Transform shipRoot,
            IList<ModuleSlot> slots,
            out HullProfile profile,
            bool includeManualSlots = false)
        {
            profile = default;
            if (shipRoot == null || slots == null) return 0;

            ScanShipHull(shipRoot, out profile);
            int updatedCount = 0;
            int total = slots.Count;

            for (int i = 0; i < total; i++)
            {
                var slot = slots[i];
                if (slot == null) continue;

                // Двигательные слоты с EngineThrusterVisual не трогаем авто-раскладкой модулей
                if (slot.slotType == SlotType.Engine || slot.GetComponent<Engine.EngineThrusterVisual>() != null)
                    continue;

                if (!includeManualSlots && slot.placementMode == SlotPlacementMode.ManualSlot)
                    continue;

                ModuleMountZone zone = ResolveEffectiveZone(slot, slot.installedModule);
                Vector3 surfaceMeters = ComputeAutoSurfacePointMeters(
                    slot, i, total, zone, profile.recommendedVisualScale, in profile);

                slot.SetBakedHullMetrics(surfaceMeters, profile.recommendedVisualScale);

                // Выставляем мировое положение слота через координату в метрах корабля
                Vector3 rootLocal = ShipMetersToRootLocal(profile.rootAbsScale, surfaceMeters + slot.slotPositionOffset);
                Vector3 worldPos = shipRoot.TransformPoint(rootLocal);
                slot.transform.position = worldPos;
                slot.transform.rotation = shipRoot.rotation * Quaternion.Euler(slot.slotRotationOffset);
                updatedCount++;
            }

            return updatedCount;
        }

        // =====================================================================
        // 3. Геометрия точек на днище (BottomHull) и на передней крыше (FrontRoof)
        // =====================================================================

        /// <summary>
        /// Вычислить координаты точки крепления на внешней поверхности HULL (в метрах корабля)
        /// для заданного слота и зоны.
        /// </summary>
        public static Vector3 ComputeAutoSurfacePointMeters(
            ModuleSlot slot,
            int slotIndex,
            int totalSlots,
            ModuleMountZone zone,
            float visualScaleMeters,
            in HullProfile profile)
        {
            Bounds b = profile.boundsMeters;
            Vector3 center = b.center;
            float width = Mathf.Max(1f, b.size.x);
            float height = Mathf.Max(0.5f, b.size.y);
            float length = Mathf.Max(2f, b.size.z);

            string slotName = slot != null ? slot.gameObject.name : string.Empty;

            if (zone == ModuleMountZone.FrontRoof)
            {
                // Пара точек в передней верхней части корабля / на крыше рубки для модулей связи:
                // левая и правая передние точки на крыше (z = +0.20..+0.25 L, x = ±0.14 W).
                GetFrontRoofNormalizedCoords(slotName, slotIndex, out float normX, out float normZ);
                float targetZ = center.z + normZ * (length * 0.5f);
                HullSlice slice = SampleSliceAtZ(in profile, targetZ);

                float sliceHalfW = slice.valid ? (slice.WidthMeters * 0.5f) : (width * 0.5f);
                float sliceCenterX = slice.valid ? (slice.minXMeters + slice.maxXMeters) * 0.5f : center.x;
                float targetX = sliceCenterX + normX * sliceHalfW;

                float topY = SampleTopSurfaceY(in profile, targetX, targetZ);
                // Оригин визуала — на поверхности крепления: слегка утапливаем его в крышу,
                // чтобы не было щели на наклонных листах (T-MOD07).
                float roofY = topY - Mathf.Max(SurfaceEmbedMetersMin, visualScaleMeters * SurfaceEmbedPerScale);
                return new Vector3(targetX, roofY, targetZ);
            }

            if (zone == ModuleMountZone.Stern)
            {
                float sternZ = b.min.z + length * 0.06f;
                float sideSign = (slotName.IndexOf("Right", StringComparison.OrdinalIgnoreCase) >= 0 || (slotIndex & 1) == 1) ? 1f : -1f;
                float sternX = center.x + sideSign * (width * 0.28f);
                return new Vector3(sternX, center.y, sternZ);
            }

            // По умолчанию: BottomHull — внешнее днище корабля.
            // Получаем нормализованные координаты (normX в [-1..1], normZ в [-1..1]) по роли слота.
            GetBottomHullNormalizedCoords(slotName, slotIndex, totalSlots, out float bottomNormX, out float bottomNormZ);

            float zMeters = center.z + bottomNormZ * (length * 0.5f);
            HullSlice bottomSlice = SampleSliceAtZ(in profile, zMeters);

            // Учитываем реальное сужение носа/кормы на срезе Z, чтобы модули никогда не висели мимо обшивки
            float halfWAtZ = bottomSlice.valid ? (bottomSlice.WidthMeters * 0.5f) : (width * 0.5f);
            float centerXAtZ = bottomSlice.valid ? (bottomSlice.minXMeters + bottomSlice.maxXMeters) * 0.5f : center.x;
            float xMeters = centerXAtZ + bottomNormX * halfWAtZ;

            float bottomY = SampleBottomSurfaceY(in profile, xMeters, zMeters);
            // Оригин визуала — на поверхности крепления: слегка утапливаем его в обшивку днища,
            // геометрия модуля растёт вниз от оригинала (T-MOD07).
            float yMeters = bottomY + Mathf.Max(SurfaceEmbedMetersMin, visualScaleMeters * SurfaceEmbedPerScale);

            return new Vector3(xMeters, yMeters, zMeters);
        }

        /// <summary>
        /// Нормализованные координаты (normX, normZ в [-1..1] от полуширины/полудлины среза)
        /// для пары точек в передней части на крыше (модули связи и верхних датчиков).
        /// </summary>
        private static void GetFrontRoofNormalizedCoords(string slotName, int slotIndex, out float normX, out float normZ)
        {
            // Две симметричные точки в передней части крыши (левый/правый борт рубки)
            bool isRight = (slotIndex & 1) == 1 ||
                           (!string.IsNullOrEmpty(slotName) &&
                            (slotName.IndexOf("ROLL", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             slotName.IndexOf("2", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             slotName.IndexOf("RIGHT", StringComparison.OrdinalIgnoreCase) >= 0));

            normX = isRight ? 0.28f : -0.28f;
            normZ = 0.42f; // Передняя треть корпуса (+21% от длины вперёд от миделя)
        }

        /// <summary>
        /// Нормализованные координаты (normX, normZ в [-1..1] от полуширины/полудлины среза)
        /// для лаконичной симметричной раскладки модулей на днище корабля снаружи.
        /// </summary>
        private static void GetBottomHullNormalizedCoords(
            string slotName,
            int slotIndex,
            int totalSlots,
            out float normX,
            out float normZ)
        {
            if (!string.IsNullOrEmpty(slotName))
            {
                string n = slotName.ToUpperInvariant();

                // 1. Носовая пара на днище: тангаж (MEZIY_PITCH слева, PITCH_ENH справа)
                if (n.Contains("MEZIY_PITCH")) { normX = -0.36f; normZ = +0.52f; return; }
                if (n.Contains("PITCH_ENH") || n.Contains("PITCH")) { normX = +0.36f; normZ = +0.52f; return; }

                // 2. Переднесредняя пара по скулам днища: крен (MEZIY_ROLL слева, ROLL справа)
                if (n.Contains("MEZIY_ROLL")) { normX = -0.46f; normZ = +0.20f; return; }
                if (n.Contains("MODULE_ROLL") || n.EndsWith("_ROLL")) { normX = +0.46f; normZ = +0.20f; return; }

                // 3. Центральная килевая группа под днищем: лифт и грузовой модуль
                if (n.Contains("LIFT"))  { normX =  0.00f; normZ = +0.04f; return; }
                if (n.Contains("CARGO")) { normX =  0.00f; normZ = -0.22f; return; }

                // 4. Средне-кормовая пара на днище: рыскание (MEZIY_YAW слева, YAW_ENH справа)
                if (n.Contains("MEZIY_YAW")) { normX = -0.38f; normZ = -0.44f; return; }
                if (n.Contains("YAW_ENH") || n.Contains("YAW")) { normX = +0.38f; normZ = -0.44f; return; }

                // 5. Кормовой килевой узел: мезиевый ускоритель
                if (n.Contains("MEZIY_THRUST") || n.Contains("THRUST")) { normX = 0.00f; normZ = -0.64f; return; }
            }

            // Универсальная решётка для любых дополнительных/кастомных слотов
            int safeTotal = Mathf.Max(1, totalSlots);
            int row = slotIndex / 2;
            int totalRows = Mathf.Max(1, (safeTotal + 1) / 2);
            float tZ = totalRows > 1 ? (float)row / (totalRows - 1) : 0.5f;
            normZ = Mathf.Lerp(0.50f, -0.55f, tZ);
            normX = ((slotIndex & 1) == 0) ? -0.35f : +0.35f;
        }

        // =====================================================================
        // 4. Продольные срезы и сэмплирование поверхности HULL
        // =====================================================================

        public static HullSlice SampleSliceAtZ(in HullProfile profile, float zMeters)
        {
            if (!profile.isValid || profile.slices == null || profile.slices.Length == 0)
            {
                return new HullSlice
                {
                    valid = true,
                    zCenterMeters = zMeters,
                    minXMeters = profile.boundsMeters.min.x,
                    maxXMeters = profile.boundsMeters.max.x,
                    minYMeters = profile.boundsMeters.min.y,
                    maxYMeters = profile.boundsMeters.max.y
                };
            }

            Bounds b = profile.boundsMeters;
            float t = b.size.z > 0.01f ? Mathf.InverseLerp(b.min.z, b.max.z, zMeters) : 0.5f;
            int idx = Mathf.Clamp(Mathf.RoundToInt(t * (profile.slices.Length - 1)), 0, profile.slices.Length - 1);

            if (profile.slices[idx].valid)
                return profile.slices[idx];

            // Ищем ближайший валидный срез
            for (int delta = 1; delta < profile.slices.Length; delta++)
            {
                if (idx - delta >= 0 && profile.slices[idx - delta].valid)
                    return profile.slices[idx - delta];
                if (idx + delta < profile.slices.Length && profile.slices[idx + delta].valid)
                    return profile.slices[idx + delta];
            }

            return new HullSlice
            {
                valid = true,
                zCenterMeters = zMeters,
                minXMeters = b.min.x,
                maxXMeters = b.max.x,
                minYMeters = b.min.y,
                maxYMeters = b.max.y
            };
        }

        public static float SampleBottomSurfaceY(in HullProfile profile, float xMeters, float zMeters)
        {
            HullSlice slice = SampleSliceAtZ(in profile, zMeters);
            return slice.valid ? slice.minYMeters : profile.boundsMeters.min.y;
        }

        public static float SampleTopSurfaceY(in HullProfile profile, float xMeters, float zMeters)
        {
            HullSlice slice = SampleSliceAtZ(in profile, zMeters);
            return slice.valid ? slice.maxYMeters : profile.boundsMeters.max.y;
        }

        private static void BuildLongitudinalSlices(ref HullProfile profile, List<Vector3> pts)
        {
            Bounds b = profile.boundsMeters;
            float minZ = b.min.z;
            float maxZ = b.max.z;
            float lenZ = Mathf.Max(0.1f, maxZ - minZ);
            float stepZ = lenZ / SliceCount;

            for (int i = 0; i < SliceCount; i++)
            {
                profile.slices[i] = new HullSlice
                {
                    valid = false,
                    zCenterMeters = minZ + (i + 0.5f) * stepZ,
                    minXMeters = float.MaxValue,
                    maxXMeters = float.MinValue,
                    minYMeters = float.MaxValue,
                    maxYMeters = float.MinValue
                };
            }

            for (int p = 0; p < pts.Count; p++)
            {
                Vector3 v = pts[p];
                int idx = Mathf.Clamp(Mathf.FloorToInt(((v.z - minZ) / lenZ) * SliceCount), 0, SliceCount - 1);
                HullSlice s = profile.slices[idx];
                s.valid = true;
                if (v.x < s.minXMeters) s.minXMeters = v.x;
                if (v.x > s.maxXMeters) s.maxXMeters = v.x;
                if (v.y < s.minYMeters) s.minYMeters = v.y;
                if (v.y > s.maxYMeters) s.maxYMeters = v.y;
                profile.slices[idx] = s;
            }

            // Сглаживание/заполнение пустых срезов по соседям, чтобы не было ступенек
            for (int i = 0; i < SliceCount; i++)
            {
                if (profile.slices[i].valid && (profile.slices[i].maxXMeters - profile.slices[i].minXMeters) > 0.05f)
                    continue;

                // Берём интерполяцию ближайших валидных соседей или общий Bounds
                HullSlice fallback = new HullSlice
                {
                    valid = true,
                    zCenterMeters = profile.slices[i].zCenterMeters,
                    minXMeters = b.min.x * 0.75f,
                    maxXMeters = b.max.x * 0.75f,
                    minYMeters = b.min.y,
                    maxYMeters = b.max.y
                };

                for (int d = 1; d < SliceCount; d++)
                {
                    if (i - d >= 0 && profile.slices[i - d].valid)
                    {
                        fallback.minXMeters = profile.slices[i - d].minXMeters;
                        fallback.maxXMeters = profile.slices[i - d].maxXMeters;
                        fallback.minYMeters = profile.slices[i - d].minYMeters;
                        fallback.maxYMeters = profile.slices[i - d].maxYMeters;
                        break;
                    }
                    if (i + d < SliceCount && profile.slices[i + d].valid)
                    {
                        fallback.minXMeters = profile.slices[i + d].minXMeters;
                        fallback.maxXMeters = profile.slices[i + d].maxXMeters;
                        fallback.minYMeters = profile.slices[i + d].minYMeters;
                        fallback.maxYMeters = profile.slices[i + d].maxYMeters;
                        break;
                    }
                }

                profile.slices[i] = fallback;
            }
        }

        // =====================================================================
        // 5. Фильтрация рендереров HULL и чтение вершин мешей
        // =====================================================================

        private static List<MeshRenderer> CollectHullRenderers(Transform shipRoot, out string primaryHullName)
        {
            primaryHullName = shipRoot.name;
            var result = new List<MeshRenderer>(64);

            // Проверяем наличие выделенных корней визуала корабля (MainVisual / SHIP_VISUAL_*)
            Transform visualRoot = FindPreferredVisualRoot(shipRoot);
            if (visualRoot != null)
                primaryHullName = visualRoot.name;

            var allRenderers = shipRoot.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                var mr = allRenderers[i];
                if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                if (IsExcludedBranch(shipRoot, mr.transform)) continue;
                if (IsLowerLodBranch(shipRoot, mr.transform)) continue;

                result.Add(mr);
            }

            // Если все рендереры были выключены в префабе (например, префаб открыт в фоновом режиме),
            // повторяем сбор без проверки activeInHierarchy
            if (result.Count == 0)
            {
                for (int i = 0; i < allRenderers.Length; i++)
                {
                    var mr = allRenderers[i];
                    if (mr == null) continue;
                    if (IsExcludedBranch(shipRoot, mr.transform)) continue;
                    if (IsLowerLodBranch(shipRoot, mr.transform)) continue;
                    result.Add(mr);
                }
            }

            return result;
        }

        private static Transform FindPreferredVisualRoot(Transform shipRoot)
        {
            for (int i = 0; i < shipRoot.childCount; i++)
            {
                var c = shipRoot.GetChild(i);
                string n = c.name;
                if (string.Equals(n, "MainVisual", StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("SHIP_VISUAL_", StringComparison.OrdinalIgnoreCase) ||
                    n.IndexOf("Hull", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return c;
                }
            }
            return null;
        }

        /// <summary>
        /// Исключаем ветки, не относящиеся к внешнему HULL корабля:
        /// слоты модулей, превью, двигатели, двери, интерактив, зоны груза, навмеш и VFX.
        /// </summary>
        private static bool IsExcludedBranch(Transform shipRoot, Transform t)
        {
            for (Transform cur = t; cur != null && cur != shipRoot; cur = cur.parent)
            {
                string n = cur.name;
                if (n.StartsWith("[PREVIEW]", StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("[MODULE_VISUAL]", StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("Slot_", StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("PilotSeat", StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("ShipCargoVisual", StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("Exchanger", StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("CrewAnchors", StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("DeckNavSurface", StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("SHIP_COLLIDERS", StringComparison.OrdinalIgnoreCase) ||
                    n.EndsWith("_Colliders", StringComparison.OrdinalIgnoreCase) ||
                    n.IndexOf("Contrail", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                if (cur.GetComponent<ModuleSlot>() != null ||
                    cur.GetComponent<Engine.EngineThrusterVisual>() != null)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Пропускаем дублирующие меши LOD1 / LOD2*, чтобы учитывать только LOD0.
        /// </summary>
        private static bool IsLowerLodBranch(Transform shipRoot, Transform t)
        {
            for (Transform cur = t; cur != null && cur != shipRoot; cur = cur.parent)
            {
                string n = cur.name;
                if (n.StartsWith("LOD1", StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("LOD2", StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("LOD3", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Прореженное чтение вершин меша через Mesh.AcquireReadOnlyMeshData (работает даже при isReadable = false)
        /// для точного построения контура днища и крыши у единых FBX-моделей.
        /// </summary>
        private static void SampleMeshVerticesInShipMeters(
            Transform shipRoot,
            Vector3 rootAbsScale,
            Transform meshTransform,
            Mesh mesh,
            List<Vector3> outPointsMeters,
            ref Bounds boundsMeters,
            ref bool hasBounds)
        {
            if (mesh == null || mesh.vertexCount <= 0) return;

            try
            {
                using var dataArray = Mesh.AcquireReadOnlyMeshData(mesh);
                if (dataArray.Length == 0) return;

                var data = dataArray[0];
                int vCount = data.vertexCount;
                if (vCount <= 0) return;

                var verts = new NativeArray<Vector3>(vCount, Allocator.Temp);
                try
                {
                    data.GetVertices(verts);
                    int step = Mathf.Max(1, vCount / MaxVerticesPerMeshSample);
                    for (int i = 0; i < vCount; i += step)
                    {
                        Vector3 worldPt = meshTransform.TransformPoint(verts[i]);
                        Vector3 metersPt = WorldToShipMeters(shipRoot, rootAbsScale, worldPt);
                        EncapsulatePoint(ref boundsMeters, ref hasBounds, metersPt);
                        outPointsMeters.Add(metersPt);
                    }
                }
                finally
                {
                    if (verts.IsCreated) verts.Dispose();
                }
            }
            catch
            {
                // Если платформа/меш не отдал MeshData — достаточно уже добавленных 8 углов mesh.bounds
            }
        }

        // =====================================================================
        // 6. Математические хелперы перевода координат (ShipMeters <-> Local <-> World)
        // =====================================================================

        public static Vector3 GetAbsScale(Vector3 scale)
        {
            return new Vector3(
                Mathf.Max(Mathf.Abs(scale.x), 0.0001f),
                Mathf.Max(Mathf.Abs(scale.y), 0.0001f),
                Mathf.Max(Mathf.Abs(scale.z), 0.0001f));
        }

        /// <summary>
        /// Перевести мировую точку в ориентированные метры корабля относительно shipRoot.
        /// </summary>
        public static Vector3 WorldToShipMeters(Transform shipRoot, Vector3 rootAbsScale, Vector3 worldPoint)
        {
            Vector3 localUnscaled = shipRoot.InverseTransformPoint(worldPoint);
            return Vector3.Scale(localUnscaled, rootAbsScale);
        }

        /// <summary>
        /// Перевести точку из ориентированных метров корабля в localPosition относительно shipRoot.
        /// </summary>
        public static Vector3 ShipMetersToRootLocal(Vector3 rootAbsScale, Vector3 shipMeters)
        {
            return new Vector3(
                shipMeters.x / Mathf.Max(rootAbsScale.x, 0.0001f),
                shipMeters.y / Mathf.Max(rootAbsScale.y, 0.0001f),
                shipMeters.z / Mathf.Max(rootAbsScale.z, 0.0001f));
        }

        private static void EncapsulatePoint(ref Bounds bounds, ref bool hasBounds, Vector3 pt)
        {
            if (!hasBounds)
            {
                bounds = new Bounds(pt, Vector3.zero);
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(pt);
            }
        }
    }
}
