using System;
using System.Collections.Generic;

namespace ProjectC.World.VoxelMine
{
    // Состояние мира: revealed-карта поверх детерминированного потенциала (T-VOX01).
    // byte=0 — клетка НЕ материализована (адаптивная генерация): рендер/физика видят
    // камень, потенциал вычислится при reveal. byte>0 — материализованный блок (BlockId+1).
    // Единственный путь записи — серверный метод ядра (Mine/Place/Reveal/Collapse):
    // вызывающий слой (хост/клиент) шлёт дельты из возвращаемых списков.
    public sealed class VoxelWorldData
    {
        private readonly byte[] _state;
        // T-VOX36: форма клетки (VoxelShape); 0 = Full. Имеет смысл только для revealed-клеток,
        // параллельный массив не ломает быстрый read-path блоков и сейв-формат _state.
        private readonly byte[] _shapes;

        public VoxelWorldSpec Spec { get; private set; }
        public VeinTable Table { get; private set; }

        public VoxelWorldData(VoxelWorldSpec spec, VeinTable table)
        {
            Spec = spec != null ? spec : new VoxelWorldSpec();
            Table = table != null ? table : VeinTable.CreateDefaultV1();
            _state = new byte[Spec.SizeX * Spec.SizeY * Spec.SizeZ];
            _shapes = new byte[Spec.SizeX * Spec.SizeY * Spec.SizeZ];

            // Рамка объёма материализуется сразу: игрок должен видеть bedrock-границу.
            for (int y = 0; y < Spec.SizeY; y++)
            {
                for (int z = 0; z < Spec.SizeZ; z++)
                {
                    for (int x = 0; x < Spec.SizeX; x++)
                    {
                        if (Spec.IsFrame(x, y, z))
                        {
                            _state[Spec.Index(x, y, z)] = (byte)(VoxelBlockId.Bedrock + 1);
                        }
                    }
                }
            }
        }

        public bool IsInside(int x, int y, int z)
        {
            return Spec.IsInside(x, y, z);
        }

        public bool IsRevealed(int x, int y, int z)
        {
            return Spec.IsInside(x, y, z) && _state[Spec.Index(x, y, z)] != 0;
        }

        // Материализованное значение; false если клетка ещё потенциал (или вне объёма).
        public bool TryGetRevealedBlock(int x, int y, int z, out VoxelBlockId block)
        {
            block = VoxelBlockId.Air;
            if (!IsRevealed(x, y, z))
            {
                return false;
            }

            block = (VoxelBlockId)(_state[Spec.Index(x, y, z)] - 1);
            return true;
        }

        // Материализованные блок и форма клетки (T-VOX36).
        public bool TryGetRevealedState(int x, int y, int z, out VoxelBlockId block, out VoxelShape shape)
        {
            block = VoxelBlockId.Air;
            shape = VoxelShape.Full;
            if (!IsRevealed(x, y, z))
            {
                return false;
            }

            int idx = Spec.Index(x, y, z);
            block = (VoxelBlockId)(_state[idx] - 1);
            byte rawShape = _shapes[idx];
            shape = VoxelShapeRules.IsValid(rawShape) ? (VoxelShape)rawShape : VoxelShape.Full;
            return true;
        }

        // Вид для рендера/физики: не материализованное = камень.
        public VoxelBlockId GetRenderBlock(int x, int y, int z)
        {
            VoxelBlockId block;
            if (TryGetRevealedBlock(x, y, z, out block))
            {
                return block;
            }

            return Spec.IsInside(x, y, z) ? VoxelBlockId.Stone : VoxelBlockId.Bedrock;
        }

        // Форма для рендера/физики: не материализованное и вне объёма — полный куб.
        public VoxelShape GetRenderShape(int x, int y, int z)
        {
            VoxelBlockId block;
            VoxelShape shape;
            if (TryGetRevealedState(x, y, z, out block, out shape))
            {
                return shape;
            }

            return VoxelShape.Full;
        }

