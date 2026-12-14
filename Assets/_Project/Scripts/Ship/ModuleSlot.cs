using UnityEngine;

namespace ProjectC.Ship
{
    /// <summary>
    /// Тип слота модуля — определяет какие модули можно установить.
    /// </summary>
    public enum SlotType
    {
        Propulsion,   // Слот для модулей движения
        Utility,      // Слот для утилит
        Special,      // Слот для специальных модулей
        Engine        // Слот для визуальных двигателей (T-ENG02)
    }

    /// <summary>
    /// ModuleSlot — компонент на корабле представляющий слот для установки модуля.
    /// Слот определяет совместимость типа и валидацию установки.
    /// Сессия 4: Module System Foundation.
    /// </summary>
    public class ModuleSlot : MonoBehaviour
    {
        [Header("Конфигурация слота")]
        [Tooltip("Тип слота — определяет какие модули можно установить")]
        public SlotType slotType;

        [Tooltip("Установленный модуль (null = пусто)")]
        public ShipModule installedModule;

        // T-MODQ01: источник установленного модуля и квест-источник (для UI/диагностики и сейва).
        // Paid по умолчанию — существующие префабы/сейвы совместимы без миграции.
        public ModuleProvenance installedProvenance = ModuleProvenance.Paid;
        public string installedSourceQuestId = "";

        [Header("Размещение визуала (T-MOD06: Auto HULL + Ручная правка)")]
        [Tooltip("AutoHull — точка крепления и базовый масштаб рассчитываются автоматически по внешнему HULL корабля.\n" +
                 "ManualSlot — используется ровно текущий Transform слота (авто-раскладка не двигает этот слот).")]
        public SlotPlacementMode placementMode = SlotPlacementMode.AutoHull;

        [Tooltip("Переопределение внешней зоны на HULL корабля (Auto = днище для обычных модулей, передняя крыша для связи).")]
        public ModuleMountZone mountZoneOverride = ModuleMountZone.Auto;

        [Tooltip("Ручная поправка позиции слота на ЭТОМ корабле (в метрах корабля). Применяется поверх авто-точки HULL.")]
        public Vector3 slotPositionOffset = Vector3.zero;

        [Tooltip("Ручная поправка вращения визуала в этом слоте на ЭТОМ корабле (Euler градусы).")]
        public Vector3 slotRotationOffset = Vector3.zero;

        [Tooltip("Индивидуальный множитель масштаба визуала для этого слота (1 = авто-масштаб от HULL).")]
        [Min(0.05f)]
        public float slotScaleMultiplier = 1f;

        [SerializeField, HideInInspector]
        private Vector3 _bakedHullPositionMeters;

        [SerializeField, HideInInspector]
        private float _bakedHullAutoScale = 1f;

        /// <summary>Последняя рассчитанная точка на внешнем HULL (в метрах корабля).</summary>
        public Vector3 BakedHullPositionMeters => _bakedHullPositionMeters;

        /// <summary>Последний рассчитанный авто-множитель масштаба от габарита HULL.</summary>
        public float BakedHullAutoScale => _bakedHullAutoScale > 0.01f ? _bakedHullAutoScale : 1f;

        /// <summary>Сохранить рассчитанные метрики HULL на слоте.</summary>
        public void SetBakedHullMetrics(Vector3 hullPositionMeters, float autoScale)
        {
            _bakedHullPositionMeters = hullPositionMeters;
            _bakedHullAutoScale = Mathf.Max(0.05f, autoScale);
        }

        /// <summary>
        /// Занят ли слот модулем.
        /// </summary>
        public bool isOccupied => installedModule != null;

        /// <summary>
        /// ID установленного модуля (или null).
        /// </summary>
        public string installedModuleId => installedModule != null ? installedModule.moduleId : null;

        /// <summary>
        /// Установить модуль в слот.
        /// </summary>
        /// <param name="module">Модуль для установки</param>
        /// <returns>true если установка успешна, false если несовместим</returns>
        public bool InstallModule(ShipModule module, ModuleProvenance provenance = ModuleProvenance.Paid, string sourceQuestId = "")
        {
            if (module == null)
            {
                Debug.LogWarning("[ModuleSlot] Cannot install null module.");
                return false;
            }

            if (isOccupied)
            {
                Debug.LogWarning($"[ModuleSlot] Slot '{gameObject.name}' is already occupied by '{installedModule.moduleId}'.");
                return false;
            }

            if (!ValidateCompatibility(module))
            {
                Debug.LogWarning($"[ModuleSlot] Module '{module.moduleId}' is not compatible with slot '{gameObject.name}' (type: {slotType}).");
                return false;
            }

            installedModule = module;
            installedProvenance = provenance;
            installedSourceQuestId = sourceQuestId ?? "";
            Debug.Log($"[ModuleSlot] Installed module '{module.moduleId}' in slot '{gameObject.name}'.");
            return true;
        }

        /// <summary>
        /// Удалить модуль из слота.
        /// </summary>
        public void RemoveModule()
        {
            if (installedModule != null)
            {
                Debug.Log($"[ModuleSlot] Removed module '{installedModule.moduleId}' from slot '{gameObject.name}'.");
                installedModule = null;
            }
            // T-MODQ01: provenance принадлежит установке; снятие модуля = снятие права из слота
            // (возврата гранта владельцу нет — решение T-MODQ01 п.2, модуль сгорает как платный).
            installedProvenance = ModuleProvenance.Paid;
            installedSourceQuestId = "";
        }

        /// <summary>
        /// Проверить совместимость модуля с этим слотом.
        /// Модуль совместим если его тип совпадает с типом слота.
        /// </summary>
        public bool ValidateCompatibility(ShipModule module)
        {
            if (module == null) return false;

            // Проверяем соответствие типа слота и типа модуля
            if (module.type == (ModuleType)slotType)
                return true;

            // Специальные слоты (Slot_MODULE_MEZIY_*) принимают Special-модули, мезиевые сопла и высотные допуски
            if (slotType == SlotType.Special && (module.isMeziyModule || module.HasAltitudePermit))
                return true;

            // Слот Propulsion также принимает мезиевые сопла (обратная совместимость)
            if (slotType == SlotType.Propulsion && module.isMeziyModule)
                return true;

            return false;
        }

#if UNITY_EDITOR
        /// <summary>
        /// Editor-валидация: срабатывает при изменении полей в Inspector.
        /// Предотвращает установку несовместимого модуля через drag-and-drop.
        /// </summary>
        private void OnValidate()
        {
            if (installedModule != null && !ValidateCompatibility(installedModule))
            {
                Debug.LogWarning($"[ModuleSlot] Incompatible module '{installedModule.moduleId}' (type: {installedModule.type}) for slot '{gameObject.name}' (type: {slotType}). Clearing.");
                installedModule = null;
                installedProvenance = ModuleProvenance.Paid;
                installedSourceQuestId = "";
            }
        }
#endif
    }
}
