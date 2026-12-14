using System;
using System.Collections.Generic;
using UnityEngine;
using ProjectC.Player;

namespace ProjectC.Ship
{
    /// <summary>
    /// T-ALT02: разрешение на выход за пределы высотного коридора.
    /// Складывается из установленных модулей (ShipModuleManager.GetAltitudePermit).
    /// </summary>
    [Serializable]
    public struct AltitudePermit
    {
        public bool bypassLower;
        public bool bypassUpper;
        public bool overrideUpperLimit;
        public float upperLimitMeters;
        public bool overrideLowerLimit;
        public float lowerLimitMeters;

        public bool HasAnyPermit =>
            bypassLower || bypassUpper || overrideUpperLimit || overrideLowerLimit;
    }

    /// <summary>
    /// Редкость корабельного модуля (T-MOD05).
    /// Соответствует канонической 5-ступенчатой шкале редкости предметов проекта.
    /// </summary>
    public enum ModuleRarity
    {
        Common = 0,     // Обычный (#B8C0CC)
        Uncommon = 1,   // Необычный (#6FCF6F)
        Rare = 2,       // Редкий (#4FA3FF)
        Epic = 3,       // Эпический (#B36BFF)
        Legendary = 4   // Легендарный (#FFB020)
    }

    /// <summary>
    /// T-MODQ01: источник установленного модуля (provenance). QuestReward = модуль получен
    /// по квестовому праву на бесплатную установку: не продаётся и не даёт trade-in (анти-фарм).
    /// Живёт на слоте/сейве корабля, НЕ на SO (тот же moduleId можно купить обычно).
    /// </summary>
    public enum ModuleProvenance : byte
    {
        Paid = 0,        // куплен у Repair Manager (или установлен до T-MODQ01 / restore старых сейвов)
        QuestReward = 1  // установлен по квестовому праву ShipModuleOwnershipWorld
    }

    /// <summary>
    /// Тип модуля корабля — определяет категорию эффектов.
    /// </summary>
    public enum ModuleType
    {
        Propulsion,   // Движение (yaw, pitch, lift enhancement)
        Utility,      // Утилиты (roll, veil, stealth)
        Special,      // Специальные (auto-dock, auto-nav, space)
        Engine        // Визуальные двигатели (T-ENG02)
    }

    /// <summary>
    /// Ориентация визуала модуля относительно reference-вектора.
    /// </summary>
    public enum ModuleAttachAxis
    {
        Slot,        // Локальная ориентация слота (default)
        ShipForward, // Вдоль forward-вектора корабля
        ShipDown,    // Вниз (к земле)
        WorldUp      // Мировой вверх
    }

    /// <summary>
    /// Режим коллайдеров на визуале модуля.
    /// </summary>
    public enum ModuleColliderMode
    {
        None,    // Все коллайдеры отключены (как у персонажа, default)
        Trigger, // Коллайдеры → isTrigger (для raycast)
        Solid    // Коллайдеры включены, влияют на физику
    }

    /// <summary>
    /// ShipModule — ScriptableObject определяющий модуль корабля.
    /// Модули устанавливаются в слоты и изменяют характеристики корабля.
    /// Сессия 4: Module System Foundation.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectC/Ship/Module", fileName = "Module_")]
    public class ShipModule : ScriptableObject
    {
        [Header("Идентификатор")]
        [Tooltip("Уникальный ID модуля (например MODULE_YAW_ENH)")]
        public string moduleId;

        [Tooltip("Отображаемое имя")]
        public string displayName;

        [Tooltip("Тип модуля")]
        public ModuleType type;

        [Tooltip("Тир модуля (1-4)")]
        [Range(1, 4)]
        public int tier;

        [Tooltip("Редкость модуля (Common..Legendary)")]
        public ModuleRarity rarity = ModuleRarity.Common;

        [Tooltip("Короткий тег для полётного HUD (до 6 символов, например LIFT1, COM3, ALT-U4)")]
        public string shortHudTag = "";

        [Tooltip("Краткое геймплейное описание модуля для UI")]
        [TextArea(1, 3)]
        public string description = "";

        [Header("Эффекты")]
        [Tooltip("Множитель тяги (1.0 = базовый)")]
        public float thrustMultiplier = 1f;

