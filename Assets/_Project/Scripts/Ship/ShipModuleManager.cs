using System.Collections.Generic;
using UnityEngine;
using ProjectC.Player;

namespace ProjectC.Ship
{
    /// <summary>
    /// ShipModuleManager — менеджер модулей на корабле.
    /// Управляет слотами, валидацией установки, применением эффектов модулей.
    /// Сессия 4: Module System Foundation.
    /// </summary>
    public class ShipModuleManager : MonoBehaviour
    {
        [Header("Слоты модулей")]
        [Tooltip("Список слотов модулей на корабле")]
        public List<ModuleSlot> slots = new List<ModuleSlot>();

        [Header("Энергия корабля")]
        [Tooltip("Доступная энергия корабля (зависит от класса)")]
        public int availablePower = 35;

        /// <summary>
        /// Текущее потребление энергии всеми установленными модулями.
        /// </summary>
        public int currentPowerUsage { get; private set; }

        /// <summary>
        /// Кэш установленного класса корабля (для валидации совместимости).
        /// Назначается из ShipController при инициализации.
        /// </summary>
        private ShipFlightClass _shipClass = ShipFlightClass.Medium;

        /// <summary>
        /// Классовый энергобюджет корабля (T-MOD05):
        /// Light=45, Medium=65, Heavy=90, HeavyII=120.
        /// </summary>
        public static int GetDefaultPowerForClass(ShipFlightClass shipClass)
        {
            return shipClass switch
            {
                ShipFlightClass.Light   => 45,
                ShipFlightClass.Medium  => 65,
                ShipFlightClass.Heavy   => 90,
                ShipFlightClass.HeavyII => 120,
                _                       => 65,
            };
        }

        /// <summary>
        /// Инициализировать менеджер с классом корабля.
        /// Вызывается из ShipController.Awake().
        /// </summary>
        public void Initialize(ShipFlightClass shipClass)
        {
            _shipClass = shipClass;

            // T-MOD05: если на префабе остался старый неразведённый дефолт (<=35),
            // поднимаем энергобюджет до классового стандарта.
            int classDefaultPower = GetDefaultPowerForClass(shipClass);
            if (availablePower <= 35 && availablePower < classDefaultPower)
                availablePower = classDefaultPower;

            // Всегда пересинхронизируем слоты из иерархии для надёжности
            var discoveredSlots = new List<ModuleSlot>(GetComponentsInChildren<ModuleSlot>(true));
            if (discoveredSlots.Count > 0)
            {
                slots = discoveredSlots;
            }
            else if (slots == null || slots.Count == 0)
            {
                Debug.LogWarning("[ShipModuleManager] No module slots found! Check hierarchy.");
            }

            // Рассчитываем текущее потребление
            RecalculatePowerUsage();
        }

        /// <summary>
        /// Установить модуль в указанный слот.
        /// </summary>
        /// <param name="slot">Слот для установки</param>
        /// <param name="module">Модуль для установки</param>
        /// <returns>true если установка успешна</returns>
        public bool InstallModule(ModuleSlot slot, ShipModule module,
            ModuleProvenance provenance = ModuleProvenance.Paid, string sourceQuestId = "")
        {
            if (slot == null || module == null)
            {
                Debug.LogWarning("[ShipModuleManager] Cannot install: slot or module is null.");
                return false;
            }

            // Проверяем энергию
            if (currentPowerUsage + module.powerConsumption > availablePower)
            {
                Debug.LogWarning($"[ShipModuleManager] Not enough power. Need: {module.powerConsumption}, Available: {availablePower - currentPowerUsage}");
                return false;
            }

            // Проверяем совместимость с классом корабля
            if (!module.IsCompatibleWithClass(_shipClass))
            {
                Debug.LogWarning($"[ShipModuleManager] Module '{module.moduleId}' not compatible with ship class '{_shipClass}'.");
                return false;
            }

            // Проверяем совместимость с другими установленными модулями
            if (!ValidateModuleCompatibility(module))
            {
                Debug.LogWarning($"[ShipModuleManager] Module '{module.moduleId}' has incompatible modules installed.");
                return false;
            }

            // Проверяем требуемые модули
            List<string> installedIds = GetInstalledModuleIds();
            if (!module.AreRequiredModulesInstalled(installedIds))
            {
                Debug.LogWarning($"[ShipModuleManager] Module '{module.moduleId}' requires modules that are not installed.");
                return false;
            }

            // Устанавливаем в слот
            bool success = slot.InstallModule(module, provenance, sourceQuestId);
            if (success)
            {
                RecalculatePowerUsage();
                Debug.Log($"[ShipModuleManager] Module '{module.moduleId}' installed. Power: {currentPowerUsage}/{availablePower}");
            }
            return success;
        }

