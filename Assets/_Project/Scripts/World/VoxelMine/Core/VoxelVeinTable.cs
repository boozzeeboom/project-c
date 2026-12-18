using System.Collections.Generic;

namespace ProjectC.World.VoxelMine
{
    // Определение одной рудной жилы (GT-модель, план v2 §2 / 06_GREGTECH_VEINS.md).
    // Чистые данные: Unity-слой в будущем сможет редактировать таблицу ассетом;
    // ядро принимает только эту структуру. defId — стабильная строка, НЕ индекс:
    // ролл жилы хэширует defId, поэтому добавление новой записи не меняет старые.
    public sealed class VeinDefinition
    {
        public string DefId = "";
        public bool Enabled = true;

        // Полоса базовых Y плиты (localY объёма, клампится в playable).
        public int MinY;
        public int MaxY;

        // Шанс на eligible-origin (шаг 32 м, ячейка 16 м). Независимый ролл.
        public float OriginProbability;

        // Выход footprint за края origin-ячейки 16м (GT size, уменьшен под остров), метры.
        public int Size = 8;

        // Базовая плотность плиты: шанс колонки слоя в центре (к краям падает).
        public float Density = 0.5f;

        // Материалы слоёв плиты (Bottom=aY, Between=случайный слой плиты, Top=aY+2).
        public VoxelBlockId Bottom = VoxelBlockId.Stone;
        public VoxelBlockId Between = VoxelBlockId.Stone;
        public VoxelBlockId Top = VoxelBlockId.Stone;

        // Spread: один случайный слой окна [aY-1..aY+3] с плотностью Density*SpreadFactor.
        public VoxelBlockId Spread = VoxelBlockId.Stone;
        public float SpreadFactor = 0.18f;
    }

    // Small-присыпка: одиночные блоки россыпью по ячейке 16×16 в Y-полосе (GT WorldgenOresSmall).
    public sealed class SmallScatter
    {
        public VoxelBlockId Block = VoxelBlockId.Stone;
        public int MinY;
        public int MaxY;

        // Среднее число блоков на ячейку 16×16 (дробное ок; GT amount/2 — ориентир).
        public float AveragePerCell = 4f;
    }

    // Таблица жил мира. Version замораживается в заголовке мира (сейв/журнал):
    // смена таблицы = новый мир, иначе не выкопанные жилы пересоздадутся.
    public sealed class VeinTable
    {
        public int Version = 1;
        public readonly List<VeinDefinition> Veins = new List<VeinDefinition>();
        public readonly List<SmallScatter> Small = new List<SmallScatter>();

        // Bedrock-карман у пола (GT WorldgenOresBedrock, частота пересчитана под остров):
        // ролл на ячейку 16×16; руда выбирается хэшем из PocketOres.
        public float PocketProbability = 0.02f;
        public readonly List<VoxelBlockId> PocketOres = new List<VoxelBlockId>();