        // Полный куб (в т.ч. неrevealed-камень/за границей объёма) — для куллинга граней
        // и правил поддержки. Тонкие формы полным кубом не считаются.
        public bool IsFullCube(int x, int y, int z)
        {
            if (!Spec.IsInside(x, y, z))
            {
                return true;
            }

            VoxelBlockId block;
            VoxelShape shape;
            if (!TryGetRevealedState(x, y, z, out block, out shape))
            {
                return true;
            }

            return block != VoxelBlockId.Air && shape == VoxelShape.Full;
        }

        public bool IsSolidForPhysics(int x, int y, int z)
        {
            if (!Spec.IsInside(x, y, z))
            {
                return true; // за границей мира — стена
            }

            return GetRenderBlock(x, y, z) != VoxelBlockId.Air;
        }

        public VoxelBlockId GetPotential(int x, int y, int z)
        {
            return VoxelGenerator.PotentialBlock(Spec, Table, x, y, z);
        }

        // Материализовать одну клетку из потенциала. Возвращает true, если была потенциалом.
        public bool RevealCell(int x, int y, int z, List<VoxelDelta> deltas)
        {
            if (!Spec.IsInside(x, y, z) || IsRevealed(x, y, z))
            {
                return false;
            }

            VoxelBlockId potential = GetPotential(x, y, z);
            SetRevealed(x, y, z, potential, VoxelShape.Full);
            if (deltas != null)
            {
                deltas.Add(new VoxelDelta(x, y, z, potential, VoxelShape.Full));
            }

            return true;
        }

        // Reveal соседей по 6 граням (дефолт Q12 плана v2).
        public void RevealNeighbors(int x, int y, int z, List<VoxelDelta> deltas)
        {
            RevealCell(x + 1, y, z, deltas);
            RevealCell(x - 1, y, z, deltas);
            RevealCell(x, y + 1, z, deltas);
            RevealCell(x, y - 1, z, deltas);
            RevealCell(x, y, z + 1, deltas);
            RevealCell(x, y, z - 1, deltas);
        }

        // Гарантированный вход: камера 7×3×7 + ствол 2×2 вверх + стартовая штольня 2×2 на 12 м
        // к северу (-Z) от камеры (проходимость при любом сиде, план v2 §3.1; T-VOX10h —
        // из маленькой камеры игрок сразу видит направление выработки и может копать дальше).
        public void InitializeEntrance(int centerX, int floorY, int centerZ, List<VoxelDelta> deltas)
        {
            int top = Spec.PlayableMaxY;
            for (int y = floorY; y <= top; y++)
            {
                for (int dx = -1; dx <= 0; dx++)
                {
                    for (int dz = -1; dz <= 0; dz++)
                    {
                        SetCellAir(centerX + dx, y, centerZ + dz, deltas);
                    }
                }
            }

            for (int y = floorY; y < floorY + 3; y++)
            {
                for (int dx = -3; dx <= 3; dx++)
                {
                    for (int dz = -3; dz <= 3; dz++)
                    {
                        SetCellAir(centerX + dx, y, centerZ + dz, deltas);
                    }
                }
            }

            // Стартовая штольня: 2 шириной × 2 высотой, 12 м к северу от камеры.
            for (int len = 4; len <= 15; len++)
            {
                int z = centerZ - len;
                for (int dx = -1; dx <= 0; dx++)
                {
                    for (int dy = 0; dy <= 1; dy++)
                    {
                        SetCellAir(centerX + dx, floorY + dy, z, deltas);
                    }

                    RevealCell(centerX + dx, floorY - 1, z, deltas);
                    RevealNeighbors(centerX + dx, floorY, z, deltas);
                    RevealNeighbors(centerX + dx, floorY + 1, z, deltas);
                }
            }

            // Пол камеры материализуем потенциалом (может быть руда — не затираем).
            for (int dx = -3; dx <= 3; dx++)
            {
                for (int dz = -3; dz <= 3; dz++)
                {
                    RevealCell(centerX + dx, floorY - 1, centerZ + dz, deltas);
                }
            }

            // Соседи выкопанного — reveal, чтобы ствол/камера не вели в "каменный потенциал":
            // периметр камеры тоже материализуем, иначе её стены видны, но не копаются (T-VOX10i).
            for (int y = floorY; y <= top; y++)
            {
                RevealNeighbors(centerX, y, centerZ, deltas);
                RevealNeighbors(centerX - 1, y, centerZ - 1, deltas);
            }

            for (int y = floorY; y < floorY + 3; y++)
            {
                for (int dx = -3; dx <= 3; dx++)
                {
                    for (int dz = -3; dz <= 3; dz++)
                    {
                        RevealNeighbors(centerX + dx, y, centerZ + dz, deltas);
                    }
                }
            }
        }

