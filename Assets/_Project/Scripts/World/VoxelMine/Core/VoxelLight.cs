using System;
using System.Collections.Generic;

namespace ProjectC.World.VoxelMine
{
    // T-VOX31: свет по вокселям (чистое ядро, без Unity).
    // Байт яркости 0..15 на клетку; распространение — BFS с затуханием 1 на шаг
    // через прозрачные клетки (revealed-воздух и тонкие формы), полные кубы и
    // unrevealed-потенциал свет не пропускают (data.IsFullCube).
    // Источники v1:
    //   • небесный свет — столбцы revealed-воздуха от верха playable-полосы вниз
    //     (входной ствол 2×2 и всё, что игрок прокопает наверх), без затухания по вертикали;
    //   • emissive-руды: CrystalOre (13), AntigravOre (14), GoldOre (8) — свет только
    //     в открытые соседние клетки (замурованная в породе руда не светит);
    //   • extraSources — зарезервированный вход для будущих ламп/электрики (T-VOX40+).
    // Видимая реализация — пул point-света в VoxelMineLighting (материалы Cobble/URP Lit
    // не читают vertex color, поэтому «свет в вершины» в v1 не используется).
    public struct VoxelLightSource
    {
        public int X;
        public int Y;
        public int Z;
        public byte Level;
    }

    public struct VoxelLightEmitter
    {
        public int X;
        public int Y;
        public int Z;
        public VoxelBlockId Block;
        public byte Level;
    }

    public sealed class VoxelLightMap
    {
        public const int MaxLight = 15;

        private static readonly int[] DirX = { 1, -1, 0, 0, 0, 0 };
        private static readonly int[] DirY = { 0, 0, 1, -1, 0, 0 };
        private static readonly int[] DirZ = { 0, 0, 0, 0, 1, -1 };

        private readonly VoxelWorldSpec _spec;
        private readonly byte[] _light;
        private readonly List<int>[] _buckets;
        private readonly List<VoxelLightEmitter> _emitters = new List<VoxelLightEmitter>();

        public VoxelWorldSpec Spec { get { return _spec; } }
        public byte[] Levels { get { return _light; } }
        public IReadOnlyList<VoxelLightEmitter> Emitters { get { return _emitters; } }
        public int Version { get; private set; }

        public VoxelLightMap(VoxelWorldSpec spec)
        {
            _spec = spec ?? new VoxelWorldSpec();
            _light = new byte[_spec.SizeX * _spec.SizeY * _spec.SizeZ];
            _buckets = new List<int>[MaxLight + 1];
            for (int i = 0; i <= MaxLight; i++)
            {
                _buckets[i] = new List<int>(64);
            }
        }

        public static byte GetEmission(VoxelBlockId block)
        {
            switch (block)
            {
                case VoxelBlockId.CrystalOre: return 13;
                case VoxelBlockId.AntigravOre: return 14;
                case VoxelBlockId.GoldOre: return 8;
                default: return 0;
            }
        }

        public byte Get(int x, int y, int z)
        {
            if (!_spec.IsInside(x, y, z))
            {
                return 0;
            }

            return _light[_spec.Index(x, y, z)];
        }

        public int CountLit()
        {
            int n = 0;
            for (int i = 0; i < _light.Length; i++)
            {
                if (_light[i] > 0)
                {
                    n++;
                }
            }

            return n;
        }