        [Tooltip("Множитель скорости рыскания (1.0 = базовый)")]
        public float yawMultiplier = 1f;

        [Tooltip("Множитель скорости тангажа (1.0 = базовый)")]
        public float pitchMultiplier = 1f;

        [Tooltip("Множитель скорости крена (1.0 = базовый)")]
        public float rollMultiplier = 1f;

        [Tooltip("Множитель скорости лифта (1.0 = базовый)")]
        public float liftMultiplier = 1f;

        [Tooltip("Изменение максимальной скорости (±м/с)")]
        public float maxSpeedModifier = 0f;

        [Tooltip("Изменение экспозиции к ветру (±к windExposure)")]
        public float windExposureModifier = 0f;

        [Tooltip("Разблокирует ли модуль ручное управление креном (Z/X)")]
        public bool enablesRoll = false;

        [Tooltip("Разблокирует ли модуль ручное управление тангажом (C/V)")]
        public bool enablesPitch = false;

        [Header("Altitude Permit (T-ALT02)")]
        [Tooltip("Разрешение модуля на снятие/поднятие пределов высотного коридора.")]
        public AltitudePermit altitudePermit;

        [Header("Cargo Expansion (T-CARGO-06)")]
        [Tooltip("Бонус к максимальному количеству грузовых слотов (flat, +N)")]
        [Min(0)] public int cargoSlotsBonus = 0;

        [Tooltip("Бонус к максимальному весу груза (flat, +N кг)")]
        [Min(0f)] public float cargoWeightBonus = 0f;

        [Tooltip("Бонус к максимальному объёму груза (flat, +N м³)")]
        [Min(0f)] public float cargoVolumeBonus = 0f;

        [Tooltip("Снижение коэффициента штрафа скорости от груза (flat, -N). Отрицательное = увеличение штрафа.")]
        public float cargoPenaltyReduction = 0f;

        [Header("Radio Range (T-COMM-02)")]
        [Tooltip("Множитель дальности бортовой радиосвязи (1 = базовая). " +
                 "Среди установленных модулей берётся максимум, а не произведение.")]
        [Min(1f)] public float commRangeMultiplier = 1f;

        [Tooltip("Покрытие всей активной сцены: дальность связи гарантированно перекрывает " +
                 "диагональ grid-сцены 80 км (T-COMM-02, тир 4).")]
        public bool commRangeCoversScene = false;

        [Header("Требования")]
        [Tooltip("Потребление энергии (0 = не потребляет)")]
        public int powerConsumption = 0;

        [Tooltip("На каких классах кораблей работает модуль")]
        public List<ShipFlightClass> compatibleClasses = new List<ShipFlightClass>();

        [Tooltip("Какие модули должны быть установлены для работы этого")]
        public List<string> requiredModules = new List<string>();

        [Tooltip("Какие модули НЕсовместимы с этим")]
        public List<string> incompatibleModules = new List<string>();

        [Header("Мезиевая Тяга (только для MEZIY модулей)")]
        [Tooltip("Является ли модуль мезиевой тяги")]
        public bool isMeziyModule = false;

        [Tooltip("Ось мезиевого модуля (Pitch/Roll/Yaw/Thrust)")]
        public MeziyAxis meziyAxis = MeziyAxis.Thrust;

        [Tooltip("Пассивный множитель управления по оси модуля (1.1 = +10%)")]
        [Min(1f)] public float meziyPassiveMultiplier = 1.1f;

        [Tooltip("Продольная тяга MODULE_MEZIY_THRUST, Н. Для угловых осей используется скорость ниже.")]
        public float meziyForce = 0f;

        [Min(0f), Tooltip("Добавочная скорость активного мезиевого сопла pitch/roll/yaw, °/с до классового замедления.")]
        public float meziyTurnRateDegPerSecond = 12f;

        [Tooltip("Стоимость топлива за активацию")]
        public float meziyFuelCost = 0f;

        // T-SHIP-FIX12: meziyDuration/meziyCooldown удалены (0 использований —
        // активатор живёт на своих overheatThreshold/cooldownDuration).

