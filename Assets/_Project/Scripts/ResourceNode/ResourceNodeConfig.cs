// =====================================================================================
// ResourceNodeConfig.cs — конфигурация узла сбора (Project C: The Clouds, ResourceNode)
// =====================================================================================
// Документация:
//   • docs/Mining/00_OVERVIEW.md
//   • docs/Mining/10_DESIGN.md §1.1
//   • docs/Mining/ROADMAP.md T-G01
//
// Назначение: ScriptableObject с параметрами одного типа ресурсного узла.
//   - что выпадает (_resultItem, _resultItemType)
//   - какой инструмент нужен (_requiredTool) — null = без требований
//   - время сбора (_gatherSeconds), кол-во попыток (_maxHarvests), перезарядка (_cooldownSeconds)
//   - параметры анимации (scale-pulse + emissive, паттерн LockBox)
//
// Поведение:
//   - ResolveItemIds() вызывается на сервере в OnNetworkSpawn (через MetaRequirementRegistry
//     parent-компонент) и на клиенте для UI-строки (itemName, icon).
//   - ResultItemId / RequiredToolId — кешированные int id в InventoryWorld (после resolve).
//
// MVP-граница (T-G01):
//   - Один предмет за сбор (1 шт). Random yield (1-3) — post-MVP.
//   - _requiredTool — только проверка наличия. Tool durability — post-MVP.
// =====================================================================================

using UnityEngine;
using ProjectC.Items;
using ProjectC.Audio;

namespace ProjectC.ResourceNode
{
    /// <summary>
    /// Категория сбора. Определяет подтип действия на узле — нужно для будущей
    /// (T-G09+) разводки анимаций игрока (mining swing / lambering chop / gathering pull).
    /// T-G08: enum + инспектор; анимации подвешиваются отдельным тикетом.
    /// </summary>
    public enum GatherType : byte
    {
        /// <summary>Добыча руды/кристаллов киркой. (default для обратной совместимости со старыми .asset'ами.)</summary>
        Mining = 0,
        /// <summary>Рубка дерева топором.</summary>
        Lambering = 1,
        /// <summary>Сбор трав/ягод руками.</summary>
        Gathering = 2,
    }

    [CreateAssetMenu(fileName = "ResourceNode_", menuName = "Project C/Resource Node Config", order = 2)]
    public class ResourceNodeConfig : ScriptableObject
    {
        [Header("Gather Type")]
        [Tooltip("Категория сбора (Mining / Lambering / Gathering). " +
                 "Определяет подтип действия — для будущей (T-G09+) разводки анимаций игрока " +
                 "на разные blend-клипы по типу узла. Сейчас (T-G08) только enum, анимации подключаются отдельно.")]
        [SerializeField] private GatherType _gatherType = GatherType.Mining;

        [Header("Result")]
        [Tooltip("Предмет, который игрок получает после сбора (ItemData SO).")]
        [SerializeField] private ItemData _resultItem;

        [Tooltip("Тип предмета (enum ItemType). Используется InventoryWorld при добавлении в инвентарь. " +
                 "Если задан _resultItem — берётся из него, иначе это поле.")]
        [SerializeField] private ItemType _resultItemType = ItemType.Resources;

        [Header("Tool (optional)")]
        [Tooltip("Профильный инструмент для этого узла (например, Pickaxe или Carpenter's Axe). " +
                 "Если _requireToolStrictly=true — обязателен для начала добычи. " +
                 "Если _requireToolStrictly=false — добывать можно и без него, но наличие инструмента в инвентаре ускоряет добычу и даёт шанс бонусного выхода.")]
        [SerializeField] private ItemData _requiredTool;

        [Tooltip("Если true — без _requiredTool в инвентаре начать сбор нельзя. " +
                 "Если false — инструмент не блокирует сбор, но даёт бонус скорости (_toolSpeedMultiplier) и шанс +1 ресурса.")]
        [SerializeField] private bool _requireToolStrictly = false;

        [Tooltip("Множитель скорости добычи при наличии профильного инструмента (_requiredTool) в инвентаре.")]
        [SerializeField] [Range(1f, 3f)] private float _toolSpeedMultiplier = 1.35f;

        [Tooltip("Дополнительный шанс (0..1) получить +1 единицу ресурса при наличии профильного инструмента.")]
        [SerializeField] [Range(0f, 1f)] private float _toolBonusYieldChance = 0.25f;

        [Header("Yield & Progression")]
        [Tooltip("Минимальное количество единиц ресурса за один успешный цикл сбора.")]
        [SerializeField] [Min(1)] private int _minYield = 1;

        [Tooltip("Максимальное количество единиц ресурса за один успешный цикл сбора.")]
        [SerializeField] [Min(1)] private int _maxYield = 1;