        /// <summary>
        /// Удалить модуль из указанного слота.
        /// </summary>
        public void RemoveModule(ModuleSlot slot)
        {
            if (slot == null) return;

            slot.RemoveModule();
            RecalculatePowerUsage();
        }

        /// <summary>
        /// Заменить модуль в слоте: снять старый + установить новый одной операцией.
        /// Атомарно (если новый несовместим — старый остаётся).
        /// </summary>
        /// <returns>true если замена успешна</returns>
        public bool ReplaceModule(ModuleSlot slot, ShipModule newModule,
            ModuleProvenance provenance = ModuleProvenance.Paid, string sourceQuestId = "")
        {
            if (slot == null || newModule == null)
            {
                Debug.LogWarning("[ShipModuleManager] ReplaceModule: slot or module is null.");
                return false;
            }

            // Запоминаем старый модуль (+ provenance T-MODQ01: rollback не должен «отмывать»
            // quest-модуль в обычный продаваемый при неудачной замене).
            ShipModule oldModule = slot.installedModule;
            ModuleProvenance oldProvenance = slot.installedProvenance;
            string oldSourceQuestId = slot.installedSourceQuestId;

            // Снимаем старый (для проверки энергии)
            if (oldModule != null)
            {
                slot.RemoveModule();
                RecalculatePowerUsage();
            }

            // Пробуем установить новый
            bool success = InstallModule(slot, newModule, provenance, sourceQuestId);
            if (!success && oldModule != null)
            {
                // Восстанавливаем старый
                slot.InstallModule(oldModule, oldProvenance, oldSourceQuestId);
                RecalculatePowerUsage();
            }
            return success;
        }

        public struct FlightModifiers
        {
            public float thrust, yaw, pitch, lift, roll, maxSpeedBonus, windExposureBonus;
            public bool hasRoll, hasPitch;
            public static FlightModifiers Neutral => new() { thrust = 1f, yaw = 1f, pitch = 1f, lift = 1f, roll = 1f };
        }

        public FlightModifiers GetFlightModifiers()
        {
            var result = FlightModifiers.Neutral;
            foreach (var slot in slots)
            {
                var module = slot != null ? slot.installedModule : null;
                if (module == null) continue;
                result.thrust *= module.thrustMultiplier;
                result.yaw *= module.yawMultiplier;
                result.pitch *= module.pitchMultiplier;
                result.lift *= module.liftMultiplier;
                result.roll *= module.rollMultiplier;
                result.maxSpeedBonus += module.maxSpeedModifier;
                result.windExposureBonus += module.windExposureModifier;
                result.hasRoll |= module.enablesRoll || module.rollMultiplier > 1.001f || module.moduleId == "MODULE_ROLL";
                result.hasPitch |= module.enablesPitch || module.pitchMultiplier > 1.001f || module.moduleId == "MODULE_PITCH_ENH";
            }
            return result;
        }

        public float GetThrustMultiplier() => GetFlightModifiers().thrust;
        public float GetYawMultiplier() => GetFlightModifiers().yaw;
        public float GetPitchMultiplier() => GetFlightModifiers().pitch;
        public float GetLiftMultiplier() => GetFlightModifiers().lift;
        public float GetRollMultiplier() => GetFlightModifiers().roll;
        public float GetMaxSpeedModifier() => GetFlightModifiers().maxSpeedBonus;
        public float GetWindExposureModifier() => GetFlightModifiers().windExposureBonus;