        [Header("Visual (L1 — module visualPrefab)")]
        [Tooltip("Префаб меша модуля. При install — спавнится как child слота; при remove — уничтожается. Если null — модуль без визуала.")]
        public GameObject visualPrefab;

        [Tooltip("Путь к дочернему socket'у внутри слота (например 'Socket_A'). Пусто = сам слот.")]
        public string visualSocketPath = "";

        [Tooltip("Локальный offset от слота/socket'а к визуалу (local space родителя).")]
        public Vector3 attachPositionOffset = Vector3.zero;

        [Tooltip("Локальное вращение визуала относительно слота/socket'а (Euler degrees).")]
        public Vector3 attachRotationOffset = Vector3.zero;

        [Tooltip("Локальный масштаб визуала. (1,1,1) = без изменений. x=-1 зеркалирует.")]
        public Vector3 attachScale = Vector3.one;

        [Tooltip("Ориентация визуала относительно reference-вектора (Slot/ShipForward/ShipDown/WorldUp).")]
        public ModuleAttachAxis attachAxis = ModuleAttachAxis.Slot;

        [Tooltip("Режим коллайдеров на визуале (None=отключены, Trigger=isTrigger, Solid=включены).")]
        public ModuleColliderMode colliderMode = ModuleColliderMode.None;

        [Tooltip("Предпочтительная внешняя зона на HULL корабля (Auto = днище снаружи для большинства модулей, передняя крыша для модулей связи).")]
        public ModuleMountZone preferredMountZone = ModuleMountZone.Auto;

        [Tooltip("Автоматически масштабировать визуал пропорционально габариту внешнего HULL корабля (T-MOD06).")]
        public bool normalizeToHullScale = true;

        [Header("Shop (цены и ресурсы)")]
        [Tooltip("Стоимость установки в кредитах")]
        [Min(0)]
        public int costCredits = 500;

        [Tooltip("Список ресурсов, требуемых для установки (itemId + количество)")]
        public ResourceRequirement[] requiredResources = new ResourceRequirement[0];

        /// <summary>
        /// Проверить совместимость модуля с классом корабля.
        /// </summary>
        public bool IsCompatibleWithClass(ShipFlightClass shipClass)
        {
            if (compatibleClasses == null || compatibleClasses.Count == 0)
                return true; // Если список пуст — совместим со всеми

            return compatibleClasses.Contains(shipClass);
        }

        /// <summary>
        /// Проверить совместимость с другим модулем.
        /// </summary>
        public bool IsCompatibleWithModule(string otherModuleId)
        {
            if (incompatibleModules != null && incompatibleModules.Contains(otherModuleId))
                return false;

            return true;
        }

        /// <summary>
        /// Проверить все требуемые модули установлены.
        /// </summary>
        public bool AreRequiredModulesInstalled(List<string> installedModuleIds)
        {
            if (requiredModules == null || requiredModules.Count == 0)
                return true;

            foreach (var requiredId in requiredModules)
            {
                if (!installedModuleIds.Contains(requiredId))
                    return false;
            }
            return true;
        }

        /// <summary>Есть ли у модуля высотный допуск (T-ALT02).</summary>
        public bool HasAltitudePermit => altitudePermit.HasAnyPermit;

        /// <summary>Является ли модуль бортовой антенной радиосвязи (T-COMM-02).</summary>
        public bool IsCommRangeModule => commRangeCoversScene || commRangeMultiplier > 1.01f;

        /// <summary>Канонический ключ мезиевой оси для MeziyModuleActivator и ShipController.</summary>
        public string GetCanonicalMeziyId()
        {
            if (!isMeziyModule) return moduleId;
            return ResolveCanonicalMeziyId(moduleId, meziyAxis);
        }

