using ProjectC.Audio;
using UnityEngine;

namespace ProjectC.World.VoxelMine
{
    // T-VOX32: звуки воксельной шахты по материалу блока. Переиспользуем банк
    // Resources/Audio/Gather и пул GatherSfxController (SFX-миксер, 3D, 4..60 м):
    // удары копки — у добывающего, разрушение/обвал/установка — у всех, кто
    // получил дельту (локальная косметика, сеть звук не синхронизирует).
    public static class VoxelMineSfx
    {
        // T-VOX32b: общий множитель громкости звуков шахты (крутится в F11-тюнере).
        public static float GlobalVolume = 1f;

        // T-VOX32c: базовая приглушка шахты относительно нодов сбора: в шахте 4 звука на блок
        // (¼/½/¾ удара + разрушение) идут плотным потоком, поэтому при F11=1 берём часть громкости.
        private const float MineMixGain = 0.75f;

        private static float _lastDeniedTime = float.NegativeInfinity;

        public static GatherSfxKind KindFor(VoxelBlockId block)
        {
            switch (block)
            {
                case VoxelBlockId.CrystalOre:
                case VoxelBlockId.SiliconOre:
                    return GatherSfxKind.Crystal;
                case VoxelBlockId.AntigravOre:
                    return GatherSfxKind.Antigrav;
                case VoxelBlockId.CopperOre:
                case VoxelBlockId.TinOre:
                case VoxelBlockId.SilverOre:
                case VoxelBlockId.GoldOre:
                case VoxelBlockId.AluminiumOre:
                    return GatherSfxKind.OreBright;
                case VoxelBlockId.SupportBeam:
                    return GatherSfxKind.Wood;
                default:
                    // Камень/углуби и тяжёлые руды (железо, свинец, вольфрам, уголь) — OreHeavy.
                    return GatherSfxKind.OreHeavy;
            }
        }

        public static void PlayHit(Vector3 worldPosition, VoxelBlockId block)
        {
            GatherSfxController sfx = GatherSfxController.Instance;
            if (sfx == null)
            {
                return;
            }

            sfx.PlayHit(worldPosition, KindFor(block), GlobalVolume * MineMixGain);
        }

        public static void PlayBreak(Vector3 worldPosition, VoxelBlockId block)
        {
            GatherSfxController sfx = GatherSfxController.Instance;
            if (sfx == null)
            {
                return;
            }

            // T-VOX32d: отдельный звук разрушения блока (осыпь по материалу), негромкий.
            sfx.PlayBreak(worldPosition, KindFor(block), GlobalVolume * MineMixGain);
        }

        public static void PlayCollapse(Vector3 worldPosition)
        {
            GatherSfxController sfx = GatherSfxController.Instance;
            if (sfx == null)
            {
                return;
            }

            sfx.PlayDepleted(worldPosition, GlobalVolume * MineMixGain);
        }

        public static void PlayDenied(Vector3 worldPosition)
        {
            if (Time.unscaledTime - _lastDeniedTime < 0.25f)
            {
                return;
            }

            _lastDeniedTime = Time.unscaledTime;
            GatherSfxController sfx = GatherSfxController.Instance;
            if (sfx == null)
            {
                return;
            }

            sfx.PlayDenied(worldPosition, GlobalVolume * MineMixGain);
        }
    }
}