        // ========================================================
        // T-ALT02: Altitude Permit — снятие/поднятие пределов коридора
        // ========================================================
        /// <summary>
        /// Собрать разрешение на высоту из всех установленных модулей.
        /// bypassLower/upper складываются OR; overrideUpperLimit берёт максимум
        /// upperLimitMeters. Взаимоисключающие верхние модули отклоняет
        /// ShipModuleServer через incompatibleModules.
        /// </summary>
        public AltitudePermit GetAltitudePermit()
        {
            var permit = default(AltitudePermit);
            foreach (var slot in slots)
            {
                if (slot == null || !slot.isOccupied) continue;

                var modulePermit = slot.installedModule.altitudePermit;
                permit.bypassLower |= modulePermit.bypassLower;
                permit.bypassUpper |= modulePermit.bypassUpper;

                if (modulePermit.overrideLowerLimit)
                {
                    if (!permit.overrideLowerLimit || modulePermit.lowerLimitMeters < permit.lowerLimitMeters)
                        permit.lowerLimitMeters = modulePermit.lowerLimitMeters;
                    permit.overrideLowerLimit = true;
                }

                if (!modulePermit.overrideUpperLimit) continue;
                if (!permit.overrideUpperLimit || modulePermit.upperLimitMeters > permit.upperLimitMeters)
                    permit.upperLimitMeters = modulePermit.upperLimitMeters;
                permit.overrideUpperLimit = true;
            }
            return permit;
        }

        // ========================================================
        // T-CARGO-06: Cargo Expansion — flat бонусы от модулей
        // ========================================================
        // Модули могут расширять трюм. Бонусы stackable (суммируются flat).
        // penaltyReduction — отрицательный = уменьшает штраф (модуль "Cargo Stabilizer"),
        // положительный = увеличивает штраф (модуль "Unstable Rack").
        // ========================================================
        public int GetCargoSlotsBonus()
        {
            int bonus = 0;
            foreach (var slot in slots)
                if (slot != null && slot.isOccupied)
                    bonus += slot.installedModule.cargoSlotsBonus;
            return bonus;
        }

        public float GetCargoWeightBonus()
        {
            float bonus = 0f;
            foreach (var slot in slots)
                if (slot != null && slot.isOccupied)
                    bonus += slot.installedModule.cargoWeightBonus;
            return bonus;
        }

        public float GetCargoVolumeBonus()
        {
            float bonus = 0f;
            foreach (var slot in slots)
                if (slot != null && slot.isOccupied)
                    bonus += slot.installedModule.cargoVolumeBonus;
            return bonus;
        }

        /// <summary>
        /// Изменение penaltyFactor. flat суммирование. Отрицательный = уменьшение штрафа.
        /// </summary>
        public float GetCargoPenaltyReduction()
        {
            float delta = 0f;
            foreach (var slot in slots)
                if (slot != null && slot.isOccupied)
                    delta += slot.installedModule.cargoPenaltyReduction;
            return delta;
        }

        // ========================================================
        // T-COMM-02: дальность бортовой радиосвязи
        // ========================================================
        // Антенна одна на корабль (ассеты сами исключают друг друга через
        // incompatibleModules), поэтому берём максимум, а не произведение:
        // это защищает дальность от случайного стека в нескольких слотах.
        // ========================================================
        /// <summary>Максимальный множитель дальности связи среди установленных модулей.</summary>
        public float GetCommRangeMultiplier()
        {
            float best = 1f;
            foreach (var slot in slots)
            {
                if (slot == null || !slot.isOccupied) continue;
                best = Mathf.Max(best, slot.installedModule.commRangeMultiplier);
            }
            return best;
        }