        /// <summary>Определить канонический ID мезиевой оси по moduleId или MeziyAxis.</summary>
        public static string ResolveCanonicalMeziyId(string id, MeziyAxis fallbackAxis = MeziyAxis.Thrust)
        {
            if (!string.IsNullOrEmpty(id))
            {
                if (id.IndexOf("PITCH", StringComparison.OrdinalIgnoreCase) >= 0) return "MODULE_MEZIY_PITCH";
                if (id.IndexOf("ROLL", StringComparison.OrdinalIgnoreCase) >= 0)  return "MODULE_MEZIY_ROLL";
                if (id.IndexOf("YAW", StringComparison.OrdinalIgnoreCase) >= 0)   return "MODULE_MEZIY_YAW";
                if (id.IndexOf("THRUST", StringComparison.OrdinalIgnoreCase) >= 0) return "MODULE_MEZIY_THRUST";
            }
            return fallbackAxis switch
            {
                MeziyAxis.Pitch  => "MODULE_MEZIY_PITCH",
                MeziyAxis.Roll   => "MODULE_MEZIY_ROLL",
                MeziyAxis.Yaw    => "MODULE_MEZIY_YAW",
                _                => "MODULE_MEZIY_THRUST",
            };
        }

        /// <summary>Короткий читаемый тег для полётного HUD (ShipHudController).</summary>
        public string GetHudShortTag()
        {
            if (!string.IsNullOrEmpty(shortHudTag))
                return shortHudTag;

            if (string.IsNullOrEmpty(moduleId))
                return "MOD";

            if (isMeziyModule)
            {
                string axis = GetCanonicalMeziyId() switch
                {
                    "MODULE_MEZIY_PITCH"  => "MZ-P",
                    "MODULE_MEZIY_ROLL"   => "MZ-R",
                    "MODULE_MEZIY_YAW"    => "MZ-Y",
                    _                     => "MZ-T",
                };
                return tier > 2 ? $"{axis}{tier}" : axis;
            }

            if (commRangeCoversScene || commRangeMultiplier > 1.01f)
                return $"COM{tier}";

            if (HasAltitudePermit)
            {
                bool isLower = altitudePermit.bypassLower || altitudePermit.overrideLowerLimit;
                return isLower ? $"ALT-L{tier}" : $"ALT-U{tier}";
            }

            if (cargoSlotsBonus > 0 || cargoWeightBonus > 0f || cargoVolumeBonus > 0f)
                return $"CRG{tier}";

            if (moduleId.IndexOf("LIFT", StringComparison.OrdinalIgnoreCase) >= 0)  return $"LIFT{tier}";
            if (moduleId.IndexOf("PITCH", StringComparison.OrdinalIgnoreCase) >= 0) return $"PTCH{tier}";
            if (moduleId.IndexOf("YAW", StringComparison.OrdinalIgnoreCase) >= 0)   return $"YAW{tier}";
            if (moduleId.IndexOf("ROLL", StringComparison.OrdinalIgnoreCase) >= 0)  return $"ROLL{tier}";
            if (moduleId.IndexOf("THRUST", StringComparison.OrdinalIgnoreCase) >= 0) return $"THR{tier}";
            if (type == ModuleType.Engine) return $"ENG{tier}";

            string clean = moduleId.StartsWith("MODULE_", StringComparison.OrdinalIgnoreCase)
                ? moduleId.Substring(7)
                : moduleId;
            return clean.Length > 6 ? clean.Substring(0, 6) : clean;
        }

        /// <summary>Локализованное название редкости.</summary>
        public string GetRarityDisplayName()
        {
            return rarity switch
            {
                ModuleRarity.Common    => "Обычный",
                ModuleRarity.Uncommon  => "Необычный",
                ModuleRarity.Rare      => "Редкий",
                ModuleRarity.Epic      => "Эпический",
                ModuleRarity.Legendary => "Легендарный",
                _                      => "Обычный",
            };
        }

        /// <summary>Цвет редкости для UI (совпадает с палитрой ItemVariationTier).</summary>
        public Color GetRarityColor()
        {
            return rarity switch
            {
                ModuleRarity.Common    => new Color(0.72f, 0.75f, 0.80f, 1f), // #B8C0CC
                ModuleRarity.Uncommon  => new Color(0.44f, 0.81f, 0.44f, 1f), // #6FCF6F
                ModuleRarity.Rare      => new Color(0.31f, 0.64f, 1.00f, 1f), // #4FA3FF
                ModuleRarity.Epic      => new Color(0.70f, 0.42f, 1.00f, 1f), // #B36BFF
                ModuleRarity.Legendary => new Color(1.00f, 0.69f, 0.13f, 1f), // #FFB020
                _                      => Color.white,
            };
        }

