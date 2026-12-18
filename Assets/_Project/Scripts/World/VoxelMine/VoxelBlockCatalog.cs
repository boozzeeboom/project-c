using System;
using System.Collections.Generic;
using UnityEngine;
using ProjectC.Items;

namespace ProjectC.World.VoxelMine
{
    // Запись каталога блока: чем копается, что падает (T-VOX02, план v2 §2.3/§4.3).
    // ItemId НЕ хардкодим в логике: DropItemName резолвится через ItemRegistry
    // (TryGetIdByName), DropItemIdHint — сверенная по реестру подсказка на случай,
    // если имя в проекте пустое/другое. Расхождение ловится на спайке каталога.
    [Serializable]
    public sealed class VoxelBlockEntry
    {
        public VoxelBlockId Block;
        [Tooltip("itemName предмета дропа в ItemRegistry (пусто = только hint).")]
        public string DropItemName = "";
        [Tooltip("Подсказка itemId дропа (сверено с ItemRegistry 2026-12-14).")]
        public int DropItemIdHint;
        public int DropQuantity = 1;

        [Tooltip("Строгий инструмент: itemName. Пусто = без инструмента (множитель — у потребителя).")]
        public string RequiredToolItemName = "";
        public int RequiredToolItemIdHint;

        [Tooltip("Базовое время копки с инструментом, секунды (темп довершает сервер).")]
        public float SecondsToMine = 2f;
    }

    // Каталог блоков шахты (SO). Пустой ассет при создании заполняется дефолтами v1.
    [CreateAssetMenu(menuName = "ProjectC/World/Voxel Block Catalog", fileName = "VoxelBlockCatalog")]
    public sealed class VoxelBlockCatalog : ScriptableObject
    {
        [SerializeField] private List<VoxelBlockEntry> _entries = new List<VoxelBlockEntry>();

        private static ItemRegistry _registryCache;
        private static bool _registryLoadTried;

        public IReadOnlyList<VoxelBlockEntry> Entries
        {
            get { return _entries; }
        }

        private void OnEnable()
        {
            if (_entries == null || _entries.Count == 0)
            {
                _entries = CreateDefaultEntries();
            }
        }

        public VoxelBlockEntry Find(VoxelBlockId block)
        {
            if (_entries == null)
            {
                return null;
            }

            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Block == block)
                {
                    return _entries[i];
                }
            }

            return null;
        }

        // Резолв дропа через реестр по имени, иначе hint. 0 = дропа нет.
        public int ResolveDropItemId(VoxelBlockEntry entry)
        {
            if (entry == null)
            {
                return 0;
            }

            return ResolveItemId(entry.DropItemName, entry.DropItemIdHint);
        }

        // T-VOX20: тип предмета дропа из ItemData реестра (как ResultItemType у нодов):
        // Raw Antigrav иначе оседал в слое Resources.
        public ItemType ResolveDropItemType(int itemId)
        {
            ItemRegistry registry = LoadRegistry();
            ItemData data;
            if (registry != null && registry.TryGetItem(itemId, out data) && data != null)
            {
                return data.itemType;
            }

            return ItemType.Resources;
        }

        public int ResolveRequiredToolItemId(VoxelBlockEntry entry)
        {
            if (entry == null)
            {
                return 0;
            }

            return ResolveItemId(entry.RequiredToolItemName, entry.RequiredToolItemIdHint);
        }

        public static int ResolveItemId(string itemName, int hintId)
        {
            ItemRegistry registry = LoadRegistry();
            int id;
            if (registry != null && !string.IsNullOrEmpty(itemName) && registry.TryGetIdByName(itemName, out id) && id > 0)
            {
                return id;
            }

            return hintId;
        }

        private static ItemRegistry LoadRegistry()
        {
            if (_registryLoadTried)
            {
                return _registryCache;
            }

            _registryLoadTried = true;
            // Тот же путь, что у ItemRegistry.asset в Resources (см. InventoryWorld загрузку).
            _registryCache = Resources.Load<ItemRegistry>("Items/Data/ItemRegistry");
            return _registryCache;
        }

        // Дефолты v1: дропы — Ore-семейство (не слитки нодов у Миры, Q16 плана v2);
        // руды — строго кирка; Камень — без инструмента, дроп Stone x1 (T-VOX10m, Q3 пересмотрен владельцем).
        // itemId сверены с ItemRegistry.asset аудитом 2026-12-14 (Pickaxe 2164, Teak Beam 1087).
        public static List<VoxelBlockEntry> CreateDefaultEntries()
        {
            const int pickaxe = 2164;
            List<VoxelBlockEntry> list = new List<VoxelBlockEntry>();
            // T-VOX10m: камень дропает собственный предмет Stone (id 2954, заведён в ItemRegistry) —
            // решение владельца после плейтеста; Q3 v1 «без дропа» отменён.
            list.Add(new VoxelBlockEntry { Block = VoxelBlockId.Stone, DropItemName = "Камень", DropItemIdHint = 2954, DropQuantity = 1, SecondsToMine = 1.2f });
            list.Add(Ore(VoxelBlockId.IronOre, "Железная руда", 2288, 2.8f, pickaxe));
            list.Add(Ore(VoxelBlockId.CopperOre, "Медная руда", 2274, 2.6f, pickaxe));
            list.Add(Ore(VoxelBlockId.TinOre, "", 2291, 2.6f, pickaxe));
            // T-VOX30: уголь дропает «Углеродную руду» (id 2577, 12 CR), а не «Углеродный блок руды»
            // (id 2599, 180 CR) — прежний hint был ошибочной подсказкой (×15 к цене).
            list.Add(Ore(VoxelBlockId.CoalOre, "Углеродная руда", 2577, 2.2f, pickaxe));
            list.Add(Ore(VoxelBlockId.LeadOre, "", 2290, 2.6f, pickaxe));
            list.Add(Ore(VoxelBlockId.SilverOre, "", 2573, 2.6f, pickaxe));
            list.Add(Ore(VoxelBlockId.GoldOre, "", 2575, 2.8f, pickaxe));
            list.Add(Ore(VoxelBlockId.AntigravOre, "", 1053, 3.4f, pickaxe));
            list.Add(Ore(VoxelBlockId.CrystalOre, "", 1046, 2.6f, pickaxe));
            list.Add(Ore(VoxelBlockId.AluminiumOre, "", 2272, 2.6f, pickaxe));
            list.Add(Ore(VoxelBlockId.TungstenOre, "", 2587, 2.8f, pickaxe));
            list.Add(Ore(VoxelBlockId.SiliconOre, "", 2583, 2.6f, pickaxe));
            // Балка: копка без возврата предмета (Q13 плана v2).
            list.Add(new VoxelBlockEntry { Block = VoxelBlockId.SupportBeam, DropItemIdHint = 0, SecondsToMine = 0.8f });
            return list;
        }

        private static VoxelBlockEntry Ore(VoxelBlockId block, string dropName, int dropHint, float seconds, int toolHint)
        {
            return new VoxelBlockEntry
            {
                Block = block,
                DropItemName = dropName,
                DropItemIdHint = dropHint,
                DropQuantity = 1,
                RequiredToolItemName = "",
                RequiredToolItemIdHint = toolHint,
                SecondsToMine = seconds,
            };
        }
    }
}
