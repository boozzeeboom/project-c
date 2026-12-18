namespace ProjectC.World.VoxelMine
{
    // T-VOX36 (расширение): удобный снаппинг тонких балок.
    // Чистые правила без Unity: по цепочке одноосных SupportBeam ищем свободный торец,
    // а для новой клетки подбираем форму по уже подходящим к ней торцам балок.
    public static class VoxelBeamSnap
    {
        public const int MaxChainLength = 256;

        public static bool IsStraightBeam(VoxelShape shape)
        {
            return shape == VoxelShape.BeamX || shape == VoxelShape.BeamY || shape == VoxelShape.BeamZ;
        }

        public static bool GetBeamAxis(VoxelShape shape, out int dx, out int dy, out int dz)
        {
            switch (shape)
            {
                case VoxelShape.BeamX:
                    dx = 1; dy = 0; dz = 0;
                    return true;
                case VoxelShape.BeamY:
                    dx = 0; dy = 1; dz = 0;
                    return true;
                case VoxelShape.BeamZ:
                    dx = 0; dy = 0; dz = 1;
                    return true;
                default:
                    dx = 0; dy = 0; dz = 0;
                    return false;
            }
        }

        // Идёт от клетки-балки вдоль (dx,dy,dz) сквозь цепочку таких же балок и
        // возвращает первую клетку за цепочкой (может быть вне мира — отсечёт вызывающий).
        public static void FindChainEnd(
            VoxelWorldData data, int x, int y, int z, int dx, int dy, int dz,
            VoxelShape beamShape, out int endX, out int endY, out int endZ)
        {
            int cx = x;
            int cy = y;
            int cz = z;
            endX = cx + dx;
            endY = cy + dy;
            endZ = cz + dz;
            if (data == null || (dx == 0 && dy == 0 && dz == 0))
            {
                return;
            }

            for (int i = 0; i < MaxChainLength; i++)
            {
                int nx = cx + dx;
                int ny = cy + dy;
                int nz = cz + dz;
                if (!data.IsInside(nx, ny, nz))
                {
                    endX = nx;
                    endY = ny;
                    endZ = nz;
                    return;
                }

                VoxelBlockId block;
                VoxelShape shape;
                if (!data.TryGetRevealedState(nx, ny, nz, out block, out shape)
                    || block != VoxelBlockId.SupportBeam || shape != beamShape)
                {
                    endX = nx;
                    endY = ny;
                    endZ = nz;
                    return;
                }

                cx = nx;
                cy = ny;
                cz = nz;
            }

            endX = cx + dx;
            endY = cy + dy;
            endZ = cz + dz;
        }

        // Если к целевой клетке подходит торец существующей балки, возвращает её форму
        // (предпочтение — preferred/авто-форма, если она уже стыкуется; иначе X → Y → Z).
        public static VoxelShape ConnectedBeamShape(
            VoxelWorldData data, int tx, int ty, int tz, VoxelShape preferred)
        {
            if (data == null)
            {
                return preferred;
            }

            if (IsStraightBeam(preferred) && HasBeamEndAt(data, tx, ty, tz, preferred))
            {
                return preferred;
            }

            if (HasBeamEndAt(data, tx, ty, tz, VoxelShape.BeamX))
            {
                return VoxelShape.BeamX;
            }

            if (HasBeamEndAt(data, tx, ty, tz, VoxelShape.BeamY))
            {
                return VoxelShape.BeamY;
            }

            if (HasBeamEndAt(data, tx, ty, tz, VoxelShape.BeamZ))
            {
                return VoxelShape.BeamZ;
            }

            return preferred;
        }

        private static bool HasBeamEndAt(VoxelWorldData data, int tx, int ty, int tz, VoxelShape shape)
        {
            int dx;
            int dy;
            int dz;
            if (!GetBeamAxis(shape, out dx, out dy, out dz))
            {
                return false;
            }

            return IsBeamCell(data, tx + dx, ty + dy, tz + dz, shape)
                || IsBeamCell(data, tx - dx, ty - dy, tz - dz, shape);
        }

        private static bool IsBeamCell(VoxelWorldData data, int x, int y, int z, VoxelShape shape)
        {
            if (!data.IsInside(x, y, z))
            {
                return false;
            }

            VoxelBlockId block;
            VoxelShape actual;
            return data.TryGetRevealedState(x, y, z, out block, out actual)
                && block == VoxelBlockId.SupportBeam && actual == shape;
        }
    }
}