        // Таблица v1 из разбора GTNH (06_GREGTECH_VEINS.md §6): 13 определений,
        // где у GT 31 жила — схлопнуты по целевому металлу, Y пересчитан от пола
        // (localY = 2 + gtY*36/128 при объёме 40), веса GT сжаты в pOrigin.
        // Diamond/Redstone/Platinum: Enabled=false (предмета в проекте нет).
        public static VeinTable CreateDefaultV1()
        {
            VeinTable t = new VeinTable();
            t.Version = 1;

            t.Veins.Add(new VeinDefinition
            {
                DefId = "iron", MinY = 5, MaxY = 13, OriginProbability = 0.14f, Size = 12, Density = 0.55f,
                Bottom = VoxelBlockId.IronOre, Between = VoxelBlockId.IronOre, Top = VoxelBlockId.IronOre,
                Spread = VoxelBlockId.CopperOre,
            });
            t.Veins.Add(new VeinDefinition
            {
                DefId = "copper", MinY = 5, MaxY = 30, OriginProbability = 0.13f, Size = 12, Density = 0.5f,
                Bottom = VoxelBlockId.IronOre, Between = VoxelBlockId.IronOre, Top = VoxelBlockId.CopperOre,
                Spread = VoxelBlockId.CopperOre,
            });
            t.Veins.Add(new VeinDefinition
            {
                DefId = "tin_cassiterite", MinY = 13, MaxY = 26, OriginProbability = 0.11f, Size = 12, Density = 0.5f,
                Bottom = VoxelBlockId.TinOre, Between = VoxelBlockId.TungstenOre, Top = VoxelBlockId.TinOre,
                Spread = VoxelBlockId.TinOre,
            });
            t.Veins.Add(new VeinDefinition
            {
                DefId = "coal_carbon", MinY = 16, MaxY = 33, OriginProbability = 0.15f, Size = 14, Density = 0.55f,
                Bottom = VoxelBlockId.CoalOre, Between = VoxelBlockId.CoalOre, Top = VoxelBlockId.CoalOre,
                Spread = VoxelBlockId.CoalOre,
            });
            t.Veins.Add(new VeinDefinition
            {
                DefId = "bauxite_al", MinY = 16, MaxY = 26, OriginProbability = 0.12f, Size = 10, Density = 0.5f,
                Bottom = VoxelBlockId.AluminiumOre, Between = VoxelBlockId.AluminiumOre, Top = VoxelBlockId.AluminiumOre,
                Spread = VoxelBlockId.Stone,
            });
            t.Veins.Add(new VeinDefinition
            {
                DefId = "galena_lead_silver", MinY = 10, MaxY = 18, OriginProbability = 0.10f, Size = 8, Density = 0.45f,
                Bottom = VoxelBlockId.LeadOre, Between = VoxelBlockId.SilverOre, Top = VoxelBlockId.LeadOre,
                Spread = VoxelBlockId.LeadOre,
            });
            t.Veins.Add(new VeinDefinition
            {
                DefId = "gold", MinY = 7, MaxY = 10, OriginProbability = 0.04f, Size = 8, Density = 0.4f,
                Bottom = VoxelBlockId.CopperOre, Between = VoxelBlockId.IronOre, Top = VoxelBlockId.CopperOre,
                Spread = VoxelBlockId.GoldOre, SpreadFactor = 0.25f,
            });
            t.Veins.Add(new VeinDefinition
            {
                DefId = "tungsten", MinY = 7, MaxY = 15, OriginProbability = 0.10f, Size = 8, Density = 0.45f,
                Bottom = VoxelBlockId.TungstenOre, Between = VoxelBlockId.TungstenOre, Top = VoxelBlockId.TungstenOre,
                Spread = VoxelBlockId.Stone,
            });
            // ProjectC-only: Between-слой глубочайшей полосы (в GT эту роль играют
            // Between у diamond/beryllium жил).
            t.Veins.Add(new VeinDefinition
            {
                DefId = "antigrav", MinY = 2, MaxY = 6, OriginProbability = 0.06f, Size = 8, Density = 0.5f,
                Bottom = VoxelBlockId.Stone, Between = VoxelBlockId.AntigravOre, Top = VoxelBlockId.Stone,
                Spread = VoxelBlockId.Stone,
            });
            // Кварц-подтип GT quartz даёт OreSilicon; лазурит-хосты v1 свёрнуты в CrystalOre.
            t.Veins.Add(new VeinDefinition
            {
                DefId = "lapis_quartz_silicon", MinY = 8, MaxY = 24, OriginProbability = 0.06f, Size = 10, Density = 0.45f,
                Bottom = VoxelBlockId.CrystalOre, Between = VoxelBlockId.SiliconOre, Top = VoxelBlockId.CrystalOre,
                Spread = VoxelBlockId.SiliconOre,
            });
            t.Veins.Add(new VeinDefinition
            {
                DefId = "diamond_graphite", Enabled = false, MinY = 3, MaxY = 8, OriginProbability = 0.04f, Size = 8, Density = 0.5f,
                Bottom = VoxelBlockId.Stone, Between = VoxelBlockId.CrystalOre, Top = VoxelBlockId.Stone,
                Spread = VoxelBlockId.Stone,
            });
            t.Veins.Add(new VeinDefinition
            {
                DefId = "redstone", Enabled = false, MinY = 5, MaxY = 13, OriginProbability = 0.06f, Size = 12, Density = 0.45f,
                Bottom = VoxelBlockId.Stone, Between = VoxelBlockId.Stone, Top = VoxelBlockId.Stone,
                Spread = VoxelBlockId.Stone,
            });
            t.Veins.Add(new VeinDefinition
            {
                DefId = "platinum_group", Enabled = false, MinY = 13, MaxY = 16, OriginProbability = 0.025f, Size = 8, Density = 0.4f,
                Bottom = VoxelBlockId.IronOre, Between = VoxelBlockId.SilverOre, Top = VoxelBlockId.SilverOre,
                Spread = VoxelBlockId.GoldOre,
            });

            t.Small.Add(new SmallScatter { Block = VoxelBlockId.IronOre, MinY = 10, MaxY = 28, AveragePerCell = 6f });
            t.Small.Add(new SmallScatter { Block = VoxelBlockId.CopperOre, MinY = 18, MaxY = 33, AveragePerCell = 5f });
            t.Small.Add(new SmallScatter { Block = VoxelBlockId.TinOre, MinY = 18, MaxY = 33, AveragePerCell = 5f });
            t.Small.Add(new SmallScatter { Block = VoxelBlockId.CoalOre, MinY = 14, MaxY = 34, AveragePerCell = 8f });
            t.Small.Add(new SmallScatter { Block = VoxelBlockId.GoldOre, MinY = 6, MaxY = 14, AveragePerCell = 1.5f });
            t.Small.Add(new SmallScatter { Block = VoxelBlockId.LeadOre, MinY = 12, MaxY = 24, AveragePerCell = 5f });
            t.Small.Add(new SmallScatter { Block = VoxelBlockId.AluminiumOre, MinY = 16, MaxY = 26, AveragePerCell = 3f });

            t.PocketProbability = 0.02f;
            t.PocketOres.Add(VoxelBlockId.IronOre);
            t.PocketOres.Add(VoxelBlockId.CopperOre);
            t.PocketOres.Add(VoxelBlockId.TinOre);
            t.PocketOres.Add(VoxelBlockId.CoalOre);
            t.PocketOres.Add(VoxelBlockId.GoldOre);
            t.PocketOres.Add(VoxelBlockId.TungstenOre);
            return t;
        }
    }

    // Одна правка revealed-карты (дельта журнала, план v2 §3.2).
    public struct VoxelDelta
    {
        public int X;
        public int Y;
        public int Z;
        public VoxelBlockId Block;
        public VoxelShape Shape;

        public VoxelDelta(int x, int y, int z, VoxelBlockId block)
            : this(x, y, z, block, VoxelShape.Full)
        {
        }

        public VoxelDelta(int x, int y, int z, VoxelBlockId block, VoxelShape shape)
        {
            X = x;
            Y = y;
            Z = z;
            Block = block;
            Shape = VoxelShapeRules.IsValid(shape) ? shape : VoxelShape.Full;
        }
    }
}
