// =====================================================================================
// RecipeData.cs — конфигурация рецепта крафта (Project C: The Clouds, Crafting)
// =====================================================================================
// Документация:
//   • docs/Crafting_system/00_OVERVIEW.md
//   • docs/Crafting_system/10_DESIGN.md §2.2
//   • docs/Crafting_system/ROADMAP.md T-C01
//
// Назначение: ScriptableObject с параметрами одного рецепта.
//   - displayName, icon, description — для UI
//   - ingredients: что нужно положить в буфер (ItemData + quantity)
//   - outputs: что выдаётся (ItemData + quantity XOR ShipKeyBinding)
//   - craftSeconds: базовое время крафта (умножается на station.craftSpeedMultiplier)
//   - requiredSkillLevel: задел на Phase 2 (0 = нет требования в MVP)
//
// Рецепты НЕ содержат стоимость в кредитах — это чисто ресурсный крафт.
// Для валютных затрат — отдельный бизнес-флоу (не в MVP).
//
// MVP-граница (T-C01):
//   - Один output за рецепт (список — задел на многовыходные рецепты Phase 2)
//   - ShipKeyBinding — для рецептов-кораблей (в MVP: только ItemData)
//   - Skill gate — не проверяется в MVP (int = 0 на SO, код не использует)
// =====================================================================================

using UnityEngine;
using ProjectC.Items;

namespace ProjectC.Crafting
{
    /// <summary>Категория рецепта для UI-фильтра.</summary>
    public enum RecipeCategory
    {
        Module = 0,
        Consumable = 1,
        Ship = 2,
        Material = 3,
        Misc = 4,
        Weapon = 5,
        Armor = 6,
        Gadget = 7,
        Companion = 8,
    }

    /// <summary>Навык для Phase 2 skill gate (MVP: не проверяется).</summary>
    public enum SkillType
    {
        None = 0,
        Engineering = 1,
        Piloting = 2,
        Trading = 3,
        Combat = 4,
    }

    /// <summary>
    /// T-KNOWLEDGE-V3: способ открытия знания о рецепте.
    /// None = всегда виден (включая все старые ассеты с value=0 — backward compat).
    /// Blueprint = скрыт, открывается чертежом/предметом.
    /// </summary>
    public enum RecipeKnowledgeUnlockType : byte
    {
        None = 0,        // всегда виден (backward compat: старые ассеты со значением 0)
        Blueprint = 1,   // скрыт, открывается чертежом/предметом
        NpcTeach = 2,    // скрыт, открывается обучением у NPC
        QuestReward = 3, // скрыт, открывается наградой квеста
        Station = 4,     // скрыт, открывается первым использованием станции
    }

    /// <summary>Один ингредиент рецепта (что и сколько нужно положить в буфер).</summary>
    [System.Serializable]
    public struct RecipeIngredient
    {
        [Tooltip("Какой предмет нужен.")]
        public ItemData item;

        [Tooltip("Сколько штук.")]
        public int quantity;

        // T-GT01 (§9): ИЛИ-слоты. Любой предмет из {item} ∪ alternatives засчитывается в quantity.
        // null/пусто = старое поведение (только item). Старые ассеты без поля десериализуются как null.
        [Tooltip("Альтернативные предметы этого слота (ИЛИ): любой из item + alternatives подходит.")]
        public ItemData[] alternatives;
    }

    /// <summary>Один output рецепта (что выдаётся после крафта).</summary>
    [System.Serializable]
    public struct RecipeOutput
    {
        [Tooltip("Обычный предмет выдачи. Если null — рецепт-корабль (Phase 2).")]
        public ItemData item;

        [Tooltip("Сколько штук выдаётся.")]
        public int quantity;
    }

    [CreateAssetMenu(menuName = "Project C/Crafting/Recipe", fileName = "CraftingRecipe_", order = 10)]
    public class RecipeData : ScriptableObject
    {
        [Header("Identity")]
        [Tooltip("Имя рецепта, показываемое в списке крафта и в окне станции.")]
        [SerializeField] private string _displayName;

        [Tooltip("Иконка рецепта (спрайт, 64x64).")]
        [SerializeField] private Sprite _icon;

        [Tooltip("Описание: что получается, из чего, для чего используется.")]
        [TextArea] [SerializeField] private string _description;

        [Tooltip("Категория рецепта для UI-фильтра / сортировки.")]
        [SerializeField] private RecipeCategory _category = RecipeCategory.Material;

        [Header("Inputs (ingredients)")]
        [Tooltip("Что нужно положить в буфер станции. Дубликаты НЕ допускаются (OnValidate).")]
        [SerializeField] private RecipeIngredient[] _ingredients;

