using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.VoxelMine
{
    // T-VOX37: запись каталога mesh-модуля (готового префаба-строения шахты).
    // Модуль занимает прямоугольный footprint в клетках (anchor = минимальный угол),
    // поворот — четверти вокруг Y (нечётный меняет X/Z местами).
    [Serializable]
    public sealed class VoxelMineModuleEntry
    {
        public string Id = "";
        public string DisplayName = "";
        public GameObject Prefab;
        public int SizeX = 1;
        public int SizeY = 1;
        public int SizeZ = 1;
        // Стоимость установки (CostQuantity = 0 — бесплатно; задел под T-VOX30).
        public string CostItemName = "";
        public int CostItemIdHint;
        public int CostQuantity;
    }

    [CreateAssetMenu(menuName = "ProjectC/World/Voxel Mine Module Catalog", fileName = "VoxelMineModuleCatalog")]
    public sealed class VoxelMineModuleCatalog : ScriptableObject
    {
        public const string ResourceName = "World/VoxelMine/VoxelMineModuleCatalog";

        [SerializeField] private List<VoxelMineModuleEntry> _entries = new List<VoxelMineModuleEntry>();

        public int Count
        {
            get { return _entries != null ? _entries.Count : 0; }
        }

        public VoxelMineModuleEntry Get(int index)
        {
            if (_entries == null || index < 0 || index >= _entries.Count)
            {
                return null;
            }

            return _entries[index];
        }

        public static VoxelMineModuleCatalog Load()
        {
            return Resources.Load<VoxelMineModuleCatalog>(ResourceName);
        }

        // Размер footprint в клетках с учётом поворота (0..3 — четверти вокруг Y).
        public static void GetFootprintSize(VoxelMineModuleEntry entry, byte rotation, out int sizeX, out int sizeY, out int sizeZ)
        {
            if (entry == null)
            {
                sizeX = 1;
                sizeY = 1;
                sizeZ = 1;
                return;
            }

            sizeX = Mathf.Max(1, entry.SizeX);
            sizeY = Mathf.Max(1, entry.SizeY);
            sizeZ = Mathf.Max(1, entry.SizeZ);
            if ((rotation & 1) != 0)
            {
                int tmp = sizeX;
                sizeX = sizeZ;
                sizeZ = tmp;
            }
        }

        public static bool FootprintsOverlap(
            int ax, int ay, int az, int asx, int asy, int asz,
            int bx, int by, int bz, int bsx, int bsy, int bsz)
        {
            return ax < bx + bsx && ax + asx > bx
                && ay < by + bsy && ay + asy > by
                && az < bz + bsz && az + asz > bz;
        }
    }

    // T-VOX37: размещённый модуль на хосте и в зеркале вида.
    public struct VoxelModulePlacement
    {
        public int InstanceId;
        public int X;
        public int Y;
        public int Z;
        public byte ModuleIndex;
        public byte Rotation;
    }
}