        [Tooltip("Шанс (0..1) получить +1 бонусную единицу ресурса за каждое очко Силы (STR) сверх базовых 10.")]
        [SerializeField] [Range(0f, 0.2f)] private float _strBonusYieldChancePerPoint = 0.015f;

        [Header("Gather Timing")]
        [Tooltip("Сколько секунд идёт сбор одной единицы ресурса.")]
        [SerializeField] [Min(0.1f)] private float _gatherSeconds = 3f;

        [Tooltip("Сколько раз подряд можно собрать с узла до истощения. После — cooldown.")]
        [SerializeField] [Min(1)] private int _maxHarvests = 5;

        [Tooltip("Сколько секунд узел нельзя собирать после истощения. После — Idle (можно собирать).")]
        [SerializeField] [Min(0f)] private float _cooldownSeconds = 60f;

        [Tooltip("Максимальная дистанция игрока до узла при нажатии F. Внутри этой дистанции " +
                 "F-key начинает сбор, дальше — игнорируется.")]
        [SerializeField] [Min(0.5f)] private float _gatherRange = 3f;

        [Header("UI / Display")]
        [Tooltip("Имя узла, показываемое в тосте. Если пусто — берётся _resultItem.itemName.")]
        [SerializeField] private string _nodeDisplayName = "";

        [Header("Audio")]
        [Tooltip("Набор звуков удара для этого узла (материал: руда/дерево/кристалл/антигравий). " +
                 "Клипы берутся из Resources/Audio/Gather (группировка по именам).")]
        [SerializeField] private GatherSfxKind _sfxKind = GatherSfxKind.OreHeavy;

        [Header("Gather Animation (client, паттерн LockBox)")]
        [Tooltip("Амплитуда пульсации scale во время сбора (0 = без анимации, 0.15 = ±15%).")]
        [SerializeField] [Range(0f, 0.5f)] private float _animScaleAmplitude = 0.15f;

        [Tooltip("Период пульсации scale в секундах. 0.4 = 2.5 цикла/сек.")]
        [SerializeField] [Range(0.1f, 1.5f)] private float _animPulsePeriod = 0.4f;

        [Tooltip("Длительность анимации появления/исчезания (scale 0→1 или 1→0) в секундах.")]
        [SerializeField] [Range(0.1f, 1.5f)] private float _animHiddenDuration = 0.3f;

        [Header("Emissive Colors (client animation)")]
        [Tooltip("Цвет emission материала в покое (Idle).")]
        [SerializeField] private Color _animIdleEmission = new Color(0.05f, 0.05f, 0.1f);

        [Tooltip("Цвет emission при сборе (Occupied) — к которому пульсирует анимация.")]
        [SerializeField] private Color _animGatherEmission = new Color(0.3f, 1.5f, 0.3f);

        // === Server-resolved item ids (кеш, выставляется в OnNetworkSpawn) ===
        private int _resultItemId = -1;
        private int _requiredToolId = -1;

        // === Публичный API ===

        /// <summary>Категория сбора. T-G08: enum-only, анимации подключаются отдельным тикетом (T-G09+).</summary>
        public GatherType GatherType => _gatherType;

        public ItemData ResultItem => _resultItem;
        public ItemData RequiredTool => _requiredTool;
        public string RequiredToolDisplayName
        {
            get
            {
                if (_requiredTool == null) return "";
                string raw = !string.IsNullOrEmpty(_requiredTool.itemName) ? _requiredTool.itemName : _requiredTool.name;
                return raw switch
                {
                    "Pickaxe" => "Кирка рудокопа",
                    "Carpenter's Axe" => "Плотницкий топор",
                    "Geological Hammer" => "Геологический молоток",
                    _ => raw
                };
            }
        }
        public bool RequireToolStrictly => _requireToolStrictly;
        public float ToolSpeedMultiplier => Mathf.Max(1f, _toolSpeedMultiplier);
        public float ToolBonusYieldChance => Mathf.Clamp01(_toolBonusYieldChance);
        public int MinYield => Mathf.Max(1, _minYield);
        public int MaxYield => Mathf.Max(MinYield, _maxYield);
        public float StrBonusYieldChancePerPoint => Mathf.Clamp(_strBonusYieldChancePerPoint, 0f, 0.2f);
        public ItemType ResultItemType =>
            _resultItem != null ? _resultItem.itemType : _resultItemType;
        public float GatherSeconds => _gatherSeconds;
        public int MaxHarvests => _maxHarvests;
        public float CooldownSeconds => _cooldownSeconds;
        public float GatherRange => _gatherRange;
        public GatherSfxKind SfxKind => _sfxKind;

        public string NodeDisplayName =>
            !string.IsNullOrEmpty(_nodeDisplayName)
                ? _nodeDisplayName
                : _resultItem != null ? _resultItem.itemName : "Ресурс";