        [Header("Outputs")]
        [Tooltip("Что выдаётся по завершению крафта. MVP: 1 элемент. Список — для будущих многовыходных рецептов.")]
        [SerializeField] private RecipeOutput[] _outputs;

        [Header("Timing")]
        [Tooltip("Сколько секунд серверного времени нужно для крафта. Умножается на station.craftSpeedMultiplier.")]
        [Min(1f)] [SerializeField] private float _craftSeconds = 600f;

        [Header("Identity (V3)")]
        [Tooltip("Стабильный строковый id рецепта (например 'recipe_health_potion'). Обязателен для knowledge-системы.")]
        [SerializeField] private string _recipeId = "";

        [Header("Knowledge Unlock (T-KNOWLEDGE-V3)")]
        [Tooltip("Как игрок узнаёт о рецепте. По умолчанию все рецепты закрыты (NpcTeach/Blueprint/QuestReward/Station) до получения знания.")]
        [SerializeField] private RecipeKnowledgeUnlockType _knowledgeUnlockType = RecipeKnowledgeUnlockType.NpcTeach;

        [Tooltip("ID источника: предмет / NPC / квест / станция.")]
        [SerializeField] private string _knowledgeUnlockId = "";

        [Tooltip("Подсказка 'как узнать' для UI.")]
        [SerializeField] private string _knowledgeUnlockDescription = "";

        [Tooltip("Опциональный предмет-источник знания: при подборе или получении этого предмета в инвентарь игрок открывает знание рецепта.")]
        [SerializeField] private ItemData _knowledgeUnlockItem;

        [Header("Intelligence & Mastery (T-CRAFT-REV01)")]
        [Tooltip("Минимальный тир Интеллекта (INT Tier 0..10), необходимый для крафта по этому рецепту. 0 = доступен при любом INT после открытия знания.")]
        [Min(0)] [SerializeField] private int _requiredIntelligenceTier = 0;

        [Tooltip("Дополнительный бонус XP Интеллекта при создании предмета (0 = базовый из ExperienceConfig).")]
        [Min(0f)] [SerializeField] private float _customIntXpReward = 0f;

        [Header("Skill Gate (Phase 2)")]
        [Tooltip("MVP: 0 = нет требования. Phase 2: минимальный уровень навыка для крафта.")]
        [Min(0)] [SerializeField] private int _requiredSkillLevel = 0;

        [Tooltip("Какой навык нужен (Phase 2). MVP: None = не проверяется.")]
        [SerializeField] private SkillType _requiredSkill = SkillType.None;

        // ---------- Server-resolved item ids (кеш, выставляется при старте) ----------
        private int[] _ingredientItemIds;
        private int[] _outputItemIds;
        // T-GT01: id альтернатив по слотам (параллельно _ingredients); null = альтернатив нет
        private int[][] _ingredientAlternativeItemIds;

        // ---------- Публичный API ----------

        public string DisplayName => _displayName;
        public Sprite Icon => _icon;
        public string Description => _description;
        public RecipeCategory Category => _category;
        public RecipeIngredient[] Ingredients => _ingredients;
        public RecipeOutput[] Outputs => _outputs;
        public float CraftSeconds => _craftSeconds;
        public int RequiredSkillLevel => _requiredSkillLevel;
        public SkillType RequiredSkill => _requiredSkill;

        public string RecipeId => _recipeId;
        public RecipeKnowledgeUnlockType KnowledgeUnlockType => _knowledgeUnlockType;
        public string KnowledgeUnlockId => _knowledgeUnlockId;
        public string KnowledgeUnlockDescription => _knowledgeUnlockDescription;
        public ItemData KnowledgeUnlockItem => _knowledgeUnlockItem;
        public int RequiredIntelligenceTier => _requiredIntelligenceTier;
        public float CustomIntXpReward => _customIntXpReward;

        public int[] IngredientItemIds => _ingredientItemIds;
        public int[] OutputItemIds => _outputItemIds;
        /// <summary>T-GT01: резолвнутые id альтернатив слота (null если альтернатив нет).</summary>
        public int[][] IngredientAlternativeItemIds => _ingredientAlternativeItemIds;