        /// <summary>Есть ли модуль, покрывающий связью всю активную сцену (тир 4).</summary>
        public bool HasSceneWideCommRange()
        {
            foreach (var slot in slots)
            {
                if (slot != null && slot.isOccupied && slot.installedModule.commRangeCoversScene)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Проверить валидность конфигурации (все модули совместимы).
        /// </summary>
        public bool ValidateConfiguration()
        {
            List<string> installedIds = GetInstalledModuleIds();

            foreach (var slot in slots)
            {
                if (slot == null || !slot.isOccupied) continue;

                var module = slot.installedModule;

                // Проверяем совместимость с классом
                if (!module.IsCompatibleWithClass(_shipClass))
                    return false;

                // Проверяем совместимость между модулями
                foreach (var otherId in installedIds)
                {
                    if (otherId == module.moduleId) continue;
                    if (!module.IsCompatibleWithModule(otherId))
                        return false;
                }

                // Проверяем требуемые модули
                if (!module.AreRequiredModulesInstalled(installedIds))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Получить доступную энергию (available - used).
        /// </summary>
        public int GetAvailablePower()
        {
            return availablePower - currentPowerUsage;
        }

        /// <summary>
        /// Пересчитать текущее потребление энергии.
        /// </summary>
        private void RecalculatePowerUsage()
        {
            currentPowerUsage = 0;
            foreach (var slot in slots)
            {
                if (slot != null && slot.isOccupied)
                    currentPowerUsage += slot.installedModule.powerConsumption;
            }
        }

        /// <summary>
        /// Получить список ID всех установленных модулей.
        /// </summary>
        private List<string> GetInstalledModuleIds()
        {
            List<string> ids = new List<string>();
            foreach (var slot in slots)
            {
                if (slot != null && slot.isOccupied)
                    ids.Add(slot.installedModule.moduleId);
            }
            return ids;
        }

        /// <summary>
        /// Проверить совместимость нового модуля с уже установленными.
        /// </summary>
        private bool ValidateModuleCompatibility(ShipModule newModule, ModuleSlot ignoreSlot = null)
        {
            foreach (var slot in slots)
            {
                if (slot == null || slot == ignoreSlot || !slot.isOccupied) continue;

                // Дубли одного и того же модуля в двух разных слотах запрещены
                if (slot.installedModuleId == newModule.moduleId)
                    return false;

                // Два мезиевых модуля одной и той же оси в разных слотах запрещены
                if (newModule.isMeziyModule && slot.installedModule.isMeziyModule &&
                    newModule.GetCanonicalMeziyId() == slot.installedModule.GetCanonicalMeziyId())
                    return false;

                // Новый модуль несовместим с установленным?
                if (!newModule.IsCompatibleWithModule(slot.installedModuleId))
                    return false;

                // Установленный модуль несовместим с новым?
                if (!slot.installedModule.IsCompatibleWithModule(newModule.moduleId))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Проверить, можно ли установить newModule в targetSlot (с учётом замены старого модуля в этом слоте).
        /// Используется UI (RepairManagerWindow) для блокировки кнопки и подсказки причины.
        /// </summary>
        public bool CanInstallModule(ModuleSlot targetSlot, ShipModule newModule, out string failReason)
        {
            failReason = string.Empty;
            if (targetSlot == null || newModule == null)
            {
                failReason = "Слот или модуль не выбран";
                return false;
            }

            if (!targetSlot.ValidateCompatibility(newModule))
            {
                failReason = $"Не подходит к типу слота ({targetSlot.slotType})";
                return false;
            }

            if (!newModule.IsCompatibleWithClass(_shipClass))
            {
                failReason = $"Требуется класс корабля: {string.Join("/", newModule.compatibleClasses)}";
                return false;
            }

            int avail = GetAvailablePower();
            if (targetSlot.isOccupied && targetSlot.installedModule != null)
                avail += targetSlot.installedModule.powerConsumption;

            if (newModule.powerConsumption > avail)
            {
                failReason = $"Недостаточно энергии (нужно {newModule.powerConsumption}, доступно {avail})";
                return false;
            }

            if (!ValidateModuleCompatibility(newModule, targetSlot))
            {
                failReason = "Несовместим с уже установленным модулем этой же линейки";
                return false;
            }

            var installedIds = GetInstalledModuleIds();
            if (targetSlot.isOccupied && !string.IsNullOrEmpty(targetSlot.installedModuleId))
                installedIds.Remove(targetSlot.installedModuleId);

            if (!newModule.AreRequiredModulesInstalled(installedIds))
            {
                failReason = $"Требуется модуль: {string.Join(", ", newModule.requiredModules)}";
                return false;
            }

            return true;
        }
    }
}
