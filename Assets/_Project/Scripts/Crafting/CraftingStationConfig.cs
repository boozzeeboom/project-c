// =====================================================================================
// CraftingStationConfig.cs — конфигурация станции крафта (Project C: The Clouds, Crafting)
// =====================================================================================
// Документация:
//   • docs/Crafting_system/00_OVERVIEW.md
//   • docs/Crafting_system/10_DESIGN.md §2.1
//   • docs/Crafting_system/ROADMAP.md T-C01
//
// Назначение: ScriptableObject с параметрами одной станции крафта.
//   - displayName, icon, description — для UI
//   - stationType — категория станции (Shipyard / CraftingTable / ...)
//   - allowedRecipes — какие рецепты доступны на этой станции
//   - craftSpeedMultiplier — множитель времени крафта
//   - maxConcurrentJobs — сколько одновременных заказов (MVP: 1)
//   - interactRadius — дистанция взаимодействия (IInteractable)
//
// Станция НЕ хранит runtime-состояние — это статическая конфигурация.
// Runtime-состояние на CraftingStation (NetworkBehaviour) + CraftingWorld (POCO).
// =====================================================================================

using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.Crafting
{
    /// <summary>Тип станции крафта. Влияет на визуал + фильтр UI.</summary>
    public enum StationType
    {
        CraftingTable = 0,
        Shipyard = 1,
        Forge = 2,
        Loom = 3,
        Alchemy = 4,  // Phase 2+
        CompanionBench = 5,
        // T-GT01: GT-машины (append-only! вставка/перестановка сломает сериализацию ассетов)
        Crusher = 6,
        Smelter = 7,
        FormingPress = 8,
        Lathe = 9,
        Wiremill = 10,
        Assembler = 11,
        ChemicalReactor = 12, // T-GT01 batch4: химия (бутыли 1000мл)
    }

    [CreateAssetMenu(menuName = "Project C/Crafting/Station Config", fileName = "CraftingStation_", order = 10)]
    public class CraftingStationConfig : ScriptableObject
    {
        [Header("Identity")]
        [Tooltip("Имя станции, показываемое в UI при взаимодействии (Title окна).")]
        [SerializeField] private string _displayName;

        [Tooltip("Иконка станции для списка / tooltip.")]
        [SerializeField] private Sprite _icon;

        [Tooltip("Описание назначения станции (для UI).")]
        [TextArea] [SerializeField] private string _description;

        [Tooltip("Тип станции — влияет на какие рецепты предлагать и какой визуал.")]
        [SerializeField] private StationType _stationType = StationType.CraftingTable;

        [Header("Recipes")]
        [Tooltip("Какие рецепты можно крафтить на этой станции. " +
                 "Порядок — UI order. Дубликаты игнорируются.")]
        [SerializeField] private List<RecipeData> _allowedRecipes = new List<RecipeData>();

        [Header("Limits")]
        [Tooltip("Максимум одновременных заказов. MVP: жёстко 1 (range не даёт поднять).")]
        [Range(1, 1)] [SerializeField] private int _maxConcurrentJobs = 1;

        [Header("Timing")]
        [Tooltip("Множитель скорости крафта для этой станции. " +
                 "1.0 = базовая скорость по рецепту. 0.5 = вдвое быстрее.")]
        [Range(0.1f, 10f)] [SerializeField] private float _craftSpeedMultiplier = 1.0f;

        [Header("Interaction")]
        [Tooltip("Дистанция, с которой игрок может взаимодействовать со станцией (F / E). " +
                 "Стандартная: 4 метра (как NetworkChestContainer, ResourceNode).")]
        [Min(0.5f)] [SerializeField] private float _interactRadius = 4f;

        [Header("Audio (T-CRAFT-AUDIO01)")]
        [Tooltip("Звук открытия станции. Если пусто — берётся по типу станции из Resources/Audio/Crafting.")]
        [SerializeField] private AudioClip _openSound;

        [Tooltip("Зацикленный звук рабочего цикла станции. Если пусто — берётся по типу станции из Resources/Audio/Crafting.")]
        [SerializeField] private AudioClip _workLoopSound;

        // === Публичный API ===

        public string DisplayName => _displayName;
        public Sprite Icon => _icon;
        public string Description => _description;
        public StationType StationType => _stationType;
        public IReadOnlyList<RecipeData> AllowedRecipes => _allowedRecipes.AsReadOnly();
        public int MaxConcurrentJobs => _maxConcurrentJobs;
        public float CraftSpeedMultiplier => _craftSpeedMultiplier;
        public float InteractRadius => _interactRadius;
        public AudioClip OpenSound => _openSound;
        public AudioClip WorkLoopSound => _workLoopSound;

#if UNITY_EDITOR
        public void ConfigureForEditor(
            string displayName,
            string description,
            Sprite icon,
            StationType stationType,
            List<RecipeData> allowedRecipes,
            float craftSpeedMultiplier = 1.0f,
            float interactRadius = 4.0f)
        {
            _displayName = displayName;
            _description = description;
            _icon = icon;
            _stationType = stationType;
            _allowedRecipes = allowedRecipes ?? new List<RecipeData>();
            _craftSpeedMultiplier = Mathf.Clamp(craftSpeedMultiplier, 0.1f, 10f);
            _interactRadius = Mathf.Max(0.5f, interactRadius);
        }

        public void ConfigureAudioForEditor(AudioClip openSound, AudioClip workLoopSound)
        {
            _openSound = openSound;
            _workLoopSound = workLoopSound;
        }

        private void OnValidate()
        {
            if (string.IsNullOrEmpty(_displayName))
            {
                Debug.LogWarning("[CraftingStationConfig] " + name + ": displayName не задан.");
            }

            if (_allowedRecipes == null || _allowedRecipes.Count == 0)
            {
                Debug.LogWarning("[CraftingStationConfig] " + name + ": allowedRecipes пуст — станция не сможет ничего крафтить.");
            }
        }
#endif
    }
}
