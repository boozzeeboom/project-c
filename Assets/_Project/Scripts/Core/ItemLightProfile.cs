using UnityEngine;

namespace ProjectC.Items
{
    // T-VOX38: встроенный источник света предмета (фонарь-каска, поясной фонарь).
    // Профиль читается VoxelMineLighting из ItemData.lightProfile надетого предмета.
    public enum ItemLightKind : byte
    {
        HeadSpot = 0,
        BeltAoe = 1,
    }

    [CreateAssetMenu(fileName = "Light_", menuName = "Project C/Items/Item Light Profile", order = 21)]
    public sealed class ItemLightProfile : ScriptableObject
    {
        [Header("Тип")]
        [Tooltip("HeadSpot — направленный луч от головы (каска); BeltAoe — точечный AOE-свет на поясе.")]
        public ItemLightKind kind = ItemLightKind.HeadSpot;

        [Header("Свет")]
        public Color color = new Color(1f, 0.93f, 0.80f, 1f);
        [Min(0f)] public float intensity = 6.5f;
        [Min(0.1f)] public float range = 22f;
        [Range(1f, 179f)] public float spotAngle = 58f;
        [Range(0f, 179f)] public float innerSpotAngle = 28f;
        public bool castShadows = true;
    }
}