        // Выкопать блок: клетка должна быть материализована и разрушимой.
        // Соседи материализуются (адаптивная генерация "по ходу копки").
        public bool TryMine(int x, int y, int z, out VoxelBlockId mined, List<VoxelDelta> deltas)
        {
            mined = VoxelBlockId.Air;
            VoxelBlockId block;
            if (!TryGetRevealedBlock(x, y, z, out block))
            {
                return false;
            }

            if (VoxelBlockRules.IsIndestructible(block) || block == VoxelBlockId.Air)
            {
                return false;
            }

            mined = block;
            SetRevealed(x, y, z, VoxelBlockId.Air, VoxelShape.Full);
            if (deltas != null)
            {
                deltas.Add(new VoxelDelta(x, y, z, VoxelBlockId.Air, VoxelShape.Full));
            }

            RevealNeighbors(x, y, z, deltas);
            return true;
        }

        // Поставить балку в материализованную воздушную клетку (B, план v2 §4.2).
        // Проверка предмета/инвентаря — вызывающий серверный слой, не ядро.
        public bool TryPlaceBeam(int x, int y, int z, List<VoxelDelta> deltas)
        {
            return TryPlaceBeam(x, y, z, VoxelShape.Full, deltas);
        }

        // T-VOX36: серверная установка балки/формы в revealed-воздух.
        public bool TryPlaceBeam(int x, int y, int z, VoxelShape shape, List<VoxelDelta> deltas)
        {
            if (!VoxelShapeRules.IsValid(shape))
            {
                return false;
            }

            VoxelBlockId block;
            if (!TryGetRevealedBlock(x, y, z, out block) || block != VoxelBlockId.Air)
            {
                return false;
            }

            SetRevealed(x, y, z, VoxelBlockId.SupportBeam, shape);
            if (deltas != null)
            {
                deltas.Add(new VoxelDelta(x, y, z, VoxelBlockId.SupportBeam, shape));
            }

            return true;
        }

        // Серверная запись произвольной клетки (хост-пути, обвалы, откаты).
        public bool SetBlock(int x, int y, int z, VoxelBlockId block, List<VoxelDelta> deltas)
        {
            return SetBlock(x, y, z, block, VoxelShape.Full, deltas);
        }

        public bool SetBlock(int x, int y, int z, VoxelBlockId block, VoxelShape shape, List<VoxelDelta> deltas)
        {
            if (!Spec.IsInside(x, y, z))
            {
                return false;
            }

            if (block == VoxelBlockId.Air)
            {
                shape = VoxelShape.Full;
            }
            else if (!VoxelShapeRules.IsValid(shape))
            {
                shape = VoxelShape.Full;
            }

            VoxelBlockId current;
            VoxelShape currentShape;
            bool had = TryGetRevealedState(x, y, z, out current, out currentShape);
            if (had && current == block && currentShape == shape)
            {
                return false;
            }

            SetRevealed(x, y, z, block, shape);
            if (deltas != null)
            {
                deltas.Add(new VoxelDelta(x, y, z, block, shape));
            }

            return true;
        }

        public int CountRevealed()
        {
            int n = 0;
            for (int i = 0; i < _state.Length; i++)
            {
                if (_state[i] != 0)
                {
                    n++;
                }
            }

            return n;
        }

        private void SetCellAir(int x, int y, int z, List<VoxelDelta> deltas)
        {
            if (!Spec.IsInside(x, y, z) || Spec.IsFrame(x, y, z))
            {
                return;
            }

            SetBlock(x, y, z, VoxelBlockId.Air, deltas);
        }

        private void SetRevealed(int x, int y, int z, VoxelBlockId block, VoxelShape shape)
        {
            int idx = Spec.Index(x, y, z);
            _state[idx] = (byte)(block + 1);
            _shapes[idx] = block == VoxelBlockId.Air ? (byte)VoxelShape.Full : (byte)shape;
        }
    }
}