        public float AnimScaleAmplitude => _animScaleAmplitude;
        public float AnimPulsePeriod => _animPulsePeriod;
        public float AnimHiddenDuration => _animHiddenDuration;
        public Color AnimIdleEmission => _animIdleEmission;
        public Color AnimGatherEmission => _animGatherEmission;

        public int ResultItemId => _resultItemId;
        public int RequiredToolId => _requiredToolId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticDomainState()
        {
            var configs = Resources.FindObjectsOfTypeAll<ResourceNodeConfig>();
            for (int i = 0; i < configs.Length; i++)
            {
                if (configs[i] != null)
                {
                    configs[i]._resultItemId = -1;
                    configs[i]._requiredToolId = -1;
                }
            }
        }

        /// <summary>
        /// Резолвит ItemData → int id через InventoryWorld. Вызывается на сервере в
        /// ResourceNode.OnNetworkSpawn (после MetaRequirement). На клиенте не нужен.
        /// </summary>
        public void ResolveItemIds()
        {
            var inv = InventoryWorld.Instance;
            if (inv == null)
            {
                Debug.LogWarning("[ResourceNodeConfig] ResolveItemIds: InventoryWorld.Instance == null. " +
                                 "Id останутся -1. ResourceNode будет deny при попытке сбора.");
                return;
            }

            if (_resultItem == null)
            {
                Debug.LogWarning($"[ResourceNodeConfig] {name}: _resultItem == null! После импорта ItemData удалены/пересозданы. " +
                    "Переназначьте _resultItem в инспекторе на новый ItemData из Resources/Items/.");
                _resultItemId = -1;
            }
            else
            {
                _resultItemId = inv.GetOrRegisterItemId(_resultItem);
                if (ProjectC.Core.ProjectLog.Verbose)
                    Debug.Log($"[ResourceNodeConfig] {name}: resolved _resultItem='{_resultItem.itemName}' -> id={_resultItemId}");
            }

            if (_requiredTool == null)
            {
                _requiredToolId = -1;
            }
            else
            {
                _requiredToolId = inv.GetOrRegisterItemId(_requiredTool);
                if (ProjectC.Core.ProjectLog.Verbose)
                    Debug.Log($"[ResourceNodeConfig] {name}: resolved _requiredTool='{_requiredTool.itemName}' -> id={_requiredToolId}");
            }
        }

#if UNITY_EDITOR
        public void ConfigureForEditor(
            GatherType gatherType,
            ItemData resultItem,
            ItemData requiredTool,
            bool requireToolStrictly,
            float gatherSeconds,
            int maxHarvests,
            float cooldownSeconds,
            float gatherRange,
            string displayName,
            int minYield = 1,
            int maxYield = 1,
            float toolSpeedMult = 1.35f,
            float toolBonusChance = 0.25f,
            Color? idleEmission = null,
            Color? gatherEmission = null,
            GatherSfxKind sfxKind = GatherSfxKind.OreHeavy)
        {
            _gatherType = gatherType;
            _resultItem = resultItem;
            _resultItemType = resultItem != null ? resultItem.itemType : ItemType.Resources;
            _requiredTool = requiredTool;
            _requireToolStrictly = requireToolStrictly;
            _toolSpeedMultiplier = Mathf.Max(1f, toolSpeedMult);
            _toolBonusYieldChance = Mathf.Clamp01(toolBonusChance);
            _minYield = Mathf.Max(1, minYield);
            _maxYield = Mathf.Max(_minYield, maxYield);
            _gatherSeconds = Mathf.Max(0.1f, gatherSeconds);
            _maxHarvests = Mathf.Max(1, maxHarvests);
            _cooldownSeconds = Mathf.Max(0f, cooldownSeconds);
            _gatherRange = Mathf.Max(0.5f, gatherRange);
            _nodeDisplayName = displayName ?? "";
            _sfxKind = sfxKind;
            if (idleEmission.HasValue) _animIdleEmission = idleEmission.Value;
            if (gatherEmission.HasValue) _animGatherEmission = gatherEmission.Value;
            _resultItemId = -1;
            _requiredToolId = -1;
        }

        private void OnValidate()
        {
            if (_maxYield < _minYield) _maxYield = _minYield;
            // Если пользователь в Editor поменял _resultItem/_requiredTool — сбрасываем кеш id.
            // ResolveItemIds() будет вызван на сервере при следующем OnNetworkSpawn.
            // В editor-режиме мы не можем знать их int id до запуска, поэтому просто warn.
            if (_resultItemId > 0 && _resultItem == null)
            {
                Debug.LogWarning("[ResourceNodeConfig] " + name + ": _resultItem был null, но _resultItemId > 0. " +
                                 "Скоуп-копия старого _resultItem, пере-ResolveItemIds на сервере при следующем OnNetworkSpawn.");
            }
        }
#endif
    }
}
