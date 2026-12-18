using UnityEngine;

namespace ProjectC.World.VoxelMine
{
    // T-VOX37: маркер на инстансе mesh-модуля — по нему прицел понимает,
    // что ЛКМ целится в модуль (снятие через хост), а не в воксель.
    [DisallowMultipleComponent]
    public sealed class VoxelMineModuleInstance : MonoBehaviour
    {
        public int InstanceId;
        public int ModuleIndex;
        public byte Rotation;
    }
}