        /// <summary>
        /// Резолвит ItemData -> int id через InventoryWorld.
        /// Вызывается на сервере при регистрации рецепта (CraftingWorld.RegisterRecipe).
        /// На клиенте не нужен.
        /// </summary>
        public void ResolveItemIds()
        {
            if (InventoryWorld.Instance == null)
            {
                Debug.LogWarning("[RecipeData] ResolveItemIds: InventoryWorld.Instance == null. Id останутся null.");
                return;
            }

            if (_ingredients != null)
            {
                _ingredientItemIds = new int[_ingredients.Length];
                _ingredientAlternativeItemIds = new int[_ingredients.Length][];
                for (int i = 0; i < _ingredients.Length; i++)
                {
                    _ingredientItemIds[i] = _ingredients[i].item != null
                        ? InventoryWorld.Instance.GetOrRegisterItemId(_ingredients[i].item)
                        : -1;
                    // T-GT01: альтернативы слота регистрируем тем же реестром
                    var alts = _ingredients[i].alternatives;
                    if (alts != null && alts.Length > 0)
                    {
                        var altIds = new int[alts.Length];
                        for (int j = 0; j < alts.Length; j++)
                            altIds[j] = alts[j] != null ? InventoryWorld.Instance.GetOrRegisterItemId(alts[j]) : -1;
                        _ingredientAlternativeItemIds[i] = altIds;
                    }
                    else
                    {
                        _ingredientAlternativeItemIds[i] = null;
                    }
                }
            }

            if (_outputs != null)
            {
                _outputItemIds = new int[_outputs.Length];
                for (int i = 0; i < _outputs.Length; i++)
                {
                    _outputItemIds[i] = _outputs[i].item != null
                        ? InventoryWorld.Instance.GetOrRegisterItemId(_outputs[i].item)
                        : -1;
                }
            }
        }

#if UNITY_EDITOR
        public void ConfigureForEditor(
            string recipeId,
            string displayName,
            string description,
            Sprite icon,
            RecipeCategory category,
            RecipeIngredient[] ingredients,
            RecipeOutput[] outputs,
            float craftSeconds,
            RecipeKnowledgeUnlockType unlockType,
            string unlockId,
            string unlockDescription,
            int requiredIntTier = 0,
            ItemData unlockItem = null,
            float customIntXp = 0f)
        {
            _recipeId = recipeId;
            _displayName = displayName;
            _description = description;
            _icon = icon;
            _category = category;
            _ingredients = ingredients;
            _outputs = outputs;
            _craftSeconds = Mathf.Max(1f, craftSeconds);
            _knowledgeUnlockType = unlockType;
            _knowledgeUnlockId = unlockId ?? "";
            _knowledgeUnlockDescription = unlockDescription ?? "";
            _requiredIntelligenceTier = Mathf.Max(0, requiredIntTier);
            _knowledgeUnlockItem = unlockItem;
            _customIntXpReward = Mathf.Max(0f, customIntXp);
            _ingredientItemIds = null;
            _outputItemIds = null;
            _ingredientAlternativeItemIds = null;
        }

        private void OnValidate()
        {
            if (_outputs == null || _outputs.Length == 0)
                Debug.LogWarning("[RecipeData] " + name + ": нет outputs. Рецепт не будет работать.");

            if (_ingredients == null || _ingredients.Length == 0)
                Debug.LogWarning("[RecipeData] " + name + ": нет ingredients. Рецепт не имеет затрат.");

            // Проверка дубликатов ingredients по itemName
            if (_ingredients != null && _ingredients.Length > 1)
            {
                for (int i = 0; i < _ingredients.Length; i++)
                {
                    if (_ingredients[i].item == null) continue;
                    for (int j = i + 1; j < _ingredients.Length; j++)
                    {
                        if (_ingredients[j].item == null) continue;
                        if (_ingredients[i].item.itemName == _ingredients[j].item.itemName)
                        {
                            Debug.LogWarning("[RecipeData] " + name + ": дубликат ingredient '"
                                + _ingredients[i].item.itemName + "' на позициях " + i + " и " + j);
                        }
                    }
                }
            }

            if (string.IsNullOrEmpty(_recipeId))
                Debug.LogWarning("[RecipeData] " + name + ": recipeId пуст. Knowledge-система не сможет идентифицировать рецепт.");

            // T-GT01: жёсткий лимит репликации (FixedString64Bytes = 61 байт UTF-8 в CraftingStation)
            if (!string.IsNullOrEmpty(_recipeId) && System.Text.Encoding.UTF8.GetByteCount(_recipeId) > 61)
                Debug.LogWarning("[RecipeData] " + name + ": recipeId '" + _recipeId + "' длиннее 61 байта UTF-8 — не зарегистрируется (FixedString64).");

            // Сбрасываем кеш id — пере-ResolveItemIds будет на сервере
            _ingredientItemIds = null;
            _outputItemIds = null;
            _ingredientAlternativeItemIds = null;
        }
#endif
    }
}