        /// <summary>Собрать краткую читаемую строку бонусов модуля для RepairManagerWindow и MyShipsTab.</summary>
        public string BuildEffectsSummary()
        {
            var parts = new List<string>(6);

            if (enablesPitch || moduleId == "MODULE_PITCH_ENH")
                parts.Add("Ось тангажа (C/V)");
            if (enablesRoll || moduleId == "MODULE_ROLL")
                parts.Add("Ось крена (Z/X)");

            if (Mathf.Abs(thrustMultiplier - 1f) > 0.001f)
                parts.Add($"Тяга {FormatMultiplier(thrustMultiplier)}");
            if (Mathf.Abs(liftMultiplier - 1f) > 0.001f)
                parts.Add($"Лифт {FormatMultiplier(liftMultiplier)}");
            if (Mathf.Abs(yawMultiplier - 1f) > 0.001f)
                parts.Add($"Курс {FormatMultiplier(yawMultiplier)}");
            if (Mathf.Abs(pitchMultiplier - 1f) > 0.001f)
                parts.Add($"Тангаж {FormatMultiplier(pitchMultiplier)}");
            if (Mathf.Abs(rollMultiplier - 1f) > 0.001f)
                parts.Add($"Крен {FormatMultiplier(rollMultiplier)}");
            if (Mathf.Abs(maxSpeedModifier) > 0.01f)
                parts.Add($"Скорость {(maxSpeedModifier > 0f ? "+" : "")}{maxSpeedModifier:F0} м/с");
            if (Mathf.Abs(windExposureModifier) > 0.001f)
                parts.Add($"Парусность {(windExposureModifier > 0f ? "+" : "")}{windExposureModifier * 100f:F0}%");

            if (isMeziyModule)
            {
                float pMult = meziyPassiveMultiplier > 1f ? meziyPassiveMultiplier : 1.1f;
                string canon = GetCanonicalMeziyId();
                if (canon == "MODULE_MEZIY_THRUST")
                    parts.Add($"Мезий: пассив {FormatMultiplier(pMult)}, импульс {meziyForce:F0} Н (Shift+W/S)");
                else
                    parts.Add($"Мезий: пассив {FormatMultiplier(pMult)}, импульс +{meziyTurnRateDegPerSecond:F0} °/с");
            }

            if (altitudePermit.bypassLower)
                parts.Add("Высота: без нижнего предела");
            else if (altitudePermit.overrideLowerLimit)
                parts.Add($"Нижний эшелон до {altitudePermit.lowerLimitMeters:F0} м");

            if (altitudePermit.bypassUpper)
                parts.Add("Высота: без верхнего предела");
            else if (altitudePermit.overrideUpperLimit)
                parts.Add($"Потолок до {altitudePermit.upperLimitMeters:F0} м");

            if (commRangeCoversScene)
                parts.Add("Рация: вся сцена (~120 км)");
            else if (commRangeMultiplier > 1.01f)
                parts.Add($"Рация ×{commRangeMultiplier:0.#} ({400f * commRangeMultiplier:F0} м)");

            if (cargoSlotsBonus > 0)
                parts.Add($"Трюм +{cargoSlotsBonus} сл.");
            if (cargoWeightBonus > 0f)
                parts.Add($"Вес +{cargoWeightBonus:F0} кг");
            if (cargoVolumeBonus > 0f)
                parts.Add($"Объём +{cargoVolumeBonus:F0} м³");
            if (Mathf.Abs(cargoPenaltyReduction) > 0.001f)
                parts.Add($"Штраф массы {(cargoPenaltyReduction < 0f ? "" : "+")}{cargoPenaltyReduction * 100f:F0}%");

            if (compatibleClasses != null && compatibleClasses.Count > 0 && compatibleClasses.Count < 4)
                parts.Add($"Класс: {string.Join("/", compatibleClasses)}");

            if (parts.Count == 0 && !string.IsNullOrEmpty(description))
                return description;

            return parts.Count > 0 ? string.Join(" · ", parts) : "Штатный узел";
        }

        private static string FormatMultiplier(float mult)
        {
            float pct = (mult - 1f) * 100f;
            return $"{(pct >= 0f ? "+" : "")}{pct:F0}%";
        }
    }
}
