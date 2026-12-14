using System;

namespace ProjectC.World.VoxelMine
{
    // Стабильный детерминированный хэш (T-VOX01, план v2 §3).
    // НЕ использовать string.GetHashCode / System.Random: нужна одинаковая
    // функция потенциала на всех пирах и между запусками (splitmix64-микс).
    public static class VoxelHash
    {
        // FNV-1a для defId-строк: стабилен между процессами и платформами.
        public static ulong HashString(string value)
        {
            if (value == null)
            {
                return 1469598103934665603UL;
            }

            ulong hash = 1469598103934665603UL;
            for (int i = 0; i < value.Length; i++)
            {
                hash ^= value[i];
                hash *= 1099511628211UL;
            }

            return hash;
        }

        // Микс координат в 64 бита. Порядок аргументов фиксирован вызывающими.
        public static ulong Mix(ulong seed, long a, long b, long c, long d)
        {
            ulong h = seed + 0x9E3779B97F4A7C15UL;
            h = MixStep(h, a);
            h = MixStep(h, b);
            h = MixStep(h, c);
            h = MixStep(h, d);
            return h;
        }

        private static ulong MixStep(ulong h, long value)
        {
            ulong x = h ^ unchecked((ulong)value + 0x9E3779B97F4A7C15UL + (h << 6) + (h >> 2));
            x ^= x >> 30;
            x *= 0xBF58476D1CE4E5B9UL;
            x ^= x >> 27;
            x *= 0x94D049BB133111EBUL;
            x ^= x >> 31;
            return x;
        }

        // Равномерное [0,1) из старших бит хэша.
        public static float Uniform01(ulong hash)
        {
            return (hash >> 11) * (1f / 9007199254740992f);
        }

        public static ulong Hash4(ulong seed, long a, long b, long c, long d)
        {
            return Mix(seed, a, b, c, d);
        }

        // Положительное/отрицательное деление для origin-ячеек (клетки у 0 и миры за ним).
        public static int FloorDiv(int value, int divisor)
        {
            int q = value / divisor;
            if ((value % divisor != 0) && ((value < 0) != (divisor < 0)))
            {
                q--;
            }

            return q;
        }

        public static int Mod(int value, int modulus)
        {
            int r = value % modulus;
            return r < 0 ? r + modulus : r;
        }
    }

    // Спецификация объёма мира шахты (чистые данные ядра, T-VOX01).
    // Unity-слой (VoxelMineConfig SO) конвертирует свои поля в эту структуру.
    public sealed class VoxelWorldSpec
    {
        public int SizeX = 64;
        public int SizeY = 40;
        public int SizeZ = 64;

        // Толщина bedrock-рамки со всех сторон объёма (не прокопаться наружу).
        public int FrameThickness = 2;

        // Порог 3D value-noise пещер: ниже порога потенциал = Air.
        // ~0.34 ≈ 15% объёма (0.42 давал ~27% — швейцарский сыр, замерено в T-VOX01).
        public float CaveThreshold = 0.34f;

        // Масштаб решётки шума пещер в блоках (больше = крупнее пещеры).
        public int CaveScale = 4;

        // Сид мира (фиксируется при создании, хранится в заголовке сейва).
        public ulong Seed = 1234567UL;

        public int Index(int x, int y, int z)
        {
            return (y * SizeZ + z) * SizeX + x;
        }

        public bool IsInside(int x, int y, int z)
        {
            return x >= 0 && y >= 0 && z >= 0 && x < SizeX && y < SizeY && z < SizeZ;
        }

        public bool IsFrame(int x, int y, int z)
        {
            int t = FrameThickness;
            return x < t || z < t || x >= SizeX - t || z >= SizeZ - t
                || y < t || y >= SizeY - t;
        }

        // Playable-полоса по Y (внутри рамки): минимумы/максимумы жил клампятся сюда.
        public int PlayableMinY
        {
            get { return FrameThickness; }
        }

        public int PlayableMaxY
        {
            get { return SizeY - FrameThickness - 1; }
        }
    }
}