        public void Rebuild(VoxelWorldData data, IReadOnlyList<VoxelLightSource> extraSources = null)
        {
            if (data == null)
            {
                return;
            }

            VoxelWorldSpec spec = data.Spec;
            if (spec.SizeX != _spec.SizeX || spec.SizeY != _spec.SizeY || spec.SizeZ != _spec.SizeZ)
            {
                throw new InvalidOperationException("VoxelLightMap.Rebuild: размеры мира не совпадают с картой света.");
            }

            Array.Clear(_light, 0, _light.Length);
            _emitters.Clear();
            for (int i = 0; i <= MaxLight; i++)
            {
                _buckets[i].Clear();
            }

            // 1. Небесный свет: колонки revealed-воздуха, открытые сверху в playable-полосе.
            for (int z = 0; z < spec.SizeZ; z++)
            {
                for (int x = 0; x < spec.SizeX; x++)
                {
                    for (int y = spec.PlayableMaxY; y >= spec.PlayableMinY; y--)
                    {
                        if (data.IsFullCube(x, y, z))
                        {
                            break;
                        }

                        int idx = spec.Index(x, y, z);
                        if (_light[idx] < MaxLight)
                        {
                            _light[idx] = MaxLight;
                            _buckets[MaxLight].Add(idx);
                        }
                    }
                }
            }

            // 2. Emissive-руды: свет только в открытые (не полные кубы) соседи.
            for (int y = spec.PlayableMinY; y <= spec.PlayableMaxY; y++)
            {
                for (int z = 0; z < spec.SizeZ; z++)
                {
                    for (int x = 0; x < spec.SizeX; x++)
                    {
                        VoxelBlockId block;
                        if (!data.TryGetRevealedBlock(x, y, z, out block))
                        {
                            continue;
                        }

                        byte emission = GetEmission(block);
                        if (emission == 0)
                        {
                            continue;
                        }

                        bool exposed = false;
                        for (int d = 0; d < 6; d++)
                        {
                            int nx = x + DirX[d];
                            int ny = y + DirY[d];
                            int nz = z + DirZ[d];
                            if (!spec.IsInside(nx, ny, nz) || data.IsFullCube(nx, ny, nz))
                            {
                                continue;
                            }

                            exposed = true;
                            int nidx = spec.Index(nx, ny, nz);
                            if (_light[nidx] < emission)
                            {
                                _light[nidx] = emission;
                                _buckets[emission].Add(nidx);
                            }
                        }

                        if (exposed)
                        {
                            _emitters.Add(new VoxelLightEmitter
                            {
                                X = x,
                                Y = y,
                                Z = z,
                                Block = block,
                                Level = emission,
                            });
                        }
                    }
                }
            }

            // 3. Дополнительные источники (будущие лампы/электрика).
            if (extraSources != null)
            {
                for (int i = 0; i < extraSources.Count; i++)
                {
                    VoxelLightSource source = extraSources[i];
                    if (source.Level == 0 || !spec.IsInside(source.X, source.Y, source.Z)
                        || data.IsFullCube(source.X, source.Y, source.Z))
                    {
                        continue;
                    }

                    byte level = source.Level > MaxLight ? (byte)MaxLight : source.Level;
                    int idx = spec.Index(source.X, source.Y, source.Z);
                    if (_light[idx] < level)
                    {
                        _light[idx] = level;
                        _buckets[level].Add(idx);
                    }
                }
            }

            // 4. Затухание: уровень 15 → 1, на каждом шаге −1 к прозрачным соседям.
            for (int level = MaxLight; level >= 1; level--)
            {
                List<int> bucket = _buckets[level];
                byte next = (byte)(level - 1);
                if (next == 0)
                {
                    continue;
                }

                for (int i = 0; i < bucket.Count; i++)
                {
                    int idx = bucket[i];
                    if (_light[idx] != level)
                    {
                        continue;
                    }

                    int x = idx % spec.SizeX;
                    int rem = idx / spec.SizeX;
                    int z = rem % spec.SizeZ;
                    int y = rem / spec.SizeZ;

                    for (int d = 0; d < 6; d++)
                    {
                        int nx = x + DirX[d];
                        int ny = y + DirY[d];
                        int nz = z + DirZ[d];
                        if (!spec.IsInside(nx, ny, nz) || data.IsFullCube(nx, ny, nz))
                        {
                            continue;
                        }

                        int nidx = spec.Index(nx, ny, nz);
                        if (_light[nidx] >= next)
                        {
                            continue;
                        }

                        _light[nidx] = next;
                        _buckets[next].Add(nidx);
                    }
                }
            }

            Version++;
        }
    }
}
