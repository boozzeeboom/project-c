namespace ProjectC.World.VoxelMine
{
    // Идентификаторы воксель-блоков шахты (план v2, T-VOX01).
    // Значения — только добавляются в конец (сейвы/журнал хранят byte).
    public enum VoxelBlockId : byte
    {
        Air = 0,
        Stone = 1,
        Bedrock = 2,

        // Целевые руды жил (GT-плиты, см. VeinTable) и small-присыпки.
        IronOre = 3,      // гематит / лимонит-хосты v1 свёрнуты в одну руду
        CopperOre = 4,    // халькопирит / Cu-spread
        TinOre = 5,       // касситерит
        CoalOre = 6,
        LeadOre = 7,      // галена
        SilverOre = 8,    // Between-слой галеновой жилы
        GoldOre = 9,      // только Spread-присыпка золотой жилы
        AntigravOre = 10, // ProjectC-only, глубочайшая полоса
        CrystalOre = 11,  // кварц/лазурит-подтип v1; алмаз-GT (def выключен)
        AluminiumOre = 12,
        TungstenOre = 13, // вольфрамовая группа (GT: 7 руд схлопнуты в одну)
        SiliconOre = 14,

        // Балка-опора: ставится игроком по B за 1 Teak Beam (T-VOX02+).
        SupportBeam = 15,
    }

    public static class VoxelBlockRules
    {
        // Неразрушимые блоки: копка запрещена ядром, клиент/сервер не уточняют.
        public static bool IsIndestructible(VoxelBlockId block)
        {
            return block == VoxelBlockId.Bedrock;
        }

        // Твёрдость: твёрдый блок занимает клетку (физика, устойчивость, мешинг).
        public static bool IsSolid(VoxelBlockId block)
        {
            return block != VoxelBlockId.Air;
        }

        // Руда: строгий инструмент (кирка) решает вызывающий слой по каталогу;
        // ядро различает только "это не камень" для reveal/статистики.
        public static bool IsOre(VoxelBlockId block)
        {
            return block >= VoxelBlockId.IronOre && block <= VoxelBlockId.SiliconOre;
        }
    }
}
