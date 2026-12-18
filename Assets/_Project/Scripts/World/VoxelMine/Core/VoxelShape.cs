namespace ProjectC.World.VoxelMine
{
    // T-VOX36: форма блока внутри клетки 1×1×1 м.
    // Значения — только добавлять в конец (байт уходит в дельты/снапшот/будущий сейв).
    // Full = 0 — полный куб (поведение всех блоков до T-VOX36 и форма по умолчанию).
    public enum VoxelShape : byte
    {
        Full = 0,
        BeamX = 1,  // горизонтальная балка по X: 1.0 × 0.25 × 0.25, по центру клетки
        BeamY = 2,  // стойка по Y: 0.25 × 1.0 × 0.25, по центру клетки
        BeamZ = 3,  // горизонтальная балка по Z: 0.25 × 0.25 × 1.0, по центру клетки
        Slab = 4,   // нижняя плита: 1.0 × 0.5 × 1.0 от пола клетки
        Corner = 5, // уголок в плоскости XY: вертикальная планка у X=0 + горизонтальная у Y=0
    }

    // Прямоугольный бокс в локальных координатах клетки (0..1), без зависимости от UnityEngine.
    public struct VoxelBox
    {
        public float MinX;
        public float MinY;
        public float MinZ;
        public float MaxX;
        public float MaxY;
        public float MaxZ;

        public VoxelBox(float minX, float minY, float minZ, float maxX, float maxY, float maxZ)
        {
            MinX = minX;
            MinY = minY;
            MinZ = minZ;
            MaxX = maxX;
            MaxY = maxY;
            MaxZ = maxZ;
        }
    }

    public static class VoxelShapeRules
    {
        public const float BeamThickness = 0.25f;
        public const int MaxBoxes = 2;

        private const float Lo = (1f - BeamThickness) * 0.5f;
        private const float Hi = 1f - Lo;

        public static bool IsValid(byte shape)
        {
            return shape <= (byte)VoxelShape.Corner;
        }

        public static bool IsValid(VoxelShape shape)
        {
            return IsValid((byte)shape);
        }

        public static bool IsFull(VoxelShape shape)
        {
            return shape == VoxelShape.Full;
        }

        // Заполняет буфер боксами формы; возвращает их число (1 или 2).
        public static int GetBoxes(VoxelShape shape, VoxelBox[] buffer)
        {
            switch (shape)
            {
                case VoxelShape.BeamX:
                    buffer[0] = new VoxelBox(0f, Lo, Lo, 1f, Hi, Hi);
                    return 1;
                case VoxelShape.BeamY:
                    buffer[0] = new VoxelBox(Lo, 0f, Lo, Hi, 1f, Hi);
                    return 1;
                case VoxelShape.BeamZ:
                    buffer[0] = new VoxelBox(Lo, Lo, 0f, Hi, Hi, 1f);
                    return 1;
                case VoxelShape.Slab:
                    buffer[0] = new VoxelBox(0f, 0f, 0f, 1f, 0.5f, 1f);
                    return 1;
                case VoxelShape.Corner:
                    // Вертикальная планка у X=0 и горизонтальная у Y=0 (без наложения объёмов).
                    buffer[0] = new VoxelBox(0f, 0f, Lo, BeamThickness, 1f, Hi);
                    buffer[1] = new VoxelBox(BeamThickness, 0f, Lo, 1f, BeamThickness, Hi);
                    return 2;
                default:
                    buffer[0] = new VoxelBox(0f, 0f, 0f, 1f, 1f, 1f);
                    return 1;
            }
        }

        // Геометрия доходит до верхней грани клетки — может держать блок сверху.
        public static bool SupportsAbove(VoxelShape shape)
        {
            return shape == VoxelShape.Full || shape == VoxelShape.BeamY || shape == VoxelShape.Corner;
        }

        // Геометрия доходит до нижней грани клетки — может опираться на блок снизу/висеть на верхнем.
        public static bool TouchesBottom(VoxelShape shape)
        {
            return shape == VoxelShape.Full || shape == VoxelShape.BeamY
                || shape == VoxelShape.Slab || shape == VoxelShape.Corner;
        }

        // Может ли форма тянуть горизонтальную опору вдоль шага (dx,dz) на тот же Y.
        public static bool CanCarryHorizontally(VoxelShape shape, int dx, int dz)
        {
            if (dx != 0)
            {
                return shape == VoxelShape.Full || shape == VoxelShape.BeamX
                    || shape == VoxelShape.Slab || shape == VoxelShape.Corner;
            }

            if (dz != 0)
            {
                return shape == VoxelShape.Full || shape == VoxelShape.BeamZ
                    || shape == VoxelShape.Slab;
            }

            return false;
        }

        public static string DisplayName(VoxelShape shape)
        {
            switch (shape)
            {
                case VoxelShape.BeamX: return "балка X (1/4)";
                case VoxelShape.BeamY: return "стойка Y (1/4)";
                case VoxelShape.BeamZ: return "балка Z (1/4)";
                case VoxelShape.Slab: return "плита 1/2";
                case VoxelShape.Corner: return "уголок 1/4";
                default: return "полный блок";
            }
        }
    }
}
